using System;
using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;

namespace SnapLite.Services.Audio;

/// <summary>
/// 识别模型的存放与下载。模型不进安装包（流式 71 MB / 高精度 223 MB），第一次用的时候下。
/// </summary>
public static class AsrModel
{
    private const string StreamArchive = "sherpa-onnx-streaming-zipformer-zh-14M-2023-02-23.tar.bz2";
    private const string StreamFolder = "sherpa-onnx-streaming-zipformer-zh-14M-2023-02-23";

    private const string ParaArchive = "sherpa-onnx-paraformer-zh-2023-09-14.tar.bz2";
    private const string ParaFolder = "sherpa-onnx-paraformer-zh-2023-09-14";

    // github 的 release 在国内经常断，走 gh-proxy 中转；同一个文件，内容不变
    private const string BaseUrl =
        "https://gh-proxy.com/https://github.com/k2-fsa/sherpa-onnx/releases/download/asr-models/";

    public static string RootDir => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "SnapLite", "asr");

    public static string ModelDir => Path.Combine(RootDir, "model");

    public static string ParaDir => Path.Combine(RootDir, "para");

    public static string ScriptPath => Path.Combine(RootDir, "asr_stream.py");

    public static string EncoderPath => Path.Combine(ModelDir, "encoder-epoch-99-avg-1.int8.onnx");

    public static string DecoderPath => Path.Combine(ModelDir, "decoder-epoch-99-avg-1.onnx");

    public static string JoinerPath => Path.Combine(ModelDir, "joiner-epoch-99-avg-1.int8.onnx");

    public static string TokensPath => Path.Combine(ModelDir, "tokens.txt");

    public static bool IsReady =>
        File.Exists(EncoderPath) && File.Exists(DecoderPath) && File.Exists(JoinerPath) && File.Exists(TokensPath);

    public static string ParaModelPath => Path.Combine(ParaDir, "model.int8.onnx");

    public static string ParaTokensPath => Path.Combine(ParaDir, "tokens.txt");

    public static bool IsParaReady => File.Exists(ParaModelPath) && File.Exists(ParaTokensPath);

    /// <summary>把随程序打包的 asr_stream.py 释放到用户目录（每次都覆盖，保证和程序版本一致）。</summary>
    public static string EnsureScript()
    {
        Directory.CreateDirectory(RootDir);
        Assembly assembly = Assembly.GetExecutingAssembly();
        string? name = Array.Find(assembly.GetManifestResourceNames(),
            n => n.EndsWith("asr_stream.py", StringComparison.OrdinalIgnoreCase));

        if (name == null)
            throw new InvalidOperationException("程序里没打包 asr_stream.py，构建配置漏了 EmbeddedResource。");

        using Stream stream = assembly.GetManifestResourceStream(name)
            ?? throw new InvalidOperationException("读不出 asr_stream.py 资源。");
        using FileStream file = File.Create(ScriptPath);
        stream.CopyTo(file);
        return ScriptPath;
    }

    /// <summary>下载并解压流式模型。progress 报的是人能看懂的阶段文字。</summary>
    public static Task DownloadAsync(IProgress<string>? progress, CancellationToken ct = default) =>
        DownloadAsync(StreamArchive, StreamFolder, "model", "下载模型", progress, ct);

    /// <summary>下载高精度（paraformer）模型，约 223 MB。</summary>
    public static Task DownloadParaAsync(IProgress<string>? progress, CancellationToken ct = default) =>
        DownloadAsync(ParaArchive, ParaFolder, "para", "下载高精度模型", progress, ct);

    private static async Task DownloadAsync(
        string archiveName,
        string folderName,
        string targetDirName,
        string label,
        IProgress<string>? progress,
        CancellationToken ct)
    {
        Directory.CreateDirectory(RootDir);
        string archive = Path.Combine(RootDir, archiveName);
        string target = Path.Combine(RootDir, targetDirName);

        progress?.Report("连接下载源…");
        using var http = new HttpClient { Timeout = TimeSpan.FromMinutes(40) };
        http.DefaultRequestHeaders.UserAgent.ParseAdd("SnapLite/0.6");

        using HttpResponseMessage response =
            await http.GetAsync(BaseUrl + archiveName, HttpCompletionOption.ResponseHeadersRead, ct);
        response.EnsureSuccessStatusCode();
        long? total = response.Content.Headers.ContentLength;

        await using (Stream remote = await response.Content.ReadAsStreamAsync(ct))
        await using (FileStream local = File.Create(archive))
        {
            var buffer = new byte[81920];
            long done = 0;
            int read;
            int lastPercent = -1;

            while ((read = await remote.ReadAsync(buffer, ct)) > 0)
            {
                await local.WriteAsync(buffer.AsMemory(0, read), ct);
                done += read;
                if (total is > 0)
                {
                    int percent = (int)(done * 100 / total.Value);
                    if (percent != lastPercent)
                    {
                        lastPercent = percent;
                        progress?.Report($"{label} {percent}% · {done / 1048576.0:0.0}/{total.Value / 1048576.0:0.0} MB");
                    }
                }
                else
                {
                    progress?.Report($"{label} {done / 1048576.0:0.0} MB");
                }
            }
        }

        progress?.Report("解压模型…");
        await ExtractAsync(archive, folderName, target, ct);

        try
        {
            File.Delete(archive);
        }
        catch
        {
            // 删不掉就留着，不影响使用
        }

        bool ok = Directory.Exists(target) && Directory.GetFiles(target).Length > 0;
        progress?.Report(ok ? "模型就绪" : "解压完了，但文件不全，请重试");
        if (!ok)
            throw new InvalidOperationException("解压后的模型文件不完整。");
    }

    private static async Task ExtractAsync(string archive, string folderName, string target, CancellationToken ct)
    {
        string tar = Path.Combine(Environment.SystemDirectory, "tar.exe");
        if (!File.Exists(tar))
            tar = "tar";

        var psi = new ProcessStartInfo(tar, $"-xjf \"{archive}\" -C \"{RootDir}\"")
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardError = true,
            RedirectStandardOutput = true
        };

        using var process = Process.Start(psi) ?? throw new InvalidOperationException("起不来 tar.exe。");
        string error = await process.StandardError.ReadToEndAsync(ct);
        await process.WaitForExitAsync(ct);

        if (process.ExitCode != 0)
            throw new InvalidOperationException("解压失败：" + error.Trim());

        string extracted = Path.Combine(RootDir, folderName);
        if (!Directory.Exists(extracted))
            return;

        Directory.CreateDirectory(target);
        foreach (string file in Directory.GetFiles(extracted))
            File.Move(file, Path.Combine(target, Path.GetFileName(file)), overwrite: true);

        try
        {
            Directory.Delete(extracted, recursive: true);
        }
        catch
        {
            // 留个空目录无所谓
        }
    }
}
