// Copyright (C) 2026 rughinnit
// SPDX-License-Identifier: GPL-2.0-or-later

using System;
using System.Runtime.InteropServices;

class RegTool
{
    [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    static extern IntPtr CreateFileW(string name, uint access, uint share, IntPtr sec, uint disp, uint flags, IntPtr tmpl);
    [DllImport("kernel32.dll", SetLastError = true)]
    static extern bool DeviceIoControl(IntPtr h, uint code, IntPtr inBuf, int inSize, IntPtr outBuf, int outSize, out int ret, IntPtr ov);
    [DllImport("kernel32.dll", SetLastError = true)]
    static extern bool CloseHandle(IntPtr h);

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

    const uint GENERIC_READ = 0x80000000, GENERIC_WRITE = 0x40000000, OPEN_EXISTING = 3;
    const uint IOCTL_SEND_USB_REQUEST = 0x80002024;

    static bool Vendor(IntPtr h, uint value, uint index, byte bRequest, byte bmType, bool dirIn, byte[] data, out int ret)
    {
        int len = data.Length;
        IntPtr buf = Marshal.AllocHGlobal(Math.Max(len, 1));
        for (int i = 0; i < len; i++) Marshal.WriteByte(buf, i, data[i]);
        IO_BLOCK_EX blk = new IO_BLOCK_EX();
        blk.uOffset = value;
        blk.uLength = (uint)len;
        blk.pbyData = buf;
        blk.uIndex = index;
        blk.bRequest = bRequest;
        blk.bmRequestType = bmType;
        blk.fTransferDirectionIn = (byte)(dirIn ? 1 : 0);
        int size = Marshal.SizeOf(typeof(IO_BLOCK_EX));
        IntPtr inBuf = Marshal.AllocHGlobal(size);
        Marshal.StructureToPtr(blk, inBuf, false);
        ret = 0;
        bool ok = DeviceIoControl(h, IOCTL_SEND_USB_REQUEST, inBuf, size, buf, len, out ret, IntPtr.Zero);
        int err = ok ? 0 : Marshal.GetLastWin32Error();
        if (!ok) Console.WriteLine("  IOCTL failed err=" + err);
        if (dirIn && ok && ret > 0) for (int i = 0; i < Math.Min(len, ret); i++) data[i] = Marshal.ReadByte(buf, i);
        Marshal.FreeHGlobal(inBuf);
        Marshal.FreeHGlobal(buf);
        return ok;
    }

    static byte ReadReg(IntPtr h, uint addr)
    {
        byte[] d = new byte[1];
        int ret;
        bool ok = Vendor(h, 0x00e1, addr, 0x0c, 0xC0, true, d, out ret);
        Console.WriteLine(string.Format("READ  reg[0x{0:X4}] ok={1} val=0x{2:X2}", addr, ok, d[0]));
        return d[0];
    }

    static void WriteReg(IntPtr h, uint addr, byte val)
    {
        byte[] d = new byte[2]; d[0] = val; d[1] = 0;
        int ret;
        bool ok = Vendor(h, 0x00e0, addr, 0x04, 0x40, false, d, out ret);
        Console.WriteLine(string.Format("WRITE reg[0x{0:X4}]=0x{1:X2} ok={2}", addr, val, ok));
    }

    static void ReadStatus(IntPtr h, int len)
    {
        byte[] d = new byte[len];
        int ret;
        bool ok = Vendor(h, 0x0040, 0, 0x04, 0xC0, true, d, out ret);
        Console.WriteLine("STATUS len=" + len + " ok=" + ok + " hex=" + BitConverter.ToString(d));
    }

    static void Main(string[] args)
    {
        IntPtr h = CreateFileW(@"\\.\Usbscan0", GENERIC_READ | GENERIC_WRITE, 3, IntPtr.Zero, OPEN_EXISTING, 0, IntPtr.Zero);
        if (h == new IntPtr(-1)) { Console.WriteLine("CreateFile failed err=" + Marshal.GetLastWin32Error()); return; }
        try
        {
            ReadStatus(h, 2);
            ReadStatus(h, 6);
            ReadReg(h, 0x0FE1F);
            ReadReg(h, 0x0FFB0);
            ReadReg(h, 0x0FFB1);
            ReadReg(h, 0x0FFBF);
            ReadReg(h, 0x0FFEB);
            ReadReg(h, 0x0FFEF);
            byte[] v = new byte[8];
            int ret;
            bool ok = Vendor(h, 0x0080, 0, 0x04, 0xC0, true, v, out ret);
            Console.WriteLine("VERSION ok=" + ok + " hex=" + BitConverter.ToString(v));
            if (args.Length >= 2)
            {
                uint addr = Convert.ToUInt32(args[0], 16);
                byte val = Convert.ToByte(args[1], 16);
                WriteReg(h, addr, val);
                ReadReg(h, addr);
            }
        }
        finally { CloseHandle(h); }
    }
}
