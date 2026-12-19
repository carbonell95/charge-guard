# Feasibility: limiting battery charge from Windows

Research date: December 2026. Target device: MacBook Pro 13" Early/Late 2011 (MacBookPro8,1) running
Windows 10 through Boot Camp.

## Short answer

* **Detecting AC / battery:** yes, on every Windows laptop (`GetSystemPowerStatus`).
* **Stopping charge at 80 %:** only if the laptop's firmware offers a switch for it. Windows has **no
  standard API** for this; every manufacturer does it differently.
* **On the 2011 MacBook Pro:** most likely **not possible**. The software and the probe are ready to confirm it
  on the real machine, and the app falls back to manual (notification) mode.

## How charging is controlled on a laptop

The battery is charged by a charge controller managed by the embedded controller (EC) or, on Macs, the
**System Management Controller (SMC)**. The operating system only *reads* battery data through ACPI.
Software can stop charging only when the firmware exposes a control:

| Vendor | Mechanism | Windows access |
|---|---|---|
| Apple (Intel, pre-T2) | SMC keys `BCLM` (max charge level), `CH0B`/`CH0C` (charge inhibit), `CH0I` (adapter disable) | No Apple driver exposes them under Boot Camp. Needs raw port I/O to 0x300/0x304 through a kernel driver. |
| Apple (T2, 2018+) | SMC behind the T2 chip | Blocked from Windows |
| ASUS | ACPI/WMI device `0x00120057` | `\\.\ATKACPI` driver (ASUS System Control Interface) |
| Dell | BIOS setting *Primary Battery Charge Configuration* | Dell Command \| Configure (`cctk.exe`) or Dell WMI |
| Lenovo | EC thresholds / IdeaPad "conservation mode" | Lenovo Vantage / Lenovo power drivers (no stable public API) |
| HP | BIOS "Battery Health Manager" / "Adaptive Battery Optimizer" | BIOS setup, HP tools |
| Microsoft Surface | UEFI "Battery Limit" (50 %) / Smart Charging | UEFI setup, Surface app |
| Framework | EC charge limit | BIOS setup / `framework_tool` |

## The MacBook Pro 2011 in detail

1. **The keys.** macOS tools such as AlDente, `bclm` and `batt` use `BCLM` and `CH0B`/`CH0C`/`CH0I`. These keys
   are found on Intel Macs from roughly 2013 onwards. On older machines users report they are missing: on a
   2008 MacBook Pro, `BCLM` and `BFCL` return *invalid key* ([MacRumors thread][mr]). Apple never documented
   which SMC firmware has which key, so the 2011 model is **unconfirmed** but the evidence points to "missing".
2. **Access from Windows.** Boot Camp's drivers do not offer any battery-control interface; Windows sees the
   battery as a standard ACPI "Control Method Battery". The SMC itself *is* reachable on pre-T2 Macs on I/O
   ports 0x300/0x304 (this is how Linux's `applesmc` driver and Macs Fan Control read sensors), but Windows does
   not allow port I/O from normal programs. A kernel driver is required:
   * **InpOut32/x64** – simple, works, but it is on lists of vulnerable drivers, and Windows' *vulnerable driver
     blocklist* or *Memory Integrity* may refuse to load it.
   * **WinRing0** – same problem; Microsoft Defender has flagged it since 2025.
   * **PawnIO** – the modern signed replacement adopted by LibreHardwareMonitor, FanControl and OpenRGB. It only
     runs signed modules and no Apple SMC module exists yet. This is the right long-term route.
   * A self-written driver would need an EV code-signing certificate and Microsoft attestation signing.
3. **Conclusion for this Mac.** ChargeGuard includes an Apple SMC backend (a port of the Linux `applesmc`
   protocol) that, as administrator and with InpOut, lists every SMC key and reports whether any charge-control
   key exists. If none does, manual mode is the honest answer for this laptop. If one does, the user can opt in
   to experimental writes (see [APPLE-SMC.md](APPLE-SMC.md)).

## Requirements the original idea listed

| Goal | Result |
|---|---|
| Identify plugged in / on battery | ✅ All laptops |
| Different behaviour plugged in vs on battery | ✅ App reacts to power changes instantly (mode, notifications); Windows power plans already cover performance settings |
| "Disconnect" the battery and run on AC only | ⚠️ Only where the firmware has charge inhibit (Apple `CH0B`/`CH0C` on newer Intel Macs, vendor thresholds elsewhere). Physically isolating the battery is not possible in software on any laptop |
| Reconnect the battery and charge | ✅ Same backends; always restored on exit |
| Use or limit the charger's power (current) | ❌ No consumer laptop exposes charge-current control to Windows. Out of scope |
| Tips and warnings | ✅ Built in |

[mr]: https://forums.macrumors.com/threads/getting-system-management-controller-core-2-duo-macbooks-and-charge-limiter-to-play-nice-together.2439923

## Sources

* Linux kernel `drivers/hwmon/applesmc.c` (SMC port protocol)
* [MacRumors: Core 2 Duo MacBooks and charge limiter][mr]
* [charge-limiter issue #51 (BCLM missing on Apple Silicon)](https://github.com/godly-devotion/charge-limiter/issues/51)
* [Windows user-space AppleSMC driver (InpOut-based)](https://sourceforge.net/p/applesmc-win32/wiki)
* [PawnIO](https://github.com/namazso/PawnIO)
* [Macs Fan Control on T2 Macs](https://crystalidea.com/blog/fan-control-on-apple-computers-with-t2-chip-on-windows-boot-camp)
* [Microsoft: battery and charging design guidance](https://learn.microsoft.com/en-us/windows-hardware/design/component-guidelines/battery-and-charging)
