// Copyright (C) 2026 rughinnit
// SPDX-License-Identifier: GPL-2.0-or-later

using System;
using System.Runtime.InteropServices;
using System.Threading;

class SafeHomeTest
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

    static bool RampUpload(uint addr, int len, int start, int end)
    {
        const int PRE = 8;
        double a = (1.0 / start - 1.0 / end) / (double)len / (double)len;
        double b = -2.0 * a * (double)len;
        double c = 1.0 / (double)start;
        int count = len - PRE;
        byte[] cve = new byte[0x800];
        int spd = start;
        for (int i = 0; i < PRE; i++) { cve[i] = (byte)((spd >> 8) & 0xFF); cve[0x400 + i] = (byte)(spd & 0xFF); }
        int idx = PRE;
        for (int j = 0; j < count; j++, idx++)
        {
            spd = (int)(1.0 / (c + j * (b + j * a)));
            cve[idx] = (byte)((spd >> 8) & 0xFF);
            cve[0x400 + idx] = (byte)(spd & 0xFF);
        }
        for (; idx < 0x400; idx++) { cve[idx] = (byte)((spd >> 8) & 0xFF); cve[0x400 + idx] = (byte)(spd & 0xFF); }
        return MemWrite(addr, cve);
    }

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

    static bool ReadStatus(out byte state, out bool atHome, out int line)
    {
        byte[] d = new byte[4];
        state = 0xFF; atHome = false; line = -1;
        if (!Vendor(0x0040, 0, 0x04, 0xC0, true, d)) return false;
        state = d[0]; atHome = d[1] == 0; line = (d[2] << 8) | d[3];
        return true;
    }

    static int Main(string[] args)
    {
        int maxMs = args.Length > 0 ? int.Parse(args[0]) : 10000;
        for (int p = 0; p < 16; p++)
        {
            h = CreateFileW(@"\\.\Usbscan" + p, GENERIC_READ | GENERIC_WRITE, 3, IntPtr.Zero, OPEN_EXISTING, FILE_FLAG_OVERLAPPED, IntPtr.Zero);
            if (h != new IntPtr(-1)) { Log("opened Usbscan" + p); break; }
        }
        if (h == new IntPtr(-1)) { Log("cannot open device"); return 1; }
        try
        {
            byte st; bool atHome; int line;
            if (!ReadStatus(out st, out atHome, out line)) { Log("status read failed"); return 1; }
            Log("pre state=0x" + st.ToString("X2") + " line=" + line + " atHome=" + atHome);
            if (st != 0x00 && st != 0x1F) { Log("ABORT: not idle"); return 2; }
            if (atHome) { Log("already at home per sensor; no motion sent"); return 0; }
            if (!SetMoveCurveAndMotor()) { Log("ABORT: ramp/motor setup failed; no motion sent"); return 3; }
            byte[] cmd = new byte[] { 0x00, 0x00, 0x02, 0x00 };
            if (!CmdOut(0x0071, cmd)) { Log("ABORT: home command failed"); return 4; }
            Log("sent reference home 0x71 {0,0,2,0}; polling");
            int last = -1; bool confirmed = false;
            var sw = System.Diagnostics.Stopwatch.StartNew();
            while (sw.ElapsedMilliseconds < maxMs)
            {
                Thread.Sleep(50);
                if (!ReadStatus(out st, out atHome, out line)) { Log("status read failed"); break; }
                if (line != last)
                {
                    last = line;
                    Log("t=" + sw.ElapsedMilliseconds + "ms state=0x" + st.ToString("X2") + " line=" + line + " atHome=" + atHome);
                }
                if (line == 0 && atHome && (st == 0x00 || st == 0x1F)) { confirmed = true; break; }
            }
            sw.Stop();
            Log("done confirmed=" + confirmed + " elapsed=" + sw.ElapsedMilliseconds + "ms");
            ReadStatus(out st, out atHome, out line);
            Log("final state=0x" + st.ToString("X2") + " line=" + line + " atHome=" + atHome);
            return confirmed ? 0 : 5;
        }
        finally { CloseHandle(h); }
    }
}
