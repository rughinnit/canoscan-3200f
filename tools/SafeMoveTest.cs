// Copyright (C) 2026 rughinnit
// SPDX-License-Identifier: GPL-2.0-or-later

using System;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Threading;

class SafeMoveTest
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
    static bool WriteByteReg(uint addr, byte val) { return Vendor(0x00e0, addr, 0x04, 0x40, false, new byte[] { val, 0 }); }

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
        if (!CmdOut(0x00f0, saddr)) { Log("cmd 0x00f0 failed"); return false; }
        if (!CmdOut(0x00f3, slen)) { Log("cmd 0x00f3 failed"); return false; }
        if (!BulkWrite(data, 5000)) { Log("bulk mem write failed"); return false; }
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

    // Exact port of SANE cs3200f r_mcurve and r_motor
    static bool SetMoveCurveAndMotor()
    {
        if (!RampUpload(0xDD00, 0x0400, 2000, 50)) return false;
        if (!CmdOutIdx(0x002b, 0x0010, new byte[] { 0x03, 0xff, 0x00 })) { Log("move params cmd failed"); return false; }
        byte b0 = ReadByteReg(0xFFB0);
        byte b1 = ReadByteReg(0xFFB1);
        if (!WriteByteReg(0xFFB0, (byte)(b0 | 0x30))) { Log("FFB0 write failed"); return false; }
        if (!WriteByteReg(0xFFB1, (byte)((b1 & 0xCF) | 0x30))) { Log("FFB1 write failed"); return false; }
        Log("move curve + motor set: FFB0 0x" + b0.ToString("X2") + "->0x" + ReadByteReg(0xFFB0).ToString("X2") + " FFB1 0x" + b1.ToString("X2") + "->0x" + ReadByteReg(0xFFB1).ToString("X2"));
        return true;
    }

    static byte[] Status()
    {
        byte[] d = new byte[4];
        Vendor(0x0040, 0, 0x04, 0xC0, true, d);
        return d;
    }

    static int Main(string[] args)
    {
        int delta = 600; // 0.25 in down/forward
        if (args.Length > 0) delta = int.Parse(args[0], CultureInfo.InvariantCulture);
        for (int p = 0; p < 16; p++)
        {
            h = CreateFileW(@"\\.\Usbscan" + p, GENERIC_READ | GENERIC_WRITE, 3, IntPtr.Zero, OPEN_EXISTING, FILE_FLAG_OVERLAPPED, IntPtr.Zero);
            if (h != new IntPtr(-1)) { port = p; break; }
        }
        if (h == new IntPtr(-1)) { Log("cannot open Usbscan0-15 err=" + Marshal.GetLastWin32Error()); return 1; }
        Log("opened Usbscan" + port);
        try
        {
            byte[] s = Status();
            int cur = (s[2] << 8) | s[3];
            Log("pre state=0x" + s[0].ToString("X2") + " homeFlag=" + s[1] + " line=" + cur);
            if (s[0] != 0x00 || s[0] == 0x1F) { Log("ABORT: scanner not idle"); return 2; }
            if (delta == 0) { Log("nothing to do"); return 0; }
            if (cur + delta < 0 || cur + delta > 29000) { Log("ABORT: target outside small safe window, target=" + (cur + delta)); return 2; }
            bool forward = delta > 0;
            int dist = Math.Abs(delta);
            if (!SetMoveCurveAndMotor()) { Log("ABORT: move setup failed; no move command sent"); return 3; }
            byte[] cmd = new byte[5];
            cmd[0] = 0; cmd[1] = (byte)((dist >> 8) & 0xFF); cmd[2] = (byte)(dist & 0xFF); cmd[3] = 2; cmd[4] = 0;
            Log("sending " + (forward ? "forward/down" : "back/up") + " move dist=" + dist + " target=" + (cur + delta) + " via 0x" + (forward ? "0023" : "0024"));
            if (!CmdOut(forward ? 0x0023u : 0x0024u, cmd)) { Log("move command failed"); return 4; }
            int last = cur;
            for (int i = 0; i < 200; i++)
            {
                Thread.Sleep(50);
                byte[] st = Status();
                int pos = (st[2] << 8) | st[3];
                if (i < 5 || i % 5 == 0 || pos != last)
                    Log("t=" + ((i + 1) * 50) + "ms state=0x" + st[0].ToString("X2") + " homeFlag=" + st[1] + " line=" + pos);
                last = pos;
                if (pos == cur + delta) { Log("reached target " + pos); break; }
            }
            byte[] fin = Status();
            Log("final state=0x" + fin[0].ToString("X2") + " homeFlag=" + fin[1] + " line=" + ((fin[2] << 8) | fin[3]));
            return 0;
        }
        finally { CloseHandle(h); }
    }
}
