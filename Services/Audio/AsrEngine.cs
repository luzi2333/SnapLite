using System;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace SnapLite.Services.Audio;

/// <summary>
/// 把 sherpa-onnx 的 python 辅助进程包成一个可喂流的对象：
/// 我们喂 16 kHz float32 的 PCM，它吐回 JSON 行（partial / final）。
/// </summary>
public sealed class AsrEngine : IDisposable
{
    private Process? _process;
    private Stream? _stdin;
    private readonly BlockingCollection<byte[]> _queue = new(new ConcurrentQueue<byte[]>(), 256);
    private Thread? _writer;
    private CancellationTokenSource? _cts;

    public event Action? Ready;
    public event Action<string>? Partial;
    public event Action<string>? Final;
    /// <summary>带序号的定稿行（序号从 0 开始，和 final 的先后一致）。</summary>
    public event Action<int, string>? FinalLine;
    /// <summary>高精度模型重认后的那一行，参数是序号和新文字。</summary>
    public event Action<int, string>? Refined;
    public event Action<string>? Failed;
    /// <summary>进程提前退出时触发，参数是退出码。</summary>
    public event Action<int>? Exited;

    public bool IsRunning => _process is { HasExited: false };

    /// <summary>启动解释器并等它报 ready。</summary>
    public async Task<bool> StartAsync(
        string modelDir,
        string scriptPath,
        string? refineModelDir = null,
        CancellationToken ct = default)
    {
        if (IsRunning)
            return true;

        string python = FindPython();
        if (python.Length == 0)
        {
            Failed?.Invoke("没找到 python。装一个 3.9+ 的 Python，并确保它能被命令行调用。");
            return false;
        }

        var psi = new ProcessStartInfo
        {
            FileName = python,
            UseShellExecute = false,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8,
            WorkingDirectory = Path.GetDirectoryName(scriptPath) ?? Environment.CurrentDirectory
        };
        psi.ArgumentList.Add("-X");
        psi.ArgumentList.Add("utf8");
        psi.ArgumentList.Add("-u");
        psi.ArgumentList.Add(scriptPath);
        psi.ArgumentList.Add("--model");
        psi.ArgumentList.Add(modelDir);
        if (!string.IsNullOrEmpty(refineModelDir))
        {
            psi.ArgumentList.Add("--refine-model");
            psi.ArgumentList.Add(refineModelDir);
        }
        psi.Environment["PYTHONIOENCODING"] = "utf-8";

        var readySignal = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        _cts = CancellationTokenSource.CreateLinkedTokenSource(ct);

        try
        {
            _process = new Process { StartInfo = psi, EnableRaisingEvents = true };
            _process.Exited += (_, _) =>
            {
                int code = -1;
                try
                {
                    code = _process?.ExitCode ?? -1;
                }
                catch
                {
                    // 拿不到退出码就按 -1 报
                }

                readySignal.TrySetResult(false);
                Exited?.Invoke(code);
            };

            _process.Start();
            _stdin = _process.StandardInput.BaseStream;

            _ = Task.Run(() => PumpStdoutAsync(_process.StandardOutput, readySignal));
            _ = Task.Run(() => PumpStderrAsync(_process.StandardError));

            _writer = new Thread(WriterLoop) { IsBackground = true, Name = "SnapLite.AsrWriter" };
            _writer.Start();

            // 调用方可能是在 UI 线程上同步等这个结果，所以这里不能用 await（会把
            // continuation 排回被阻塞的 Dispatcher）；同步 Wait 最稳。
            bool gotReady = readySignal.Task.Wait(TimeSpan.FromSeconds(30), ct);
            if (!gotReady || !readySignal.Task.Result)
            {
                Failed?.Invoke("识别引擎没能在 30 秒内准备好，看看 python 里装没装 sherpa-onnx。");
                Stop();
                return false;
            }

            return true;
        }
        catch (Exception ex)
        {
            Failed?.Invoke("启动识别引擎失败：" + ex.Message);
            Stop();
            return false;
        }
    }

    /// <summary>喂 16 kHz 单声道 float 样本。内部排队，不阻塞采集线程。</summary>
    public void Feed(float[] samples)
    {
        if (!IsRunning || samples.Length == 0)
            return;

        var bytes = new byte[samples.Length * sizeof(float)];
        Buffer.BlockCopy(samples, 0, bytes, 0, bytes.Length);
        if (!_queue.TryAdd(bytes))
            _queue.TryTake(out _); // 队列满了丢最旧的，宁可丢一点也别卡住采集
    }

    private void WriterLoop()
    {
        try
        {
            foreach (byte[] bytes in _queue.GetConsumingEnumerable(_cts?.Token ?? CancellationToken.None))
            {
                if (_stdin == null)
                    break;

                _stdin.Write(bytes, 0, bytes.Length);
                _stdin.Flush();
            }
        }
        catch
        {
            // 进程退出时写管道会抛，忽略
        }
    }

    private async Task PumpStdoutAsync(StreamReader reader, TaskCompletionSource<bool> ready)
    {
        try
        {
            while (await reader.ReadLineAsync() is { } line)
            {
                if (line.Length == 0)
                    continue;

                try
                {
                    using JsonDocument doc = JsonDocument.Parse(line);
                    JsonElement root = doc.RootElement;
                    string type = root.TryGetProperty("type", out JsonElement t) ? t.GetString() ?? "" : "";

                    switch (type)
                    {
                        case "ready":
                            ready.TrySetResult(true);
                            Ready?.Invoke();
                            break;
                        case "partial":
                            Partial?.Invoke(GetText(root));
                            break;
                        case "final":
                            string finalText = GetText(root);
                            int index = root.TryGetProperty("index", out JsonElement idx) && idx.TryGetInt32(out int n)
                                ? n
                                : -1;
                            Final?.Invoke(finalText);
                            FinalLine?.Invoke(index, finalText);
                            break;
                        case "refine":
                            if (root.TryGetProperty("index", out JsonElement ridx) && ridx.TryGetInt32(out int ri))
                                Refined?.Invoke(ri, GetText(root));
                            break;
                        case "error":
                            Failed?.Invoke(GetText(root));
                            break;
                    }
                }
                catch (JsonException)
                {
                    // 非 JSON 行（例如 python 的警告）忽略
                }
            }
        }
        catch
        {
            // 读管道结束
        }
    }

    private static string GetText(JsonElement root) =>
        root.TryGetProperty("text", out JsonElement text) ? text.GetString() ?? "" :
        root.TryGetProperty("message", out JsonElement message) ? message.GetString() ?? "" : "";

    private Task PumpStderrAsync(StreamReader reader) =>
        Task.Run(async () =>
        {
            try
            {
                while (await reader.ReadLineAsync() is { } line)
                {
                    if (line.Contains("Error", StringComparison.OrdinalIgnoreCase))
                        Failed?.Invoke(line.Trim());
                }
            }
            catch
            {
                // 忽略
            }
        });

    public void Stop()
    {
        try
        {
            _queue.CompleteAdding();
        }
        catch
        {
            // 已关闭
        }

        try
        {
            _stdin?.Close();
        }
        catch
        {
            // 忽略
        }

        _cts?.Cancel();

        try
        {
            if (_process is { HasExited: false })
            {
                if (!_process.WaitForExit(1200))
                    _process.Kill(true);
            }
        }
        catch
        {
            // 进程可能已退
        }

        _process?.Dispose();
        _process = null;
        _stdin = null;
    }

    private static string FindPython()
    {
        foreach (string candidate in new[] { "python", "python3", "py" })
        {
            try
            {
                var psi = new ProcessStartInfo(candidate, "--version")
                {
                    UseShellExecute = false,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    CreateNoWindow = true
                };
                using var p = Process.Start(psi);
                if (p == null)
                    continue;
                p.WaitForExit(2500);
                if (p.HasExited && p.ExitCode == 0)
                    return candidate;
            }
            catch
            {
                // 试下一个
            }
        }

        return "";
    }

    public void Dispose() => Stop();
}
