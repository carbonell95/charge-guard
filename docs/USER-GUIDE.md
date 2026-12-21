# ChargeGuard user guide

Everything ChargeGuard shows you, explained. Right-click the battery icon next to the clock to open the menu. Rest the mouse on any option to see what it does.

## The tray icon

| What you see | Meaning |
|---|---|
| Number | The battery percentage, in the colour of its band. A white bar under it means charging. By default the icon alternates between the face and the number; change it under *Settings → Change icon display* |
| Face and colour | The battery level, in 10 % bands: big grin and neon green at 91-100 %, smiling down to 71 %, neutral around 50 %, frowning in yellow, worried in amber at 21-30 %, red and sweating at 20 % or below |
| White tip on the right | The battery is charging |
| Colour tip | Not charging: either held at the limit (plugged in) or running on battery |
| Tooltip (hover) | Exact percentage, power state, mode and how charging is controlled. On Macs, "(Windows shows X %)" appears when Windows' own reading differs |

On Boot Camp Macs ChargeGuard shows the battery's **own gauge** (the SMC), because that is the number the
firmware limit uses. Windows gets its percentage from Apple's Boot Camp driver, which can read a few points lower.

## The menu

### STATUS

* **First line**: the same text as the tooltip, for example `80 % · plugged in, not charging · limit 80 % · firmware limit`.
* **Control: …**: which method ChargeGuard uses on this laptop (Apple SMC, ASUS, Dell, Lenovo, HP, or Manual).

### CHARGE MODE

* **Limit (adjusted by Charge Levels below)**: normal mode. Charging stops and resumes at the levels chosen under
  CHARGE LEVELS. On ASUS, Lenovo and HP the firmware decides when to resume, so only the stop level matters.
* **Full charge once (then back to limit)**: charges to 100 % one time, for a trip, then returns to the limit by itself.
* **AC only (stop charging, use the charger)**: stops charging at the level the battery has right now and runs the
  laptop from the charger, so the battery just rests (useful at a desk for days). The menu then shows the level being
  held. Choose Limit to go back. Below 20 % charging is still allowed. On Lenovo and HP this switches on their fixed
  conservation level instead. Not shown in manual mode.
* **Pause limiting (charge to 100 %)**: switches the limit off until you choose Limit again.

### CHARGE LEVELS

* **Stop charging at (X %)**: presets for the upper level (60-100 %). 80 % is the recommended default.
* **Resume charging at (X %)**: presets for the lower level. Kept at least 5 points below the stop level. Hidden on
  laptops whose firmware decides when to resume (ASUS, Lenovo, HP). On Macs it works by moving the SMC limit:
  once the battery reaches the stop level, the limit drops to the resume level, and goes back up when the battery gets there.
* **Custom charge levels…**: type any pair of levels.
* **Run on battery while plugged in**: only on laptops that support it (not on the MacBook Pro 2011). Forces the
  battery to discharge even with the charger connected.

### SETTINGS

* **Start with Windows (as administrator)**: starts ChargeGuard at sign-in, with the rights it needs to talk to the
  firmware. On by default.
* **Hide Windows battery icon while ChargeGuard runs**: removes the duplicate Windows battery icon so only
  ChargeGuard's percentage is on the taskbar. On by default. The taskbar blinks once when this changes. Exit or
  uninstall brings the Windows icon back.
* **Change icon display**: choose what the icon shows: *Alternate face and percentage* (default), *Battery face only* or
  *Percentage only*. **Swap speed** sets how often it switches when alternating (every 1, 2, 3, 5 or 10 seconds; 3 by default).
* **Allow experimental SMC writes (Mac)**: lets ChargeGuard write the charge limit into the Mac's SMC. Needed once
  on Boot Camp Macs; off on every other laptop.
* **Restore factory charging now**: puts the firmware back to charging to 100 % and pauses limiting.
* **Restart as administrator**: shown only when ChargeGuard runs without administrator rights.

### HELP AND UPDATES

* **Check for updates / Install update vX**: ChargeGuard checks GitHub by itself once a month (one small request of
  a few KB), without notifications. Click it to check right away. A **red dot** and bold text mean a new version is ready. Clicking it shows a progress window:
  download, SHA-256 check, then the installer, after which ChargeGuard reopens by itself.
* **User guide…**: opens this guide in your browser.
* **Diagnostics report…**: writes a text file describing the laptop and what each control method found, and
  opens it. Attach it to a GitHub issue when asking for help (see below).
* **Tips and warnings…**: battery advice for your current situation. Double-clicking the icon opens it too.
* **Open settings folder**: `%AppData%\ChargeGuard`, with `settings.json`, the log and saved reports.
* **About ChargeGuard X (installed/portable)**: opens the GitHub page.
* **Exit**: closes ChargeGuard. Firmware limits (Mac, ASUS, Dell, Lenovo, HP) stay active on purpose, so the battery
  stays protected; use *Restore factory charging now* first if you want 100 %.

## Reading the diagnostics report

| Line | What it tells you |
|---|---|
| `ChargeGuard 0.5.4+…` | Version and build |
| `Machine:` | Maker and model as read from the firmware (SMBIOS) |
| `Apple hints:` | Boot Camp signs: Apple ACPI device, Apple's HAL driver, and whether PawnIO and its SMC module are installed |
| `Windows: … admin=True` | Windows version, and whether ChargeGuard has administrator rights (needed for firmware access) |
| `Battery: Percent = 80 … WindowsPercent = 79` | Gauge percentage, charger connected, charging, and Windows' own percentage |
| `Active backend:` | The method in use and what it can do (`FirmwareStopThreshold` = the firmware keeps the limit) |
| `== <method>: AVAILABLE / not available` | One block per brand method, with the reason it does or does not apply |

### Apple SMC keys

| Key | Meaning | Example |
|---|---|---|
| `BCLM` | Battery charge level max: the limit ChargeGuard writes (hex) | `50` = 80 % |
| `BRSC` | Battery relative state of charge: the SMC's percentage | `0050` = 80 % |
| `B0RM` | Remaining capacity in mAh | `05CE` = 1486 mAh |
| `B0FC` | Full-charge capacity in mAh (compare with the design capacity to estimate health) | `0759` = 1881 mAh |
| `B0CT` | Charge cycle count | `0561` = 1377 cycles |
| `CHLC` | Charger state reported by the SMC | `02` while held, `01` while charging in our tests |
| `CHBI` | Charging current requested (mA); `0000` when not charging | `0580` = 1408 mA |
| `BNum`, `BSIn` | Number of batteries and battery status flags | |
| `CH0B`, `CH0C`, `CH0I`, `BFCL` | Charge-inhibit and adapter keys used by newer Macs; `missing` on the 2011 models | |

Values are hexadecimal. "Live SMC values" are read when you open the report; the blocks above them were read when
ChargeGuard started. The full key list at the end is read-only and helps add support for other Mac models.

## Undoing everything

* **Restore factory charging now** in the menu, or uninstall ChargeGuard: both set the firmware back to 100 %.
* On a Mac, an SMC reset also clears the limit.
