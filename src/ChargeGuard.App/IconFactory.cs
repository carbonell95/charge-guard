using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using ChargeGuard.Core;

namespace ChargeGuard.App;

/// <summary>
/// Tray icon: a battery with a face, one design per 10 % band. The whole battery is filled with the band's
/// colour (neon green → yellow → amber → red) and the face is drawn thick in matte black on top, so it stays
/// readable at 16 px. The face goes from a big grin (91-100 %) to worried (21-30 %) and suffering with a
/// sweat drop (20 % or below). A white tip means charging. The background is transparent.
/// </summary>
internal static class IconFactory
{
    private static readonly Color Neon = Color.FromArgb(57, 255, 20);
    private static readonly Color Low = Color.FromArgb(255, 60, 40);
    private static readonly Color Black = Color.FromArgb(28, 28, 28);
    private static readonly Color Amber = Color.FromArgb(255, 176, 0);
    private static readonly Color Sweat = Color.FromArgb(90, 200, 255);
    public const int SufferingAt = 20;

    private static Icon? _current;
    private static (int?, bool, bool) _key;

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
        var key = ((int?)Band(s.Percent ?? 0), s.Charging, false);
        if (_current is not null && key == _key) return _current;

        using var bmp = new Bitmap(32, 32);
        using (var g = Graphics.FromImage(bmp))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(Color.Transparent);
            DrawBattery(g, s.HasBattery ? Band(s.Percent ?? 0) : 6, s.Charging);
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

    private static Color BandColor(int band) => band switch
    {
        >= 8 => Neon,
        7 => Color.FromArgb(120, 255, 20),
        6 => Color.FromArgb(175, 245, 20),
        5 => Color.FromArgb(225, 230, 20),
        4 => Color.FromArgb(255, 205, 0),
        3 => Amber,
        _ => Low,
    };

    private static void DrawBattery(Graphics g, int band, bool charging)
    {
        Color c = BandColor(band);
        using (var body = new SolidBrush(c)) FillRounded(g, body, new RectangleF(1.5f, 5, 25.5f, 22), 3);
        using (var tip = new SolidBrush(charging ? Color.White : c)) g.FillRectangle(tip, 27, 11.5f, 3.8f, 9);
        DrawFace(g, band, Black);
        if (band <= 2)
        {
            using var drop = new SolidBrush(Sweat);
            g.FillPolygon(drop, [new PointF(24.5f, 1), new PointF(21.6f, 7), new PointF(27.4f, 7)]);
            g.FillEllipse(drop, 21.6f, 4.6f, 5.8f, 5.6f);
        }
    }

    private static Icon? _number;
    private static (int, bool) _numberKey;

    /// <summary>
    /// The percentage icon shown next to the face: bold digits in the band's colour with a dark outline, so they
    /// read on dark and light taskbars. Charging adds a small white bar under the number.
    /// </summary>
    public static Icon Number(int percent, bool charging)
    {
        var key = (percent, charging);
        if (_number is not null && key == _numberKey) return _number;
        using var bmp = new Bitmap(32, 32);
        using (var g = Graphics.FromImage(bmp))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(Color.Transparent);
            string text = percent.ToString();
            float size = text.Length switch { 1 => 26f, 2 => 22f, _ => 15f };
            using var family = new FontFamily("Segoe UI");
            using var path = new GraphicsPath();
            using var fmt = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
            path.AddString(text, family, (int)FontStyle.Bold, size, new RectangleF(-2, charging ? -2 : 0, 36, 32), fmt);
            using (var outline = new Pen(Black, 3f) { LineJoin = LineJoin.Round }) g.DrawPath(outline, path);
            using (var fill = new SolidBrush(BandColor(Band(percent)))) g.FillPath(fill, path);
            if (charging)
            {
                using var bar = new SolidBrush(Color.White);
                g.FillRectangle(bar, 6, 28, 20, 3);
            }
        }
        IntPtr h = bmp.GetHicon();
        var icon = (Icon)Icon.FromHandle(h).Clone();
        DestroyIcon(h);
        _number?.Dispose();
        _number = icon;
        _numberKey = key;
        return icon;
    }

    private static void DrawFace(Graphics g, int band, Color c)
    {
        using var pen = new Pen(c, 2.6f) { StartCap = LineCap.Round, EndCap = LineCap.Round };
        using var brush = new SolidBrush(c);
        void DotEyes() { g.FillEllipse(brush, 7.4f, 11.8f, 3.6f, 3.6f); g.FillEllipse(brush, 17.5f, 11.8f, 3.6f, 3.6f); }
        void HappyEyes() { g.DrawArc(pen, 7, 12, 4.6f, 5.2f, 180, 180); g.DrawArc(pen, 17, 12, 4.6f, 5.2f, 180, 180); }
        void WorriedBrows() { g.DrawLine(pen, 6.6f, 10.6f, 10.8f, 9); g.DrawLine(pen, 21.9f, 10.6f, 17.7f, 9); }
        switch (band)
        {
            case 10: HappyEyes(); g.FillPie(brush, 8.3f, 15, 12, 8.5f, 0, 180); break;            // big grin
            case 9: HappyEyes(); g.DrawArc(pen, 8.3f, 13.5f, 12, 8.3f, 20, 140); break;           // happy
            case 8: DotEyes(); g.DrawArc(pen, 8.3f, 13.5f, 12, 8.3f, 20, 140); break;             // smile
            case 7: DotEyes(); g.DrawArc(pen, 9.8f, 15.5f, 9, 5.8f, 30, 120); break;              // small smile
            case 6: DotEyes(); g.DrawLine(pen, 9.8f, 19.6f, 18.8f, 19.6f); break;                 // neutral
            case 5: DotEyes(); g.DrawLine(pen, 9.8f, 20.6f, 18.8f, 18.4f); break;                 // unsure
            case 4: DotEyes(); g.DrawArc(pen, 9.8f, 18.3f, 9, 5.5f, 210, 120); break;             // frown
            case 3: DotEyes(); WorriedBrows(); g.DrawArc(pen, 8.8f, 18, 11, 6.4f, 205, 130); break; // worried
            default: DotEyes(); WorriedBrows(); g.DrawArc(pen, 8, 18.3f, 12.5f, 7.7f, 200, 140); break; // suffering
        }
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
}
