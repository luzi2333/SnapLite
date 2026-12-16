using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Windows.Interop;
using SnapLite.Interop;

namespace SnapLite.Services;

/// <summary>Registers global hotkeys on a hidden message-only window.</summary>
public sealed class HotkeyService : IDisposable
{
    private readonly HwndSource _source;
    private readonly Dictionary<int, Action> _actions = new();
    private int _nextId;

    public HotkeyService()
    {
        var parameters = new HwndSourceParameters("SnapLite.HotkeyWindow")
        {
            Width = 0,
            Height = 0,
            PositionX = 0,
            PositionY = 0,
            WindowStyle = 0,
            ExtendedWindowStyle = 0
        };

        _source = new HwndSource(parameters);
        _source.AddHook(WndProc);
    }

    public bool Register(int modifiers, int virtualKey, Action action)
    {
        int id = ++_nextId;
        if (!NativeMethods.RegisterHotKey(_source.Handle, id, modifiers | NativeMethods.MOD_NOREPEAT, virtualKey))
        {
            _nextId--;
            return false;
        }

        _actions[id] = action;
        return true;
    }

    /// <summary>反注册全部快捷键，保留消息窗口，便于改键后重新注册。</summary>
    public void Clear()
    {
        foreach (int id in _actions.Keys)
            NativeMethods.UnregisterHotKey(_source.Handle, id);

        _actions.Clear();
    }

    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == NativeMethods.WM_HOTKEY && _actions.TryGetValue(wParam.ToInt32(), out Action? action))
        {
            handled = true;
            try
            {
                action();
            }
            catch
            {
                // 快捷键回调异常不应终止消息循环
            }
        }

        return IntPtr.Zero;
    }

    public void Dispose()
    {
        Clear();
        _source.Dispose();
    }
}
