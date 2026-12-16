using System;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media.Imaging;
using SnapLite.Interop;
using SnapLite.Services;
using DrawingRectangle = System.Drawing.Rectangle;

namespace SnapLite.Views;

public sealed record CaptureResult(BitmapSource Image, DrawingRectangle ScreenRectPx);

public partial class OverlayWindow : Window
{
    private enum DragMode
    {
        None,
        Drawing,
        Moving
    }

    private readonly BitmapSource _image;
    private readonly DrawingRectangle _bounds;
    private DragMode _mode;
    private Point _startPx;
    private Int32Rect _moveOrigin;
    private bool _finished;

    public event EventHandler<CaptureResult>? Captured;

    public OverlayWindow(Shot shot)
        : base()
    {
        InitializeComponent();

        _image = shot.Image;
        _bounds = shot.BoundsPx;

        Backdrop.Source = _image;
        Layer.Shot = _image;
        Layer.Pixels = ScreenCapture.GetBgraPixels(_image, out _);

        // 以 96dpi 的虚拟屏幕尺寸摆放；Loaded 后再用物理像素精确校正一次。
        double scale = ScreenService.SystemScale;
        Left = _bounds.Left / scale;
        Top = _bounds.Top / scale;
        Width = _bounds.Width / scale;
        Height = _bounds.Height / scale;

        Loaded += OnLoaded;
        PreviewKeyDown += OnPreviewKeyDown;
        MouseLeftButtonDown += OnMouseLeftButtonDown;
        MouseMove += OnMouseMove;
        MouseLeftButtonUp += OnMouseLeftButtonUp;
        MouseRightButtonDown += OnMouseRightButtonDown;
        MouseWheel += (_, e) => e.Handled = true;
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        IntPtr handle = new WindowInteropHelper(this).Handle;
        NativeMethods.SetWindowPos(handle, IntPtr.Zero,
            _bounds.Left, _bounds.Top, _bounds.Width, _bounds.Height,
            NativeMethods.SWP_NOZORDER | NativeMethods.SWP_NOACTIVATE);

        Activate();
        Focus();
        Keyboard.Focus(this);
        Mouse.OverrideCursor = Cursors.Cross;
    }

    private void OnPreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            Cancel();
            e.Handled = true;
            return;
        }

        if (e.Key == Key.Enter || e.Key == Key.Space)
        {
            Confirm();
            e.Handled = true;
            return;
        }

        if (e.Key == Key.A && (Keyboard.Modifiers & ModifierKeys.Control) != 0)
        {
            Layer.SelectionPx = new Int32Rect(0, 0, _image.PixelWidth, _image.PixelHeight);
            Layer.Refresh();
            e.Handled = true;
        }
    }

    private void OnMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        Point px = ToPixel(e.GetPosition(Layer));
        Layer.CursorPx = px;

        if (e.ClickCount >= 2)
        {
            if (Layer.SelectionPx is Int32Rect current && Contains(current, px))
                Confirm();
            e.Handled = true;
            return;
        }

        if (Layer.SelectionPx is Int32Rect selection && Contains(selection, px))
        {
            _mode = DragMode.Moving;
            _startPx = px;
            _moveOrigin = selection;
        }
        else
        {
            _mode = DragMode.Drawing;
            _startPx = px;
            Layer.SelectionPx = new Int32Rect((int)Math.Round(px.X), (int)Math.Round(px.Y), 0, 0);
        }

        CaptureMouse();
        Layer.Refresh();
        e.Handled = true;
    }

    private void OnMouseMove(object sender, MouseEventArgs e)
    {
        Point px = ToPixel(e.GetPosition(Layer));
        Layer.CursorPx = px;

        if (_mode == DragMode.Drawing)
        {
            Layer.SelectionPx = Normalize(_startPx, px);
            Layer.Refresh();
        }
        else if (_mode == DragMode.Moving)
        {
            int dx = (int)Math.Round(px.X - _startPx.X);
            int dy = (int)Math.Round(px.Y - _startPx.Y);
            int maxX = Math.Max(0, _image.PixelWidth - _moveOrigin.Width);
            int maxY = Math.Max(0, _image.PixelHeight - _moveOrigin.Height);
            int x = Math.Clamp(_moveOrigin.X + dx, 0, maxX);
            int y = Math.Clamp(_moveOrigin.Y + dy, 0, maxY);
            Layer.SelectionPx = new Int32Rect(x, y, _moveOrigin.Width, _moveOrigin.Height);
            Layer.Refresh();
        }
        else
        {
            Layer.Refresh();
        }
    }

    private void OnMouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (_mode == DragMode.None)
            return;

        _mode = DragMode.None;
        ReleaseMouseCapture();

        if (Layer.SelectionPx is Int32Rect selection && (selection.Width < 3 || selection.Height < 3))
            Layer.SelectionPx = null;

        Layer.Refresh();
        e.Handled = true;
    }

    private void OnMouseRightButtonDown(object sender, MouseButtonEventArgs e)
    {
        Cancel();
        e.Handled = true;
    }

    private Int32Rect Normalize(Point a, Point b)
    {
        int x1 = (int)Math.Round(Math.Min(a.X, b.X));
        int y1 = (int)Math.Round(Math.Min(a.Y, b.Y));
        int x2 = (int)Math.Round(Math.Max(a.X, b.X));
        int y2 = (int)Math.Round(Math.Max(a.Y, b.Y));

        int x = Math.Clamp(x1, 0, _image.PixelWidth);
        int y = Math.Clamp(y1, 0, _image.PixelHeight);
        int width = Math.Clamp(x2, 0, _image.PixelWidth) - x;
        int height = Math.Clamp(y2, 0, _image.PixelHeight) - y;
        return new Int32Rect(x, y, Math.Max(0, width), Math.Max(0, height));
    }

    private Point ToPixel(Point dip)
    {
        double x = dip.X / Math.Max(1, Layer.ActualWidth) * _image.PixelWidth;
        double y = dip.Y / Math.Max(1, Layer.ActualHeight) * _image.PixelHeight;
        return new Point(
            Math.Clamp(x, 0, _image.PixelWidth - 1),
            Math.Clamp(y, 0, _image.PixelHeight - 1));
    }

    private static bool Contains(Int32Rect rect, Point px) =>
        rect.Width > 0 && rect.Height > 0 &&
        px.X >= rect.X && px.X <= rect.X + rect.Width &&
        px.Y >= rect.Y && px.Y <= rect.Y + rect.Height;

    private void Confirm()
    {
        if (_finished || Layer.SelectionPx is not Int32Rect selection)
            return;

        int x = Math.Clamp(selection.X, 0, Math.Max(0, _image.PixelWidth - 1));
        int y = Math.Clamp(selection.Y, 0, Math.Max(0, _image.PixelHeight - 1));
        int width = Math.Min(selection.Width, _image.PixelWidth - x);
        int height = Math.Min(selection.Height, _image.PixelHeight - y);
        if (width < 2 || height < 2)
            return;

        var rect = new Int32Rect(x, y, width, height);
        var crop = new CroppedBitmap(_image, rect);
        crop.Freeze();

        _finished = true;
        Captured?.Invoke(this, new CaptureResult(crop, new DrawingRectangle(
            rect.X + _bounds.Left, rect.Y + _bounds.Top, rect.Width, rect.Height)));

        Close();
    }

    private void Cancel()
    {
        if (_finished)
            return;

        _finished = true;
        Close();
    }

    protected override void OnClosed(EventArgs e)
    {
        Mouse.OverrideCursor = null;
        if (IsMouseCaptured)
            ReleaseMouseCapture();
        base.OnClosed(e);
    }
}
