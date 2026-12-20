# AppleSmcIo – PawnIO module for pre-T2 Intel Macs

`AppleSmcIo.p` is a [PawnIO](https://pawnio.eu) module that talks to the Apple SMC on legacy I/O ports
0x300/0x304 (Intel Macs from about 2006 to 2017, without a T2 chip). It lets ChargeGuard set the battery charge
limit (`BCLM`) **without InpOut**, so it keeps working with Windows 11's Memory Integrity and vulnerable-driver
blocklist turned on.

* Reads: any key, key-by-index, key type (same IOCTL interface as the official `AppleT2Smc` module).
* Writes: **only** fan keys (`F?Md`, `F?Tg`, `F?Mn`, `FS! `) and charge keys (`BCLM`, `BFCL`, `CH0B`, `CH0C`, `CH0I`).
* Loads only on Apple hardware (registry `SystemManufacturer`, ACPI device `APP0001`, or Boot Camp's `MacHALDriver`)
  and only if the SMC answers the `#KEY` query.

**License:** LGPL-2.1-or-later (required for PawnIO modules). This folder is not covered by ChargeGuard's
PolyForm Noncommercial license.

## Status

PawnIO only loads modules signed by its author, so this module has to be accepted into
[namazso/PawnIO.Modules](https://github.com/namazso/PawnIO.Modules) first. Until a signed `AppleSmcIo.bin`
exists, ChargeGuard falls back to InpOut automatically. When it is available, put `AppleSmcIo.bin` next to
`ChargeGuard.exe` (future releases will include it) and install PawnIO from pawnio.eu.

## Building

```
pawncc AppleSmcIo.p -i<PawnIO.Modules>/include -C64 '-;+' '-(+' -p
```
(compiled successfully with Pawn 4.1.7152, the compiler PawnIO.Modules' CI uses).
