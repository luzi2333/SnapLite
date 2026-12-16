using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace SnapLite.Services;

/// <summary>单个工具的偏好：是否启用、自定义快捷键。</summary>
public sealed class ToolSetting
{
    public bool Enabled { get; set; } = true;

    /// <summary>形如 "Ctrl+Alt+A"；空串表示这个工具没有快捷键。</summary>
    public string Hotkey { get; set; } = "";
}

public sealed class AppSettings
{
    /// <summary>截图 / 贴图“另存为”的默认目录。</summary>
    public string SaveDirectory { get; set; } = DefaultSaveDirectory();

    /// <summary>截图后自动落盘。</summary>
    public bool AutoSave { get; set; }

    /// <summary>截图后写入剪贴板。</summary>
    public bool CopyAfterCapture { get; set; } = true;

    /// <summary>截图后自动贴图。</summary>
    public bool PinAfterCapture { get; set; } = true;

    /// <summary>按工具 id 存的开关键 / 快捷键。</summary>
    /// <summary>音频转文字是否用高精度（paraformer）二次校对。</summary>
    public bool AsrHighAccuracy { get; set; }

    public Dictionary<string, ToolSetting> Tools { get; set; } = new();

    /// <summary>取某个工具的设置；第一次用到时用默认快捷键建一条并写回字典。</summary>
    public ToolSetting ToolFor(string id, string defaultHotkey)
    {
        if (Tools.TryGetValue(id, out ToolSetting? setting) && setting != null)
            return setting;

        var created = new ToolSetting { Enabled = true, Hotkey = defaultHotkey };
        Tools[id] = created;
        return created;
    }

    public static string SettingsDirectory =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "SnapLite");

    public static string SettingsPath => Path.Combine(SettingsDirectory, "settings.json");

    public static string DefaultSaveDirectory() =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyPictures), "SnapLite");

    public static AppSettings Load()
    {
        try
        {
            if (File.Exists(SettingsPath))
            {
                var loaded = JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(SettingsPath));
                if (loaded != null)
                {
                    if (string.IsNullOrWhiteSpace(loaded.SaveDirectory))
                        loaded.SaveDirectory = DefaultSaveDirectory();
                    loaded.Tools ??= new Dictionary<string, ToolSetting>();
                    return loaded;
                }
            }
        }
        catch
        {
            // 配置损坏时回落到默认值，不阻塞启动
        }

        var settings = new AppSettings();
        settings.Save();
        return settings;
    }

    public void Save()
    {
        try
        {
            Directory.CreateDirectory(SettingsDirectory);
            File.WriteAllText(SettingsPath,
                JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true }));
        }
        catch
        {
            // 配置写入失败不影响截图主流程
        }
    }
}
