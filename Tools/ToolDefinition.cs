using System;
using System.Collections.Generic;
using System.Text;
using SnapLite.Interop;

namespace SnapLite.Tools;

/// <summary>一个工具的描述：id、名字、图标、默认快捷键、触发入口。</summary>
public sealed class ToolDefinition
{
    public required string Id { get; init; }

    public required string Name { get; init; }

    /// <summary>悬浮提示里的一句话说明。</summary>
    public required string Tip { get; init; }

    /// <summary>24×24 视图里的 Path Data。</summary>
    public required string Icon { get; init; }

    /// <summary>默认快捷键（不可改的工具留空）。</summary>
    public string DefaultHotkey { get; init; } = "";

    public bool HasHotkey => DefaultHotkey.Length > 0;

    /// <summary>由 ToolHost 绑定的执行入口。</summary>
    public Action? Run { get; set; }
}

/// <summary>全局快捷键的组合键，用 Win32 的 MOD_* 加虚拟键码表示。</summary>
public readonly record struct HotkeySpec(int Modifiers, int VirtualKey)
{
    public static readonly HotkeySpec Empty = new(0, 0);

    public bool IsEmpty => VirtualKey == 0;

    public bool HasModifier =>
        (Modifiers & (NativeMethods.MOD_CONTROL | NativeMethods.MOD_ALT | NativeMethods.MOD_SHIFT | NativeMethods.MOD_WIN)) != 0;

    public override string ToString()
    {
        if (IsEmpty)
            return "";

        var text = new StringBuilder();
        if ((Modifiers & NativeMethods.MOD_CONTROL) != 0)
            text.Append("Ctrl+");
        if ((Modifiers & NativeMethods.MOD_ALT) != 0)
            text.Append("Alt+");
        if ((Modifiers & NativeMethods.MOD_SHIFT) != 0)
            text.Append("Shift+");
        if ((Modifiers & NativeMethods.MOD_WIN) != 0)
            text.Append("Win+");

        text.Append(NameOf(VirtualKey));
        return text.ToString();
    }

    public static string NameOf(int virtualKey)
    {
        if (virtualKey >= 0x41 && virtualKey <= 0x5A)
            return ((char)virtualKey).ToString();
        if (virtualKey >= 0x30 && virtualKey <= 0x39)
            return ((char)virtualKey).ToString();
        if (virtualKey >= 0x70 && virtualKey <= 0x87)
            return "F" + (virtualKey - 0x6F);

        return virtualKey switch
        {
            0x08 => "Backspace",
            0x09 => "Tab",
            0x0D => "Enter",
            0x1B => "Esc",
            0x20 => "Space",
            0x21 => "PageUp",
            0x22 => "PageDown",
            0x23 => "End",
            0x24 => "Home",
            0x25 => "Left",
            0x26 => "Up",
            0x27 => "Right",
            0x28 => "Down",
            0x2C => "PrtSc",
            0x2D => "Insert",
            0x2E => "Delete",
            0xC0 => "`",
            0xBA => ";",
            0xBB => "=",
            0xBC => ",",
            0xBD => "-",
            0xBE => ".",
            0xBF => "/",
            0xDB => "[",
            0xDC => "\\",
            0xDD => "]",
            0xDE => "'",
            _ => "0x" + virtualKey.ToString("X2")
        };
    }

    private static readonly Dictionary<string, int> NamedKeys = BuildNamedKeys();

    private static Dictionary<string, int> BuildNamedKeys()
    {
        var map = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        for (int c = 'A'; c <= 'Z'; c++)
            map[((char)c).ToString()] = c;
        for (int c = '0'; c <= '9'; c++)
            map[((char)c).ToString()] = c;
        for (int f = 1; f <= 24; f++)
            map["F" + f] = 0x6F + f;

        map["Backspace"] = 0x08;
        map["Tab"] = 0x09;
        map["Enter"] = 0x0D;
        map["Esc"] = 0x1B;
        map["Escape"] = 0x1B;
        map["Space"] = 0x20;
        map["PageUp"] = 0x21;
        map["PageDown"] = 0x22;
        map["End"] = 0x23;
        map["Home"] = 0x24;
        map["Left"] = 0x25;
        map["Up"] = 0x26;
        map["Right"] = 0x27;
        map["Down"] = 0x28;
        map["PrtSc"] = 0x2C;
        map["PrintScreen"] = 0x2C;
        map["Insert"] = 0x2D;
        map["Delete"] = 0x2E;
        map["`"] = 0xC0;
        map[";"] = 0xBA;
        map["="] = 0xBB;
        map[","] = 0xBC;
        map["-"] = 0xBD;
        map["."] = 0xBE;
        map["/"] = 0xBF;
        map["["] = 0xDB;
        map["\\"] = 0xDC;
        map["]"] = 0xDD;
        map["'"] = 0xDE;
        return map;
    }

    public static bool TryParse(string? text, out HotkeySpec spec)
    {
        spec = Empty;
        if (string.IsNullOrWhiteSpace(text))
            return false;

        int modifiers = 0;
        int key = 0;

        foreach (string raw in text.Split('+', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            switch (raw.ToUpperInvariant())
            {
                case "CTRL":
                case "CONTROL":
                    modifiers |= NativeMethods.MOD_CONTROL;
                    continue;
                case "ALT":
                    modifiers |= NativeMethods.MOD_ALT;
                    continue;
                case "SHIFT":
                    modifiers |= NativeMethods.MOD_SHIFT;
                    continue;
                case "WIN":
                case "WINDOWS":
                    modifiers |= NativeMethods.MOD_WIN;
                    continue;
            }

            if (!NamedKeys.TryGetValue(raw, out key))
                return false;
        }

        if (key == 0)
            return false;

        // 纯字母/数字键会吞掉正常输入，必须带修饰键；F 键例外
        if (modifiers == 0 && !(key >= 0x70 && key <= 0x87))
            return false;

        spec = new HotkeySpec(modifiers, key);
        return true;
    }
}
