using System;
using System.Globalization;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace SnapLite.Views;

/// <summary>
/// Draws the frozen desktop image's chrome: dim veil, selection frame,
/// size badge, magnifier with colour probe, and the hint pill.
/// All public geometry is expressed in *image pixels*; the element maps to DIPs.
/// </summary>
public sealed class SelectionLayer : FrameworkElement
{
    private static readonly SolidColorBrush Veil = Frozen(Color.FromArgb(0x9C, 0x05, 0x08, 0x0D));
    private static readonly SolidColorBrush Hud = Frozen(Color.FromArgb(0xE8, 0x0C, 0x11, 0x18));
    private static readonly SolidColorBrush HudStroke = Frozen(Color.FromArgb(0x33, 0xFF, 0xFF, 0xFF));
    private static readonly SolidColorBrush Accent = Frozen(Color.FromRgb(0x38, 0xBD, 0xF8));
    private static readonly SolidColorBrush Muted = Frozen(Color.FromArgb(0xC4, 0xE6, 0xEA, 0xF2));
    private static readonly SolidColorBrush White = Frozen(Colors.White);
    private static readonly Pen SelectionPen = FrozenPen(Accent, 1.5);
    private static readonly Pen Hairline = FrozenPen(Frozen(Color.FromArgb(0x59, 0x00, 0x00, 0x00)), 1);

    private int _cropX = int.MinValue;
    private int _cropY = int.MinValue;
    private CroppedBitmap? _crop;

    public BitmapSource? Shot { get; set; }

    /// <summary>BGRA32 pixels of <see cref="Shot"/>, used for the colour probe.</summary>
    public byte[]? Pixels { get; set; }

    public Int32Rect? SelectionPx { get; set; }

    public Point? CursorPx { get; set; }

    public void Refresh() => InvalidateVisual();

    protected override void OnRender(DrawingContext dc)
    {
        base.OnRender(dc);

        double width = ActualWidth;
        double height = ActualHeight;
        if (width <= 0 || height <= 0 || Shot == null)
            return;

        double pxPerDipX = Shot.PixelWidth / width;
        double pxPerDipY = Shot.PixelHeight / height;

        bool hasSelection = SelectionPx is Int32Rect selection && selection.Width > 0 && selection.Height > 0;
        Rect selectionDip = default;

        if (!hasSelection)
        {
            dc.DrawRectangle(Veil, null, new Rect(0, 0, width, height));
        }
        else
        {
            var active = SelectionPx!.Value;
            selectionDip = new Rect(
                active.X / pxPerDipX,
                active.Y / pxPerDipY,
                active.Width / pxPerDipX,
                active.Height / pxPerDipY);

            dc.DrawRectangle(Veil, null, new Rect(0, 0, width, selectionDip.Top));
            dc.DrawRectangle(Veil, null, new Rect(0, selectionDip.Bottom, width, Math.Max(0, height - selectionDip.Bottom)));
            dc.DrawRectangle(Veil, null, new Rect(0, selectionDip.Top, Math.Max(0, selectionDip.Left), selectionDip.Height));
            dc.DrawRectangle(Veil, null, new Rect(selectionDip.Right, selectionDip.Top, Math.Max(0, width - selectionDip.Right), selectionDip.Height));

            dc.DrawRectangle(null, Hairline, new Rect(selectionDip.X - 1, selectionDip.Y - 1, selectionDip.Width + 2, selectionDip.Height + 2));
            dc.DrawRectangle(null, SelectionPen, selectionDip);

            DrawCornerMarks(dc, selectionDip);
            DrawSizeBadge(dc, active, selectionDip, height);
        }

        if (CursorPx is Point cursor)
            DrawMagnifier(dc, cursor, pxPerDipX, pxPerDipY, width, height);

        DrawHint(dc, width, height);
    }

    private void DrawCornerMarks(DrawingContext dc, Rect selection)
    {
        const double arm = 9;
        var pen = FrozenPen(White, 2.2);
        double left = selection.Left, right = selection.Right, top = selection.Top, bottom = selection.Bottom;

        // TL
        dc.DrawLine(pen, new Point(left, top + arm), new Point(left, top));
        dc.DrawLine(pen, new Point(left, top), new Point(left + arm, top));
        // TR
        dc.DrawLine(pen, new Point(right - arm, top), new Point(right, top));
        dc.DrawLine(pen, new Point(right, top), new Point(right, top + arm));
        // BL
        dc.DrawLine(pen, new Point(left, bottom - arm), new Point(left, bottom));
        dc.DrawLine(pen, new Point(left, bottom), new Point(left + arm, bottom));
        // BR
        dc.DrawLine(pen, new Point(right - arm, bottom), new Point(right, bottom));
        dc.DrawLine(pen, new Point(right, bottom), new Point(right, bottom - arm));
    }

    private void DrawSizeBadge(DrawingContext dc, Int32Rect selection, Rect selectionDip, double windowHeight)
    {
        string text = $"{selection.Width} × {selection.Height}";
        FormattedText formatted = MakeText(text, 12, White);
        const double padX = 7;
        const double padY = 3;

        double badgeWidth = formatted.Width + padX * 2;
        double badgeHeight = formatted.Height + padY * 2;
        double x = selectionDip.Left;
        double y = selectionDip.Top - badgeHeight - 8;
        if (y < 0)
            y = Math.Min(selectionDip.Top + 8, windowHeight - badgeHeight - 8);

        var badge = new Rect(x, y, badgeWidth, badgeHeight);
        dc.DrawRoundedRectangle(Hud, new Pen(HudStroke, 1), badge, 5, 5);
        dc.DrawText(formatted, new Point(badge.X + padX, badge.Y + padY));
    }

    private void DrawMagnifier(DrawingContext dc, Point cursorPx, double pxPerDipX, double pxPerDipY, double width, double height)
    {
        if (Shot == null)
            return;

        const double radius = 54;
        const double gap = 22;

        double cursorDipX = cursorPx.X / pxPerDipX;
        double cursorDipY = cursorPx.Y / pxPerDipY;

        double left = cursorDipX + gap;
        double top = cursorDipY + gap;
        if (left + radius * 2 > width - 8)
            left = cursorDipX - gap - radius * 2;
        if (top + radius * 2 > height - 8)
            top = cursorDipY - gap - radius * 2;

        left = Math.Clamp(left, 8, Math.Max(8, width - radius * 2 - 8));
        top = Math.Clamp(top, 8, Math.Max(8, height - radius * 2 - 8));

        var box = new Rect(left, top, radius * 2, radius * 2);
        var center = new Point(box.X + radius, box.Y + radius);

        int ix = Math.Clamp((int)Math.Round(cursorPx.X), 0, Shot.PixelWidth - 1);
        int iy = Math.Clamp((int)Math.Round(cursorPx.Y), 0, Shot.PixelHeight - 1);

        const int cropSize = 32;
        int sx = Math.Clamp(ix - cropSize / 2, 0, Math.Max(0, Shot.PixelWidth - cropSize));
        int sy = Math.Clamp(iy - cropSize / 2, 0, Math.Max(0, Shot.PixelHeight - cropSize));

        if (_crop == null || sx != _cropX || sy != _cropY)
        {
            _crop = new CroppedBitmap(Shot, new Int32Rect(sx, sy, cropSize, cropSize));
            _crop.Freeze();
            _cropX = sx;
            _cropY = sy;
        }

        dc.PushClip(new EllipseGeometry(center, radius, radius));
        dc.DrawRectangle(Frozen(Color.FromRgb(0x0B, 0x0F, 0x14)), null, box);
        dc.DrawImage(_crop, box);
        dc.Pop();

        dc.DrawEllipse(null, FrozenPen(White, 1.6), center, radius, radius);
        dc.DrawEllipse(null, Hairline, center, radius + 1.8, radius + 1.8);

        Pen cross = FrozenPen(Accent, 1);
        dc.DrawLine(cross, new Point(center.X - 7, center.Y), new Point(center.X + 7, center.Y));
        dc.DrawLine(cross, new Point(center.X, center.Y - 7), new Point(center.X, center.Y + 7));

        Color color = SampleColor(ix, iy);
        string hex = $"#{color.R:X2}{color.G:X2}{color.B:X2}";
        FormattedText title = MakeText(hex, 11.5, White);
        FormattedText detail = MakeText($"R {color.R}   G {color.G}   B {color.B}", 10, Muted);

        double contentWidth = Math.Max(title.Width, detail.Width) + 30;
        double contentHeight = title.Height + detail.Height + 12;
        double badgeX = center.X - contentWidth / 2;
        double badgeY = box.Bottom + 8;
        if (badgeY + contentHeight > height)
            badgeY = box.Top - contentHeight - 8;
        badgeY = Math.Clamp(badgeY, 4, Math.Max(4, height - contentHeight - 4));

        var badge = new Rect(badgeX, badgeY, contentWidth, contentHeight);
        dc.DrawRoundedRectangle(Hud, new Pen(HudStroke, 1), badge, 6, 6);
        dc.DrawRoundedRectangle(Frozen(color), null, new Rect(badge.X + 8, badge.Y + 8, 10, contentHeight - 16), 2, 2);
        dc.DrawText(title, new Point(badge.X + 24, badge.Y + 5));
        dc.DrawText(detail, new Point(badge.X + 24, badge.Y + 6 + title.Height));
    }

    private void DrawHint(DrawingContext dc, double width, double height)
    {
        FormattedText text = MakeText("拖动选择区域      Enter / 空格 确认      Esc 取消", 12, White);
        const double padX = 14;
        const double padY = 7;

        double w = text.Width + padX * 2;
        double h = text.Height + padY * 2;
        double x = (width - w) / 2;
        double y = height - h - 46;

        dc.DrawRoundedRectangle(Hud, new Pen(HudStroke, 1), new Rect(x, y, w, h), 8, 8);
        dc.DrawText(text, new Point(x + padX, y + padY));
    }

    private Color SampleColor(int x, int y)
    {
        if (Pixels == null || Shot == null)
            return Colors.Black;

        int stride = Shot.PixelWidth * 4;
        int index = y * stride + x * 4;
        if (index < 0 || index + 2 >= Pixels.Length)
            return Colors.Black;

        // BGRA
        return Color.FromRgb(Pixels[index + 2], Pixels[index + 1], Pixels[index]);
    }

    private FormattedText MakeText(string text, double size, Brush brush) =>
        new(text,
            CultureInfo.CurrentUICulture,
            FlowDirection.LeftToRight,
            new Typeface(new FontFamily("Microsoft YaHei UI"), FontStyles.Normal, FontWeights.Normal, FontStretches.Normal),
            size,
            brush,
            VisualTreeHelper.GetDpi(this).PixelsPerDip);

    private static SolidColorBrush Frozen(Color color)
    {
        var brush = new SolidColorBrush(color);
        brush.Freeze();
        return brush;
    }

    private static Pen FrozenPen(Brush brush, double thickness)
    {
        var pen = new Pen(brush, thickness);
        pen.Freeze();
        return pen;
    }
}
