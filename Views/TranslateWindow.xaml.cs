using System;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using SnapLite.Services;

namespace SnapLite.Views;

/// <summary>贴图右键「翻译图中文字」：先 OCR，再翻成另一种语言，原文和译文并排可复制。</summary>
public partial class TranslateWindow : Window
{
    private readonly BitmapSource _image;
    private string _text = string.Empty;
    private string _target = "en";
    private bool _targetChosen;
    private CancellationTokenSource? _cancel;

    public TranslateWindow(BitmapSource image)
    {
        InitializeComponent();
        _image = image;
        UpdateTargetButtons();
        Loaded += async (_, _) => await RecognizeAndTranslateAsync();
        PreviewKeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape)
            {
                Close();
                e.Handled = true;
            }
        };
    }

    private void OnHeaderDrag(object sender, MouseButtonEventArgs e)
    {
        if (e.ButtonState != MouseButtonState.Pressed || e.OriginalSource is System.Windows.Controls.Button)
            return;

        try
        {
            DragMove();
        }
        catch (InvalidOperationException)
        {
            // 拖动过程中窗口被关掉，忽略
        }
    }

    private void OnClose(object sender, RoutedEventArgs e) => Close();

    private async void OnRetry(object sender, RoutedEventArgs e) => await RecognizeAndTranslateAsync();

    private async void OnTargetChinese(object sender, RoutedEventArgs e) => await SwitchTargetAsync("zh-CN");

    private async void OnTargetEnglish(object sender, RoutedEventArgs e) => await SwitchTargetAsync("en");

    private async void OnCopyResult(object sender, RoutedEventArgs e)
    {
        if (string.IsNullOrWhiteSpace(ResultBox.Text))
            return;

        for (int attempt = 0; attempt < 3; attempt++)
        {
            try
            {
                Clipboard.SetText(ResultBox.Text);
                StatusText.Text = $"译文已复制 · {ResultBox.Text.Length} 字";
                return;
            }
            catch (Exception)
            {
                await Task.Delay(50);
            }
        }

        StatusText.Text = "复制失败，请手动选中";
    }

    private async Task RecognizeAndTranslateAsync()
    {
        var cts = BeginRequest();
        try
        {
            StatusText.Text = "识别中…";
            SourceBox.Text = string.Empty;
            ResultBox.Text = string.Empty;
            _text = string.Empty;

            string text = await OcrService.RecognizeAsync(_image);
            if (cts.IsCancellationRequested)
                return;

            _text = text;
            SourceBox.Text = text;

            if (string.IsNullOrWhiteSpace(text))
            {
                StatusText.Text = "没有识别到文字";
                return;
            }

            if (!_targetChosen)
            {
                _target = TranslateService.GuessTarget(text);
                UpdateTargetButtons();
            }

            await TranslateWithAsync(text, cts);
        }
        catch (OperationCanceledException) when (cts.IsCancellationRequested)
        {
            // 被新的请求取代，界面上已经有别的状态在显示
        }
        catch (OperationCanceledException)
        {
            StatusText.Text = "识别超时，请点「重新识别」";
        }
        catch (Exception ex)
        {
            StatusText.Text = "识别失败：" + ex.Message;
        }
    }

    private async Task SwitchTargetAsync(string target)
    {
        _targetChosen = true;
        if (string.Equals(_target, target, StringComparison.Ordinal))
            return;

        _target = target;
        UpdateTargetButtons();

        if (string.IsNullOrWhiteSpace(_text))
            return;

        await TranslateWithAsync(_text, BeginRequest());
    }

    private async Task TranslateWithAsync(string text, CancellationTokenSource cts)
    {
        try
        {
            StatusText.Text = "翻译中…";
            string translated = await TranslateService.TranslateAsync(text, _target, cts.Token);
            if (cts.IsCancellationRequested)
                return;

            ResultBox.Text = translated;
            StatusText.Text = translated.Length == 0
                ? "翻译返回空结果"
                : $"{TranslateService.Describe(_target)} · {translated.Length} 字";
        }
        catch (OperationCanceledException) when (cts.IsCancellationRequested)
        {
            // 被新的请求取代
        }
        catch (OperationCanceledException)
        {
            StatusText.Text = "翻译超时，点「重新识别」再试一次";
        }
        catch (System.Net.Http.HttpRequestException ex)
        {
            StatusText.Text = "翻译失败：网络不可用（" + ex.Message + "）";
        }
        catch (Exception ex)
        {
            StatusText.Text = "翻译失败：" + ex.Message;
        }
    }

    /// <summary>取消在途请求，返回新的令牌。</summary>
    private CancellationTokenSource BeginRequest()
    {
        _cancel?.Cancel();
        _cancel?.Dispose();
        _cancel = new CancellationTokenSource();
        return _cancel;
    }

    private void UpdateTargetButtons()
    {
        bool zh = _target == "zh-CN";
        Brush accent = FindBrush("AccentBrush", "#38BDF8");
        Brush text = FindBrush("TextBrush", "#E6EAF2");
        var idle = new SolidColorBrush(Color.FromRgb(0x1A, 0x22, 0x2E));
        var dark = new SolidColorBrush(Color.FromRgb(0x0B, 0x0F, 0x14));

        ZhButton.Background = zh ? accent : idle;
        ZhButton.Foreground = zh ? dark : text;
        EnButton.Background = zh ? idle : accent;
        EnButton.Foreground = zh ? text : dark;

        if (TargetLabel != null)
            TargetLabel.Text = "译文 · " + TranslateService.Describe(_target);
    }

    private Brush FindBrush(string key, string fallback)
    {
        if (TryFindResource(key) is Brush brush)
            return brush;

        return (Brush)new BrushConverter().ConvertFromString(fallback)!;
    }

    protected override void OnClosed(EventArgs e)
    {
        _cancel?.Cancel();
        _cancel?.Dispose();
        _cancel = null;
        base.OnClosed(e);
    }
}
