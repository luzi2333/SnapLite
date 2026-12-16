using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Runtime.InteropServices.WindowsRuntime;
using System.Threading.Tasks;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Windows.Globalization;
using Windows.Graphics.Imaging;
using Windows.Media.Ocr;

namespace SnapLite.Services;

/// <summary>用 Windows 自带的 OCR 引擎识别位图里的文字，不依赖任何第三方包。</summary>
public static class OcrService
{
    private static readonly string[] PreferredLanguages = { "zh-Hans-CN", "zh-Hant-TW", "ja", "en-US" };

    private static readonly Regex CjkGap = new(@"(?<=[\u3400-\u9fff\u3000-\u303f])[ \t]+(?=[\u3400-\u9fff\u3000-\u303f])", RegexOptions.Compiled);
    private static readonly Regex SpaceBeforePunct = new(@"[ \t]+(?=[，。；：！？、）》」』】])", RegexOptions.Compiled);

    /// <summary>本机 OCR 可用的语言标签，按偏好排序。</summary>
    public static IReadOnlyList<string> AvailableLanguages()
    {
        try
        {
            return OcrEngine.AvailableRecognizerLanguages
                .Select(l => l.LanguageTag)
                .OrderBy(tag =>
                {
                    int i = Array.IndexOf(PreferredLanguages, tag);
                    return i < 0 ? 99 : i;
                })
                .ToList();
        }
        catch (Exception)
        {
            return Array.Empty<string>();
        }
    }

    /// <summary>识别位图文字；没有可用引擎时抛 InvalidOperationException。</summary>
    public static async Task<string> RecognizeAsync(BitmapSource image)
    {
        OcrEngine? engine = CreateEngine();
        if (engine == null)
            throw new InvalidOperationException("系统没有安装可用的 OCR 语言包（设置 → 时间和语言 → 语言 → 可选功能）。");

        SoftwareBitmap bitmap = ToSoftwareBitmap(image, out int width, out int height);
        OcrResult result = await engine.RecognizeAsync(bitmap).AsTask().ConfigureAwait(false);

        var sb = new StringBuilder();
        foreach (OcrLine line in result.Lines)
        {
            string text = JoinWords(line);
            if (text.Trim().Length == 0)
                continue;
            if (sb.Length > 0)
                sb.Append('\n');
            sb.Append(text);
        }

        return Cleanup(sb.ToString());
    }

    /// <summary>
    /// 按词框间距拼一行：间距小于 0.22 倍字高就当同一个词，避免出现 “b row n” 这种被拆开的英文；
    /// 汉字间距本来就小，会被直接连成一串。
    /// </summary>
    private static string JoinWords(OcrLine line)
    {
        IReadOnlyList<OcrWord> words = line.Words;
        if (words == null || words.Count == 0)
            return line.Text ?? string.Empty;

        var sb = new StringBuilder();
        Windows.Foundation.Rect? previous = null;
        string? previousText = null;

        for (int i = 0; i < words.Count; i++)
        {
            OcrWord word = words[i];
            string piece = word.Text ?? string.Empty;
            Windows.Foundation.Rect box = word.BoundingRect;

            if (previous.HasValue && previousText != null)
            {
                double gap = box.X - (previous.Value.X + previous.Value.Width);
                double unit = Math.Max(1.0, Math.Max(box.Height, previous.Value.Height));
                if (gap > unit * 0.22)
                    sb.Append(' ');
            }

            sb.Append(piece);
            previous = box;
            previousText = piece;
        }

        return sb.ToString();
    }

    private static OcrEngine? CreateEngine()
    {
        foreach (string tag in PreferredLanguages)
        {
            try
            {
                OcrEngine? engine = OcrEngine.TryCreateFromLanguage(new Language(tag));
                if (engine != null)
                    return engine;
            }
            catch (Exception)
            {
                // 该语言没装，试下一个
            }
        }

        try
        {
            return OcrEngine.TryCreateFromUserProfileLanguages();
        }
        catch (Exception)
        {
            return null;
        }
    }

    /// <summary>小图先放大，OCR 对小字号很不友好；再转成紧凑 Bgra8 缓冲交给 WinRT。</summary>
    private static SoftwareBitmap ToSoftwareBitmap(BitmapSource image, out int width, out int height)
    {
        BitmapSource source = image;

        double upscale = Math.Clamp(1600.0 / Math.Max(1, image.PixelWidth), 1.0, 4.0);
        if (upscale > 1.05)
            source = Rescale(image, upscale);

        var converted = new FormatConvertedBitmap();
        converted.BeginInit();
        converted.Source = source;
        converted.DestinationFormat = PixelFormats.Bgra32;
        converted.EndInit();

        width = converted.PixelWidth;
        height = converted.PixelHeight;

        int stride = width * 4;
        byte[] pixels = new byte[stride * height];
        converted.CopyPixels(pixels, stride, 0);

        return SoftwareBitmap.CreateCopyFromBuffer(
            pixels.AsBuffer(),
            BitmapPixelFormat.Bgra8,
            width,
            height,
            BitmapAlphaMode.Premultiplied);
    }

    private static BitmapSource Rescale(BitmapSource image, double scale)
    {
        var transform = new ScaleTransform(scale, scale);
        var scaled = new TransformedBitmap();
        scaled.BeginInit();
        scaled.Source = image;
        scaled.Transform = transform;
        scaled.EndInit();
        return scaled;
    }

    /// <summary>OCR 会在汉字之间插空格，还会在标点前留空格，清掉更接近原文。</summary>
    private static string Cleanup(string text)
    {
        string cleaned = CjkGap.Replace(text, string.Empty);
        cleaned = SpaceBeforePunct.Replace(cleaned, string.Empty);
        return cleaned.Trim();
    }
}
