using System;
using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Media.Imaging;

namespace SnapLite.Services;

/// <summary>
/// Headless pipeline check: capture → crop → encode → verify pixels are not black.
/// Run with <c>SnapLite.exe --selftest [outputDir]</c>, exit code 0 = good.
/// </summary>
public static class SelfTest
{
    public static int Run(string[] args)
    {
        string outputDirectory = Environment.CurrentDirectory;
        if (args.Length > 1)
        {
            try
            {
                outputDirectory = Path.GetFullPath(args[1]);
            }
            catch
            {
                outputDirectory = Environment.CurrentDirectory;
            }
        }

        var log = new StringBuilder();
        int exitCode = 0;

        try
        {
            Directory.CreateDirectory(outputDirectory);

            log.AppendLine($"time={DateTime.Now:O}");
            log.AppendLine($"os={Environment.OSVersion}");
            log.AppendLine($"virtualBoundsPx={ScreenService.VirtualBoundsPx}");
            log.AppendLine($"systemScale={ScreenService.SystemScale:0.###}");

            foreach (MonitorInfo monitor in ScreenService.GetMonitors())
                log.AppendLine($"monitor={monitor.BoundsPx} work={monitor.WorkAreaPx} dpi={monitor.Dpi} primary={monitor.Primary}");

            Shot shot = ScreenCapture.CaptureVirtualScreen();
            log.AppendLine($"captured={shot.Image.PixelWidth}x{shot.Image.PixelHeight} format={shot.Image.Format} bounds={shot.BoundsPx}");

            int width = Math.Min(640, shot.Image.PixelWidth);
            int height = Math.Min(360, shot.Image.PixelHeight);
            var rect = new Int32Rect((shot.Image.PixelWidth - width) / 2, (shot.Image.PixelHeight - height) / 2, width, height);
            var crop = new CroppedBitmap(shot.Image, rect);
            crop.Freeze();
            log.AppendLine($"crop={rect.X},{rect.Y} {rect.Width}x{rect.Height}");

            string pngPath = Path.Combine(outputDirectory, $"selftest-{DateTime.Now:yyyyMMdd-HHmmss}.png");
            ImageIO.SavePng(crop, pngPath);
            log.AppendLine($"png={pngPath} bytes={new FileInfo(pngPath).Length}");

            byte[] pixels = ScreenCapture.GetBgraPixels(crop, out int stride);
            log.AppendLine($"stride={stride} bytes={pixels.Length}");

            int lit = 0;
            int total = pixels.Length / 4;
            for (int i = 0; i + 3 < pixels.Length; i += 4)
            {
                if (pixels[i] + pixels[i + 1] + pixels[i + 2] > 24)
                    lit++;
            }

            double ratio = total == 0 ? 0 : (double)lit / total;
            log.AppendLine($"nonBlackRatio={ratio:P2}");

            if (ratio < 0.01)
            {
                log.AppendLine("FAIL: screenshot is essentially black");
                exitCode = 3;
            }
            else
            {
                log.AppendLine("OK");
            }
        }
        catch (Exception ex)
        {
            log.AppendLine("ERROR " + ex);
            exitCode = 2;
        }

        try
        {
            File.WriteAllText(Path.Combine(outputDirectory, "selftest.log"), log.ToString());
        }
        catch
        {
            // 日志写不出去也不影响退出码
        }

        return exitCode;
    }
}
