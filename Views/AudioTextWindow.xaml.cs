using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Input;
using System.Threading.Tasks;
using System.Windows.Media;
using SnapLite.Services;
using SnapLite.Services.Audio;

namespace SnapLite.Views;

/// <summary>
/// 音频转文字：录系统正在播放的声音（loopback，不碰麦克风），实时出字幕。
/// </summary>
public partial class AudioTextWindow : Window
{
    private readonly WasapiLoopback _loopback = new();
    private readonly AsrEngine _engine = new();
    private readonly List<string> _lines = new();
    private bool _running;
    private bool _busy;
    private string _partial = string.Empty;

    private static AudioTextWindow? _instance;

    /// <summary>工具箱和热键都走这里：已经开着就激活，没有就新建。</summary>
    public static void ShowOnce()
    {
        if (_instance is { IsVisible: true })
        {
            _instance.Activate();
            return;
        }

        _instance = new AudioTextWindow();
        _instance.Closed += (_, _) => _instance = null;
        _instance.Show();
    }

    public AudioTextWindow()
    {
        InitializeComponent();
        PreviewKeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape)
                Close();
        };
        Closed += (_, _) => ShutDown();

        _loopback.SamplesReady += samples => _engine.Feed(samples);
        _loopback.LevelChanged += level => Dispatcher.BeginInvoke(() => ShowLevel(level));
        _loopback.Started += desc => Dispatcher.BeginInvoke(() => DeviceText.Text = desc);
        _loopback.Failed += message => Dispatcher.BeginInvoke(() => Report(message));

        _engine.Partial += text => Dispatcher.BeginInvoke(() => ShowPartial(text));
        _engine.FinalLine += (index, text) => Dispatcher.BeginInvoke(() => AppendFinal(index, text));
        _engine.Refined += (index, text) => Dispatcher.BeginInvoke(() => ApplyRefine(index, text));
        _engine.Failed += message => Dispatcher.BeginInvoke(() => Report(message));
        _engine.Exited += _ => Dispatcher.BeginInvoke(() =>
        {
            if (_running)
            {
                ShutDown();
                Report("识别引擎退出了，点「开始收听」重来一次。");
            }
        });

        HighAccuracy.IsChecked = AppSettings.Load().AsrHighAccuracy;
        RefreshModelState();

        try
        {
            AsrModel.EnsureScript();
        }
        catch
        {
            // 脚本释放失败等真正开始时再报
        }
    }

    private void RefreshModelState()
    {
        if (!AsrModel.IsReady)
        {
            ModelBar.Visibility = Visibility.Visible;
            StatusText.Text = "缺模型";
            ModelText.Text = "还需要下载识别模型（约 71 MB，一次性，装在 %APPDATA%\\SnapLite\\asr）";
            DownloadButton.Content = "下载模型";
            DownloadButton.IsEnabled = true;
            return;
        }

        if (HighAccuracy.IsChecked == true && !AsrModel.IsParaReady)
        {
            ModelBar.Visibility = Visibility.Visible;
            StatusText.Text = "缺高精度模型";
            ModelText.Text = "高精度要多下 223 MB 的模型（离线大模型，唱歌和噪声场景准得多）";
            DownloadButton.Content = "下载高精度模型";
            DownloadButton.IsEnabled = true;
            return;
        }

        ModelBar.Visibility = Visibility.Collapsed;
        StatusText.Text = HighAccuracy.IsChecked == true ? "就绪 · 高精度" : "就绪";
    }

    /// <summary>给 --asr-auto 和托盘菜单用：窗口一出来就开始听。</summary>
    public void BeginListening()
    {
        if (!_running)
            _ = StartListeningAsync();
    }

    private async void OnToggle(object sender, RoutedEventArgs e)
    {
        if (_running)
        {
            StopListening("已停止");
            return;
        }

        await StartListeningAsync();
    }

    private async Task StartListeningAsync()
    {
        if (!AsrModel.IsReady)
        {
            Report("先点「下载模型」，下完才能识别。");
            return;
        }

        if (_busy || _running)
            return;

        _busy = true;
        StartButton.IsEnabled = false;
        StatusText.Text = "启动中…";
        try
        {
            string script = AsrModel.EnsureScript();
            string? refine = HighAccuracy.IsChecked == true && AsrModel.IsParaReady ? AsrModel.ParaDir : null;
            bool ok = await _engine.StartAsync(AsrModel.ModelDir, script, refine);
            if (!ok)
            {
                StatusText.Text = "启动失败";
                return;
            }

            _loopback.Start();
            _running = true;
            StartButton.Content = "停止";
            StatusText.Text = "收听中 · 只录系统声音";
            EmptyHint.Visibility = Visibility.Visible;
        }
        finally
        {
            StartButton.IsEnabled = true;
            _busy = false;
        }
    }

    private void StopListening(string status)
    {
        _running = false;
        _loopback.Stop();
        _engine.Stop();
        StartButton.Content = "开始收听";
        StatusText.Text = status;
        LevelScale.ScaleX = 0;
        EmptyHint.Visibility = Visibility.Collapsed;
        CommitPartial();
    }

    private void ShowLevel(float level)
    {
        // 对数刻度，安静的底噪不占满整条
        double scaled = Math.Clamp((Math.Log10(Math.Max(level, 1e-4f)) + 3.2) / 3.2, 0, 1);
        LevelScale.ScaleX = scaled;
        EmptyHint.Visibility = level > 0.0008f ? Visibility.Collapsed : Visibility.Visible;
    }

    private void ShowPartial(string text)
    {
        _partial = (text ?? string.Empty).Trim();
        PartialText.Text = _partial;
        TranscriptScroller.ScrollToEnd();
    }

    private void AppendFinal(int index, string text)
    {
        string line = (text ?? string.Empty).Trim();
        if (line.Length == 0)
            return;

        // 引擎会给序号；万一没给（老脚本），就按到达顺序追加
        if (index < 0 || index >= _lines.Count)
            _lines.Add(line);
        else
            _lines[index] = line;

        // 这一句已经定稿，屏幕上那行临时文字就没有意义了
        _partial = string.Empty;
        PartialText.Text = string.Empty;

        RenderTranscript();
    }

    /// <summary>高精度模型把某一句重认完了：就地把那一行换掉。</summary>
    private void ApplyRefine(int index, string text)
    {
        string line = (text ?? string.Empty).Trim();
        if (line.Length == 0 || index < 0 || index >= _lines.Count)
            return;

        if (_lines[index] == line)
            return;

        _lines[index] = line;
        RenderTranscript();
        StatusText.Text = "已用高精度模型校对第 " + (index + 1) + " 句";
    }

    private void CommitPartial()
    {
        if (_partial.Length > 0)
        {
            AppendFinal(-1, _partial);
            _partial = string.Empty;
        }

        PartialText.Text = string.Empty;
    }

    private string BuildText() => string.Join("\n", _lines);

    private void RenderTranscript()
    {
        string all = BuildText();
        TranscriptText.Text = all;
        TranscriptText.Foreground = all.Length == 0
            ? (Brush)FindResource("Dim")
            : (Brush)FindResource("Text");
        TranscriptScroller.ScrollToEnd();
    }

    private void OnHighAccuracyChanged(object sender, RoutedEventArgs e)
    {
        bool on = HighAccuracy.IsChecked == true;
        AppSettings settings = AppSettings.Load();
        settings.AsrHighAccuracy = on;
        settings.Save();

        if (!on)
        {
            ModelBar.Visibility = Visibility.Collapsed;
            RefreshModelState();
            return;
        }

        if (AsrModel.IsParaReady)
        {
            Report(_running ? "高精度已开启，下次开始收听生效" : "高精度已开启");
            return;
        }

        ModelBar.Visibility = Visibility.Visible;
        ModelText.Text = "高精度要多下 223 MB 的模型（离线大模型，唱歌和噪声场景准得多）";
        DownloadButton.Content = "下载高精度模型";
        StatusText.Text = "还缺高精度模型";
    }

    private void Report(string message)
    {
        StatusText.Text = message;
    }

    private async void OnDownload(object sender, RoutedEventArgs e)
    {
        DownloadButton.IsEnabled = false;
        var progress = new Progress<string>(text => ModelText.Text = text);
        bool wantPara = AsrModel.IsReady && HighAccuracy.IsChecked == true && !AsrModel.IsParaReady;
        try
        {
            if (wantPara)
                await AsrModel.DownloadParaAsync(progress);
            else
                await AsrModel.DownloadAsync(progress);
            RefreshModelState();
            if (StatusText.Text is "缺模型" or "缺高精度模型")
                return;
            StatusText.Text = "模型就绪，可以开始了";
        }
        catch (Exception ex)
        {
            ModelText.Text = "下载失败：" + ex.Message;
            DownloadButton.IsEnabled = true;
            StatusText.Text = "下载失败";
        }
    }

    private void OnCopy(object sender, RoutedEventArgs e)
    {
        string all = BuildText();
        if (all.Length == 0)
        {
            Report("还没有文字可复制");
            return;
        }

        try
        {
            Clipboard.SetText(all);
            Report("已复制 " + all.Length + " 字");
        }
        catch (Exception ex)
        {
            Report("复制失败：" + ex.Message);
        }
    }

    private void OnSave(object sender, RoutedEventArgs e)
    {
        if (BuildText().Length == 0)
        {
            Report("还没有文字可保存");
            return;
        }

        var dialog = new Microsoft.Win32.SaveFileDialog
        {
            Filter = "文本文件 (*.txt)|*.txt",
            FileName = "转写-" + DateTime.Now.ToString("yyyyMMdd-HHmmss") + ".txt",
            InitialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments)
        };

        if (dialog.ShowDialog() != true)
            return;

        try
        {
            File.WriteAllText(dialog.FileName, BuildText(), new UTF8Encoding(true));
            Report("已保存 " + Path.GetFileName(dialog.FileName));
        }
        catch (Exception ex)
        {
            Report("保存失败：" + ex.Message);
        }
    }

    private void OnClear(object sender, RoutedEventArgs e)
    {
        _lines.Clear();
        _partial = string.Empty;
        PartialText.Text = string.Empty;
        RenderTranscript();
        Report("已清空");
    }

    private void ShutDown()
    {
        _running = false;
        _loopback.Dispose();
        _engine.Dispose();
    }

    private void OnClose(object sender, RoutedEventArgs e) => Close();

    private void OnDragArea(object sender, MouseButtonEventArgs e)
    {
        if (e.ButtonState == MouseButtonState.Pressed)
            DragMove();
    }
}
