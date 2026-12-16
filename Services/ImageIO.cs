using System;
using System.IO;
using System.Windows.Media.Imaging;

namespace SnapLite.Services;

public static class ImageIO
{
    public static void SavePng(BitmapSource image, string path)
    {
        string? directory = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(directory))
            Directory.CreateDirectory(directory);

        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(image));
        using var stream = File.Create(path);
        encoder.Save(stream);
    }

    public static string BuildPngPath(string directory) => BuildPath(directory, "png");

    public static string BuildGifPath(string directory) => BuildPath(directory, "gif");

    private static string BuildPath(string directory, string extension)
    {
        try
        {
            Directory.CreateDirectory(directory);
        }
        catch
        {
            directory = AppSettings.DefaultSaveDirectory();
            Directory.CreateDirectory(directory);
        }

        return Path.Combine(directory, $"SnapLite_{DateTime.Now:yyyyMMdd_HHmmss_fff}.{extension}");
    }

    public static string FormatBytes(long bytes) =>
        bytes < 1024 * 1024 ? $"{bytes / 1024.0:0.#} KB" : $"{bytes / 1024.0 / 1024.0:0.##} MB";
}
