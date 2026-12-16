using System;
using System.Collections.Generic;
using System.Drawing;
using SnapLite.Interop;

namespace SnapLite.Services;

public sealed record MonitorInfo(Rectangle BoundsPx, Rectangle WorkAreaPx, uint Dpi, bool Primary)
{
    public double Scale => Dpi / 96.0;
}

public static class ScreenService
{
    public static Rectangle VirtualBoundsPx => System.Windows.Forms.SystemInformation.VirtualScreen;

    public static IReadOnlyList<MonitorInfo> GetMonitors()
    {
        var list = new List<MonitorInfo>();
        foreach (var screen in System.Windows.Forms.Screen.AllScreens)
        {
            uint dpi = QueryDpi(screen.Bounds.Left + screen.Bounds.Width / 2.0,
                                screen.Bounds.Top + screen.Bounds.Height / 2.0);
            list.Add(new MonitorInfo(screen.Bounds, screen.WorkingArea, dpi, screen.Primary));
        }

        return list;
    }

    /// <summary>Effective DPI of the monitor containing the given physical pixel point.</summary>
    public static uint QueryDpi(double x, double y)
    {
        try
        {
            var point = new NativeMethods.POINT { X = (int)Math.Round(x), Y = (int)Math.Round(y) };
            IntPtr monitor = NativeMethods.MonitorFromPoint(point, NativeMethods.MONITOR_DEFAULTTONEAREST);
            if (monitor != IntPtr.Zero &&
                NativeMethods.GetDpiForMonitor(monitor, NativeMethods.MDT_EFFECTIVE_DPI, out uint dpiX, out _) == 0 &&
                dpiX > 0)
            {
                return dpiX;
            }
        }
        catch
        {
            // shcore unavailable: fall through
        }

        return 96;
    }

    public static double GetScaleForPoint(double x, double y) => QueryDpi(x, y) / 96.0;

    public static double SystemScale => Math.Max(1.0, NativeMethods.GetDpiForSystem() / 96.0);

    public static MonitorInfo MonitorFor(Rectangle rectPx)
    {
        var monitors = GetMonitors();
        double cx = rectPx.Left + rectPx.Width / 2.0;
        double cy = rectPx.Top + rectPx.Height / 2.0;
        foreach (var monitor in monitors)
        {
            if (cx >= monitor.BoundsPx.Left && cx < monitor.BoundsPx.Right &&
                cy >= monitor.BoundsPx.Top && cy < monitor.BoundsPx.Bottom)
            {
                return monitor;
            }
        }

        return monitors.Count > 0 ? monitors[0] : new MonitorInfo(rectPx, rectPx, 96, true);
    }
}
