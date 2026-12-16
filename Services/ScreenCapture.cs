using System;
using System.ComponentModel;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using SnapLite.Interop;
using DrawingRectangle = System.Drawing.Rectangle;

namespace SnapLite.Services;

public sealed record Shot(BitmapSource Image, DrawingRectangle BoundsPx);

public static class ScreenCapture
{
    /// <summary>
    /// Grabs the whole virtual desktop (all monitors) in physical pixels.
    /// The process must be Per-Monitor-V2 DPI aware (see app.manifest) so that
    /// the GDI bitmap is 1:1 with the screen pixels.
    /// </summary>
    public static Shot CaptureVirtualScreen()
    {
        DrawingRectangle bounds = ScreenService.VirtualBoundsPx;
        if (bounds.Width <= 0 || bounds.Height <= 0)
            throw new InvalidOperationException("无效的桌面尺寸");

        IntPtr screenDc = NativeMethods.GetDC(IntPtr.Zero);
        if (screenDc == IntPtr.Zero)
            throw new Win32Exception(Marshal.GetLastWin32Error(), "GetDC 失败");

        IntPtr memoryDc = IntPtr.Zero;
        IntPtr bitmap = IntPtr.Zero;
        IntPtr previous = IntPtr.Zero;

        try
        {
            memoryDc = NativeMethods.CreateCompatibleDC(screenDc);
            bitmap = NativeMethods.CreateCompatibleBitmap(screenDc, bounds.Width, bounds.Height);
            if (memoryDc == IntPtr.Zero || bitmap == IntPtr.Zero)
                throw new Win32Exception(Marshal.GetLastWin32Error(), "创建截图缓冲区失败");

            previous = NativeMethods.SelectObject(memoryDc, bitmap);
            if (!NativeMethods.BitBlt(memoryDc, 0, 0, bounds.Width, bounds.Height,
                                      screenDc, bounds.Left, bounds.Top,
                                      NativeMethods.SRCCOPY | NativeMethods.CAPTUREBLT))
            {
                throw new Win32Exception(Marshal.GetLastWin32Error(), "BitBlt 截图失败");
            }

            BitmapSource image = Imaging.CreateBitmapSourceFromHBitmap(
                bitmap, IntPtr.Zero, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
            image.Freeze();
            return new Shot(image, bounds);
        }
        finally
        {
            if (memoryDc != IntPtr.Zero && previous != IntPtr.Zero)
                NativeMethods.SelectObject(memoryDc, previous);
            if (bitmap != IntPtr.Zero)
                NativeMethods.DeleteObject(bitmap);
            if (memoryDc != IntPtr.Zero)
                NativeMethods.DeleteDC(memoryDc);
            NativeMethods.ReleaseDC(IntPtr.Zero, screenDc);
        }
    }

    /// <summary>只抓一块屏幕矩形（物理像素），录屏和滚动长截图都靠它。</summary>
    public static BitmapSource CaptureRect(DrawingRectangle rect)
    {
        if (rect.Width <= 0 || rect.Height <= 0)
            throw new InvalidOperationException("无效的截图区域");

        IntPtr screenDc = NativeMethods.GetDC(IntPtr.Zero);
        if (screenDc == IntPtr.Zero)
            throw new Win32Exception(Marshal.GetLastWin32Error(), "GetDC 失败");

        IntPtr memoryDc = IntPtr.Zero;
        IntPtr bitmap = IntPtr.Zero;
        IntPtr previous = IntPtr.Zero;

        try
        {
            memoryDc = NativeMethods.CreateCompatibleDC(screenDc);
            bitmap = NativeMethods.CreateCompatibleBitmap(screenDc, rect.Width, rect.Height);
            if (memoryDc == IntPtr.Zero || bitmap == IntPtr.Zero)
                throw new Win32Exception(Marshal.GetLastWin32Error(), "创建截图缓冲区失败");

            previous = NativeMethods.SelectObject(memoryDc, bitmap);
            if (!NativeMethods.BitBlt(memoryDc, 0, 0, rect.Width, rect.Height,
                                      screenDc, rect.Left, rect.Top,
                                      NativeMethods.SRCCOPY | NativeMethods.CAPTUREBLT))
            {
                throw new Win32Exception(Marshal.GetLastWin32Error(), "BitBlt 截图失败");
            }

            BitmapSource image = Imaging.CreateBitmapSourceFromHBitmap(
                bitmap, IntPtr.Zero, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
            image.Freeze();
            return image;
        }
        finally
        {
            if (memoryDc != IntPtr.Zero && previous != IntPtr.Zero)
                NativeMethods.SelectObject(memoryDc, previous);
            if (bitmap != IntPtr.Zero)
                NativeMethods.DeleteObject(bitmap);
            if (memoryDc != IntPtr.Zero)
                NativeMethods.DeleteDC(memoryDc);
            NativeMethods.ReleaseDC(IntPtr.Zero, screenDc);
        }
    }

    /// <summary>BGRA32 pixel copy used by the magnifier / colour probe.</summary>
    public static byte[] GetBgraPixels(BitmapSource source, out int stride)
    {
        BitmapSource converted = source;
        if (source.Format != PixelFormats.Bgra32)
            converted = new FormatConvertedBitmap(source, PixelFormats.Bgra32, null, 0);

        stride = converted.PixelWidth * 4;
        var buffer = new byte[stride * converted.PixelHeight];
        converted.CopyPixels(buffer, stride, 0);
        return buffer;
    }
}
