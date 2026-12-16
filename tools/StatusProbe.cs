// Copyright (C) 2026 rughinnit
// SPDX-License-Identifier: GPL-2.0-or-later

using System;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

class StatusProbe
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

    [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    static extern IntPtr CreateEventW(IntPtr sec, bool manual, bool init, string name);
    [DllImport("kernel32.dll", SetLastError = true)]
    static extern bool ResetEvent(IntPtr ev);
    [DllImport("kernel32.dll", SetLastError = true)]
    static extern uint WaitForSingleObject(IntPtr h, uint ms);
    [DllImport("kernel32.dll", SetLastError = true)]
    static extern bool CancelIoEx(IntPtr h, IntPtr ov);

    static string Hex(byte[] d) { return BitConverter.ToString(d); }

    static void Dump(string label)
    {
        byte[] s2 = new byte[2]; Vendor(0x0040, 0, 0x04, 0xC0, true, s2);
        byte[] s6 = new byte[6]; Vendor(0x0040, 0, 0x04, 0xC0, true, s6);
        int line = (s6[2] << 8) | s6[3];
        Console.WriteLine(label + " status2=" + Hex(s2) + " status6=" + Hex(s6) + " state=0x" + s6[0].ToString("X2") + " homeFlag=" + s6[1] + " line=" + line);
    }

    static byte ReadReg(uint addr)
    {
        byte[] d = new byte[1];
        Vendor(0x00e1, addr, 0x0c, 0xC0, true, d);
        return d[0];
    }

    static bool BootFirmwareIfNeeded()
    {
        byte[] ver = new byte[8];
        if (!Vendor(0x0080, 0, 0x04, 0xC0, true, ver)) { Console.WriteLine("version read failed"); return false; }
        Console.WriteLine("version before boot: ascii=\"" + Encoding.ASCII.GetString(ver) + "\" hex=" + Hex(ver));
        if (Encoding.ASCII.GetString(ver) == "00000054") { Console.WriteLine("firmware already booted"); return true; }

        string fwPath = @"C:\Users\Acer\CanoScanControlPanel\firmware-0054.bin";
        byte[] fwRaw = File.ReadAllBytes(fwPath);
        int fwLen = (fwRaw.Length + 511) & ~511;
        byte[] fw = new byte[fwLen];
        Buffer.BlockCopy(fwRaw, 0, fw, 0, fwRaw.Length);
        Console.WriteLine("uploading firmware bytes=" + fwRaw.Length + " padded=" + fwLen);

        if (!CmdOut(0x00f0, new byte[] { 0, 0, 0, 0, 0 })) { Console.WriteLine("cmd 0x00f0 failed"); return false; }
        byte[] slen = new byte[4];
        for (int i = 0; i < 3; i++) slen[i] = (byte)((fwLen >> (8 * i + 1)) & 0xFF);
        if (!CmdOut(0x00f3, slen)) { Console.WriteLine("cmd 0x00f3 failed"); return false; }
        if (!BulkWrite(fw, 5000)) { Console.WriteLine("bulk fw write failed"); return false; }

        byte[] warmTimer = new byte[1];
        if (!Vendor(0x00e1, 0xfdf6, 0x0c, 0xC0, true, warmTimer)) { Console.WriteLine("warm timer read failed"); return false; }
        if (!CmdOut(0x00b0, new byte[] { 0, 0, 0 })) { Console.WriteLine("cmd 0x00b0 failed"); return false; }
        byte[] warmUp = new byte[3];
        if (!Vendor(0x002c, 0, 0x04, 0xC0, true, warmUp)) { Console.WriteLine("warmup read failed"); return false; }
        warmUp[0] = 0x80;
        int wt = warmTimer[0];
        wt += wt / 24;
        if (wt <= warmUp[1]) warmUp[1] = (byte)(warmUp[1] - wt);
        warmUp[2] = 0;
        if (!CmdOut(0x002b, warmUp)) { Console.WriteLine("warmup write failed"); return false; }

        for (int i = 0; i < 25; i++)
        {
            Thread.Sleep(150);
            byte[] v2 = new byte[8];
            if (Vendor(0x0080, 0, 0x04, 0xC0, true, v2) && Encoding.ASCII.GetString(v2) == "00000054")
            {
                Console.WriteLine("firmware booted version=" + Encoding.ASCII.GetString(v2));
                return true;
            }
        }
        Console.WriteLine("firmware version did not become 00000054");
        return false;
    }

    static int Main(string[] args)
    {
        int port = -1;
        for (int p = 0; p < 16; p++)
        {
            h = CreateFileW(@"\\.\Usbscan" + p, GENERIC_READ | GENERIC_WRITE, 3, IntPtr.Zero, OPEN_EXISTING, FILE_FLAG_OVERLAPPED, IntPtr.Zero);
            if (h != new IntPtr(-1)) { port = p; break; }
        }
        if (h == new IntPtr(-1)) { Console.WriteLine("Cannot open Usbscan0-15 err=" + Marshal.GetLastWin32Error()); return 1; }
        Console.WriteLine("opened Usbscan" + port);
        try
        {
            Dump("before boot:");
            Console.WriteLine("regs before FE1F=0x" + ReadReg(0xFE1F).ToString("X2") + " FFB0=0x" + ReadReg(0xFFB0).ToString("X2") + " FFB1=0x" + ReadReg(0xFFB1).ToString("X2") + " FFBF=0x" + ReadReg(0xFFBF).ToString("X2"));
            bool booted = BootFirmwareIfNeeded();
            Console.WriteLine("booted=" + booted);
            if (booted)
            {
                for (int i = 0; i < 5; i++)
                {
                    Dump("after boot[" + i + "]:");
                    Thread.Sleep(300);
                }
                Console.WriteLine("regs after FE1F=0x" + ReadReg(0xFE1F).ToString("X2") + " FFB0=0x" + ReadReg(0xFFB0).ToString("X2") + " FFB1=0x" + ReadReg(0xFFB1).ToString("X2") + " FFBF=0x" + ReadReg(0xFFBF).ToString("X2"));
            }
            return 0;
        }
        finally { CloseHandle(h); }
    }
}
