using System;
using System.Collections.Generic;
using System.IO;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace SnapLite.Services;

/// <summary>
/// 自己写 GIF89a：每帧 median cut 量化到 256 色 + 局部调色板 + LZW。
/// WPF 的 GifBitmapEncoder 不接受多帧（只会留下第一帧），所以这里手写。
/// </summary>
public static class GifWriter
{
    /// <summary>把若干同尺寸帧写成动画 GIF；delayMs 是每帧停留时间。</summary>
    public static void Save(string path, IReadOnlyList<BitmapSource> frames, int delayMs)
    {
        if (frames.Count == 0)
            throw new ArgumentException("没有帧", nameof(frames));

        int width = frames[0].PixelWidth;
        int height = frames[0].PixelHeight;
        int delay = Math.Max(2, (int)Math.Round(delayMs / 10.0)); // GIF 单位是 1/100 秒

        using var stream = new FileStream(path, FileMode.Create, FileAccess.Write);
        using var writer = new BinaryWriter(stream);

        WriteHeader(writer, width, height);
        WriteLoopExtension(writer);

        foreach (BitmapSource frame in frames)
        {
            byte[] index = Quantize(frame, out byte[] palette, out int paletteBits);
            WriteFrame(writer, index, palette, paletteBits, width, height, delay);
        }

        writer.Write((byte)0x3B); // trailer
    }

    private static void WriteHeader(BinaryWriter writer, int width, int height)
    {
        writer.Write("GIF89a"u8.ToArray());
        writer.Write((ushort)width);
        writer.Write((ushort)height);
        writer.Write((byte)0x70); // 无全局调色板，8 位色深
        writer.Write((byte)0);
        writer.Write((byte)0);
    }

    private static void WriteLoopExtension(BinaryWriter writer)
    {
        writer.Write((byte)0x21);
        writer.Write((byte)0xFF);
        writer.Write((byte)0x0B);
        writer.Write("NETSCAPE2.0"u8.ToArray());
        writer.Write((byte)0x03);
        writer.Write((byte)0x01);
        writer.Write((ushort)0); // 无限循环
        writer.Write((byte)0);
    }

    private static void WriteFrame(BinaryWriter writer, byte[] index, byte[] palette, int paletteBits,
        int width, int height, int delay)
    {
        // 图形控制扩展：delay + 不做透明
        writer.Write((byte)0x21);
        writer.Write((byte)0xF9);
        writer.Write((byte)0x04);
        writer.Write((byte)0x04); // disposal = 恢复背景，无透明
        writer.Write((ushort)delay);
        writer.Write((byte)0x00);
        writer.Write((byte)0x00);

        // 图像描述符 + 局部调色板
        writer.Write((byte)0x2C);
        writer.Write((ushort)0);
        writer.Write((ushort)0);
        writer.Write((ushort)width);
        writer.Write((ushort)height);
        writer.Write((byte)(0x80 | (paletteBits - 1))); // LCT 标志 + 位数

        writer.Write(palette);

        WriteLzw(writer, index, Math.Max(2, paletteBits));
    }

    /// <summary>median cut 量化，返回每像素的调色板索引。</summary>
    private static byte[] Quantize(BitmapSource frame, out byte[] palette, out int paletteBits)
    {
        var converted = new FormatConvertedBitmap();
        converted.BeginInit();
        converted.Source = frame;
        converted.DestinationFormat = PixelFormats.Bgra32;
        converted.EndInit();

        int width = converted.PixelWidth;
        int height = converted.PixelHeight;
        int stride = width * 4;
        var bgra = new byte[stride * height];
        converted.CopyPixels(bgra, stride, 0);

        int pixelCount = width * height;
        var colors = new int[pixelCount];
        for (int i = 0, p = 0; i < pixelCount; i++, p += 4)
            colors[i] = (bgra[p + 2] << 16) | (bgra[p + 1] << 8) | bgra[p];

        // 采样足够多的点做量化统计，整帧几十万像素全排序太慢
        int step = Math.Max(1, pixelCount / 40000);
        var samples = new List<int>(pixelCount / step + 1);
        for (int i = 0; i < pixelCount; i += step)
            samples.Add(colors[i]);

        List<int> centers = MedianCut(samples, 256);
        paletteBits = 1;
        while ((1 << paletteBits) < centers.Count)
            paletteBits++;
        if (paletteBits < 2)
            paletteBits = 2;

        int size = 1 << paletteBits;
        palette = new byte[size * 3];
        for (int i = 0; i < centers.Count; i++)
        {
            palette[i * 3 + 0] = (byte)((centers[i] >> 16) & 0xFF);
            palette[i * 3 + 1] = (byte)((centers[i] >> 8) & 0xFF);
            palette[i * 3 + 2] = (byte)(centers[i] & 0xFF);
        }

        // 15 位查找表：把 RGB 压成 5:5:5，一次算好最近色，后面每像素查表
        var lookup = new byte[32768];
        for (int i = 0; i < 32768; i++)
        {
            int r = ((i >> 10) & 0x1F) * 255 / 31;
            int g = ((i >> 5) & 0x1F) * 255 / 31;
            int b = (i & 0x1F) * 255 / 31;
            lookup[i] = (byte)Nearest(centers, r, g, b);
        }

        var index = new byte[pixelCount];
        for (int i = 0; i < pixelCount; i++)
        {
            int c = colors[i];
            int r = (c >> 16) & 0xFF;
            int g = (c >> 8) & 0xFF;
            int b = c & 0xFF;
            index[i] = lookup[((r >> 3) << 10) | ((g >> 3) << 5) | (b >> 3)];
        }

        return index;
    }

    private static int Nearest(List<int> centers, int r, int g, int b)
    {
        int best = 0;
        int bestDistance = int.MaxValue;

        for (int i = 0; i < centers.Count; i++)
        {
            int c = centers[i];
            int dr = r - ((c >> 16) & 0xFF);
            int dg = g - ((c >> 8) & 0xFF);
            int db = b - (c & 0xFF);
            int distance = dr * dr + dg * dg + db * db;
            if (distance < bestDistance)
            {
                bestDistance = distance;
                best = i;
            }
        }

        return best;
    }

    private static List<int> MedianCut(List<int> samples, int maxColors)
    {
        var boxes = new List<List<int>> { samples };
        var result = new List<int>();

        while (boxes.Count + result.Count < maxColors)
        {
            int pick = -1;
            long pickScore = 0;
            int pickChannel = 0;

            for (int i = 0; i < boxes.Count; i++)
            {
                List<int> box = boxes[i];
                if (box.Count < 2)
                    continue;

                ChannelRange(box, out int rr, out int gr, out int br);
                int channel = rr >= gr && rr >= br ? 0 : gr >= br ? 1 : 2;
                int span = channel == 0 ? rr : channel == 1 ? gr : br;
                long score = (long)span * span * box.Count;

                if (score > pickScore)
                {
                    pickScore = score;
                    pick = i;
                    pickChannel = channel;
                }
            }

            if (pick < 0)
                break;

            List<int> target = boxes[pick];
            target.Sort((x, y) => Channel(x, pickChannel).CompareTo(Channel(y, pickChannel)));

            int mid = target.Count / 2;
            List<int> low = target.GetRange(0, mid);
            List<int> high = target.GetRange(mid, target.Count - mid);

            if (low.Count == 0 || high.Count == 0)
                break;

            boxes[pick] = low;
            boxes.Add(high);
        }

        foreach (List<int> box in boxes)
        {
            if (box.Count == 0)
                continue;
            result.Add(Average(box));
        }

        if (result.Count == 0)
            result.Add(0);

        return result;
    }

    private static int Channel(int color, int channel) =>
        channel == 0 ? (color >> 16) & 0xFF : channel == 1 ? (color >> 8) & 0xFF : color & 0xFF;

    private static void ChannelRange(List<int> box, out int r, out int g, out int b)
    {
        int rMin = 255, rMax = 0, gMin = 255, gMax = 0, bMin = 255, bMax = 0;

        foreach (int color in box)
        {
            int cr = (color >> 16) & 0xFF;
            int cg = (color >> 8) & 0xFF;
            int cb = color & 0xFF;

            if (cr < rMin) rMin = cr;
            if (cr > rMax) rMax = cr;
            if (cg < gMin) gMin = cg;
            if (cg > gMax) gMax = cg;
            if (cb < bMin) bMin = cb;
            if (cb > bMax) bMax = cb;
        }

        r = rMax - rMin;
        g = gMax - gMin;
        b = bMax - bMin;
    }

    private static int Average(List<int> colors)
    {
        long r = 0, g = 0, b = 0;
        foreach (int c in colors)
        {
            r += (c >> 16) & 0xFF;
            g += (c >> 8) & 0xFF;
            b += c & 0xFF;
        }

        int n = colors.Count;
        return (int)(r / n) << 16 | (int)(g / n) << 8 | (int)(b / n);
    }

    private static void WriteLzw(BinaryWriter writer, byte[] index, int minCodeSize)
    {
        writer.Write((byte)minCodeSize);

        var packer = new BitPacker();
        int clear = 1 << minCodeSize;
        int end = clear + 1;
        int codeSize = minCodeSize + 1;
        int next = clear + 2;
        var dictionary = new Dictionary<int, int>(1 << 12);

        packer.Write(clear, codeSize);

        int prefix = index[0];
        for (int i = 1; i < index.Length; i++)
        {
            int k = index[i];
            int key = (prefix << 8) | k;

            if (dictionary.TryGetValue(key, out int code))
            {
                prefix = code;
                continue;
            }

            packer.Write(prefix, codeSize);

            if (next < 4096)
            {
                dictionary[key] = next++;
                // 解码器的字典总比编码器晚一项，码长要等它一步再涨
                if (next > (1 << codeSize) && codeSize < 12)
                    codeSize++;
            }
            else
            {
                packer.Write(clear, codeSize);
                dictionary.Clear();
                next = clear + 2;
                codeSize = minCodeSize + 1;
            }

            prefix = k;
        }

        packer.Write(prefix, codeSize);
        packer.Write(end, codeSize);
        packer.Flush();

        byte[] data = packer.ToArray();
        int offset = 0;
        while (offset < data.Length)
        {
            int count = Math.Min(255, data.Length - offset);
            writer.Write((byte)count);
            writer.Write(data, offset, count);
            offset += count;
        }

        writer.Write((byte)0);
    }

    /// <summary>GIF 的 LZW 码流是低位在前。</summary>
    private sealed class BitPacker
    {
        private readonly List<byte> _bytes = new();
        private int _accumulator;
        private int _bits;

        public void Write(int code, int size)
        {
            _accumulator |= code << _bits;
            _bits += size;

            while (_bits >= 8)
            {
                _bytes.Add((byte)(_accumulator & 0xFF));
                _accumulator >>= 8;
                _bits -= 8;
            }
        }

        public void Flush()
        {
            if (_bits <= 0)
                return;

            _bytes.Add((byte)(_accumulator & 0xFF));
            _accumulator = 0;
            _bits = 0;
        }

        public byte[] ToArray() => _bytes.ToArray();
    }
}
