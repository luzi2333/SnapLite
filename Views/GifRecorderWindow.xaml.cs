using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using SnapLite.Interop;
using SnapLite.Services;
using DrawingRectangle = System.Drawing.Rectangle;

namespace SnapLite.Views;

/// <summary>选定区域后开始录 GIF：100ms 一帧，停止后编码保存。</summary>
public partial class GifRecorderWindow : Window
{
    private const int IntervalMs = 100;
    private const int MaxSeconds = 30;
    private const long MemoryBudget = 420L * 1024 * 1024;

    private readonly DrawingRectangle _rect;
    private readonly AppSettings _settings;
    private readonly Action<string> _notify;
    private readonly List<BitmapSource> _frames = new();
    private readonly DispatcherTimer _timer;
    private readonly Stopwatch _clock = Stopwatch.StartNew();
    private readonly int _maxFrames;

    private Window? _frameBorder;
    private bool _stopping;

    public GifRecorderWindow(DrawingRectangle rectPx, AppSettings settings, Action<string> notify)
    {
        InitializeComponent();

        _rect = rectPx;
        _settings = settings;
        _notify = notify;

        long perFrame = Math.Max(1, rectPx.Width * (long)rectPx.Height * 4);
        _maxFrames = (int)Math.Clamp(MemoryBudget / perFrame, 8, MaxSeconds * 10);

        _timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(IntervalMs) };
        _timer.Tick += OnTick;

        Loaded += OnLoaded;
        Closed += OnClosed;
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        PlaceToolbar();
        ShowFrameBorder();
        _timer.Start();
        CaptureOne();
    }

    /// <summary>工具条放在录制区下面；贴到底了就放到上面。</summary>
    private void PlaceToolbar()
    {
        double scale = ScreenService.GetScaleForPoint(
            _rect.Left + _rect.Width / 2.0, _rect.Top + _rect.Height / 2.0);
        if (scale <= 0)
            scale = 1;

        MonitorInfo monitor = ScreenService.MonitorFor(_rect);
        double width = Width * scale;
        double height = Height * scale;

        double left = _rect.Left + (_rect.Width - width) / 2;
        double top = _rect.Bottom + 12 * scale;

        if (top + height > monitor.WorkAreaPx.Bottom)
            top = _rect.Top - height - 12 * scale;
        if (top < monitor.WorkAreaPx.Top)
            top = monitor.WorkAreaPx.Bottom - height - 8 * scale;

        left = Math.Clamp(left, monitor.WorkAreaPx.Left + 8, Math.Max(monitor.WorkAreaPx.Left + 8,
            monitor.WorkAreaPx.Right - width - 8));
        top = Math.Clamp(top, monitor.WorkAreaPx.Top + 8, Math.Max(monitor.WorkAreaPx.Top + 8,
            monitor.WorkAreaPx.Bottom - height - 8));

        Left = left / scale;
        Top = top / scale;

        IntPtr handle = new WindowInteropHelper(this).Handle;
        NativeMethods.SetWindowPos(handle, IntPtr.Zero, (int)Math.Round(left), (int)Math.Round(top),
            (int)Math.Round(width), (int)Math.Round(height),
            NativeMethods.SWP_NOZORDER | NativeMethods.SWP_NOACTIVATE);
    }

    /// <summary>红色边框画在录制区外面 2px，不会被录进 GIF。</summary>
    private void ShowFrameBorder()
    {
        double scale = ScreenService.GetScaleForPoint(
            _rect.Left + _rect.Width / 2.0, _rect.Top + _rect.Height / 2.0);
        if (scale <= 0)
            scale = 1;

        const int pad = 3;
        _frameBorder = new Window
        {
            WindowStyle = WindowStyle.None,
            AllowsTransparency = true,
            Background = Brushes.Transparent,
            ShowInTaskbar = false,
            ShowActivated = false,
            Topmost = true,
            ResizeMode = ResizeMode.NoResize,
            WindowStartupLocation = WindowStartupLocation.Manual,
            Content = new Border
            {
                BorderBrush = new SolidColorBrush(Color.FromRgb(0xEF, 0x44, 0x44)),
                BorderThickness = new Thickness(2)
            }
        };

        _frameBorder.Left = (_rect.Left - pad) / scale;
        _frameBorder.Top = (_rect.Top - pad) / scale;
        _frameBorder.Width = (_rect.Width + pad * 2) / scale;
        _frameBorder.Height = (_rect.Height + pad * 2) / scale;
        _frameBorder.Show();

        IntPtr handle = new WindowInteropHelper(_frameBorder).Handle;
        NativeMethods.SetWindowPos(handle, IntPtr.Zero,
            _rect.Left - pad, _rect.Top - pad, _rect.Width + pad * 2, _rect.Height + pad * 2,
            NativeMethods.SWP_NOZORDER | NativeMethods.SWP_NOACTIVATE);
    }

    private void OnTick(object? sender, EventArgs e)
    {
        if (_stopping)
            return;

        if (_clock.Elapsed.TotalSeconds >= MaxSeconds || _frames.Count >= _maxFrames)
        {
            UpdateTexts();
            OnStop(this, new RoutedEventArgs());
            return;
        }

        CaptureOne();
    }

    private void CaptureOne()
    {
        try
        {
            _frames.Add(ScreenCapture.CaptureRect(_rect));
        }
        catch (Exception)
        {
            // 抓帧偶尔失败（锁屏、切换桌面），跳过这一帧即可
        }

        UpdateTexts();
    }

    private void UpdateTexts()
    {
        TimeSpan elapsed = _clock.Elapsed;
        TimeText.Text = $"{elapsed.Minutes:00}:{elapsed.Seconds:00}";
        FrameText.Text = $"{_frames.Count} 帧";

        bool full = _clock.Elapsed.TotalSeconds >= MaxSeconds || _frames.Count >= _maxFrames;
        HintText.Text = _stopping
            ? "正在编码…"
            : full ? "到上限了，正在停止" : "录制中，点停止保存";
    }

    private async void OnStop(object? sender, RoutedEventArgs e)
    {
        if (_stopping)
            return;

        _stopping = true;
        _timer.Stop();
        UpdateTexts();

        List<BitmapSource> frames = new(_frames);
        _frames.Clear();

        if (frames.Count < 2)
        {
            _notify("帧数太少，没保存");
            Close();
            return;
        }

        string path = ImageIO.BuildGifPath(_settings.SaveDirectory);

        try
        {
            await Task.Run(() => GifWriter.Save(path, frames, IntervalMs));
            long size = new System.IO.FileInfo(path).Length;
            ClipboardService.TrySetText(path);

            _notify($"GIF 已保存 · {frames.Count} 帧 · {ImageIO.FormatBytes(size)} · 路径已复制");
        }
        catch (Exception ex)
        {
            _notify("GIF 保存失败：" + ex.Message);
        }

        Close();
    }

    private void OnCancel(object? sender, RoutedEventArgs e)
    {
        _stopping = true;
        _timer.Stop();
        _frames.Clear();
        Close();
    }

    private void OnClosed(object? sender, EventArgs e)
    {
        _timer.Stop();
        _frameBorder?.Close();
        _frameBorder = null;
    }
}
