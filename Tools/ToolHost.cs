using System;
using System.Collections.Generic;
using System.Linq;
using SnapLite.Interop;
using SnapLite.Services;

namespace SnapLite.Tools;

/// <summary>工具的运行时：持有清单、把设置里的快捷键注册成全局热键、按 id 触发。</summary>
public sealed class ToolHost
{
    private readonly AppSettings _settings;
    private readonly HotkeyService _hotkeys;
    private readonly Action<string> _notify;

    public ToolHost(AppSettings settings, CaptureController controller, HotkeyService hotkeys, Action<string> notify)
    {
        _settings = settings;
        _hotkeys = hotkeys;
        _notify = notify;
        Tools = ToolCatalog.Create(controller);
    }

    public IReadOnlyList<ToolDefinition> Tools { get; }

    public AppSettings Settings => _settings;

    /// <summary>工具启停或改键后触发，界面用来刷新。</summary>
    public event Action? Changed;

    public ToolSetting SettingFor(ToolDefinition tool) => _settings.ToolFor(tool.Id, tool.DefaultHotkey);

    public bool IsEnabled(ToolDefinition tool) => SettingFor(tool).Enabled;

    /// <summary>显示用的快捷键文本；被禁用或没设键时返回空串。</summary>
    public string HotkeyText(ToolDefinition tool)
    {
        ToolSetting setting = SettingFor(tool);
        return setting.Enabled ? setting.Hotkey : "";
    }

    /// <summary>按当前设置（重新）注册所有启用中的快捷键。</summary>
    public void ApplyHotkeys()
    {
        _hotkeys.Clear();
        var blocked = new List<string>();

        foreach (ToolDefinition tool in Tools)
        {
            ToolSetting setting = SettingFor(tool);
            if (!setting.Enabled || tool.Run == null)
                continue;

            if (!HotkeySpec.TryParse(setting.Hotkey, out HotkeySpec spec))
                continue;

            if (!_hotkeys.Register(spec.Modifiers, spec.VirtualKey, tool.Run))
                blocked.Add($"{tool.Name} {spec}");
        }

        if (blocked.Count > 0)
            _notify("快捷键被占用：" + string.Join("、", blocked));

        Changed?.Invoke();
    }

    public void Run(string toolId)
    {
        ToolDefinition? tool = Tools.FirstOrDefault(t => t.Id == toolId);
        if (tool == null)
            return;

        if (!IsEnabled(tool))
        {
            _notify($"{tool.Name} 已禁用，在设置里打开它");
            return;
        }

        RunDirect(tool);
    }

    /// <summary>绕过启用开关（托盘双击这类不归快捷键管的入口用）。</summary>
    public void RunDirect(ToolDefinition tool)
    {
        try
        {
            tool.Run?.Invoke();
        }
        catch (Exception ex)
        {
            _notify(tool.Name + " 出错：" + ex.Message);
        }
    }

    public void SetEnabled(ToolDefinition tool, bool enabled)
    {
        ToolSetting setting = SettingFor(tool);
        if (setting.Enabled == enabled)
            return;

        setting.Enabled = enabled;
        _settings.Save();
        ApplyHotkeys();
    }

    public void SetHotkey(ToolDefinition tool, HotkeySpec spec)
    {
        SettingFor(tool).Hotkey = spec.ToString();
        _settings.Save();
        ApplyHotkeys();
    }

    /// <summary>录制新组合键期间先摘掉所有全局热键，免得按下旧键把工具弹出来。</summary>
    public void SuspendHotkeys() => _hotkeys.Clear();
}
