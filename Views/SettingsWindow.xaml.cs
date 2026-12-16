using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using SnapLite.Interop;
using SnapLite.Services;
using SnapLite.Tools;

namespace SnapLite.Views;

/// <summary>按工具分组的设置：启用开关 + 快捷键录制。</summary>
public partial class SettingsWindow : Window
{
    private readonly ToolHost _host;
    private readonly AppSettings _settings;
    private Button? _capturing;
    private ToolDefinition? _capturingTool;

    public SettingsWindow(ToolHost host)
    {
        InitializeComponent();
        _host = host;
        _settings = host.Settings;
        PreviewKeyDown += OnCaptureKey;
        Rebuild();
    }

    private void Rebuild()
    {
        double offset = Scroller.VerticalOffset;
        Groups.Children.Clear();

        foreach (ToolDefinition tool in _host.Tools)
            Groups.Children.Add(BuildToolGroup(tool));

        Groups.Children.Add(BuildGeneralGroup());
        Scroller.ScrollToVerticalOffset(offset);
    }

    private Border BuildToolGroup(ToolDefinition tool)
    {
        ToolSetting setting = _host.SettingFor(tool);

        var body = new StackPanel();

        // ── 第一行：图标 + 名字 + 开关
        var header = new DockPanel { LastChildFill = true };

        var title = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        title.Children.Add(ToolIcon(tool.Icon, true));
        var name = new TextBlock
        {
            Text = tool.Name,
            Foreground = Brush("TextBrush"),
            FontSize = 13,
            FontFamily = new FontFamily("Microsoft YaHei UI"),
            Margin = new Thickness(9, 0, 0, 0),
            VerticalAlignment = VerticalAlignment.Center
        };
        title.Children.Add(name);

        if (setting.Enabled)
        {
            string hotkey = _host.HotkeyText(tool);
            title.Children.Add(new TextBlock
            {
                Text = hotkey.Length > 0 ? hotkey : "无快捷键",
                Foreground = Brush("MutedBrush"),
                FontSize = 11,
                FontFamily = new FontFamily("Microsoft YaHei UI"),
                Margin = new Thickness(10, 1, 0, 0),
                VerticalAlignment = VerticalAlignment.Center
            });
        }

        var toggle = new ToggleButton
        {
            Style = (Style)FindResource("ToggleSwitch"),
            IsChecked = setting.Enabled,
            Tag = tool,
            ToolTip = setting.Enabled ? "关掉后这个工具不再响应快捷键" : "打开这个工具",
            HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Center
        };
        toggle.Click += OnToggle;
        DockPanel.SetDock(toggle, Dock.Right);
        header.Children.Add(toggle);
        header.Children.Add(title);
        body.Children.Add(header);

        body.Children.Add(new TextBlock
        {
            Text = tool.Tip,
            Foreground = Brush("MutedBrush"),
            FontSize = 11,
            FontFamily = new FontFamily("Microsoft YaHei UI"),
            Margin = new Thickness(0, 5, 0, 10)
        });

        // ── 第二行：快捷键录制
        if (tool.HasHotkey)
        {
            var row = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Opacity = setting.Enabled ? 1 : 0.4
            };

            row.Children.Add(new TextBlock
            {
                Text = "快捷键",
                Foreground = Brush("MutedBrush"),
                FontSize = 12,
                FontFamily = new FontFamily("Microsoft YaHei UI"),
                Width = 48,
                VerticalAlignment = VerticalAlignment.Center
            });

            var box = new Button
            {
                Style = (Style)FindResource("HotkeyBox"),
                Content = setting.Hotkey.Length > 0 ? setting.Hotkey : "未设置",
                Tag = tool,
                IsEnabled = setting.Enabled
            };
            box.Click += OnBeginCapture;
            row.Children.Add(box);

            row.Children.Add(new TextBlock
            {
                Text = "点一下再按组合键 · Backspace 清除",
                Foreground = Brush("MutedBrush"),
                FontSize = 11,
                FontFamily = new FontFamily("Microsoft YaHei UI"),
                Margin = new Thickness(10, 0, 0, 0),
                VerticalAlignment = VerticalAlignment.Center
            });

            body.Children.Add(row);
        }

        return Group(body);
    }

    private Border BuildGeneralGroup()
    {
        var body = new StackPanel();

        body.Children.Add(new TextBlock
        {
            Text = "通用",
            Foreground = Brush("TextBrush"),
            FontSize = 13,
            FontFamily = new FontFamily("Microsoft YaHei UI")
        });
        body.Children.Add(new TextBlock
        {
            Text = "截图之后做什么",
            Foreground = Brush("MutedBrush"),
            FontSize = 11,
            FontFamily = new FontFamily("Microsoft YaHei UI"),
            Margin = new Thickness(0, 5, 0, 10)
        });

        body.Children.Add(SwitchRow("复制到剪贴板", "CopyAfterCapture", _settings.CopyAfterCapture));
        body.Children.Add(SwitchRow("自动保存到目录", "AutoSave", _settings.AutoSave));
        body.Children.Add(SwitchRow("截图后贴图", "PinAfterCapture", _settings.PinAfterCapture));

        var folderRow = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Margin = new Thickness(0, 8, 0, 0)
        };
        folderRow.Children.Add(new TextBlock
        {
            Text = _settings.SaveDirectory,
            Foreground = Brush("MutedBrush"),
            FontSize = 11,
            FontFamily = new FontFamily("Microsoft YaHei UI"),
            VerticalAlignment = VerticalAlignment.Center,
            TextTrimming = TextTrimming.CharacterEllipsis,
            MaxWidth = 340
        });
        var open = new Button
        {
            Content = "打开目录",
            Style = (Style)FindResource("FlatButton"),
            Margin = new Thickness(10, 0, 0, 0),
            Height = 26,
            Padding = new Thickness(10, 0, 10, 0)
        };
        open.Click += OnOpenFolder;
        folderRow.Children.Add(open);
        body.Children.Add(folderRow);

        return Group(body);
    }

    private UIElement SwitchRow(string label, string key, bool value)
    {
        var row = new DockPanel { LastChildFill = true, Margin = new Thickness(0, 0, 0, 8) };

        var toggle = new ToggleButton
        {
            Style = (Style)FindResource("ToggleSwitch"),
            IsChecked = value,
            Tag = key,
            HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Center
        };
        toggle.Click += OnGeneralToggle;
        DockPanel.SetDock(toggle, Dock.Right);

        row.Children.Add(toggle);
        row.Children.Add(new TextBlock
        {
            Text = label,
            Foreground = Brush("TextBrush"),
            FontSize = 12,
            FontFamily = new FontFamily("Microsoft YaHei UI"),
            VerticalAlignment = VerticalAlignment.Center
        });
        return row;
    }

    private Border Group(UIElement content)
    {
        return new Border
        {
            Background = new SolidColorBrush(Color.FromRgb(0x12, 0x19, 0x26)),
            BorderBrush = new SolidColorBrush(Color.FromRgb(0x24, 0x30, 0x40)),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(10),
            Padding = new Thickness(14, 12, 14, 12),
            Margin = new Thickness(0, 0, 0, 10),
            Child = content
        };
    }

    private FrameworkElement ToolIcon(string data, bool accent)
    {
        return new Path
        {
            Data = Geometry.Parse(data),
            Stroke = accent ? Brush("AccentBrush") : Brush("MutedBrush"),
            StrokeThickness = 1.5,
            StrokeStartLineCap = PenLineCap.Round,
            StrokeEndLineCap = PenLineCap.Round,
            StrokeLineJoin = PenLineJoin.Round,
            Fill = Brushes.Transparent,
            Stretch = Stretch.Uniform,
            Width = 17,
            Height = 17,
            VerticalAlignment = VerticalAlignment.Center
        };
    }

    private Brush Brush(string key) => (Brush)FindResource(key);

    private void OnToggle(object sender, RoutedEventArgs e)
    {
        if (sender is not ToggleButton toggle || toggle.Tag is not ToolDefinition tool)
            return;

        bool enabled = toggle.IsChecked == true;
        _host.SetEnabled(tool, enabled);
        StatusText.Text = $"{tool.Name} 已{(enabled ? "启用" : "禁用")}";
        Rebuild();
    }

    private void OnGeneralToggle(object sender, RoutedEventArgs e)
    {
        if (sender is not ToggleButton toggle || toggle.Tag is not string key)
            return;

        bool value = toggle.IsChecked == true;
        switch (key)
        {
            case "CopyAfterCapture":
                _settings.CopyAfterCapture = value;
                StatusText.Text = value ? "截图后会复制到剪贴板" : "截图后不再复制";
                break;
            case "AutoSave":
                _settings.AutoSave = value;
                StatusText.Text = value ? "截图后会自动存 PNG" : "截图后不再自动保存";
                break;
            case "PinAfterCapture":
                _settings.PinAfterCapture = value;
                StatusText.Text = value ? "截图后会自动贴图" : "截图后不再贴图";
                break;
        }

        _settings.Save();
    }

    private void OnBeginCapture(object sender, RoutedEventArgs e)
    {
        if (sender is not Button box || box.Tag is not ToolDefinition tool)
            return;

        if (_capturing != null)
            EndCapture(apply: true);

        _capturing = box;
        _capturingTool = tool;
        box.Content = "按下组合键…";
        box.BorderBrush = Brush("AccentBrush");
        StatusText.Text = "按 Ctrl / Alt / Shift / Win 加一个键，Esc 取消";
        _host.SuspendHotkeys();
        box.Focus();
        Keyboard.Focus(box);
    }

    private void OnCaptureKey(object sender, KeyEventArgs e)
    {
        if (_capturing == null || _capturingTool == null)
            return;

        Key key = e.Key == Key.System ? e.SystemKey : e.Key;

        // 只按修饰键时等真正的键
        if (key is Key.LeftCtrl or Key.RightCtrl or Key.LeftAlt or Key.RightAlt
            or Key.LeftShift or Key.RightShift or Key.LWin or Key.RWin
            or Key.None or Key.ImeProcessed or Key.DeadCharProcessed)
        {
            e.Handled = true;
            return;
        }

        if (key == Key.Escape)
        {
            EndCapture(apply: true);
            StatusText.Text = "已取消";
            e.Handled = true;
            return;
        }

        if (key is Key.Back or Key.Delete)
        {
            _host.SetHotkey(_capturingTool, HotkeySpec.Empty);
            StatusText.Text = $"{_capturingTool.Name} 的快捷键已清除";
            EndCapture(apply: false);
            Rebuild();
            e.Handled = true;
            return;
        }

        int virtualKey = KeyInterop.VirtualKeyFromKey(key);
        if (virtualKey == 0)
        {
            e.Handled = true;
            return;
        }

        int modifiers = 0;
        ModifierKeys current = Keyboard.Modifiers;
        if ((current & ModifierKeys.Control) != 0)
            modifiers |= NativeMethods.MOD_CONTROL;
        if ((current & ModifierKeys.Alt) != 0)
            modifiers |= NativeMethods.MOD_ALT;
        if ((current & ModifierKeys.Shift) != 0)
            modifiers |= NativeMethods.MOD_SHIFT;
        if ((current & ModifierKeys.Windows) != 0)
            modifiers |= NativeMethods.MOD_WIN;

        bool isFunctionKey = virtualKey >= 0x70 && virtualKey <= 0x87;
        if (modifiers == 0 && !isFunctionKey)
        {
            StatusText.Text = "要带上 Ctrl / Alt / Shift / Win，单独一个键会抢走正常输入";
            e.Handled = true;
            return;
        }

        var spec = new HotkeySpec(modifiers, virtualKey);
        _host.SetHotkey(_capturingTool, spec);
        StatusText.Text = $"{_capturingTool.Name} → {spec}";
        EndCapture(apply: false);
        Rebuild();
        e.Handled = true;
    }

    private void EndCapture(bool apply)
    {
        if (_capturing != null)
        {
            _capturing.BorderBrush = new SolidColorBrush(Color.FromRgb(0x2A, 0x34, 0x42));
            _capturing = null;
        }

        _capturingTool = null;

        if (apply)
            _host.ApplyHotkeys();
    }

    private void OnOpenFolder(object sender, RoutedEventArgs e)
    {
        try
        {
            System.IO.Directory.CreateDirectory(_settings.SaveDirectory);
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
            {
                FileName = _settings.SaveDirectory,
                UseShellExecute = true
            });
        }
        catch (Exception ex)
        {
            StatusText.Text = "打不开目录：" + ex.Message;
        }
    }

    private void OnHeaderDrag(object sender, MouseButtonEventArgs e)
    {
        if (e.ButtonState == MouseButtonState.Pressed)
            DragMove();
    }

    private void OnClose(object sender, RoutedEventArgs e) => Close();

    protected override void OnClosed(EventArgs e)
    {
        // 录制中途关窗时，把热键恢复回去
        _host.ApplyHotkeys();
        base.OnClosed(e);
    }
}
