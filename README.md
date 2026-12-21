<div align="center">
             <img src="docs/img/icon.png" alt="ChargeGuard Logo" width="256" />
             <h1>ChargeGuard</h1>
</div>

A small Windows tray app that protects your laptop battery: it **stops charging at 80 %**, lets the
battery **rest until 70 %**, and offers a one-click **"Full charge once"** for the days you need 100 %.

Our main goal is to give older laptops the battery care their makers never shipped for Windows, starting
with Intel Macs that run Windows through Boot Camp, so the battery you have lasts as long as possible.

----------

![GitHub all releases](https://img.shields.io/github/downloads/carbonell95/charge-guard/total?color=white&style=plastic) ![GitHub release](https://img.shields.io/github/v/release/carbonell95/charge-guard?color=39FF14&style=plastic) ![GitHub top language](https://img.shields.io/github/languages/top/carbonell95/charge-guard?color=512BD4&style=plastic) ![Platform](https://img.shields.io/badge/platform-Windows%2010%20%7C%2011-1C1C1C?style=plastic) ![License](https://img.shields.io/badge/license-PolyForm%20Noncommercial-lightgrey?style=plastic)

----------

Noteworthy features of ChargeGuard:

* Firmware charge limit on Boot Camp Macs through the Apple SMC (`BCLM`), confirmed on a MacBook Pro 13" 2011
* Firmware charge limits on ASUS, Dell, Lenovo (Conservation mode) and HP (Battery Health Manager)
* **AC only** mode: stop charging where the battery is and run from the charger, so the battery just rests
* Manual mode for every other Windows laptop: notifications tell you when to unplug and plug in
* Shows the battery's own gauge percentage (the one the limit uses), not the Boot Camp driver's estimate
* A tray icon with a face for every 10 % band, from a big grin to a sweating, suffering battery at 20 %, alternating with the percentage (can be turned off)
* Hides the Windows battery icon while it runs, and brings it back on Exit or uninstall
* Discreet self-updates (checked once a month; a red dot marks a new version) with SHA-256 verification and a progress window
* A short description of every menu option when you rest the mouse on it
* Real installer and portable build, start with Windows, diagnostics report for new hardware
* The limit lives in the firmware: it keeps protecting the battery even when ChargeGuard is closed

<div align="center">
  <img src="docs/img/tray-icons.png" alt="ChargeGuard tray icons for each 10 % band" width="860" />
</div>

----------

Note: on Macs, ChargeGuard writes to the System Management Controller. This is opt-in (*Allow experimental
SMC writes*), and an SMC reset or **Restore factory charging now** undoes it.

Note 2: Macs with the T2 chip (2018-2020) block the access ChargeGuard uses, and Apple Silicon Macs do not run
Windows natively, so neither is supported.

## How it started

ChargeGuard was born on a MacBook Pro 13" from 2011 that runs Windows 10 through Boot Camp. On macOS, tools
like AlDente can cap charging at 80 %; on Windows nothing did, so the laptop sat at 100 % on the charger every
day, the worst place for a lithium-ion battery to live.

Reading the Mac's SMC key by key showed that this 2011 machine has a writable charge-limit key (`BCLM`).
Writing 80 there made the MagSafe light turn green and charging stop, with no macOS involved. ChargeGuard grew
from that test into a tray app, then learned the charge-limit mechanisms of other brands so more people could
use it.

## Who it is for

* **Owners of Intel Macs (2008-2017) who use Windows through Boot Camp.** This is the core audience: no other
  Windows tool controls the Mac's charging.
* **ASUS, Dell, Lenovo IdeaPad / Legion / Yoga / LOQ and HP owners** who want one small app instead of the
  vendor suite, with the limit applied automatically at start-up.
* **Anyone whose laptop stays plugged in all day**, on any brand: manual mode reminds you when to unplug and
  plug in, which already avoids most of the wear.
* **People keeping an old laptop alive.** Every month a battery lasts is one less replacement.

## Download

Get the latest version from the [Releases page](https://github.com/carbonell95/charge-guard/releases/latest):

| File | What it is | Choose it if… |
|---|---|---|
| **`ChargeGuard-Setup.exe`** | Installer: Start menu, *Settings → Apps*, start with Windows, clean uninstall | You want a normal installation (recommended). **Boot Camp Macs:** pick the *Boot Camp Mac* type, which adds the InpOut driver |
| **`ChargeGuard.exe`** | Portable single file | You prefer not to install anything |
| **`ChargeGuard-win-x64.zip`** | Portable, zipped | Same, for browsers or antivirus programs that block downloading an `.exe` |
| `ChargeGuard-Setup.exe.sha256`, `ChargeGuard.exe.sha256` | Each program's SHA-256 fingerprint | You don't need them: ChargeGuard uses them to check its own updates arrived complete and unaltered |
| Source code (zip / tar.gz) | Added by GitHub to every release | You want to read or build the code. Not needed to use the app |

In short: **`ChargeGuard-Setup.exe`** for almost everyone, **`ChargeGuard.exe`** if you'd rather not install.
ChargeGuard updates itself afterwards, so you only download once. Every release page repeats this guide.

**What is the portable version?** A copy of ChargeGuard that runs straight from its file, like opening a
document: nothing is installed, and deleting the file removes it. It suits people who can't or don't want to
install programs (for example on a work computer), who want to try ChargeGuard first, or who carry their tools
on a USB stick. Everyone else should use the installer.


## Getting started

1. Install or unzip, then run ChargeGuard. On a Mac, let it run as administrator.
2. Right-click the battery icon next to the clock. The menu is grouped into **Status**, **Charge mode**,
   **Charge levels**, **Settings** and **Help and updates**.
3. Mac users: turn on **Allow experimental SMC writes** once. The default limit is 80 %; change it under
   **Charge levels** or with **Custom charge levels…**.

Settings and logs live in `%AppData%\ChargeGuard\`. The interface is in English.

📖 **[User guide](docs/USER-GUIDE.md)**: every menu option, the tray icons and how to read the diagnostics report.

### What works where

| Laptop | How ChargeGuard controls charging | Status |
|---|---|---|
| **MacBook Pro 13" 2011 (Boot Camp)** | Apple SMC key `BCLM` (firmware limit) through a port-I/O driver. Opt-in. | **✅ Confirmed** (MacBookPro8,1) |
| Other pre-T2 Intel Macs (2008-2017) | Same; the diagnostics report shows whether `BCLM` exists | Likely, please send your report |
| ASUS (*ASUS System Control Interface*) | Firmware charge limit (same as MyASUS / G-Helper) | Implemented, untested on hardware |
| Dell (*Dell Command \| Configure*) | BIOS custom charge thresholds (start/stop) | Implemented, untested on hardware |
| Lenovo IdeaPad / Legion / Yoga / LOQ (*Lenovo Energy Management*) | Conservation mode, on/off; Lenovo fixes the level (≈ 60 % or 80 %) | Implemented, untested on hardware |
| HP with *Battery Health Manager* in the BIOS | "Maximize my battery health" (≈ 80 %), may apply after a restart | Implemented, untested on hardware |
| ThinkPad, Surface, Framework, MSI, Acer, Samsung… | Use the vendor tool for now (see [docs/BACKENDS.md](docs/BACKENDS.md)) | Planned |
| **Any other Windows laptop** | **Manual mode**: notifications tell you when to unplug (80 %) and plug in (45 %) | Works everywhere |

The research behind this table is in [docs/FEASIBILITY.md](docs/FEASIBILITY.md) and [docs/APPLE-SMC.md](docs/APPLE-SMC.md).

### Why 80 % / 70 %?

* Lithium-ion cells age fastest when they sit **full and warm**. Holding them at or below ~80 % is the standard
  recommendation and the default of Lenovo, ASUS, Dell and Apple's own "optimized charging".
* When charging is held, a plugged-in laptop runs from the charger and the battery barely drains, so the resume
  level mostly sets **how often charging restarts**. A 10-point band keeps the battery in its healthiest zone
  without the charger flipping on and off (minimum gap: 5 points).
* In manual mode *you* unplug and replug, so ChargeGuard waits until **45 %** to ask: fewer interruptions,
  still inside the healthy range. Below **20 %** charging is always allowed.

## Support

ChargeGuard is offered as-is and maintained in spare time. If something does not work, or you want your laptop
supported:

* Run **Diagnostics report…** from the tray menu and attach the text file to a
  [new issue](https://github.com/carbonell95/charge-guard/issues/new). It lists what each backend found and,
  on Macs, every SMC key (read-only).
* Reports from Lenovo, HP, ASUS, Dell and other Intel Macs are especially welcome: they turn "implemented"
  into "confirmed".

## Credits

* [Linux `applesmc` driver](https://github.com/torvalds/linux/blob/master/drivers/hwmon/applesmc.c)
  * Reference for the legacy SMC port protocol (no code copied)
* [AlDente](https://apphousekitchen.com) and the macOS `bclm` tools
  * Showed that `BCLM` is the Mac's charge-limit key
* [InpOut32/x64](https://www.highrez.co.uk/downloads/inpout32/) by Phil Gibbons
  * Port I/O driver used on Boot Camp Macs today
* [PawnIO](https://pawnio.eu) by namazso
  * Signed driver framework for the Windows 11-ready SMC module in `pawnio/`
* [G-Helper](https://github.com/seerge/g-helper) and [Lenovo Legion Toolkit](https://github.com/BartoszCichecki/LenovoLegionToolkit)
  * Public documentation of the ASUS and Lenovo charge-limit interfaces
* [Inno Setup](https://jrsoftware.org/isinfo.php)
  * The installer

## License

**PolyForm Noncommercial 1.0.0**, see [LICENSE](LICENSE). Anyone may use, study, modify and share ChargeGuard
and contribute improvements, for any **noncommercial** purpose. Selling it, bundling it into a commercial product
or using it commercially is not allowed without the author's permission. Third-party components: see
[THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md). Use at your own risk: ChargeGuard writes firmware settings on
some laptops.

## Running from source

Requires the .NET 10 SDK.

```
dotnet test
dotnet publish src/ChargeGuard.App -c Release -r win-x64 --self-contained -p:PublishSingleFile=true
```

The app compiles on Linux and macOS too (`EnableWindowsTargeting`) but only runs on Windows. Every push builds
and tests on GitHub Actions.

To release, bump `<Version>` in `src/ChargeGuard.App/ChargeGuard.App.csproj` and `app.manifest`, add
`docs/releases/vX.Y.Z.md`, and push to `main`: the `release` workflow builds both the installer and the portable
files, publishes them, and every running copy offers the update.

```
src/ChargeGuard.Core   platform-independent logic: hysteresis policy, settings, backend interface, tips
src/ChargeGuard.App    Windows tray app + backends (Apple SMC, ASUS, Dell, Lenovo, HP, manual), self-updater
installer/             Inno Setup script for ChargeGuard-Setup.exe
pawnio/                PawnIO module for Apple SMC access (Windows 11 path)
tests/                 unit tests for the policy and controller
docs/                  feasibility research, Apple SMC guide, other brands, release notes
```
