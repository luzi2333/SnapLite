using System;
using System.Diagnostics;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media.Imaging;
using SnapLite.Services;

namespace SnapLite.Views;

/// <summary>把一张图里的文字识别出来，顺手复制到剪贴板。</summary>
public partial class TextExtractWindow : Window
{
    private readonly BitmapSource _image;
    private CancellationTokenSource? _cts;

    public TextExtractWindow(BitmapSource image)
    {
        InitializeComponent();
        _image = image;
        Loaded += async (_, _) => await RecognizeAsync();
        Closed += (_, _) => _cts?.Cancel();
        KeyDown += OnKeyDown;
    }

    private async Task RecognizeAsync()
    {
        _cts?.Cancel();
        _cts?.Dispose();
        _cts = new CancellationTokenSource();
        CancellationToken token = _cts.Token;

        StatusText.Text = "识别中…";
        CopyButton.IsEnabled = false;
        TextBox.Text = "";

        var watch = Stopwatch.StartNew();
        try
        {
            string text = await OcrService.RecognizeAsync(_image).WaitAsync(token);
            if (token.IsCancellationRequested)
                return;

            watch.Stop();
            string trimmed = text.Trim();
            TextBox.Text = text;

            if (trimmed.Length == 0)
            {
                StatusText.Text = "没识别到文字";
                return;
            }

            CopyButton.IsEnabled = true;
            bool copied = TryCopy(trimmed);
            StatusText.Text = copied
                ? $"{trimmed.Length} 字 · {watch.ElapsedMilliseconds} ms · 已复制"
                : $"{trimmed.Length} 字 · {watch.ElapsedMilliseconds} ms · 复制失败，手动 Ctrl+C";
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            // 窗口关了或重新识别，静默
        }
        catch (Exception ex)
        {
            watch.Stop();
            StatusText.Text = "识别失败：" + ex.Message;
            TextBox.Text = ex.ToString();
        }
    }

    private static bool TryCopy(string text)
    {
        for (int attempt = 0; attempt < 3; attempt++)
        {
            try
            {
                Clipboard.SetText(text);
                return true;
            }
            catch
            {
                Thread.Sleep(60);
            }
        }

        return false;
    }

    private void OnKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            Close();
            e.Handled = true;
        }
    }

    private void OnHeaderDrag(object sender, MouseButtonEventArgs e)
    {
        if (e.ButtonState == MouseButtonState.Pressed)
            DragMove();
    }

    private async void OnRetry(object sender, RoutedEventArgs e) => await RecognizeAsync();

    private void OnCopy(object sender, RoutedEventArgs e)
    {
        string text = TextBox.Text.Trim();
        if (text.Length == 0)
            return;

        StatusText.Text = TryCopy(text) ? "已复制" : "复制失败，请手动 Ctrl+C";
    }

    private void OnTranslate(object sender, RoutedEventArgs e)
    {
        var window = new TranslateWindow(_image) { Owner = null, ShowInTaskbar = false };
        window.Show();
        window.Activate();
    }

    private void OnClose(object sender, RoutedEventArgs e) => Close();
}
