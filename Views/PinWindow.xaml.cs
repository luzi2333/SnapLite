using System;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media.Imaging;
using SnapLite.Interop;
using SnapLite.Services;
using DrawingRectangle = System.Drawing.Rectangle;

namespace SnapLite.Views;

/// <summary>A frameless, always-on-top image pinned on the desktop (贴图).</summary>
public partial class PinWindow : Window
{
    private readonly BitmapSource _image;
    private readonly AppSettings _settings;
    private readonly double _scale;
    private readonly double _baseWidthDip;
    private readonly double _baseHeightDip;
    private readonly DrawingRectangle _originRectPx;

    private double _zoom = 1.0;
    private bool _locked;
    private bool _dragging;
    private Point _grabOffsetPx;

    public PinWindow(BitmapSource image, DrawingRectangle screenRectPx, AppSettings settings)
    {
        InitializeComponent();

        _image = image;
        _settings = settings;
        _originRectPx = screenRectPx;
        Picture.Source = image;

        MonitorInfo monitor = ScreenService.MonitorFor(screenRectPx);
        _scale = monitor.Scale;
        _baseWidthDip = Math.Max(1, screenRectPx.Width) / _scale;
        _baseHeightDip = Math.Max(1, screenRectPx.Height) / _scale;

        // 大图先自动缩到工作区内，避免贴图比屏幕还大。
        double fitWidth = Math.Max(120, monitor.WorkAreaPx.Width - 60) / _scale;
        double fitHeight = Math.Max(120, monitor.WorkAreaPx.Height - 60) / _scale;
        _zoom = Math.Min(1.0, Math.Min(fitWidth / _baseWidthDip, fitHeight / _baseHeightDip));

        Width = _baseWidthDip * _zoom;
        Height = _baseHeightDip * _zoom;

        if (_zoom < 0.999)
        {
            Left = (screenRectPx.Left + screenRectPx.Width / 2.0) / _scale - Width / 2;
            Top = (screenRectPx.Top + screenRectPx.Height / 2.0) / _scale - Height / 2;
        }
        else
        {
            Left = screenRectPx.Left / _scale;
            Top = screenRectPx.Top / _scale;
        }

        ClampIntoWorkArea(monitor);

        BuildContextMenu();

        MouseLeftButtonDown += OnMouseLeftButtonDown;
        MouseMove += OnMouseMove;
        MouseLeftButtonUp += OnMouseLeftButtonUp;
        MouseWheel += OnMouseWheel;
        PreviewKeyDown += OnPreviewKeyDown;
        MouseEnter += (_, _) => Frame.BorderBrush = (System.Windows.Media.Brush)FindResource("AccentBrush");
        MouseLeave += (_, _) => Frame.BorderBrush = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromArgb(0xB3, 0x26, 0x2E, 0x3B));
    }

    private void ClampIntoWorkArea(MonitorInfo monitor)
    {
        double minLeft = monitor.WorkAreaPx.Left / _scale;
        double minTop = monitor.WorkAreaPx.Top / _scale;
        double maxLeft = (monitor.WorkAreaPx.Right) / _scale - Width;
        double maxTop = (monitor.WorkAreaPx.Bottom) / _scale - Height;

        if (Width > (monitor.WorkAreaPx.Width / _scale))
            Left = minLeft;
        else
            Left = Math.Clamp(Left, minLeft, Math.Max(minLeft, maxLeft));

        if (Height > (monitor.WorkAreaPx.Height / _scale))
            Top = minTop;
        else
            Top = Math.Clamp(Top, minTop, Math.Max(minTop, maxTop));
    }

    private void BuildContextMenu()
    {
        var menu = new ContextMenu();

        menu.Items.Add(BuildItem("复制到剪贴板", CopyToClipboard));
        menu.Items.Add(BuildItem("另存为 PNG…", SaveAs));
        menu.Items.Add(BuildItem("翻译图中文字…", TranslateImage));
        menu.Items.Add(new Separator());
        menu.Items.Add(BuildItem("原始大小 100%", () => ZoomTo(1.0, new Point(Width / 2, Height / 2))));
        menu.Items.Add(BuildItem("放大 10%", () => ZoomBy(1.1)));
        menu.Items.Add(BuildItem("缩小 10%", () => ZoomBy(1 / 1.1)));
        menu.Items.Add(new Separator());

        var lockItem = new MenuItem { Header = "锁定位置", IsCheckable = true, IsChecked = _locked };
        lockItem.Click += (_, _) =>
        {
            _locked = lockItem.IsChecked;
            Cursor = _locked ? Cursors.Arrow : Cursors.SizeAll;
        };
        menu.Items.Add(lockItem);

        var topmostItem = new MenuItem { Header = "总在最前", IsCheckable = true, IsChecked = Topmost };
        topmostItem.Click += (_, _) => Topmost = topmostItem.IsChecked;
        menu.Items.Add(topmostItem);

        menu.Items.Add(new Separator());
        menu.Items.Add(BuildItem("关闭贴图", Close));

        ContextMenu = menu;
        Cursor = Cursors.SizeAll;
    }

    private static MenuItem BuildItem(string header, Action action)
    {
        var item = new MenuItem { Header = header };
        item.Click += (_, _) => action();
        return item;
    }

    private void CopyToClipboard()
    {
        ClipboardService.TrySetImage(_image);
    }

    /// <summary>OCR + 翻译。窗口自己管异步，贴图窗口只负责把图递过去。</summary>
    private void TranslateImage()
    {
        var window = new TranslateWindow(_image)
        {
            Owner = null,
            ShowInTaskbar = false
        };
        window.Show();
        window.Activate();
    }

    private void SaveAs()
    {
        var directory = _settings.SaveDirectory;
        try
        {
            // SaveFileDialog 不会自己建目录；不先建好，对话框会退回到「文档」。
            if (!string.IsNullOrWhiteSpace(directory))
                Directory.CreateDirectory(directory);
        }
        catch (Exception)
        {
            directory = null;
        }

        var dialog = new Microsoft.Win32.SaveFileDialog
        {
            Filter = "PNG 图片|*.png",
            DefaultExt = ".png",
            AddExtension = true,
            FileName = $"SnapLite_{DateTime.Now:yyyyMMdd_HHmmss}.png",
            InitialDirectory = directory
        };

        if (dialog.ShowDialog(this) == true)
            ImageIO.SavePng(_image, dialog.FileName);
    }

    private void ZoomBy(double factor) => ZoomTo(_zoom * factor, new Point(Width / 2, Height / 2));

    private void ZoomTo(double zoom, Point anchorDip)
    {
        zoom = Math.Clamp(zoom, 0.2, 5.0);
        if (Math.Abs(zoom - _zoom) < 0.0001 || Width <= 0 || Height <= 0)
            return;

        double oldWidth = Width;
        double oldHeight = Height;
        double relX = Math.Clamp(anchorDip.X / oldWidth, 0, 1);
        double relY = Math.Clamp(anchorDip.Y / oldHeight, 0, 1);
        double anchorScreenX = Left + anchorDip.X;
        double anchorScreenY = Top + anchorDip.Y;

        _zoom = zoom;
        Width = _baseWidthDip * _zoom;
        Height = _baseHeightDip * _zoom;
        Left = anchorScreenX - relX * Width;
        Top = anchorScreenY - relY * Height;
    }

    private void OnMouseWheel(object sender, MouseWheelEventArgs e)
    {
        ZoomTo(_zoom * (e.Delta > 0 ? 1.1 : 1 / 1.1), e.GetPosition(this));
        e.Handled = true;
    }

    private void OnMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ClickCount >= 2)
        {
            Close();
            return;
        }

        if (_locked)
            return;

        if (!NativeMethods.GetCursorPos(out NativeMethods.POINT cursor))
            return;

        _grabOffsetPx = new Point(cursor.X - Left * _scale, cursor.Y - Top * _scale);
        _dragging = true;
        CaptureMouse();
        e.Handled = true;
    }

    private void OnMouseMove(object sender, MouseEventArgs e)
    {
        if (!_dragging)
            return;

        if (!NativeMethods.GetCursorPos(out NativeMethods.POINT cursor))
            return;

        Left = (cursor.X - _grabOffsetPx.X) / _scale;
        Top = (cursor.Y - _grabOffsetPx.Y) / _scale;
    }

    private void OnMouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (!_dragging)
            return;

        _dragging = false;
        ReleaseMouseCapture();
        e.Handled = true;
    }

    private void OnPreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            Close();
            e.Handled = true;
        }
        else if (e.Key == Key.C && (Keyboard.Modifiers & ModifierKeys.Control) != 0)
        {
            CopyToClipboard();
            e.Handled = true;
        }
        else if (e.Key == Key.S && (Keyboard.Modifiers & ModifierKeys.Control) != 0)
        {
            SaveAs();
            e.Handled = true;
        }
    }

    protected override void OnClosed(EventArgs e)
    {
        if (IsMouseCaptured)
            ReleaseMouseCapture();
        base.OnClosed(e);
    }
}
