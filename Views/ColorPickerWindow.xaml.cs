using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using SnapLite.Interop;
using SnapLite.Services;
using DrawingRectangle = System.Drawing.Rectangle;

namespace SnapLite.Views;

public sealed record ColorPick(byte R, byte G, byte B, string Hex);

/// <summary>全屏取色：冻结桌面当底图，光标下面的 9×9 像素放大，单击取走颜色。</summary>
public partial class ColorPickerWindow : Window
{
    private const int SampleSize = 9;
    private const int ZoomPixels = 184;

    private readonly BitmapSource _image;
    private readonly DrawingRectangle _bounds;
    private readonly byte[] _pixels;
    private readonly int _stride;
    private Point _cursorPx;

    public ColorPickerWindow(Shot shot)
    {
        InitializeComponent();

        _image = shot.Image;
        _bounds = shot.BoundsPx;
        _pixels = ScreenCapture.GetBgraPixels(_image, out _stride);

        Backdrop.Source = _image;

        double scale = ScreenService.SystemScale;
        Left = _bounds.Left / scale;
        Top = _bounds.Top / scale;
        Width = _bounds.Width / scale;
        Height = _bounds.Height / scale;

        Loaded += OnLoaded;
        PreviewKeyDown += OnPreviewKeyDown;
        MouseMove += OnMouseMove;
        MouseLeftButtonDown += OnMouseLeftButtonDown;
        MouseRightButtonDown += (_, e) =>
        {
            Cancel();
            e.Handled = true;
        };
    }

    /// <summary>左键确认取色（窗口已关闭），调用方拿去复制/提示。</summary>
    public event EventHandler<ColorPick>? Picked;

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        IntPtr handle = new WindowInteropHelper(this).Handle;
        NativeMethods.SetWindowPos(handle, IntPtr.Zero,
            _bounds.Left, _bounds.Top, _bounds.Width, _bounds.Height,
            NativeMethods.SWP_NOZORDER | NativeMethods.SWP_NOACTIVATE);

        Activate();
        Focus();
        Keyboard.Focus(this);

        NativeMethods.GetCursorPos(out NativeMethods.POINT cursor);
        _cursorPx = new Point(
            Math.Clamp(cursor.X - _bounds.Left, 0, _image.PixelWidth - 1),
            Math.Clamp(cursor.Y - _bounds.Top, 0, _image.PixelHeight - 1));

        UpdateLoupe();
    }

    private void OnMouseMove(object sender, MouseEventArgs e)
    {
        _cursorPx = ToPixel(e.GetPosition(this));
        UpdateLoupe();
    }

    private void OnMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        ColorPick pick = Sample(_cursorPx);
        Picked?.Invoke(this, pick);
        Close();
        e.Handled = true;
    }

    private void OnPreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            Cancel();
            e.Handled = true;
            return;
        }

        if (e.Key == Key.C)
        {
            ColorPick pick = Sample(_cursorPx);
            string text = (Keyboard.Modifiers & ModifierKeys.Shift) != 0
                ? $"{pick.R}, {pick.G}, {pick.B}"
                : pick.Hex;

            try
            {
                Clipboard.SetText(text);
            }
            catch (Exception)
            {
                // 剪贴板被别的进程占着，忽略即可，窗口还会显示颜色
            }

            e.Handled = true;
        }
    }

    private void UpdateLoupe()
    {
        ColorPick pick = Sample(_cursorPx);

        Zoom.Source = MakeSample(_cursorPx);
        Swatch.Background = new SolidColorBrush(Color.FromRgb(pick.R, pick.G, pick.B));
        HexText.Text = pick.Hex;
        RgbText.Text = $"R {pick.R}  G {pick.G}  B {pick.B}";
        HslText.Text = DescribeHsl(pick);

        PositionLoupe();
    }

    /// <summary>放大镜默认在光标右上，靠边时翻到另一侧，always 留在屏幕内。</summary>
    private void PositionLoupe()
    {
        Loupe.Visibility = Visibility.Visible;

        double x = _cursorPx.X / Math.Max(1, _image.PixelWidth) * ActualWidth;
        double y = _cursorPx.Y / Math.Max(1, _image.PixelHeight) * ActualHeight;

        const double gap = 26;
        double left = x + gap;
        double top = y + gap;

        if (left + Loupe.Width > ActualWidth - 8)
            left = x - gap - Loupe.Width;
        if (top + Loupe.Height > ActualHeight - 8)
            top = y - gap - Loupe.Height;

        Canvas.SetLeft(Loupe, Math.Max(8, Math.Min(left, ActualWidth - Loupe.Width - 8)));
        Canvas.SetTop(Loupe, Math.Max(8, Math.Min(top, ActualHeight - Loupe.Height - 8)));
    }

    private BitmapSource MakeSample(Point center)
    {
        int half = SampleSize / 2;
        int x = Math.Clamp((int)Math.Round(center.X) - half, 0, Math.Max(0, _image.PixelWidth - SampleSize));
        int y = Math.Clamp((int)Math.Round(center.Y) - half, 0, Math.Max(0, _image.PixelHeight - SampleSize));
        int w = Math.Min(SampleSize, _image.PixelWidth - x);
        int h = Math.Min(SampleSize, _image.PixelHeight - y);

        var crop = new CroppedBitmap(_image, new Int32Rect(x, y, w, h));
        crop.Freeze();
        return crop;
    }

    private ColorPick Sample(Point px)
    {
        int x = Math.Clamp((int)Math.Round(px.X), 0, _image.PixelWidth - 1);
        int y = Math.Clamp((int)Math.Round(px.Y), 0, _image.PixelHeight - 1);
        int offset = y * _stride + x * 4;

        byte b = _pixels[offset];
        byte g = _pixels[offset + 1];
        byte r = _pixels[offset + 2];
        return new ColorPick(r, g, b, $"#{r:X2}{g:X2}{b:X2}");
    }

    private static string DescribeHsl(ColorPick pick)
    {
        double r = pick.R / 255.0;
        double g = pick.G / 255.0;
        double b = pick.B / 255.0;

        double max = Math.Max(r, Math.Max(g, b));
        double min = Math.Min(r, Math.Min(g, b));
        double lightness = (max + min) / 2;
        double delta = max - min;

        double hue = 0;
        double saturation = 0;

        if (delta > 1e-6)
        {
            saturation = delta / (1 - Math.Abs(2 * lightness - 1));
            if (Math.Abs(max - r) < 1e-6)
                hue = 60 * (((g - b) / delta) % 6);
            else if (Math.Abs(max - g) < 1e-6)
                hue = 60 * ((b - r) / delta + 2);
            else
                hue = 60 * ((r - g) / delta + 4);

            if (hue < 0)
                hue += 360;
        }

        return $"H {Math.Round(hue):0}°  S {Math.Round(saturation * 100):0}%  L {Math.Round(lightness * 100):0}%";
    }

    private Point ToPixel(Point dip)
    {
        double x = dip.X / Math.Max(1, ActualWidth) * _image.PixelWidth;
        double y = dip.Y / Math.Max(1, ActualHeight) * _image.PixelHeight;
        return new Point(
            Math.Clamp(x, 0, _image.PixelWidth - 1),
            Math.Clamp(y, 0, _image.PixelHeight - 1));
    }

    private void Cancel() => Close();

    protected override void OnClosed(EventArgs e)
    {
        Mouse.OverrideCursor = null;
        if (IsMouseCaptured)
            ReleaseMouseCapture();
        base.OnClosed(e);
    }
}
