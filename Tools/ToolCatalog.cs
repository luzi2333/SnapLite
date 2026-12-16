using System.Collections.Generic;
using SnapLite.Services;

namespace SnapLite.Tools;

/// <summary>内置工具清单；后续加工具只改这里。</summary>
public static class ToolCatalog
{
    public const string SettingsId = "app.settings";

    public static IReadOnlyList<ToolDefinition> Create(CaptureController controller)
    {
        return new List<ToolDefinition>
        {
            new()
            {
                Id = "capture.region",
                Name = "区域截图",
                Tip = "框选一块区域，Enter 或空格确认",
                Icon = "M3,8 V3 H8 M16,3 H21 V8 M21,16 V21 H16 M3,16 V21 H8",
                DefaultHotkey = "Ctrl+Alt+A",
                Run = controller.CaptureRegion
            },
            new()
            {
                Id = "capture.fullscreen",
                Name = "全屏截图",
                Tip = "立刻抓整块屏幕并复制到剪贴板",
                Icon = "M3,5 H21 V17 H3 Z M9,21 H15",
                DefaultHotkey = "Ctrl+Alt+S",
                Run = controller.CaptureFullScreen
            },
            new()
            {
                Id = "pin.clipboard",
                Name = "剪贴板贴图",
                Tip = "把剪贴板里的图片贴到屏幕上",
                Icon = "M7.5,5 H16.5 V20.5 H7.5 Z M10,2.6 H14 V6.2 H10 Z M10,10 H14 M10,13.5 H14 M10,17 H12.6",
                DefaultHotkey = "Ctrl+Alt+V",
                Run = controller.PinClipboard
            },
            new()
            {
                Id = "text.extract",
                Name = "文本提取",
                Tip = "框选后把画面里的文字识别出来",
                Icon = "M6,3.2 H14.4 L18.6,7.4 V20.8 H6 Z M14.2,3.4 V7.6 H18.4 M9,12 H15.6 M9,15.4 H15.6 M9,18.8 H12.8",
                DefaultHotkey = "Ctrl+Alt+T",
                Run = controller.ExtractText
            },
            new()
            {
                Id = "tool.picker",
                Name = "取色器",
                Tip = "全屏移动取色，左键复制 HEX",
                Icon = "M12,3.2 A8.8,8.8 0 1 0 12,20.8 A8.8,8.8 0 1 0 12,3.2 M12,7.4 A4.6,4.6 0 1 0 12,16.6 A4.6,4.6 0 1 0 12,7.4",
                DefaultHotkey = "Ctrl+Alt+C",
                Run = controller.PickColor
            },
            new()
            {
                Id = "capture.scroll",
                Name = "滚动长截图",
                Tip = "框选后自动往下滚，拼成一张长图",
                Icon = "M6,3.4 H18 V20.6 H6 Z M6,8.6 H18 M9.4,15.2 L12,17.8 L14.6,15.2 M12,9.8 V17.4",
                DefaultHotkey = "Ctrl+Alt+L",
                Run = controller.CaptureScroll
            },
            new()
            {
                Id = "capture.gif",
                Name = "录制 GIF",
                Tip = "框选后录成动图，停止即保存",
                Icon = "M3.2,6 H20.8 V18 H3.2 Z M7.2,9.4 H9.6 V14.6 H7.2 Z M12.4,9.4 H16.8 M12.4,12 H15.2 M12.4,14.6 H16.8",
                DefaultHotkey = "Ctrl+Alt+G",
                Run = controller.RecordGif
            },
            new()
            {
                Id = "audio.asr",
                Name = "音频转文字",
                Tip = "录系统正在播放的声音并实时转文字，不碰麦克风",
                Icon = "M3.4,12 H5.6 M7.6,8.2 V15.8 M10.4,5.4 V18.6 M13.2,7.8 V16.2 M16,10 V14 M18.6,11.4 H20.6",
                DefaultHotkey = "Ctrl+Alt+Shift+V",
                Run = Views.AudioTextWindow.ShowOnce
            },
            new()
            {
                Id = "app.wezterm",
                Name = "WezTerm",
                Tip = "打开一个 WezTerm 终端窗口",
                Icon = "M3,5 H21 V19 H3 Z M3,9 H21 M6.6,12.4 L9,14.4 L6.6,16.4 M11,16.4 H15.4",
                DefaultHotkey = "Ctrl+Alt+Shift+W",
                Run = AppLauncher.OpenWezTerm
            }
        };
    }
}
