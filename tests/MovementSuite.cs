// Copyright (C) 2026 rughinnit
// SPDX-License-Identifier: GPL-2.0-or-later

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Threading;

class MovementSuite
{
    [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    static extern IntPtr CreateFileW(string name, uint access, uint share, IntPtr sec, uint disp, uint flags, IntPtr tmpl);
    [DllImport("kernel32.dll", SetLastError = true)]
    static extern bool DeviceIoControl(IntPtr h, uint code, IntPtr inBuf, int inSize, IntPtr outBuf, int outSize, out int ret, IntPtr ov);
    [DllImport("kernel32.dll", SetLastError = true)]
    static extern bool CloseHandle(IntPtr h);
    [DllImport("kernel32.dll", SetLastError = true)]
    static extern bool WriteFile(IntPtr h, IntPtr buf, uint n, IntPtr written, IntPtr ov);
    [DllImport("kernel32.dll", SetLastError = true)]
    static extern bool GetOverlappedResult(IntPtr h, IntPtr ov, out uint xfer, bool wait);
    [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    static extern IntPtr CreateEventW(IntPtr sec, bool manual, bool init, string name);
    [DllImport("kernel32.dll", SetLastError = true)]
    static extern bool ResetEvent(IntPtr ev);
    [DllImport("kernel32.dll", SetLastError = true)]
    static extern uint WaitForSingleObject(IntPtr h, uint ms);
    [DllImport("kernel32.dll", SetLastError = true)]
    static extern bool CancelIoEx(IntPtr h, IntPtr ov);

    [StructLayout(LayoutKind.Sequential, Pack = 8)]
    struct IO_BLOCK_EX
    {
        public uint uOffset;
        public uint uLength;
        public IntPtr pbyData;
        public uint uIndex;
        public byte bRequest;
        public byte bmRequestType;
        public byte fTransferDirectionIn;
    }

    const uint GENERIC_READ = 0x80000000;
    const uint GENERIC_WRITE = 0x40000000;
    const uint OPEN_EXISTING = 3;
    const uint FILE_FLAG_OVERLAPPED = 0x40000000;
    const uint IOCTL_SEND_USB_REQUEST = 0x80002024;
    const int MIN_SAFE_LINE = 120;   // 0.05 in
    const int MAX_SAFE_LINE = 29976; // 12.49 in, saved bottom limit
    const double LinesPerInch = 2400.0;
    static IntPtr h = new IntPtr(-1);
    static int port = -1;

    static void Log(string s) { Console.WriteLine(DateTime.Now.ToString("HH:mm:ss.fff") + " " + s); }

    static bool Vendor(uint value, uint index, byte bRequest, byte bmType, bool dirIn, byte[] data)
    {
        int len = data.Length;
        IntPtr buf = Marshal.AllocHGlobal(Math.Max(len, 1));
        for (int i = 0; i < len; i++) Marshal.WriteByte(buf, i, data[i]);
        IO_BLOCK_EX blk = new IO_BLOCK_EX();
        blk.uOffset = value; blk.uLength = (uint)len; blk.pbyData = buf; blk.uIndex = index;
        blk.bRequest = bRequest; blk.bmRequestType = bmType; blk.fTransferDirectionIn = (byte)(dirIn ? 1 : 0);
        int size = Marshal.SizeOf(typeof(IO_BLOCK_EX));
        IntPtr inBuf = Marshal.AllocHGlobal(size);
        Marshal.StructureToPtr(blk, inBuf, false);
        int ret = 0;
        bool ok = DeviceIoControl(h, IOCTL_SEND_USB_REQUEST, inBuf, size, buf, len, out ret, IntPtr.Zero);
        if (dirIn && ok && ret > 0) for (int i = 0; i < Math.Min(len, ret); i++) data[i] = Marshal.ReadByte(buf, i);
        Marshal.FreeHGlobal(inBuf); Marshal.FreeHGlobal(buf);
        return ok;
    }

    static bool CmdOut(uint value, byte[] data) { return Vendor(value, 0, 0x04, 0x40, false, data); }
    static bool CmdOutIdx(uint value, uint index, byte[] data) { return Vendor(value, index, 0x04, 0x40, false, data); }
    static byte ReadByteReg(uint addr) { byte[] d = new byte[1]; Vendor(0x00e1, addr, 0x0c, 0xC0, true, d); return d[0]; }
    static void WriteByteReg(uint addr, byte val) { Vendor(0x00e0, addr, 0x04, 0x40, false, new byte[] { val, 0 }); }

    static bool BulkWrite(byte[] data, int timeoutMs)
    {
        int len = data.Length;
        IntPtr buf = Marshal.AllocHGlobal(len);
        Marshal.Copy(data, 0, buf, len);
        IntPtr ev = CreateEventW(IntPtr.Zero, true, false, null);
        IntPtr ov = Marshal.AllocHGlobal(40);
        for (int i = 0; i < 40; i++) Marshal.WriteByte(ov, i, 0);
        Marshal.WriteIntPtr(ov, 24, ev);
        ResetEvent(ev);
        uint xfer = 0;
        bool ok = WriteFile(h, buf, (uint)len, IntPtr.Zero, ov);
        int e = ok ? 0 : Marshal.GetLastWin32Error();
        if (ok) ok = GetOverlappedResult(h, ov, out xfer, false);
        else if (e == 997)
        {
            uint w = WaitForSingleObject(ev, (uint)timeoutMs);
            if (w == 0) ok = GetOverlappedResult(h, ov, out xfer, false);
            else { CancelIoEx(h, ov); uint x2; GetOverlappedResult(h, ov, out x2, true); ok = false; }
        }
        Marshal.FreeHGlobal(ov); CloseHandle(ev); Marshal.FreeHGlobal(buf);
        return ok && xfer == (uint)len;
    }

    static bool MemWrite(uint addr, byte[] data)
    {
        byte[] saddr = new byte[5];
        for (int i = 0; i < 4; i++) saddr[i] = (byte)((addr >> (8 * i + 1)) & 0xFF);
        saddr[4] = 0;
        int len = data.Length;
        byte[] slen = new byte[4];
        for (int i = 0; i < 3; i++) slen[i] = (byte)((len >> (8 * i + 1)) & 0xFF);
        slen[3] = 0;
        if (!CmdOut(0x00f0, saddr)) return false;
        if (!CmdOut(0x00f3, slen)) return false;
        if (!BulkWrite(data, 5000)) return false;
        return true;
    }

    // Exact port of SANE cs3200f r_ramp_gnu
    static bool RampUpload(uint addr, int len, int start, int end)
    {
        const int PRE = 8;
        double a = (1.0 / start - 1.0 / end) / (double)len / (double)len;
        double b = -2.0 * a * (double)len;
        double c = 1.0 / (double)start;
        int count = len - PRE;
        byte[] cve = new byte[0x800];
        int spd = start;
        for (int i = 0; i < PRE; i++)
        {
            cve[i] = (byte)((spd >> 8) & 0xFF);
            cve[0x400 + i] = (byte)(spd & 0xFF);
        }
        int idx = PRE;
        for (int j = 0; j < count; j++, idx++)
        {
            spd = (int)(1.0 / (c + j * (b + j * a)));
            cve[idx] = (byte)((spd >> 8) & 0xFF);
            cve[0x400 + idx] = (byte)(spd & 0xFF);
        }
        for (; idx < 0x400; idx++)
        {
            cve[idx] = (byte)((spd >> 8) & 0xFF);
            cve[0x400 + idx] = (byte)(spd & 0xFF);
        }
        return MemWrite(addr, cve);
    }

    // Exact port of SANE cs3200f r_mcurve and r_motor (level 3)
    static bool SetMoveCurveAndMotor()
    {
        if (!RampUpload(0xDD00, 0x0400, 2000, 50)) return false;
        if (!CmdOutIdx(0x002b, 0x0010, new byte[] { 0x03, 0xff, 0x00 })) return false;
        byte b0 = ReadByteReg(0xFFB0);
        byte b1 = ReadByteReg(0xFFB1);
        WriteByteReg(0xFFB0, (byte)(b0 | 0x30));
        WriteByteReg(0xFFB1, (byte)((b1 & 0xCF) | 0x30));
        return (ReadByteReg(0xFFB0) & 0x30) == 0x30 && (ReadByteReg(0xFFB1) & 0x30) == 0x30;
    }

    static bool ReadStatus(out byte state, out bool away, out int line)
    {
        byte[] d = new byte[4];
        state = 0xFF; away = true; line = -1;
        if (!Vendor(0x0040, 0, 0x04, 0xC0, true, d)) return false;
        state = d[0];
        away = d[1] != 0;
        line = (d[2] << 8) | d[3];
        return true;
    }

    static bool IsIdle(byte state) { return state == 0x00 || state == 0x1F; }

    static string Inches(int line) { return (line / LinesPerInch).ToString("0.000", CultureInfo.InvariantCulture) + " in"; }

    static bool WaitIdle(ref int line, ref bool away, int tries)
    {
        for (int i = 0; i < tries; i++)
        {
            byte st; bool aw; int ln;
            if (!ReadStatus(out st, out aw, out ln)) return false;
            line = ln; away = aw;
            if (IsIdle(st)) return true;
            Thread.Sleep(50);
        }
        return false;
    }

    static bool MoveTo(int expectedCur, int target, string name, out string detail)
    {
        detail = "";
        byte st; bool away; int cur;
        if (!ReadStatus(out st, out away, out cur)) { detail = "status read failed before move"; return false; }
        if (!IsIdle(st)) { detail = "scanner not idle before move (state=0x" + st.ToString("X2") + ")"; return false; }
        if (cur != expectedCur) { detail = "position model mismatch: scanner=" + cur + " expected=" + expectedCur + "; no move sent"; return false; }
        if (target < MIN_SAFE_LINE || target > MAX_SAFE_LINE) { detail = "target outside safe range: " + target; return false; }
        if (target == cur) { detail = "already at target"; return true; }

        bool forward = target > cur;
        int dist = Math.Abs(target - cur);
        if (!SetMoveCurveAndMotor()) { detail = "move ramp/motor setup failed; no move sent"; return false; }

        byte[] cmd = new byte[5];
        cmd[0] = 0; cmd[1] = (byte)((dist >> 8) & 0xFF); cmd[2] = (byte)(dist & 0xFF); cmd[3] = 2; cmd[4] = 0;
        Stopwatch sw = Stopwatch.StartNew();
        if (!CmdOut(forward ? 0x0023u : 0x0024u, cmd)) { detail = "move command write failed"; return false; }

        int lastPos = cur;
        int lastLog = 0;
        bool reached = false;
        for (int i = 0; i < 1200; i++) // up to 60 seconds per move, no retries
        {
            Thread.Sleep(50);
            byte s; bool aw; int pos;
            if (!ReadStatus(out s, out aw, out pos)) { detail = "status read failed during move at line " + lastPos; return false; }
            if (pos != lastPos)
            {
                lastPos = pos;
                if ((int)sw.ElapsedMilliseconds - lastLog >= 1500)
                {
                    lastLog = (int)sw.ElapsedMilliseconds;
                    Log("      progress " + name + ": line=" + pos + " (" + Inches(pos) + ")");
                }
            }
            if (pos == target)
            {
                reached = true;
                sw.Stop();
                int idleLine = pos; bool idleAway = aw;
                if (!WaitIdle(ref idleLine, ref idleAway, 40))
                {
                    detail = "reached target line " + target + " but state did not return to idle";
                    return false;
                }
                if (idleLine != target)
                {
                    detail = "position changed while waiting for idle: " + idleLine + " vs " + target;
                    return false;
                }
                double sec = sw.Elapsed.TotalSeconds;
                double lps = dist / Math.Max(sec, 0.001);
                detail = (target > cur ? "down" : "up") + " " + cur + " -> " + target + " (" + Inches(target) + ") in " + sec.ToString("0.00", CultureInfo.InvariantCulture) + " s, " + lps.ToString("0", CultureInfo.InvariantCulture) + " lines/s, sensor=" + (idleAway ? "away" : "at home");
                return true;
            }
            if (pos != cur && !forward && pos < target) { detail = "overshoot during up move: pos=" + pos + " target=" + target; return false; }
            if (pos != cur && forward && pos > target) { detail = "overshoot during down move: pos=" + pos + " target=" + target; return false; }
        }
        sw.Stop();
        detail = "timeout after " + sw.Elapsed.TotalSeconds.ToString("0.0", CultureInfo.InvariantCulture) + "s at line " + lastPos + "; target=" + target + "; no retry sent";
        return false;
    }

    static int Main(string[] args)
    {
        int initialExpected = -1;
        if (args.Length > 0) initialExpected = int.Parse(args[0], CultureInfo.InvariantCulture);

        for (int p = 0; p < 16; p++)
        {
            h = CreateFileW(@"\\.\Usbscan" + p, GENERIC_READ | GENERIC_WRITE, 3, IntPtr.Zero, OPEN_EXISTING, FILE_FLAG_OVERLAPPED, IntPtr.Zero);
            if (h != new IntPtr(-1)) { port = p; break; }
        }
        if (h == new IntPtr(-1)) { Log("FAIL cannot open Usbscan0-15 err=" + Marshal.GetLastWin32Error()); return 1; }
        Log("opened Usbscan" + port);
        int passed = 0, failed = 0;
        try
        {
            byte[] ver = new byte[8];
            bool vok = Vendor(0x0080, 0, 0x04, 0xC0, true, ver);
            string vstr = System.Text.Encoding.ASCII.GetString(ver);
            Log("firmware version ascii=\"" + vstr + "\" readOk=" + vok);
            if (!vok || vstr != "00000054") { Log("FAIL firmware not booted to 00000054; no moves sent"); return 1; }

            byte st; bool away; int cur;
            if (!ReadStatus(out st, out away, out cur)) { Log("FAIL initial status read failed"); return 1; }
            Log("initial state=0x" + st.ToString("X2") + " line=" + cur + " (" + Inches(cur) + ") sensor=" + (away ? "away" : "at home"));
            if (!IsIdle(st)) { Log("FAIL scanner not idle; no moves sent"); return 1; }
            if (cur < MIN_SAFE_LINE || cur > MAX_SAFE_LINE) { Log("FAIL initial position outside safe range " + MIN_SAFE_LINE + ".." + MAX_SAFE_LINE + "; no moves sent"); return 1; }
            if (initialExpected >= 0 && cur != initialExpected) { Log("FAIL initial position mismatch expected=" + initialExpected + " actual=" + cur + "; no moves sent"); return 1; }

            var steps = new List<KeyValuePair<string, int>>();
            steps.Add(new KeyValuePair<string, int>("enter lower boundary 0.05in", 120));
            steps.Add(new KeyValuePair<string, int>("step down 0.05in", 240));
            steps.Add(new KeyValuePair<string, int>("step up 0.05in", 120));
            steps.Add(new KeyValuePair<string, int>("jog down 2x0.01in", 168));
            steps.Add(new KeyValuePair<string, int>("jog up 1x0.01in", 144));
            steps.Add(new KeyValuePair<string, int>("jog up 1x0.01in", 120));
            steps.Add(new KeyValuePair<string, int>("go 0.25in", 600));
            steps.Add(new KeyValuePair<string, int>("go 0.50in", 1200));
            steps.Add(new KeyValuePair<string, int>("go 1.00in", 2400));
            steps.Add(new KeyValuePair<string, int>("go 2.50in", 6000));
            steps.Add(new KeyValuePair<string, int>("go 5.00in", 12000));
            steps.Add(new KeyValuePair<string, int>("go 8.00in", 19200));
            steps.Add(new KeyValuePair<string, int>("go 10.00in", 24000));
            steps.Add(new KeyValuePair<string, int>("go 12.00in", 28800));
            steps.Add(new KeyValuePair<string, int>("go 12.40in", 29760));
            steps.Add(new KeyValuePair<string, int>("go 12.49in bottom limit", 29976));
            steps.Add(new KeyValuePair<string, int>("jog up at bottom 0.01in", 29952));
            steps.Add(new KeyValuePair<string, int>("jog down at bottom to limit", 29976));
            steps.Add(new KeyValuePair<string, int>("up to 12.00in", 28800));
            steps.Add(new KeyValuePair<string, int>("up to 6.00in", 14400));
            steps.Add(new KeyValuePair<string, int>("up to 1.00in", 2400));
            steps.Add(new KeyValuePair<string, int>("up to 0.50in", 1200));
            steps.Add(new KeyValuePair<string, int>("up to 0.05in", 120));
            steps.Add(new KeyValuePair<string, int>("full sweep down 0.05in -> 12.49in", 29976));
            steps.Add(new KeyValuePair<string, int>("full sweep up 12.49in -> 0.05in", 120));
            steps.Add(new KeyValuePair<string, int>("go 0.10in", 240));
            steps.Add(new KeyValuePair<string, int>("go 0.05in", 120));
            steps.Add(new KeyValuePair<string, int>("final park at 1.00in", 2400));

            int idx = 0;
            foreach (var step in steps)
            {
                idx++;
                string detail;
                Log("TEST " + idx + "/" + steps.Count + ": " + step.Key + " target=" + step.Value + " (" + Inches(step.Value) + ")");
                bool ok = MoveTo(cur, step.Value, step.Key, out detail);
                if (ok)
                {
                    passed++;
                    Log("  PASS " + detail);
                    cur = step.Value;
                }
                else
                {
                    failed++;
                    Log("  FAIL " + detail);
                    byte fst; bool faway; int fline;
                    if (ReadStatus(out fst, out faway, out fline))
                        Log("  final scanner status: state=0x" + fst.ToString("X2") + " line=" + fline + " (" + Inches(fline) + ") sensor=" + (faway ? "away" : "at home"));
                    Log("SUMMARY passed=" + passed + " failed=" + failed + " aborted=yes");
                    return 1;
                }
            }

            Log("SUMMARY passed=" + passed + " failed=" + failed + " aborted=no");
            Log("final position line=" + cur + " (" + Inches(cur) + ")");
            return 0;
        }
        finally { CloseHandle(h); }
    }
}
