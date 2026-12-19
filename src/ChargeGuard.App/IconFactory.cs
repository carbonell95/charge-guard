using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using ChargeGuard.Core;

namespace ChargeGuard.App;

/// <summary>Draws a small battery icon showing the level; green while held at the limit, amber while charging.</summary>
internal static class IconFactory
{
    private static Icon? _current;
    private static (int?, bool, ChargeDecision) _key;

    [DllImport("user32.dll")] private static extern bool DestroyIcon(IntPtr h);

    public static Icon For(BatterySnapshot s, ChargeDecision d)
    {
        var key = (s.Percent, s.Charging, d);
        if (_current is not null && key == _key) return _current;

        using var bmp = new Bitmap(32, 32);
        using (var g = Graphics.FromImage(bmp))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(Color.Transparent);
            using var outline = new Pen(Color.White, 2.5f);
            g.DrawRectangle(outline, 2, 8, 24, 16);
            g.FillRectangle(Brushes.White, 27, 13, 3, 6);
            int level = s.Percent ?? 0;
            Color fill = d == ChargeDecision.Inhibit ? Color.LimeGreen : s.Charging ? Color.Orange : Color.DeepSkyBlue;
            if (level <= 20) fill = Color.Red;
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
