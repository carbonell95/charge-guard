using System.Diagnostics;
using System.Text;

namespace ChargeGuard.App.Backends;

/// <summary>
/// Minimal Apple SMC client for pre-T2 Intel Macs (2006-2017), which expose the SMC on
/// legacy I/O ports 0x300 (data) and 0x304 (command/status).
/// The protocol follows the Linux kernel driver drivers/hwmon/applesmc.c.
/// </summary>
internal sealed class AppleSmc
{
    private const ushort DataPort = 0x300;
    private const ushort CmdPort = 0x304;

    private const byte ReadCmd = 0x10;
    private const byte WriteCmd = 0x11;
    private const byte GetKeyByIndexCmd = 0x12;
    private const byte GetKeyTypeCmd = 0x13;

    private const byte StatusAwaitingData = 0x01;
    private const byte StatusIbClosed = 0x02;
    private const byte StatusBusy = 0x04;

    private const int MinWaitUs = 16;

    private readonly IPortIo _io;
    private readonly object _gate = new();

    public AppleSmc(IPortIo io) => _io = io;

    public sealed record KeyInfo(string Key, int Length, string Type, byte Flags);

    /// <summary>Heuristic check that an SMC answers on the ports at all.</summary>
    public bool LooksPresent()
    {
        byte status = _io.In(CmdPort);
        return status != 0xFF && TryReadKeyCount(out _);
    }

    public bool TryReadKeyCount(out uint count)
    {
        count = 0;
        var buf = new byte[4];
        if (!Read(ReadCmd, Encoding.ASCII.GetBytes("#KEY"), buf)) return false;
        count = (uint)(buf[0] << 24 | buf[1] << 16 | buf[2] << 8 | buf[3]);
        return count is > 0 and < 10000;
    }

    public string? KeyAt(uint index)
    {
        var arg = new[] { (byte)(index >> 24), (byte)(index >> 16), (byte)(index >> 8), (byte)index };
        var buf = new byte[4];
        return Read(GetKeyByIndexCmd, arg, buf) ? Encoding.ASCII.GetString(buf) : null;
    }

    public KeyInfo? Info(string key)
    {
        var buf = new byte[6];
        if (!Read(GetKeyTypeCmd, Encoding.ASCII.GetBytes(key), buf)) return null;
        if (buf[0] == 0) return null; // key does not exist
        return new KeyInfo(key, buf[0], Encoding.ASCII.GetString(buf, 1, 4), buf[5]);
    }

    public byte[]? ReadKey(string key)
    {
        var info = Info(key);
        if (info is null) return null;
        var buf = new byte[info.Length];
        return Read(ReadCmd, Encoding.ASCII.GetBytes(key), buf) ? buf : null;
    }

    public bool WriteKey(string key, byte[] value)
    {
        if (key.Length != 4) throw new ArgumentException("SMC keys are 4 characters", nameof(key));
        lock (_gate)
        {
            if (!Sane()) return false;
            if (!SendCommand(WriteCmd) || !SendArgument(Encoding.ASCII.GetBytes(key))) return End(false);
            if (!SendByte((byte)value.Length, DataPort)) return End(false);
            foreach (var b in value)
                if (!SendByte(b, DataPort)) return End(false);
            return End(true);
        }
    }

    // ---- protocol (port of applesmc.c) ----

    private bool Read(byte cmd, byte[] arg, byte[] buffer)
    {
        lock (_gate)
        {
            if (!Sane()) return false;
            if (!SendCommand(cmd) || !SendArgument(arg)) return End(false);
            if (!SendByte((byte)buffer.Length, DataPort)) return End(false);
            for (int i = 0; i < buffer.Length; i++)
            {
                if (!WaitStatus(StatusAwaitingData | StatusBusy, StatusAwaitingData | StatusBusy)) return End(false);
                buffer[i] = _io.In(DataPort);
            }
            // Drain anything left so the next command starts clean.
            for (int i = 0; i < 16; i++)
            {
                SpinUs(MinWaitUs);
                if ((_io.In(CmdPort) & StatusAwaitingData) == 0) break;
                _io.In(DataPort);
            }
            return End(true);
        }
    }

    private bool End(bool ok) => WaitStatus(0, StatusBusy) && ok;

    private bool Sane()
    {
        if (WaitStatus(0, StatusBusy)) return true;
        if (!SendCommand(ReadCmd)) return false;
        return WaitStatus(0, StatusBusy);
    }

    private bool SendCommand(byte cmd)
    {
        if (!WaitStatus(0, StatusIbClosed)) return false;
        _io.Out(CmdPort, cmd);
        return true;
    }

    private bool SendByte(byte value, ushort port)
    {
        if (!WaitStatus(0, StatusIbClosed)) return false;
        if (!WaitStatus(StatusBusy, StatusBusy)) return false;
        _io.Out(port, value);
        return true;
    }

    private bool SendArgument(byte[] arg)
    {
        foreach (var b in arg)
            if (!SendByte(b, DataPort)) return false;
        return true;
    }

    private bool WaitStatus(byte value, byte mask)
    {
        int us = MinWaitUs;
        for (int i = 0; i < 24; i++)
        {
            if ((_io.In(CmdPort) & mask) == value) return true;
            SpinUs(us);
            if (i > 9) us <<= 1;
        }
        return false;
    }

    private static void SpinUs(int microseconds)
    {
        if (microseconds >= 2000) { Thread.Sleep(microseconds / 1000); return; }
        long ticks = microseconds * Stopwatch.Frequency / 1_000_000;
        var sw = Stopwatch.StartNew();
        while (sw.ElapsedTicks < ticks) Thread.SpinWait(10);
    }
}
