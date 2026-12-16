using System;
using System.Collections.Generic;
using System.Threading;
using System.Windows;
using SnapLite.Services;
using SnapLite.Tools;

namespace SnapLite;

public partial class App : Application
{
    private Mutex? _mutex;
    private TrayService? _tray;
    private HotkeyService? _hotkeys;
    private CaptureController? _controller;
    private AppSettings? _settings;
    private ToolHost? _tools;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        if (e.Args.Length > 0 && string.Equals(e.Args[0], "--selftest", StringComparison.OrdinalIgnoreCase))
        {
            int code = SelfTest.Run(e.Args);
            Shutdown(code);
            return;
        }

        if (e.Args.Length > 0 && string.Equals(e.Args[0], "--ocr", StringComparison.OrdinalIgnoreCase))
        {
            Shutdown(FeatureTest.RunOcr(e.Args));
            return;
        }

        if (e.Args.Length > 0 && string.Equals(e.Args[0], "--translate", StringComparison.OrdinalIgnoreCase))
        {
            Shutdown(FeatureTest.RunTranslate(e.Args));
            return;
        }

        if (e.Args.Length > 0 && string.Equals(e.Args[0], "--asr", StringComparison.OrdinalIgnoreCase))
        {
            Shutdown(FeatureTest.RunAsr(e.Args));
            return;
        }

        if (e.Args.Length > 0 && string.Equals(e.Args[0], "--asr-refine", StringComparison.OrdinalIgnoreCase))
        {
            Shutdown(FeatureTest.RunAsrRefine(e.Args));
            return;
        }

        if (e.Args.Length > 0 && string.Equals(e.Args[0], "--asr-ui", StringComparison.OrdinalIgnoreCase))
        {
            new Views.AudioTextWindow().Show();
            return;
        }

        if (e.Args.Length > 0 && string.Equals(e.Args[0], "--asr-auto", StringComparison.OrdinalIgnoreCase))
        {
            var window = new Views.AudioTextWindow();
            window.Loaded += (_, _) => window.BeginListening();
            window.Show();
            return;
        }

        if (e.Args.Length > 0 && string.Equals(e.Args[0], "--gif", StringComparison.OrdinalIgnoreCase))
        {
            Shutdown(FeatureTest.RunGif(e.Args));
            return;
        }

        _mutex = new Mutex(true, @"Local\SnapLite.SingleInstance", out bool createdNew);
        if (!createdNew)
        {
            Shutdown(0);
            return;
        }

        _settings = AppSettings.Load();
        _controller = new CaptureController(_settings);
        _tray = new TrayService(_controller, _settings);
        _controller.Info += msg => _tray.Notify(msg);

        _hotkeys = new HotkeyService();
        _tools = new ToolHost(_settings, _controller, _hotkeys, msg => _tray?.Notify(msg));
        _tray.AttachTools(_tools);
        _tools.ApplyHotkeys();

        DispatcherUnhandledException += (_, args) =>
        {
            _tray?.Notify("出错了：" + args.Exception.Message);
            args.Handled = true;
        };

        _tray.Notify("已启动 · 托盘右键「打开工具箱」看全部工具与设置");
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _hotkeys?.Dispose();
        _tray?.Dispose();
        _mutex?.Dispose();
        base.OnExit(e);
    }
}
