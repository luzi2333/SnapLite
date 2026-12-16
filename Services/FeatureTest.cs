using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Threading;
using System.Windows.Media.Imaging;
using SnapLite.Services.Audio;

namespace SnapLite.Services;

/// <summary>给 OCR / 翻译这两条新链路留的命令行自检入口，GUI 之外也能验。</summary>
public static class FeatureTest
{
    public static int RunOcr(string[] args)
    {
        if (args.Length < 2)
            return 2;

        string imagePath = args[1];
        string logPath = args.Length > 2
            ? args[2]
            : Path.Combine(Path.GetDirectoryName(imagePath) ?? ".", "ocr.log");

        // 允许直接给一个目录：省得每次都要想文件名
        if (Directory.Exists(logPath))
            logPath = Path.Combine(logPath, "ocr.log");

        var log = new StringBuilder();
        try
        {
            var image = new BitmapImage();
            image.BeginInit();
            image.CacheOption = BitmapCacheOption.OnLoad;
            image.UriSource = new Uri(Path.GetFullPath(imagePath));
            image.EndInit();
            image.Freeze();

            log.AppendLine("image=" + imagePath + $" {image.PixelWidth}x{image.PixelHeight}");
            log.AppendLine("engines=" + string.Join(",", OcrService.AvailableLanguages()));

            string text = OcrService.RecognizeAsync(image).GetAwaiter().GetResult();
            log.AppendLine("chars=" + text.Length);
            log.AppendLine("--- text ---");
            log.AppendLine(text);
            log.AppendLine("--- end ---");
            File.WriteAllText(logPath, log.ToString(), Encoding.UTF8);
            return string.IsNullOrWhiteSpace(text) ? 4 : 0;
        }
        catch (Exception ex)
        {
            log.AppendLine("error=" + ex.GetType().Name + ": " + ex.Message);
            File.WriteAllText(logPath, log.ToString(), Encoding.UTF8);
            return 3;
        }
    }

    /// <summary>`--gif out.gif`：生成 3 帧 64×64 的测试动图，用来回归 GIF 编码器。</summary>
    public static int RunGif(string[] args)
    {
        if (args.Length < 2)
            return 2;

        string path = args[1];
        string logPath = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(path)) ?? ".", "gif.log");
        var log = new StringBuilder();

        try
        {
            var frames = new System.Collections.Generic.List<BitmapSource>();
            frames.Add(MakeTestFrame(0xE1, 0x1D, 0x48));
            frames.Add(MakeTestFrame(0x22, 0xC5, 0x5E));
            frames.Add(MakeTestFrame(0x3B, 0x82, 0xF6));

            GifWriter.Save(path, frames, 100);
            long size = new FileInfo(path).Length;
            log.AppendLine($"path={path}");
            log.AppendLine($"frames={frames.Count} size={size}");
            File.WriteAllText(logPath, log.ToString(), Encoding.UTF8);
            return size > 0 ? 0 : 4;
        }
        catch (Exception ex)
        {
            log.AppendLine("error=" + ex.GetType().Name + ": " + ex.Message);
            File.WriteAllText(logPath, log.ToString(), Encoding.UTF8);
            return 3;
        }
    }

    private static BitmapSource MakeTestFrame(byte r, byte g, byte b)
    {
        const int size = 64;
        const int stride = size * 4;
        var pixels = new byte[stride * size];

        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                int offset = y * stride + x * 4;
                bool stripe = ((x / 8) + (y / 8)) % 2 == 0;
                pixels[offset + 0] = stripe ? b : (byte)(b / 2);
                pixels[offset + 1] = stripe ? g : (byte)(g / 2);
                pixels[offset + 2] = stripe ? r : (byte)(r / 2);
                pixels[offset + 3] = 255;
            }
        }

        var bitmap = BitmapSource.Create(size, size, 96, 96, System.Windows.Media.PixelFormats.Bgra32, null, pixels, stride);
        bitmap.Freeze();
        return bitmap;
    }

    public static int RunTranslate(string[] args)
    {
        if (args.Length < 2)
            return 2;

        string logPath = Path.Combine(Path.GetTempPath(), "snaplite-translate.log");
        var log = new StringBuilder();
        try
        {
            string text = args.Length > 2 ? string.Join(' ', args, 2, args.Length - 2) : "截图翻译测试";
            string target = args[1];

            log.AppendLine("source=" + text);
            log.AppendLine("target=" + target);
            string translated = TranslateService.TranslateAsync(text, target).GetAwaiter().GetResult();
            log.AppendLine("result=" + translated);
            File.WriteAllText(logPath, log.ToString(), Encoding.UTF8);
            return string.IsNullOrWhiteSpace(translated) ? 4 : 0;
        }
        catch (Exception ex)
        {
            log.AppendLine("error=" + ex.GetType().Name + ": " + ex.Message);
            File.WriteAllText(logPath, log.ToString(), Encoding.UTF8);
            return 3;
        }
    }

    /// <summary>--asr &lt;音频文件&gt; [模型目录]：把任意音频转成文字，用来验链路 / 批量转写。</summary>

    /// <summary>
    /// 高精度链路自检：流式出 final，再用 paraformer 重认一遍。
    /// 用法：SnapLite.exe --asr-refine some16k.wav
    /// </summary>
    public static int RunAsrRefine(string[] args)
    {
        if (args.Length < 2 || !File.Exists(args[1]))
            return 2;

        Console.OutputEncoding = Encoding.UTF8;
        var lines = new List<string>();
        var engine = new AsrEngine();

        engine.FinalLine += (index, text) =>
        {
            while (lines.Count <= index)
                lines.Add(string.Empty);
            lines[index] = text;
            Console.WriteLine($"[final {index}] {text}");
        };
        engine.Refined += (index, text) =>
        {
            if (index < lines.Count)
                lines[index] = text;
            Console.WriteLine($"[refine {index}] {text}");
        };
        engine.Failed += message => Console.WriteLine("[error] " + message);

        string? refine = AsrModel.IsParaReady ? AsrModel.ParaDir : null;
        Console.WriteLine($"step=start refine={(refine == null ? "off" : "on")}");

        bool ok = engine.StartAsync(AsrModel.ModelDir, AsrModel.EnsureScript(), refine)
            .GetAwaiter().GetResult();
        if (!ok)
        {
            Console.WriteLine("step=start-failed");
            return 4;
        }

        float[] samples;
        using (var stream = File.OpenRead(args[1]))
        {
            // 只认 44 字节头 + 16k/mono/s16 的 wav
            stream.Seek(44, SeekOrigin.Begin);
            var bytes = new byte[stream.Length - 44];
            stream.ReadExactly(bytes, 0, bytes.Length);
            samples = new float[bytes.Length / 2];
            for (int i = 0; i < samples.Length; i++)
                samples[i] = BitConverter.ToInt16(bytes, i * 2) / 32768f;
        }

        int chunk = 3200;
        for (int at = 0; at < samples.Length; at += chunk)
        {
            int take = Math.Min(chunk, samples.Length - at);
            var part = new float[take];
            Array.Copy(samples, at, part, 0, take);
            engine.Feed(part);
            Thread.Sleep(20);
        }

        Console.WriteLine("step=flushed");
        Thread.Sleep(9000);          // 等流式收尾 + 高精度把队列认完
        engine.Stop();

        Console.WriteLine("finals=" + lines.Count);
        Console.WriteLine("text=" + string.Join(" | ", lines));
        return 0;
    }

    public static int RunAsr(string[] args)
    {
        if (args.Length < 2)
            return 2;

        string input = args[1];
        if (!File.Exists(input))
            return 3;

        string modelDir = args.Length > 2 ? args[2] : AsrModel.ModelDir;
        string logPath = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(input)) ?? ".", "asr.log");
        var log = new StringBuilder();

        try
        {
            Console.OutputEncoding = Encoding.UTF8;
        }
        catch
        {
            // 某些重定向场景下设不了，忽略
        }

        void Note(string line)
        {
            log.AppendLine(line);
            Console.WriteLine(line);
        }

        if (!Directory.Exists(modelDir))
        {
            Note("error=模型目录不存在: " + modelDir);
            File.WriteAllText(logPath, log.ToString(), Encoding.UTF8);
            return 4;
        }

        string pcmPath = Path.Combine(Path.GetTempPath(), "snaplite-asr-" + Guid.NewGuid().ToString("N") + ".pcm");
        try
        {
            string ffmpeg = FindFfmpeg();
            if (ffmpeg.Length == 0)
            {
                Note("error=没找到 ffmpeg");
                return 6;
            }

            // 先把音频转成 16k 单声道 float32 的裸文件，省掉管道死锁的可能
            Note("step=ffmpeg");
            var psi = new ProcessStartInfo(ffmpeg,
                $"-v error -y -i \"{input}\" -f f32le -ar 16000 -ac 1 \"{pcmPath}\"")
            {
                UseShellExecute = false,
                RedirectStandardError = true,
                CreateNoWindow = true
            };
            using (var ff = Process.Start(psi) ?? throw new InvalidOperationException("起不来 ffmpeg"))
            {
                string err = ff.StandardError.ReadToEnd();
                ff.WaitForExit(120000);
                if (ff.ExitCode != 0 || !File.Exists(pcmPath))
                {
                    Note("error=ffmpeg 转换失败: " + err.Trim());
                    return 6;
                }
            }

            long bytes = new FileInfo(pcmPath).Length;
            Note("step=audio " + (bytes / 4 / 16000.0).ToString("0.0") + "s");

            var finals = new List<string>();
            using var engine = new AsrEngine();
            engine.Final += text =>
            {
                finals.Add(text);
                Note("final=" + text);
            };
            engine.Partial += _ => { };
            engine.Failed += message => log.AppendLine("warn=" + message);

            Note("step=engine-start");
            if (!engine.StartAsync(modelDir, AsrModel.EnsureScript()).GetAwaiter().GetResult())
            {
                Note("error=识别引擎没起来");
                File.WriteAllText(logPath, log.ToString(), Encoding.UTF8);
                return 5;
            }

            Note("step=feed");
            using (var stream = File.OpenRead(pcmPath))
            {
                var buffer = new byte[6400]; // 1600 个 float = 0.1 秒
                int read;
                while ((read = stream.Read(buffer, 0, buffer.Length)) > 0)
                {
                    int count = read / sizeof(float);
                    if (count == 0)
                        continue;

                    var samples = new float[count];
                    Buffer.BlockCopy(buffer, 0, samples, 0, count * sizeof(float));
                    engine.Feed(samples);
                    Thread.Sleep(20); // 模拟实时喂入，识别器才不会把整段当成一口气
                }
            }

            Note("step=flush");
            Thread.Sleep(3000);
            engine.Stop();

            Note("finals=" + finals.Count);
            Note("text=" + string.Join(" | ", finals));
            File.WriteAllText(logPath, log.ToString(), Encoding.UTF8);
            return finals.Count > 0 ? 0 : 7;
        }
        catch (Exception ex)
        {
            Note("error=" + ex.GetType().Name + ": " + ex.Message);
            File.WriteAllText(logPath, log.ToString(), Encoding.UTF8);
            return 8;
        }
        finally
        {
            try
            {
                File.Delete(pcmPath);
            }
            catch
            {
                // 临时文件删不掉无所谓
            }
        }
    }

    private static string FindFfmpeg()
    {
        foreach (string candidate in new[] { "ffmpeg", @"C:\Users\luzi666\msys64\ucrt64\bin\ffmpeg.exe" })
        {
            try
            {
                var psi = new ProcessStartInfo(candidate, "-version")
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
}
