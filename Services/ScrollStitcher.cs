using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace SnapLite.Services;

/// <summary>
/// 滚动长截图的拼接：先算出下一帧相对上一帧往上滚了多少行，只把新露出来的部分接上去。
/// 用一整带的归一化互相关来定位位移 —— 比逐行比对耐空白，也对整体亮度变化不敏感。
/// </summary>
public static class ScrollStitcher
{
    private const int Samples = 96;      // 每行取多少个采样点算亮度
    private const int BandRows = 220;    // 参与相关的带高
    private const double MinCorrelation = 0.90;
    private const double MaxShiftRatio = 0.85;

    /// <summary>
    /// 返回 next 相对 previous 向上移动的行数（内容上移为正）；0 表示看不出位移，
    /// 负数表示两帧宽度不一致之类的无效情况。
    /// </summary>
    public static int FindShift(BitmapSource previous, BitmapSource next)
    {
        if (previous.PixelWidth != next.PixelWidth)
            return -1;

        byte[] prev = ScreenCapture.GetBgraPixels(previous, out int prevStride);
        byte[] cur = ScreenCapture.GetBgraPixels(next, out int curStride);

        int width = previous.PixelWidth;
        int height = Math.Min(previous.PixelHeight, next.PixelHeight);
        if (height < 80)
            return -1;

        int band = Math.Min(BandRows, height / 2);
        double[] a = RowProfile(prev, prevStride, width, height);
        double[] b = RowProfile(cur, curStride, width, height);

        int maxShift = (int)(height * MaxShiftRatio);
        int bestShift = 0;
        double bestCorr = 0;

        for (int shift = 1; shift + band <= height && shift <= maxShift; shift++)
        {
            double corr = Correlation(a, shift, b, band);
            if (corr > bestCorr)
            {
                bestCorr = corr;
                bestShift = shift;
            }
        }

        return bestCorr >= MinCorrelation ? bestShift : 0;
    }

    /// <summary>按「上一帧 + 重叠行数」把所有帧拼成一张长图。</summary>
    public static BitmapSource Combine(IReadOnlyList<BitmapSource> frames, IReadOnlyList<int> overlaps)
    {
        int width = frames[0].PixelWidth;
        int total = frames[0].PixelHeight;

        for (int i = 1; i < frames.Count; i++)
        {
            int overlap = i - 1 < overlaps.Count ? overlaps[i - 1] : 0;
            total += Math.Max(0, frames[i].PixelHeight - overlap);
        }

        total = Math.Min(total, 30000);
        int stride = width * 4;

        var target = new WriteableBitmap(width, total, 96, 96, PixelFormats.Bgra32, null);
        int y = 0;

        for (int i = 0; i < frames.Count && y < total; i++)
        {
            byte[] pixels = ScreenCapture.GetBgraPixels(frames[i], out int frameStride);
            int overlap = i == 0 ? 0 : (i - 1 < overlaps.Count ? overlaps[i - 1] : 0);
            int start = Math.Clamp(overlap, 0, frames[i].PixelHeight);
            int rows = Math.Min(frames[i].PixelHeight - start, total - y);
            if (rows <= 0)
                continue;

            var slice = new byte[stride * rows];
            Buffer.BlockCopy(pixels, start * frameStride, slice, 0, slice.Length);
            target.WritePixels(new Int32Rect(0, y, width, rows), slice, stride, 0);
            y += rows;
        }

        target.Freeze();
        return target;
    }

    /// <summary>每行压成一个亮度值（采样点加权平均）。</summary>
    private static double[] RowProfile(byte[] pixels, int stride, int width, int height)
    {
        var profile = new double[height];
        int step = Math.Max(1, width / Samples);
        int count = 0;
        for (int x = 0; x < width; x += step)
            count++;

        for (int y = 0; y < height; y++)
        {
            int rowStart = y * stride;
            long sum = 0;
            for (int x = 0; x < width; x += step)
            {
                int offset = rowStart + x * 4;
                // 近似亮度权重：B*1 + G*4 + R*2，放大行与行的差异
                sum += pixels[offset] + pixels[offset + 1] * 4L + pixels[offset + 2] * 2L;
            }

            profile[y] = (double)sum / count;
        }

        return profile;
    }

    /// <summary>a[shift .. shift+band) 与 b[0 .. band) 的皮尔逊相关系数。</summary>
    private static double Correlation(double[] a, int shift, double[] b, int band)
    {
        double meanA = 0, meanB = 0;
        for (int i = 0; i < band; i++)
        {
            meanA += a[shift + i];
            meanB += b[i];
        }

        meanA /= band;
        meanB /= band;

        double num = 0, sqA = 0, sqB = 0;
        for (int i = 0; i < band; i++)
        {
            double x = a[shift + i] - meanA;
            double y = b[i] - meanB;
            num += x * y;
            sqA += x * x;
            sqB += y * y;
        }

        if (sqA < 1e-6 || sqB < 1e-6)
            return 0;

        return num / Math.Sqrt(sqA * sqB);
    }
}
