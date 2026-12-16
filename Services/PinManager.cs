using System;
using System.Collections.Generic;
using System.Windows.Media.Imaging;
using SnapLite.Views;
using DrawingRectangle = System.Drawing.Rectangle;

namespace SnapLite.Services;

/// <summary>Keeps every pinned image alive and lets the app close them all.</summary>
public sealed class PinManager
{
    private readonly List<PinWindow> _windows = new();
    private readonly AppSettings _settings;

    public PinManager(AppSettings settings)
    {
        _settings = settings;
    }

    public int Count => _windows.Count;

    public void Pin(BitmapSource image, DrawingRectangle screenRectPx)
    {
        var window = new PinWindow(image, screenRectPx, _settings);
        _windows.Add(window);
        window.Closed += (_, _) => _windows.Remove(window);
        window.Show();
    }

    public void CloseAll()
    {
        foreach (PinWindow window in _windows.ToArray())
            window.Close();
    }
}
