using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using SnapLite.Tools;

namespace SnapLite.Views;

/// <summary>工具入口面板：一个工具一块，最后一块是设置。</summary>
public partial class ToolboxWindow : Window
{
    private const string SettingsIcon =
        "M12,8.6 A3.4,3.4 0 1 0 12,15.4 A3.4,3.4 0 1 0 12,8.6 M12,3 V5.4 M12,18.6 V21 "
        + "M3,12 H5.4 M18.6,12 H21 M5.7,5.7 L7.4,7.4 M16.6,16.6 L18.3,18.3 "
        + "M18.3,5.7 L16.6,7.4 M7.4,16.6 L5.7,18.3";

    private readonly ToolHost _host;

    public ToolboxWindow(ToolHost host)
    {
        InitializeComponent();
        _host = host;
        _host.Changed += Refresh;
        Closed += (_, _) => _host.Changed -= Refresh;
        KeyDown += OnKeyDown;
        Refresh();
    }

    private void Refresh()
    {
        Cards.Children.Clear();
        foreach (ToolDefinition tool in _host.Tools)
            Cards.Children.Add(MakeCard(tool));

        Cards.Children.Add(MakeSettingsCard());

        int enabled = _host.Tools.Count(_host.IsEnabled);
        CountText.Text = $"{_host.Tools.Count} 个工具，{enabled} 个启用中";

        FitHeight(Cards.Children.Count);
    }

    /// <summary>一行三个，行数决定窗口高度；两行以内保持原来的 300，再多就往下长，长到 640 就滚动。</summary>
    private void FitHeight(int cardCount)
    {
        const double header = 48;   // 标题栏 + 边框
        const double rowHeight = 108; // 卡片 102 + 上下 margin
        const double padding = 21;  // UniformGrid 的 9 + 12

        int rows = Math.Max(1, (cardCount + 2) / 3);
        double wanted = header + rows * rowHeight + padding;
        Height = Math.Clamp(Math.Max(300, wanted), 300, 640);
    }

    private Button MakeCard(ToolDefinition tool)
    {
        bool enabled = _host.IsEnabled(tool);
        var content = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center };

        content.Children.Add(MakeIcon(tool.Icon, enabled));
        content.Children.Add(new TextBlock
        {
            Text = tool.Name,
            Foreground = Brush(enabled ? "TextBrush" : "MutedBrush"),
            FontSize = 12.5,
            FontFamily = new FontFamily("Microsoft YaHei UI"),
            HorizontalAlignment = HorizontalAlignment.Center,
            Margin = new Thickness(0, 7, 0, 2)
        });

        string hotkey = _host.HotkeyText(tool);
        content.Children.Add(new TextBlock
        {
            Text = enabled ? (hotkey.Length > 0 ? hotkey : "无快捷键") : "已禁用",
            Foreground = Brush(enabled ? "MutedBrush" : "MutedBrush"),
            FontSize = 10,
            FontFamily = new FontFamily("Microsoft YaHei UI"),
            HorizontalAlignment = HorizontalAlignment.Center,
            Opacity = enabled ? 1 : 0.75
        });

        var card = new Button
        {
            Style = (Style)FindResource("Card"),
            Content = content,
            ToolTip = tool.Tip,
            Opacity = enabled ? 1 : 0.42
        };
        card.Click += (_, _) => _host.Run(tool.Id);
        return card;
    }

    private Button MakeSettingsCard()
    {
        var content = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center };
        content.Children.Add(MakeIcon(SettingsIcon, true));
        content.Children.Add(new TextBlock
        {
            Text = "设置",
            Foreground = Brush("TextBrush"),
            FontSize = 12.5,
            FontFamily = new FontFamily("Microsoft YaHei UI"),
            HorizontalAlignment = HorizontalAlignment.Center,
            Margin = new Thickness(0, 7, 0, 2)
        });
        content.Children.Add(new TextBlock
        {
            Text = "快捷键 · 启用开关",
            Foreground = Brush("MutedBrush"),
            FontSize = 10,
            FontFamily = new FontFamily("Microsoft YaHei UI"),
            HorizontalAlignment = HorizontalAlignment.Center
        });

        var card = new Button
        {
            Style = (Style)FindResource("Card"),
            Content = content,
            ToolTip = "按工具改快捷键，或整个关掉"
        };
        card.Click += (_, _) => OpenSettings();
        return card;
    }

    private FrameworkElement MakeIcon(string data, bool enabled)
    {
        return new Path
        {
            Data = Geometry.Parse(data),
            Stroke = enabled ? Brush("AccentBrush") : Brush("MutedBrush"),
            StrokeThickness = 1.5,
            StrokeStartLineCap = PenLineCap.Round,
            StrokeEndLineCap = PenLineCap.Round,
            StrokeLineJoin = PenLineJoin.Round,
            Fill = Brushes.Transparent,
            Stretch = Stretch.Uniform,
            Width = 26,
            Height = 26,
            HorizontalAlignment = HorizontalAlignment.Center
        };
    }

    private Brush Brush(string key) => (Brush)FindResource(key);

    private void OpenSettings()
    {
        var window = new SettingsWindow(_host) { Owner = this };
        window.ShowDialog();
        Refresh();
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

    private void OnClose(object sender, RoutedEventArgs e) => Close();
}
