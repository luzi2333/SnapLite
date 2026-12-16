using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Windows.Forms;
using SnapLite.Tools;
using SnapLite.Views;

namespace SnapLite.Services;

/// <summary>Tray icon, its dark menu, and balloon feedback.</summary>
public sealed class TrayService : IDisposable
{
    private readonly CaptureController _controller;
    private readonly AppSettings _settings;
    private readonly NotifyIcon _icon;
    private readonly Icon _appIcon;
    private readonly Dictionary<string, ToolStripMenuItem> _toolItems = new();
    private ToolHost? _host;
    private ToolStripMenuItem? _toolboxItem;

    public TrayService(CaptureController controller, AppSettings settings)
    {
        _controller = controller;
        _settings = settings;
        _appIcon = LoadIcon();

        _icon = new NotifyIcon
        {
            Icon = _appIcon,
            Text = "SnapLite 截图",
            Visible = true,
            ContextMenuStrip = BuildMenu()
        };

        _icon.DoubleClick += (_, _) => _controller.CaptureRegion();
    }

    public void Notify(string message)
    {
        try
        {
            _icon.ShowBalloonTip(2200, "SnapLite", message, ToolTipIcon.None);
        }
        catch
        {
            // 通知被系统关闭时忽略
        }
    }

    private ContextMenuStrip BuildMenu()
    {
        var menu = new ContextMenuStrip
        {
            ShowImageMargin = false,
            ShowCheckMargin = false,
            Font = new Font("Microsoft YaHei UI", 9f),
            Renderer = new DarkMenuRenderer()
        };

        AddToolItem(menu, "capture.region", "区域截图", "Ctrl+Alt+A", _controller.CaptureRegion);
        AddToolItem(menu, "capture.fullscreen", "全屏截图", "Ctrl+Alt+S", _controller.CaptureFullScreen);
        AddToolItem(menu, "pin.clipboard", "剪贴板贴图", "Ctrl+Alt+V", _controller.PinClipboard);
        AddToolItem(menu, "text.extract", "文本提取", "Ctrl+Alt+T", _controller.ExtractText);
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(MenuItem("打开保存目录", "", OpenSaveFolder));
        menu.Items.Add(MenuItem("快捷键与说明", "", ShowHelp));
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(MenuItem("退出 SnapLite", "", Exit));

        return menu;
    }

    private void AddToolItem(ContextMenuStrip menu, string id, string text, string shortcut, Action action)
    {
        ToolStripMenuItem item = MenuItem(text, shortcut, action);
        _toolItems[id] = item;
        menu.Items.Add(item);
    }

    /// <summary>托盘菜单接上工具箱：加“打开工具箱”，并让快捷键标注跟着设置走。</summary>
    public void AttachTools(ToolHost host)
    {
        _host = host;

        ContextMenuStrip menu = _icon.ContextMenuStrip ?? BuildMenu();
        _toolboxItem = MenuItem("打开工具箱", "", OpenToolbox);
        menu.Items.Insert(0, _toolboxItem);
        menu.Items.Insert(1, new ToolStripSeparator());

        host.Changed += RefreshShortcuts;
        RefreshShortcuts();
    }

    private void RefreshShortcuts()
    {
        if (_host == null)
            return;

        foreach (ToolDefinition tool in _host.Tools)
        {
            if (_toolItems.TryGetValue(tool.Id, out ToolStripMenuItem? item))
            {
                item.ShortcutKeyDisplayString = _host.HotkeyText(tool);
                item.Enabled = true;
            }
        }
    }

    private void OpenToolbox()
    {
        if (_host == null)
            return;

        var window = new ToolboxWindow(_host);
        window.Show();
        window.Activate();
    }

    private static ToolStripMenuItem MenuItem(string text, string shortcut, Action action)
    {
        var item = new ToolStripMenuItem(text)
        {
            ShortcutKeyDisplayString = string.IsNullOrEmpty(shortcut) ? null : shortcut
        };
        item.Click += (_, _) => action();
        return item;
    }

    private void OpenSaveFolder()
    {
        try
        {
            Directory.CreateDirectory(_settings.SaveDirectory);
            Process.Start(new ProcessStartInfo
            {
                FileName = _settings.SaveDirectory,
                UseShellExecute = true
            });
        }
        catch (Exception ex)
        {
            Notify("打开目录失败：" + ex.Message);
        }
    }

    private void ShowHelp()
    {
        string[] lines =
        {
            "区域截图\t\tCtrl + Alt + A",
            "全屏截图\t\tCtrl + Alt + S",
            "贴剪贴板图片\tCtrl + Alt + V",
            "文本提取\t\tCtrl + Alt + T",
            "",
            "快捷键都能在「打开工具箱 → 设置」里改，也能整个关掉。",
            "",
            "选区：拖动选择 · Enter / 空格 确认 · Esc 取消 · Ctrl+A 全选 · 双击选区内确认",
            "贴图：拖动移动 · 滚轮缩放 · 双击关闭 · 右键菜单（复制 / 另存 / 翻译 / 锁定 / 置顶）"
        };

        System.Windows.MessageBox.Show(
            string.Join(Environment.NewLine, lines),
            "SnapLite 快捷键",
            System.Windows.MessageBoxButton.OK,
            System.Windows.MessageBoxImage.None);
    }

    private void Exit()
    {
        System.Windows.Application.Current.Shutdown();
    }

    private static Icon LoadIcon()
    {
        try
        {
            Stream? stream = System.Windows.Application
                .GetResourceStream(new Uri("pack://application:,,,/Assets/app.ico"))?.Stream;
            if (stream != null)
                return new Icon(stream);
        }
        catch
        {
            // 回落到 exe 图标
        }

        try
        {
            string? processPath = Environment.ProcessPath;
            if (!string.IsNullOrEmpty(processPath))
            {
                Icon? extracted = Icon.ExtractAssociatedIcon(processPath);
                if (extracted != null)
                    return extracted;
            }
        }
        catch
        {
            // 忽略
        }

        return SystemIcons.Application;
    }

    public void Dispose()
    {
        _icon.Visible = false;
        _icon.Dispose();
    }

    private sealed class DarkMenuRenderer : ToolStripProfessionalRenderer
    {
        private static readonly Color BackgroundColor = Color.FromArgb(24, 29, 38);
        private static readonly Color TextColor = Color.FromArgb(230, 234, 242);
        private static readonly Color HoverColor = Color.FromArgb(42, 52, 66);
        private static readonly Color LineColor = Color.FromArgb(58, 70, 88);

        protected override void OnRenderToolStripBackground(ToolStripRenderEventArgs e)
        {
            e.Graphics.Clear(BackgroundColor);
        }

        protected override void OnRenderToolStripBorder(ToolStripRenderEventArgs e)
        {
            using var pen = new Pen(LineColor);
            e.Graphics.DrawRectangle(pen, 0, 0, e.ToolStrip.Width - 1, e.ToolStrip.Height - 1);
        }

        protected override void OnRenderMenuItemBackground(ToolStripItemRenderEventArgs e)
        {
            var rect = new Rectangle(3, 0, e.Item.Width - 6, e.Item.Height);
            using var brush = new SolidBrush(e.Item.Selected ? HoverColor : BackgroundColor);
            e.Graphics.FillRectangle(brush, rect);
        }

        protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
        {
            e.TextColor = e.Item.Enabled ? TextColor : Color.FromArgb(110, 120, 134);
            base.OnRenderItemText(e);
        }

        protected override void OnRenderSeparator(ToolStripSeparatorRenderEventArgs e)
        {
            using var pen = new Pen(LineColor);
            int y = e.Item.Height / 2;
            e.Graphics.DrawLine(pen, 10, y, e.Item.Width - 10, y);
        }
    }
}
