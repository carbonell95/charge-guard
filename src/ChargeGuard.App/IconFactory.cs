using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using ChargeGuard.Core;

namespace ChargeGuard.App;

/// <summary>
/// Tray icon in the ChargeGuard palette (matte black + neon green): a battery whose fill shows the level.
/// Bright neon = held at the limit, mid green = charging, dim green = on battery.
/// At 20 % or below the battery turns red with a suffering face and a sweat drop.
/// </summary>
internal static class IconFactory
{
    private static readonly Color Neon = Color.FromArgb(57, 255, 20);
    private static readonly Color Charging = Color.FromArgb(40, 190, 15);
    private static readonly Color Dim = Color.FromArgb(25, 110, 10);
    private static readonly Color Low = Color.FromArgb(255, 60, 40);
    private static readonly Color Black = Color.FromArgb(28, 28, 28);
    private static readonly Color Sweat = Color.FromArgb(90, 200, 255);
    public const int SufferingAt = 20;

    private static Icon? _current;
    private static (int?, bool, ChargeDecision) _key;

    [DllImport("user32.dll")] private static extern bool DestroyIcon(IntPtr h);

    /// <summary>The app logo (smiling battery with glasses), embedded in the exe.</summary>
    public static Icon Logo
    {
        get
        {
            using var s = typeof(IconFactory).Assembly.GetManifestResourceStream("ChargeGuard.ico");
            return s is null ? SystemIcons.Application : new Icon(s);
        }
    }

    public static Icon For(BatterySnapshot s, ChargeDecision d)
    {
        var key = (s.Percent, s.Charging, d);
        if (_current is not null && key == _key) return _current;

        using var bmp = new Bitmap(32, 32);
        using (var g = Graphics.FromImage(bmp))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(Color.Transparent);
            int level = s.Percent ?? 0;
            if (s.HasBattery && level <= SufferingAt) DrawSuffering(g);
            else DrawLevel(g, level, d == ChargeDecision.Inhibit ? Neon : s.Charging ? Charging : Dim);
        }
        IntPtr h = bmp.GetHicon();
        var icon = (Icon)Icon.FromHandle(h).Clone();
        DestroyIcon(h);
        _current?.Dispose();
        _current = icon;
        _key = key;
        return icon;
    }

    private static void DrawLevel(Graphics g, int level, Color fill)
    {
        using (var bg = new SolidBrush(Black)) g.FillRectangle(bg, 0, 4, 32, 24);
        using var outline = new Pen(Neon, 2.5f);
        g.DrawRectangle(outline, 2, 8, 24, 16);
        using (var tip = new SolidBrush(Neon)) g.FillRectangle(tip, 27, 13, 3, 6);
        using var b = new SolidBrush(fill);
        g.FillRectangle(b, 4, 10, Math.Max(1, 21 * level / 100), 13);
    }

    /// <summary>Low battery: a red battery with worried brows, a frown and a sweat drop.</summary>
    private static void DrawSuffering(Graphics g)
    {
        using (var bg = new SolidBrush(Black)) FillRounded(g, bg, new RectangleF(0, 3, 32, 26), 3);
        using var pen = new Pen(Low, 2f) { StartCap = LineCap.Round, EndCap = LineCap.Round };
        using (var outline = new Pen(Low, 2f)) DrawRounded(g, outline, new RectangleF(2.5f, 6, 23.5f, 20), 2);
        using var red = new SolidBrush(Low);
        g.FillRectangle(red, 27, 12, 3.5f, 8);
        g.DrawLine(pen, 6, 12, 10.5f, 10);      // brows, inner ends raised
        g.DrawLine(pen, 22, 12, 17.5f, 10);
        g.FillEllipse(red, 7.5f, 13.5f, 3, 3);   // eyes
        g.FillEllipse(red, 17.5f, 13.5f, 3, 3);
        g.DrawArc(pen, 8, 18.5f, 12, 7.5f, 200, 140); // frown
        using var drop = new SolidBrush(Sweat);
        g.FillPolygon(drop, [new PointF(24.5f, 4), new PointF(21.8f, 9.5f), new PointF(27.2f, 9.5f)]);
        g.FillEllipse(drop, 21.8f, 7.3f, 5.4f, 5.3f);
    }

    private static GraphicsPath Rounded(RectangleF r, float radius)
    {
        var p = new GraphicsPath();
        float d = radius * 2;
        p.AddArc(r.X, r.Y, d, d, 180, 90);
        p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        p.CloseFigure();
        return p;
    }

    private static void FillRounded(Graphics g, Brush b, RectangleF r, float radius) { using var p = Rounded(r, radius); g.FillPath(b, p); }
    private static void DrawRounded(Graphics g, Pen pen, RectangleF r, float radius) { using var p = Rounded(r, radius); g.DrawPath(pen, p); }
}
