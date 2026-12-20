using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using ChargeGuard.Core;

namespace ChargeGuard.App;

/// <summary>
/// Tray icon in the ChargeGuard palette (matte black + neon green): a battery with a face, one design per
/// 10 % band. The fill shows the band, the face goes from a big grin (91-100 %) to worried and amber
/// (21-30 %), and at 20 % or below the battery turns red with a suffering face and a sweat drop.
/// Fill brightness shows the state: bright = held at the limit, mid = charging, dim = on battery.
/// </summary>
internal static class IconFactory
{
    private static readonly Color Neon = Color.FromArgb(57, 255, 20);
    private static readonly Color Charging = Color.FromArgb(40, 190, 15);
    private static readonly Color Dim = Color.FromArgb(25, 110, 10);
    private static readonly Color Low = Color.FromArgb(255, 60, 40);
    private static readonly Color Black = Color.FromArgb(28, 28, 28);
    private static readonly Color Amber = Color.FromArgb(255, 176, 0);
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
        var key = ((int?)Band(s.Percent ?? 0), s.Charging, d);
        if (_current is not null && key == _key) return _current;

        using var bmp = new Bitmap(32, 32);
        using (var g = Graphics.FromImage(bmp))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(Color.Transparent);
            int band = Band(s.Percent ?? 0);
            if (s.HasBattery && band <= 2) DrawSuffering(g);
            else DrawBand(g, band, d == ChargeDecision.Inhibit ? 1f : s.Charging ? 0.72f : 0.45f);
        }
        IntPtr h = bmp.GetHicon();
        var icon = (Icon)Icon.FromHandle(h).Clone();
        DestroyIcon(h);
        _current?.Dispose();
        _current = icon;
        _key = key;
        return icon;
    }

    /// <summary>10 % bands: 10 = 91-100 %, 9 = 81-90 %, ... 3 = 21-30 %, 2 = 20 % or below.</summary>
    public static int Band(int percent) => percent <= SufferingAt ? 2 : Math.Min(10, (percent + 9) / 10);

    private static Color Shade(Color c, float f) => Color.FromArgb((int)(c.R * f), (int)(c.G * f), (int)(c.B * f));

    private static void DrawBand(Graphics g, int band, float brightness)
    {
        Color baseColor = band == 3 ? Amber : Neon;
        using (var bg = new SolidBrush(Black)) FillRounded(g, bg, new RectangleF(0, 3, 32, 26), 3);
        using (var outline = new Pen(baseColor, 2f)) DrawRounded(g, outline, new RectangleF(2.5f, 6, 23.5f, 20), 2);
        using (var tip = new SolidBrush(baseColor)) g.FillRectangle(tip, 27, 12, 3.5f, 8);

        const float x0 = 4.5f, y0 = 8, x1 = 24, y1 = 24;
        float fx = x0 + (x1 - x0) * band / 10f;
        using (var fill = new SolidBrush(Shade(baseColor, brightness))) g.FillRectangle(fill, x0, y0, fx - x0, y1 - y0);

        // The face is cut out of the fill (matte black) and drawn in the battery colour over the empty part.
        var state = g.Save();
        g.SetClip(new RectangleF(0, 0, fx, 32));
        DrawFace(g, band, Black);
        g.SetClip(new RectangleF(fx, 0, 32 - fx, 32));
        DrawFace(g, band, baseColor);
        g.Restore(state);
    }

    private static void DrawFace(Graphics g, int band, Color c)
    {
        using var pen = new Pen(c, 2f) { StartCap = LineCap.Round, EndCap = LineCap.Round };
        using var brush = new SolidBrush(c);
        void DotEyes() { g.FillEllipse(brush, 7.8f, 12.3f, 3, 3); g.FillEllipse(brush, 17.7f, 12.3f, 3, 3); }
        void HappyEyes() { g.DrawArc(pen, 7.3f, 12.5f, 4, 4.5f, 180, 180); g.DrawArc(pen, 17.2f, 12.5f, 4, 4.5f, 180, 180); }
        switch (band)
        {
            case 10: HappyEyes(); g.FillPie(brush, 8.5f, 15, 11.5f, 8, 0, 180); break;           // big grin
            case 9: HappyEyes(); g.DrawArc(pen, 8.5f, 14, 11.5f, 7.5f, 20, 140); break;          // happy
            case 8: DotEyes(); g.DrawArc(pen, 8.5f, 14, 11.5f, 7.5f, 20, 140); break;            // smile
            case 7: DotEyes(); g.DrawArc(pen, 10, 16, 8.5f, 5, 30, 120); break;                  // small smile
            case 6: DotEyes(); g.DrawLine(pen, 10, 19.5f, 18.5f, 19.5f); break;                  // neutral
            case 5: DotEyes(); g.DrawLine(pen, 10, 20.5f, 18.5f, 18.5f); break;                  // unsure
            case 4: DotEyes(); g.DrawArc(pen, 10, 18.5f, 8.5f, 5, 210, 120); break;              // frown
            default:                                                                                // worried
                DotEyes();
                g.DrawLine(pen, 7, 11, 11, 9.5f); g.DrawLine(pen, 21.5f, 11, 17.5f, 9.5f);
                g.DrawArc(pen, 9, 18, 10.5f, 6, 205, 130);
                break;
        }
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
