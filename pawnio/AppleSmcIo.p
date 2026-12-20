//  AppleSmcIo - PawnIO module for the legacy Apple SMC (I/O-port interface)
//  Copyright (C) 2026  carbonell95
//
//  This library is free software; you can redistribute it and/or
//  modify it under the terms of the GNU Lesser General Public
//  License as published by the Free Software Foundation; either
//  version 2.1 of the License, or (at your option) any later version.
//
//  This library is distributed in the hope that it will be useful,
//  but WITHOUT ANY WARRANTY; without even the implied warranty of
//  MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE.  See the GNU
//  Lesser General Public License for more details.
//
//  SPDX-License-Identifier: LGPL-2.1-or-later
//
//  Intel Macs without a T2 chip (roughly 2006-2017) expose the SMC on I/O
//  ports 0x300 (data) and 0x304 (command/status). This module performs the
//  SMC request/response handshake in kernel mode and exposes only SMC read,
//  get-key-by-index, get-key-type and a restricted write. It never offers raw
//  port access.
//
//  Writes are limited to:
//    * fan control:     F<n>Md, F<n>Tg, F<n>Mn, "FS! "
//    * charge control:  BCLM (max charge level), BFCL (final charge level),
//                       CH0B / CH0C (charge inhibit), CH0I (adapter disable)
//  so the module cannot be used to change arbitrary SMC state.
//
//  The protocol, status bits and timings mirror the Linux driver
//  drivers/hwmon/applesmc.c. The ioctl interface matches AppleT2Smc so that
//  user-mode code can drive both with the same calls.
//
//  Safety: before touching the ports the module requires evidence of Apple
//  hardware: SystemManufacturer = "Apple Inc." or, because Boot Camp leaves
//  that value empty on some models (seen on a 2011 MacBook Pro), the ACPI
//  SMC device APP0001 enumerated by Windows, or Boot Camp's MacHALDriver
//  service. It then checks that the ports answer the "#KEY" query with a
//  plausible key count.

#include <pawnio.inc>
#include <registry.inc>

#define SMC_DATA_PORT        0x300
#define SMC_CMD_PORT         0x304

#define SMC_READ_CMD         0x10
#define SMC_WRITE_CMD        0x11
#define SMC_GET_INDEX_CMD    0x12
#define SMC_GET_TYPE_CMD     0x13

#define SMC_STATUS_AWAITING_DATA  0x01
#define SMC_STATUS_IB_CLOSED      0x02
#define SMC_STATUS_BUSY           0x04

#define SMC_MAX_DATA         32
#define SMC_MIN_WAIT         0x10

new bool:g_ready = false;

stock str_eq(const str1[], const str2[]) {
    new i = 0;
    while (str1[i] != 0) {
        new c = str2[i];
        if (c == 0)
            return 1;
        if (str1[i] != c)
            return 1;
        i++;
    }
    return str2[i] != 0 ? 1 : 0;
}

bool:registry_says_apple() {
    if (!reg_resolve_imports())
        return false;
    new bios_path[] = ''\\Registry\\Machine\\HARDWARE\\DESCRIPTION\\System\\BIOS'';
    new manufacturer[64];
    new mfg_len = 0;
    if (reg_query_sz(bios_path, ''SystemManufacturer'', manufacturer, sizeof manufacturer, mfg_len) != STATUS_SUCCESS)
        return false;
    return str_eq(manufacturer, ''Apple Inc.'') == 0;
}

bool:reg_value_exists(const path[], const name[]) {
    new value = 0;
    new NTSTATUS:st = reg_query_dword(path, name, value);
    return st == STATUS_SUCCESS || st == STATUS_OBJECT_TYPE_MISMATCH || st == STATUS_BUFFER_TOO_SMALL;
}

bool:looks_like_apple() {
    if (registry_says_apple())
        return true;
    // Apple SMC ACPI device (same id Linux applesmc binds to), first instance.
    if (reg_value_exists(''\\Registry\\Machine\\SYSTEM\\CurrentControlSet\\Enum\\ACPI\\APP0001\\0'', ''HardwareID''))
        return true;
    // Boot Camp hardware abstraction driver.
    if (reg_value_exists(''\\Registry\\Machine\\SYSTEM\\CurrentControlSet\\Services\\MacHALDriver'', ''Type''))
        return true;
    return false;
}

// ---- protocol (port of applesmc.c) ----

NTSTATUS:wait_status(val, mask) {
    new us = SMC_MIN_WAIT;
    for (new i = 0; i < 24; i++) {
        if ((io_in_byte(SMC_CMD_PORT) & mask) == val)
            return STATUS_SUCCESS;
        microsleep(us);
        if (i > 9)
            us <<= 1;
    }
    return STATUS_IO_TIMEOUT;
}

NTSTATUS:send_byte(value, port) {
    new NTSTATUS:st = wait_status(0, SMC_STATUS_IB_CLOSED);
    if (!NT_SUCCESS(st))
        return st;
    // A separate read looking for BUSY after IB_CLOSED falls.
    st = wait_status(SMC_STATUS_BUSY, SMC_STATUS_BUSY);
    if (!NT_SUCCESS(st))
        return st;
    io_out_byte(port, value & 0xFF);
    return STATUS_SUCCESS;
}

NTSTATUS:send_command(cmd) {
    new NTSTATUS:st = wait_status(0, SMC_STATUS_IB_CLOSED);
    if (!NT_SUCCESS(st))
        return st;
    io_out_byte(SMC_CMD_PORT, cmd);
    return STATUS_SUCCESS;
}

NTSTATUS:smc_sane() {
    if (NT_SUCCESS(wait_status(0, SMC_STATUS_BUSY)))
        return STATUS_SUCCESS;
    new NTSTATUS:st = send_command(SMC_READ_CMD);
    if (!NT_SUCCESS(st))
        return st;
    return wait_status(0, SMC_STATUS_BUSY);
}

// key is packed little-endian: key[0] in the low byte, sent first.
NTSTATUS:send_argument(key) {
    for (new i = 0; i < 4; i++) {
        new NTSTATUS:st = send_byte((key >> (8 * i)) & 0xFF, SMC_DATA_PORT);
        if (!NT_SUCCESS(st))
            return st;
    }
    return STATUS_SUCCESS;
}

NTSTATUS:finish(NTSTATUS:result) {
    new NTSTATUS:st = wait_status(0, SMC_STATUS_BUSY);
    if (!NT_SUCCESS(result))
        return result;
    return st;
}

NTSTATUS:smc_read_op(cmd, key, len, data[SMC_MAX_DATA]) {
    if (len < 1 || len > SMC_MAX_DATA)
        return STATUS_INVALID_PARAMETER;

    new NTSTATUS:st = smc_sane();
    if (!NT_SUCCESS(st))
        return st;

    st = send_command(cmd);
    if (NT_SUCCESS(st)) st = send_argument(key);
    // The length byte has no effect on newer (2012+) SMCs but older ones need it.
    if (NT_SUCCESS(st)) st = send_byte(len, SMC_DATA_PORT);
    if (!NT_SUCCESS(st))
        return finish(st);

    for (new i = 0; i < len; i++) {
        st = wait_status(SMC_STATUS_AWAITING_DATA | SMC_STATUS_BUSY, SMC_STATUS_AWAITING_DATA | SMC_STATUS_BUSY);
        if (!NT_SUCCESS(st))
            return finish(st);
        data[i] = io_in_byte(SMC_DATA_PORT) & 0xFF;
    }

    // Drain anything left so the next command starts clean.
    for (new i = 0; i < 16; i++) {
        microsleep(SMC_MIN_WAIT);
        if ((io_in_byte(SMC_CMD_PORT) & SMC_STATUS_AWAITING_DATA) == 0)
            break;
        io_in_byte(SMC_DATA_PORT);
    }
    return finish(STATUS_SUCCESS);
}

bool:is_allowed_write(key) {
    new c0 =  key        & 0xFF;
    new c1 = (key >> 8)  & 0xFF;
    new c2 = (key >> 16) & 0xFF;
    new c3 = (key >> 24) & 0xFF;

    // Fan control
    if (c0 == 'F') {
        if (c2 == 'M' && c3 == 'd') return true;   // F?Md manual mode
        if (c2 == 'T' && c3 == 'g') return true;   // F?Tg target
        if (c2 == 'M' && c3 == 'n') return true;   // F?Mn minimum
        if (c1 == 'S' && c2 == '!' && c3 == ' ') return true; // FS!
        return false;
    }
    // Charge control
    if (c0 == 'B' && c1 == 'C' && c2 == 'L' && c3 == 'M') return true; // BCLM
    if (c0 == 'B' && c1 == 'F' && c2 == 'C' && c3 == 'L') return true; // BFCL
    if (c0 == 'C' && c1 == 'H' && c2 == '0') {
        if (c3 == 'B' || c3 == 'C' || c3 == 'I') return true;          // CH0B, CH0C, CH0I
    }
    return false;
}

NTSTATUS:smc_write_op(key, len, data[SMC_MAX_DATA]) {
    if (len < 1 || len > SMC_MAX_DATA)
        return STATUS_INVALID_PARAMETER;
    if (!is_allowed_write(key))
        return STATUS_ACCESS_DENIED;

    new NTSTATUS:st = smc_sane();
    if (!NT_SUCCESS(st))
        return st;

    st = send_command(SMC_WRITE_CMD);
    if (NT_SUCCESS(st)) st = send_argument(key);
    if (NT_SUCCESS(st)) st = send_byte(len, SMC_DATA_PORT);
    for (new i = 0; i < len && NT_SUCCESS(st); i++)
        st = send_byte(data[i], SMC_DATA_PORT);
    return finish(st);
}

/// Read an SMC key (or query a key name / type).
///
/// @param in [0] = command (0x10 read, 0x12 get-key-by-index, 0x13 get-key-type)
/// @param in [1] = key packed little-endian (key[0] in the low byte). For 0x12, the
///                 big-endian 32-bit index packed the same way (index >> 24 in the low byte).
/// @param in [2] = number of bytes to read (1..32)
/// @param in_size Must be 3
/// @param out [0..len-1] = bytes read, one byte per cell
/// @param out_size Must be 32
/// @return An NTSTATUS
DEFINE_IOCTL_SIZED(ioctl_smc_read, 3, 32) {
    if (!g_ready)
        return STATUS_DEVICE_NOT_READY;

    new cmd = in[0];
    new key = in[1];
    new len = in[2];
    if (cmd != SMC_READ_CMD && cmd != SMC_GET_INDEX_CMD && cmd != SMC_GET_TYPE_CMD)
        return STATUS_INVALID_PARAMETER;

    new data[SMC_MAX_DATA];
    new NTSTATUS:st = smc_read_op(cmd, key, len, data);
    if (!NT_SUCCESS(st))
        return st;

    for (new i = 0; i < SMC_MAX_DATA; i++)
        out[i] = (i < len) ? data[i] : 0;
    return STATUS_SUCCESS;
}

/// Write an allowed SMC key (fan or charge control, see header).
///
/// @param in [0] = key packed little-endian
/// @param in [1] = number of bytes to write (1..32)
/// @param in [2..33] = bytes to write, one byte per cell
/// @param in_size Must be 34
/// @param out_size Must be 0
/// @return An NTSTATUS
DEFINE_IOCTL_SIZED(ioctl_smc_write, 34, 0) {
    if (!g_ready)
        return STATUS_DEVICE_NOT_READY;

    new key = in[0];
    new len = in[1];
    new data[SMC_MAX_DATA];
    for (new i = 0; i < SMC_MAX_DATA; i++)
        data[i] = in[2 + i];
    return smc_write_op(key, len, data);
}

NTSTATUS:main() {
    if (get_arch() != ARCH_X64)
        return STATUS_NOT_SUPPORTED;
    if (!looks_like_apple())
        return STATUS_NOT_SUPPORTED;

    // A floating bus reads 0xFF; the SMC never reports all status bits set.
    if (io_in_byte(SMC_CMD_PORT) == 0xFF)
        return STATUS_NOT_SUPPORTED;

    // Ask for the key count ("#KEY", 4 bytes, big-endian) as a protocol check.
    g_ready = true;
    new data[SMC_MAX_DATA];
    new key = '#' | ('K' << 8) | ('E' << 16) | ('Y' << 24);
    new NTSTATUS:st = smc_read_op(SMC_READ_CMD, key, 4, data);
    new count = (data[0] << 24) | (data[1] << 16) | (data[2] << 8) | data[3];
    if (!NT_SUCCESS(st) || count <= 0 || count >= 10000) {
        g_ready = false;
        return STATUS_NOT_SUPPORTED;
    }

    return STATUS_SUCCESS;
}
