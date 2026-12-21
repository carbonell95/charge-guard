# Testing the Apple SMC backend on a Boot Camp Mac

> **Confirmed:** MacBook Pro 13" 2011 (MacBookPro8,1) has a writable `BCLM` key. Writing 60 stopped charging at the
> SMC's 60 % (Windows showed 52 %: the SMC and Windows compute the percentage differently). No `CH0B`/`CH0C`/`CH0I`.

This only applies to Intel Macs **without** a T2 chip (2006-2017), e.g. the MacBook Pro 13" 2011.

## Drivers: PawnIO first, InpOut as fallback

ChargeGuard reaches the SMC through one of two drivers and picks the first that works:

1. **PawnIO** (recommended, signed, works with Windows 11 security defaults) – install it from pawnio.eu. It needs
   the signed `AppleSmcIo.bin` module next to ChargeGuard.exe; see [pawnio/README.md](../pawnio/README.md). Not
   available yet: the module is waiting to be signed by PawnIO's author.
2. **InpOut x64** – included by the installer's *Boot Camp Mac* option (or copy `inpoutx64.dll` next to the portable
   exe). Windows may refuse it when Memory Integrity or the vulnerable-driver blocklist is on.

The diagnostics report says which driver was used.

## 1. Read-only probe (safe)

1. Download **InpOut32/x64** from highrez.co.uk and copy `x64\inpoutx64.dll` next to `ChargeGuard.exe`.
   ChargeGuard does not ship it, on purpose.
2. Right-click the tray icon → **Restart as administrator**.
3. Right-click → **Diagnostics report…**

The report lists every SMC key and, for the keys that matter, whether they exist:

| Key | Meaning | What to look for |
|---|---|---|
| `BCLM` | Max charge level (firmware limit) | present → best case, firmware keeps 80 % |
| `CH0B`, `CH0C` | Charge inhibit | present → ChargeGuard can run the 80/70 cycle itself |
| `CH0I` | Adapter disable (run on battery while plugged) | present → "Run on battery while plugged in" menu item |
| `B0RM`, `B0FC`, `BRSC` | Remaining/full capacity, relative charge | reading only |

If the probe says **"no known charge-control key"**, this Mac cannot limit charging from software and ChargeGuard
stays in manual mode. Please keep the report anyway: it documents the 2011 SMC.

If Windows refuses the driver (*"A driver cannot load on this device"*), that is the vulnerable-driver blocklist or
Memory Integrity doing its job. Do not turn those protections off just for this test.

## 2. Experimental writes (only if keys were found)

Tray menu → **Allow experimental SMC writes (Mac)**. ChargeGuard then:

* writes `BCLM` = stop level (if present), or toggles `CH0B`/`CH0C` between `0x02` (hold) and `0x00` (charge);
* reads every key back and logs the result to `%AppData%\ChargeGuard\chargeguard.log`;
* restores `0x00` / `100` when it exits.

Check that the charging LED on the MagSafe connector turns green at 80 % and that Windows shows
"plugged in, not charging".

### Undo

An **SMC reset** clears everything ChargeGuard wrote: shut down, then hold **Shift + Ctrl + Option (Alt) + Power**
for 10 seconds on the built-in keyboard, release, and power on.

## Battery percentage: SMC gauge vs Windows

Windows reads the battery through the Boot Camp driver, which reports a lower percentage than the SMC's
own gauge on a MacBookPro8,1 (69 % vs 80 % in testing). BCLM is compared with the SMC value, so since
v0.4.2 ChargeGuard displays `BRSC` (fallback: `B0RM` / `B0FC`, both big-endian ui16 in mAh) and shows the
Windows value beside it. The Windows battery icon itself cannot be changed; users can hide it under
Settings → Personalization → Taskbar → system icons → Power.

## Resume level on BCLM-only Macs (since v0.7.1)

The SMC resumes charging as soon as the battery is below `BCLM`, so `BCLM` alone gives a stop level with a tiny
band. ChargeGuard emulates a real resume level by moving `BCLM`: when the battery reaches the stop level it writes
`BCLM = resume`, so charging stays off while the battery is between the two levels; when the battery has dropped to
the resume level it writes `BCLM = stop` again. That is two SMC writes per cycle. If ChargeGuard is closed, `BCLM`
keeps whichever of the two values it had, so the battery stays protected.
