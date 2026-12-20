using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using ChargeGuard.Core;

namespace ChargeGuard.App;

/// <summary>
/// Tray icon in the ChargeGuard palette (matte black + neon green): a battery whose fill shows the level.
/// Bright neon = held at the limit, mid green = charging, dim green = on battery, red = low.
/// </summary>
internal static class IconFactory
{
    private static readonly Color Neon = Color.FromArgb(57, 255, 20);
    private static readonly Color Charging = Color.FromArgb(40, 190, 15);
    private static readonly Color Dim = Color.FromArgb(25, 110, 10);
    private static readonly Color Low = Color.FromArgb(255, 60, 40);
    private static readonly Color Black = Color.FromArgb(28, 28, 28);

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
            using (var bg = new SolidBrush(Black)) g.FillRectangle(bg, 0, 4, 32, 24);
            using var outline = new Pen(Neon, 2.5f);
            g.DrawRectangle(outline, 2, 8, 24, 16);
            using (var tip = new SolidBrush(Neon)) g.FillRectangle(tip, 27, 13, 3, 6);
            int level = s.Percent ?? 0;
            Color fill = d == ChargeDecision.Inhibit ? Neon : s.Charging ? Charging : Dim;
            if (level <= 20) fill = Low;
            using var b = new SolidBrush(fill);
            g.FillRectangle(b, 4, 10, Math.Max(1, 21 * level / 100), 13);
        }
        IntPtr h = bmp.GetHicon();
        var icon = (Icon)Icon.FromHandle(h).Clone();
        DestroyIcon(h);
        _current?.Dispose();
        _current = icon;
        _key = key;
        return icon;
    }
}
