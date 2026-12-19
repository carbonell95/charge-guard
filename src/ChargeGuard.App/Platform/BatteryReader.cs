using System.Runtime.InteropServices;
using ChargeGuard.Core;

namespace ChargeGuard.App.Platform;

/// <summary>Reads battery state through the Win32 GetSystemPowerStatus API (works on every Windows laptop, Boot Camp included).</summary>
internal static class BatteryReader
{
    [StructLayout(LayoutKind.Sequential)]
    private struct SYSTEM_POWER_STATUS
    {
        public byte ACLineStatus;        // 0 offline, 1 online, 255 unknown
        public byte BatteryFlag;         // 8 charging, 128 no battery, 255 unknown
        public byte BatteryLifePercent;  // 0-100, 255 unknown
        public byte SystemStatusFlag;
        public int BatteryLifeTime;
        public int BatteryFullLifeTime;
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool GetSystemPowerStatus(out SYSTEM_POWER_STATUS status);

    public static BatterySnapshot Read()
    {
        if (!GetSystemPowerStatus(out var s)) return new BatterySnapshot(null, true, false);
        bool noBattery = (s.BatteryFlag & 128) != 0 || s.BatteryLifePercent == 255;
        int? percent = noBattery ? null : Math.Clamp((int)s.BatteryLifePercent, 0, 100);
        bool onAc = s.ACLineStatus == 1;
        bool charging = s.BatteryFlag != 255 && (s.BatteryFlag & 8) != 0;
        return new BatterySnapshot(percent, onAc, charging);
    }
}
