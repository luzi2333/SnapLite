using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using System.Windows.Media.Imaging;
using SnapLite.Interop;
using SnapLite.Views;
using DrawingRectangle = System.Drawing.Rectangle;

namespace SnapLite.Services;

/// <summary>Glue between hotkeys/tray and the overlay + pin windows.</summary>
public sealed class CaptureController
{
    private readonly AppSettings _settings;
    private readonly PinManager _pins;
    private bool _busy;

    public CaptureController(AppSettings settings)
    {
        _settings = settings;
        _pins = new PinManager(settings);
    }

    public event Action<string>? Info;

    public void CaptureRegion()
    {
        if (_busy)
            return;

        _busy = true;
        try
        {
            Shot shot = ScreenCapture.CaptureVirtualScreen();
            var overlay = new OverlayWindow(shot);
            overlay.Captured += (_, result) => Deliver(result);
            overlay.ShowDialog();
        }
        catch (Exception ex)
        {
            Info?.Invoke("截图失败：" + ex.Message);
        }
        finally
        {
            _busy = false;
        }
    }

    /// <summary>框选一块区域开始录 GIF，停止后编码保存。</summary>
    public void RecordGif()
    {
        if (_busy)
            return;

        _busy = true;
        try
        {
            DrawingRectangle? rect = PickRect();
            if (rect == null)
                return;

            var window = new GifRecorderWindow(rect.Value, _settings,
                message => Info?.Invoke(message) /* Info 是 UI 线程的事件，气泡在托盘线程上重投 */);
            window.Show();
        }
        catch (Exception ex)
        {
            Info?.Invoke("录制失败：" + ex.Message);
        }
        finally
        {
            _busy = false;
        }
    }

    /// <summary>滚动长截图：选好区域后自动往下滚，边滚边拼，最后存一张长图。</summary>
    public async void CaptureScroll()
    {
        if (_busy)
            return;

        _busy = true;
        try
        {
            DrawingRectangle? rect = PickRect();
            if (rect == null)
                return;

            DrawingRectangle area = rect.Value;
            Info?.Invoke("开始滚动截屏，请先别动鼠标…");

            BitmapSource? stitched = await Task.Run(() => ScrollCapture(area));
            if (stitched == null)
            {
                Info?.Invoke("没滚动起来：这块区域的内容没动，或者已经滚到底了");
                return;
            }

            // 长截图总是落盘：一张两千多像素高的图，只在剪贴板里太容易丢
            string? saved = null;
            try
            {
                string path = ImageIO.BuildPngPath(_settings.SaveDirectory);
                ImageIO.SavePng(stitched, path);
                saved = System.IO.Path.GetFileName(path);
            }
            catch (Exception ex)
            {
                Log("save failed: " + ex.Message);
            }

            bool copied = ClipboardService.TrySetImage(stitched);
            Info?.Invoke(
                $"长截图完成 · {stitched.PixelWidth}×{stitched.PixelHeight}"
                + (saved != null ? " · 已存 " + saved : "")
                + (copied ? " · 已复制" : ""));
        }
        catch (Exception ex)
        {
            Info?.Invoke("滚动截屏失败：" + ex.Message);
        }
        finally
        {
            _busy = false;
        }
    }

    /// <summary>框选一块区域，返回物理像素矩形；取消返回 null。</summary>
    private DrawingRectangle? PickRect()
    {
        Shot shot = ScreenCapture.CaptureVirtualScreen();
        var overlay = new OverlayWindow(shot);
        DrawingRectangle? rect = null;
        overlay.Captured += (_, result) => rect = result.ScreenRectPx;
        overlay.ShowDialog();
        return rect;
    }

    /// <summary>在后台线程里滚一次抓一帧，靠重叠行数把内容接起来。</summary>
    private static void Log(string message)
    {
        try
        {
            System.IO.File.AppendAllText(
                System.IO.Path.Combine(System.IO.Path.GetTempPath(), "snaplite-scroll.log"),
                $"{DateTime.Now:HH:mm:ss.fff} {message}{Environment.NewLine}");
        }
        catch
        {
            // 日志失败不影响主流程
        }
    }

    private static BitmapSource? ScrollCapture(DrawingRectangle area)
    {
        NativeMethods.SetCursorPos(area.Left + area.Width / 2, area.Top + area.Height / 2);
        System.Threading.Thread.Sleep(250);

        BitmapSource first = ScreenCapture.CaptureRect(area);
        var frames = new List<BitmapSource> { first };
        var overlaps = new List<int>();
        int misses = 0;

        for (int i = 0; i < 40; i++)
        {
            NativeMethods.ScrollWheel(-1);
            System.Threading.Thread.Sleep(380);

            BitmapSource next = ScreenCapture.CaptureRect(area);
            int shift = ScrollStitcher.FindShift(frames[^1], next);
            Log($"frame {frames.Count}: shift={shift}");

            if (shift <= 0)
            {
                // 到底了还是滚太快？连续两次对不上就收工，中间偶尔失败一次跳过继续
                if (++misses >= 2)
                    break;
                continue;
            }

            misses = 0;
            overlaps.Add(frames[^1].PixelHeight - shift);
            frames.Add(next);

            if (frames.Count >= 40 || frames.Count * area.Height > 30000)
                break;
        }

        Log($"done: frames={frames.Count}");

        if (frames.Count < 2)
            return null;

        return ScrollStitcher.Combine(frames, overlaps);
    }

    /// <summary>全屏取色：光标处 9×9 放大，左键把 HEX 复制走。</summary>
    public void PickColor()
    {
        if (_busy)
            return;

        _busy = true;
        try
        {
            Shot shot = ScreenCapture.CaptureVirtualScreen();
            var picker = new ColorPickerWindow(shot);
            picker.Picked += (_, pick) =>
            {
                bool copied = ClipboardService.TrySetText(pick.Hex);
                Info?.Invoke(copied ? $"已取色并复制 {pick.Hex}" : $"取了 {pick.Hex}，剪贴板写入失败");
            };
            picker.ShowDialog();
        }
        catch (Exception ex)
        {
            Info?.Invoke("取色失败：" + ex.Message);
        }
        finally
        {
            _busy = false;
        }
    }

    /// <summary>框选一块区域，把里面的文字识别出来（不复制、不贴图）。</summary>
    public void ExtractText()
    {
        if (_busy)
            return;

        _busy = true;
        try
        {
            Shot shot = ScreenCapture.CaptureVirtualScreen();
            var overlay = new OverlayWindow(shot);
            BitmapSource? picked = null;
            overlay.Captured += (_, result) => picked = result.Image;
            overlay.ShowDialog();

            if (picked == null)
                return;

            var window = new TextExtractWindow(picked);
            window.Show();
            window.Activate();
        }
        catch (Exception ex)
        {
            Info?.Invoke("文本提取失败：" + ex.Message);
        }
        finally
        {
            _busy = false;
        }
    }

    public void CaptureFullScreen()    {
        if (_busy)
            return;

        _busy = true;
        try
        {
            Shot shot = ScreenCapture.CaptureVirtualScreen();
            bool copied = ClipboardService.TrySetImage(shot.Image);
            if (_settings.AutoSave)
                SaveQuiet(shot.Image);

            Info?.Invoke(copied
                ? $"全屏截图已复制 · {shot.Image.PixelWidth}×{shot.Image.PixelHeight}"
                : "全屏截图完成，但剪贴板写入失败");
        }
        catch (Exception ex)
        {
            Info?.Invoke("全屏截图失败：" + ex.Message);
        }
        finally
        {
            _busy = false;
        }
    }

    public void PinClipboard()
    {
        BitmapSource? image = ClipboardService.GetImage();
        if (image == null)
        {
            Info?.Invoke("剪贴板里没有图片");
            return;
        }

        NativeMethods.GetCursorPos(out NativeMethods.POINT cursor);
        MonitorInfo monitor = ScreenService.MonitorFor(new DrawingRectangle(cursor.X, cursor.Y, 1, 1));

        int width = image.PixelWidth;
        int height = image.PixelHeight;
        int left = (int)Math.Round(cursor.X - width / 2.0);
        int top = (int)Math.Round(cursor.Y - height / 2.0);
        left = Math.Clamp(left, monitor.WorkAreaPx.Left, Math.Max(monitor.WorkAreaPx.Left, monitor.WorkAreaPx.Right - width));
        top = Math.Clamp(top, monitor.WorkAreaPx.Top, Math.Max(monitor.WorkAreaPx.Top, monitor.WorkAreaPx.Bottom - height));

        _pins.Pin(image, new DrawingRectangle(left, top, width, height));
        Info?.Invoke("已贴图 · 滚轮缩放 / 右键菜单 / 双击关闭");
    }

    private void Deliver(CaptureResult result)
    {
        bool copied = false;
        if (_settings.CopyAfterCapture)
            copied = ClipboardService.TrySetImage(result.Image);

        if (_settings.AutoSave)
            SaveQuiet(result.Image);

        if (_settings.PinAfterCapture)
        {
            _pins.Pin(result.Image, result.ScreenRectPx);
        }
        else if (copied)
        {
            Info?.Invoke($"已复制 {result.Image.PixelWidth}×{result.Image.PixelHeight}");
        }
    }

    private void SaveQuiet(BitmapSource image)
    {
        try
        {
            ImageIO.SavePng(image, ImageIO.BuildPngPath(_settings.SaveDirectory));
        }
        catch (Exception ex)
        {
            Info?.Invoke("保存失败：" + ex.Message);
        }
    }
}
