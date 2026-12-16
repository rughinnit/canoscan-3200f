// Copyright (C) 2026 rughinnit
// SPDX-License-Identifier: GPL-2.0-or-later

using System;
using System.Runtime.InteropServices;
using System.Threading;

class MoveTest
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
    static IntPtr h = new IntPtr(-1);

    static void Log(string s) { Console.WriteLine(DateTime.Now.ToString("HH:mm:ss.fff") + " " + s); }

    static bool Vendor(uint value, uint index, byte bRequest, byte bmType, bool dirIn, byte[] data, out int ret)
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
        ret = 0;
        bool ok = DeviceIoControl(h, IOCTL_SEND_USB_REQUEST, inBuf, size, buf, len, out ret, IntPtr.Zero);
        if (dirIn && ok && ret > 0) for (int i = 0; i < Math.Min(len, ret); i++) data[i] = Marshal.ReadByte(buf, i);
        Marshal.FreeHGlobal(inBuf); Marshal.FreeHGlobal(buf);
        return ok;
    }

    static void CmdOut(uint value, uint index, byte[] data)
    {
        int ret;
        bool ok = Vendor(value, index, 0x04, 0x40, false, data, out ret);
        Log("CMD_OUT value=0x" + value.ToString("X") + " len=" + data.Length + " ok=" + ok + " data=" + BitConverter.ToString(data));
    }

    static byte[] Status(int len)
    {
        byte[] d = new byte[len];
        int ret;
        Vendor(0x0040, 253, 0x04, 0xC0, true, d, out ret); // corrected below
        return d;
    }

    static byte[] StatusReg(int len)
    {
        byte[] d = new byte[len];
        int ret;
        Vendor(0x0040, 0, 0x04, 0xC0, true, d, out ret);
        return d;
    }

    static int LinePos()
    {
        byte[] s = StatusReg(4);
        if (s.Length < 4) return -1;
        return (s[2] << 8) | s[3];
    }

    static void Main(string[] args)
    {
        bool homeMode = args.Length > 0 && args[0].ToLowerInvariant() == "home";
        int target = (!homeMode && args.Length > 0) ? int.Parse(args[0]) : 13800;
        Log(homeMode ? "MoveTest HOME command" : "MoveTest targetLine=" + target);
        int openPort = -1;
        for (int p = 0; p < 16; p++)
        {
            h = CreateFileW(@"\\.\Usbscan" + p, GENERIC_READ | GENERIC_WRITE, 3, IntPtr.Zero, OPEN_EXISTING, 0, IntPtr.Zero);
            if (h != new IntPtr(-1)) { openPort = p; break; }
        }
        if (h == new IntPtr(-1)) { Log("CreateFile failed on Usbscan0-15 err=" + Marshal.GetLastWin32Error()); return; }
        Log("opened Usbscan" + openPort);
        try
        {
            byte[] st = StatusReg(6);
            int cur = (st.Length >= 4) ? ((st[2] << 8) | st[3]) : 0;
            Log("before: status=" + BitConverter.ToString(st) + " line=" + cur);
            if (homeMode)
            {
                Log("sending home command");
                CmdOut(0x0071, 0, new byte[] { 0x00, 0x00, 0x02, 0x00 });
                int homeLast = cur;
                for (int i = 0; i < 150; i++)
                {
                    Thread.Sleep(200);
                    byte[] s4 = StatusReg(4);
                    int pos = (s4.Length >= 4) ? ((s4[2] << 8) | s4[3]) : -1;
                    byte[] s2 = StatusReg(2);
                    if (i < 5 || i % 5 == 0 || pos != homeLast)
                        Log("pos=" + pos + " state=" + BitConverter.ToString(s2));
                    homeLast = pos;
                    if (pos == 0 && s2.Length >= 2 && s2[1] == 0x00 && (s2[0] == 0x00 || s2[0] == 0x1F)) { Log("home reached"); break; }
                }
                byte[] homeFin = StatusReg(6);
                Log("final: status=" + BitConverter.ToString(homeFin));
                return;
            }
            int delta = target - cur;
            if (delta == 0) { Log("already at target"); return; }
            bool back = delta < 0;
            int dist = Math.Abs(delta);
            if (dist > 0xFFFF) dist = 0xFFFF;
            byte[] cmd = new byte[5];
            cmd[0] = 0;
            cmd[1] = (byte)((dist >> 8) & 0xFF);
            cmd[2] = (byte)(dist & 0xFF);
            cmd[3] = 2;
            cmd[4] = 0;
            Log("sending " + (back ? "back" : "forward") + " move dist=" + dist + " cmd=" + BitConverter.ToString(cmd));
            CmdOut(back ? 0x0024u : 0x0023u, 0, cmd);
            int last = cur;
            for (int i = 0; i < 200; i++)
            {
                Thread.Sleep(200);
                byte[] s4 = StatusReg(4);
                int pos = (s4.Length >= 4) ? ((s4[2] << 8) | s4[3]) : -1;
                byte[] s2 = StatusReg(2);
                if (i < 5 || i % 5 == 0 || pos != last)
                    Log("pos=" + pos + " state=" + BitConverter.ToString(s2));
                last = pos;
                bool reached = back ? (pos <= target + 20) : (pos >= target - 20);
                if (reached && pos >= 0) { Log("reached target window"); break; }
            }
            byte[] fin = StatusReg(6);
            Log("final: status=" + BitConverter.ToString(fin));
        }
        finally { CloseHandle(h); }
    }
}
