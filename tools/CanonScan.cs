// Copyright (C) 2026 rughinnit
// SPDX-License-Identifier: GPL-2.0-or-later

using System;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;

class CanonScan
{
    [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    static extern IntPtr CreateFileW(string name, uint access, uint share, IntPtr sec, uint disp, uint flags, IntPtr tmpl);
    [DllImport("kernel32.dll", SetLastError = true)]
    static extern bool DeviceIoControl(IntPtr h, uint code, IntPtr inBuf, int inSize, IntPtr outBuf, int outSize, out int ret, IntPtr ov);
    [DllImport("kernel32.dll", SetLastError = true)]
    static extern bool ReadFile(IntPtr h, IntPtr buf, uint n, IntPtr got, IntPtr ov);
    [DllImport("kernel32.dll", SetLastError = true)]
    static extern bool WriteFile(IntPtr h, IntPtr buf, uint n, IntPtr wrote, IntPtr ov);
    [DllImport("kernel32.dll", SetLastError = true)]
    static extern bool GetOverlappedResult(IntPtr h, IntPtr ov, out uint xfer, bool wait);
    [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    static extern IntPtr CreateEventW(IntPtr sec, bool manual, bool init, string name);
    [DllImport("kernel32.dll", SetLastError = true)]
    static extern bool ResetEvent(IntPtr ev);
    [DllImport("kernel32.dll", SetLastError = true)]
    static extern bool CloseHandle(IntPtr h);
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

    const uint GENERIC_READ = 0x80000000, GENERIC_WRITE = 0x40000000, OPEN_EXISTING = 3;
    const uint FILE_FLAG_OVERLAPPED = 0x40000000;
    const uint IOCTL_SEND_USB_REQUEST = 0x80002024;
    static IntPtr h = new IntPtr(-1);

    static void Log(string s) { Console.WriteLine(s); }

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
        int err = ok ? 0 : Marshal.GetLastWin32Error();
        if (dirIn && ok && ret > 0) for (int i = 0; i < Math.Min(len, ret); i++) data[i] = Marshal.ReadByte(buf, i);
        if (!ok) Log("  USB control request failed err=" + err);
        Marshal.FreeHGlobal(inBuf); Marshal.FreeHGlobal(buf);
        return ok;
    }

    static bool CmdOut(uint value, uint index, byte[] data)
    {
        int ret;
        return Vendor(value, index, 0x04, 0x40, false, data, out ret);
    }

    static byte[] Status(int len)
    {
        byte[] d = new byte[len];
        int ret;
        Vendor(0x0040, 0, 0x04, 0xC0, true, d, out ret);
        return d;
    }

    static bool BulkRead(int len, int timeoutMs, out byte[] data, out int err)
    {
        data = new byte[0]; err = 0;
        IntPtr buf = Marshal.AllocHGlobal(len);
        IntPtr ev = CreateEventW(IntPtr.Zero, true, false, null);
        IntPtr ov = Marshal.AllocHGlobal(40);
        for (int i = 0; i < 40; i++) Marshal.WriteByte(ov, i, 0);
        Marshal.WriteIntPtr(ov, 24, ev);
        ResetEvent(ev);
        uint xfer = 0;
        bool ok = ReadFile(h, buf, (uint)len, IntPtr.Zero, ov);
        int e = ok ? 0 : Marshal.GetLastWin32Error();
        if (ok)
        {
            ok = GetOverlappedResult(h, ov, out xfer, false);
            if (!ok) err = Marshal.GetLastWin32Error();
        }
        else if (e == 997)
        {
            uint w = WaitForSingleObject(ev, (uint)timeoutMs);
            if (w == 0)
            {
                ok = GetOverlappedResult(h, ov, out xfer, false);
                if (!ok) err = Marshal.GetLastWin32Error();
            }
            else
            {
                err = (w == 258) ? 1460 : (int)w;
                CancelIoEx(h, ov);
                uint x2;
                GetOverlappedResult(h, ov, out x2, true);
                ok = false;
            }
        }
        else err = e;
        if (ok) { data = new byte[xfer]; Marshal.Copy(buf, data, 0, (int)xfer); }
        Marshal.FreeHGlobal(ov); CloseHandle(ev); Marshal.FreeHGlobal(buf);
        return ok;
    }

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
        if (ok)
        {
            ok = GetOverlappedResult(h, ov, out xfer, false);
        }
        else if (e == 997)
        {
            uint w = WaitForSingleObject(ev, (uint)timeoutMs);
            if (w == 0) ok = GetOverlappedResult(h, ov, out xfer, false);
            else
            {
                CancelIoEx(h, ov);
                uint x2;
                GetOverlappedResult(h, ov, out x2, true);
                ok = false;
            }
        }
        Marshal.FreeHGlobal(ov);
        CloseHandle(ev);
        Marshal.FreeHGlobal(buf);
        return ok && xfer == (uint)len;
    }

    static void MemWrite(uint addr, byte[] data)
    {
        byte[] saddr = new byte[5];
        for (int i = 0; i < 4; i++) saddr[i] = (byte)((addr >> (8 * i + 1)) & 0xFF);
        saddr[4] = 0;
        int len = data.Length;
        byte[] slen = new byte[4];
        for (int i = 0; i < 3; i++) slen[i] = (byte)((len >> (8 * i + 1)) & 0xFF);
        slen[3] = 0;
        CmdOut(0x00f0, 0, saddr);
        CmdOut(0x00f3, 0, slen);
        if (!BulkWrite(data, 5000)) Log("  memory write bulk failed at 0x" + addr.ToString("X"));
    }

    static void RampUpload(int addr, int len, int start, int end)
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
        MemWrite((uint)addr, cve);
    }

    static readonly byte[] dd_param_300 = new byte[] {
        0xc0, 0x1f, 0xf0, 0x01, 0x00, 0x60, 0x00, 0x00,
        0x00, 0x0e, 0x00, 0x00, 0xc0, 0xff, 0xff, 0x3f,
        0xc0, 0xcc, 0xcc, 0x0c, 0x00, 0x00, 0x3c, 0x00,
        0x80, 0x87, 0x87, 0x07, 0xe0, 0x1d, 0x06, 0x04,
        0x14, 0x1d, 0x06, 0x18, 0x1d, 0x06, 0x01, 0x18,
        0xf0, 0x00, 0x26, 0x90, 0xc0, 0x1f, 0xf0, 0x01,
        0x00, 0xe0, 0x0f, 0x3e, 0x10, 0x04, 0x40, 0x9a,
        0x62, 0x07, 0x9e };

    static void UploadGammaIdentity()
    {
        byte[] gd = new byte[0x2000];
        for (int i = 0; i < gd.Length; i++) gd[i] = (byte)((i * 256) / 0x2000);
        MemWrite(0x010000, gd);
        MemWrite(0x110000, gd);
        MemWrite(0x012000, gd);
        MemWrite(0x112000, gd);
        MemWrite(0x014000, gd);
        MemWrite(0x114000, gd);
    }

    static void UploadNullShading()
    {
        byte[] shd = new byte[0xf000];
        MemWrite(0x100000, shd);
        for (uint addr = 0xff40; addr <= 0xff45; addr++) WriteByteReg(addr, 0xff);
        for (uint addr = 0xff46; addr <= 0xff58; addr++) WriteByteReg(addr, 0x00);
        WriteByteReg(0xff4f, 2);
    }

    static void SetupScanTables(int dpi, int exp)
    {
        int res, strideLen, stride1, stride2;
        if (dpi == 150) { res = 300; strideLen = 16; stride1 = 8; stride2 = 1; }
        else { res = 300; strideLen = 16; stride1 = 4; stride2 = 1; }
        byte[] param = new byte[512];
        byte[] src = (res <= 300) ? dd_param_300 : dd_param_300;
        Array.Copy(src, param, src.Length);
        param[0x01c0] = (byte)(strideLen - 1);
        for (int i = 0; i < strideLen; i++)
        {
            if (i % stride1 == 0) param[0x100 + i] = 1;
            if (i % stride2 == 0) param[0x180 + i] = 1;
        }
        MemWrite(0xf900, param);
        RampUpload(0xDD00, 256, 925, exp);
        RampUpload(0xE500, 256, exp, exp);
        RampUpload(0xF100, 512, 600, exp);
        byte[] curves = new byte[] { 0x00, 0xFF, 0x00, 0xFF, 0x01, 0xFF, 0x01, 0xFF, 0x03, 0xFF, 0x00 };
        CmdOut(0x002b, 8, curves);
        CmdOut(0x0029, 0, new byte[] { 0x00, 0x00, 0x00, 0x00, 0x00 });
    }

    static int GetLinePos()
    {
        byte[] st = Status(6);
        if (st.Length < 4) return -1;
        return (st[2] << 8) | st[3];
    }

    static byte ReadByteReg(uint addr)
    {
        byte[] d = new byte[1];
        int ret;
        Vendor(0x00e1, addr, 0x0c, 0xC0, true, d, out ret);
        return d[0];
    }

    static void WriteByteReg(uint addr, byte val)
    {
        byte[] d = new byte[] { val, 0 };
        int ret;
        Vendor(0x00e0, addr, 0x04, 0x40, false, d, out ret);
    }

    static void SetAfe(byte offR, byte offG, byte offB, byte gainR, byte gainG, byte gainB)
    {
        CmdOut(0x00d0, 0x20, new byte[] { 0, offR, 0 });
        CmdOut(0x00d0, 0x21, new byte[] { 0, offG, 0 });
        CmdOut(0x00d0, 0x22, new byte[] { 0, offB, 0 });
        CmdOut(0x00d0, 0x28, new byte[] { 0, gainR, 0 });
        CmdOut(0x00d0, 0x29, new byte[] { 0, gainG, 0 });
        CmdOut(0x00d0, 0x2a, new byte[] { 0, gainB, 0 });
    }

    static void InitLamp(int warmupMs)
    {
        WriteByteReg(0xFFB0, (byte)(ReadByteReg(0xFFB0) | 0x8C));
        WriteByteReg(0xFFB1, (byte)((ReadByteReg(0xFFB1) & 0x7F) | 0x0C));
        WriteByteReg(0xFFBF, (byte)(ReadByteReg(0xFFBF) & 0xF3));
        CmdOut(0x002B, 0, new byte[] { 0xA0, 0x00 });
        Thread.Sleep(warmupMs);
    }

    static void StopAndHome()
    {
        if (h == new IntPtr(-1)) return;
        CmdOut(0x0070, 0, new byte[] { 0x00 });
        Thread.Sleep(200);
        int pos = GetLinePos();
        Log("  current line=" + pos);
        if (pos > 0)
        {
            int dist = Math.Min(pos, 0xFFFF);
            byte[] cmd = new byte[] { 0, (byte)((dist >> 8) & 0xFF), (byte)(dist & 0xFF), 2, 0 };
            CmdOut(0x0024, 0, cmd);
            for (int i = 0; i < 900; i++)
            {
                Thread.Sleep(100);
                int p = GetLinePos();
                if (p >= 0 && p <= 2) break;
            }
            Log("  home line=" + GetLinePos());
        }
    }

    static void WriteBmp(string path, byte[] rgb, int width, int height)
    {
        int rowStride = ((width * 3 + 3) / 4) * 4;
        int imageSize = rowStride * height;
        int fileSize = 54 + imageSize;
        using (FileStream fs = new FileStream(path, FileMode.Create, FileAccess.Write))
        using (BinaryWriter bw = new BinaryWriter(fs))
        {
            bw.Write((byte)'B'); bw.Write((byte)'M');
            bw.Write(fileSize);
            bw.Write((short)0); bw.Write((short)0);
            bw.Write(54);
            bw.Write(40);
            bw.Write(width);
            bw.Write(height);
            bw.Write((short)1);
            bw.Write((short)24);
            bw.Write(0);
            bw.Write(imageSize);
            bw.Write(2835);
            bw.Write(2835);
            bw.Write(0);
            bw.Write(0);
            byte[] row = new byte[rowStride];
            for (int y = height - 1; y >= 0; y--)
            {
                int srcRow = y * width * 3;
                int planeR = srcRow;
                int planeG = srcRow + width;
                int planeB = srcRow + 2 * width;
                int dst = 0;
                for (int x = 0; x < width; x++)
                {
                    row[dst++] = rgb[planeB + x];
                    row[dst++] = rgb[planeG + x];
                    row[dst++] = rgb[planeR + x];
                }
                for (int p = width * 3; p < rowStride; p++) row[p] = 0;
                bw.Write(row, 0, rowStride);
            }
        }
    }

    static void Main(string[] args)
    {
        string outPath = null;
        int dpi = 150;
        int width = 1276;
        int lines = 1720;
        int row = 306;
        int warmupMs = 800;
        for (int i = 0; i < args.Length; i++)
        {
            string a = args[i];
            if (a == "--dpi" && i + 1 < args.Length) { dpi = int.Parse(args[++i], CultureInfo.InvariantCulture); }
            else if (a == "--width" && i + 1 < args.Length) { width = int.Parse(args[++i], CultureInfo.InvariantCulture); }
            else if (a == "--lines" && i + 1 < args.Length) { lines = int.Parse(args[++i], CultureInfo.InvariantCulture); }
            else if (a == "--row" && i + 1 < args.Length) { row = int.Parse(args[++i], CultureInfo.InvariantCulture); }
            else if (a == "--warmup" && i + 1 < args.Length) { warmupMs = int.Parse(args[++i], CultureInfo.InvariantCulture); }
            else if (outPath == null && !a.StartsWith("--")) { outPath = a; }
        }
        if (outPath == null)
        {
            string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyPictures), "Scans");
            Directory.CreateDirectory(dir);
            outPath = Path.Combine(dir, "scan-" + DateTime.Now.ToString("yyyyMMdd-HHmmss") + ".bmp");
        }
        if (width <= 0 || lines <= 0 || (dpi != 150 && dpi != 300))
        {
            Log("Usage: CanonScan.exe [output.bmp] [--dpi 150|300] [--width px] [--lines n] [--row n] [--warmup ms]");
            Environment.ExitCode = 2;
            return;
        }
        int exp, speed, ccdRes, motv = 0x20;
        if (dpi == 150) { exp = 208; speed = 0; ccdRes = 300; }
        else { exp = 416; speed = 4; ccdRes = 300; }
        int colorCode = 3;
        string cEnv = Environment.GetEnvironmentVariable("CANON_C");
        if (!string.IsNullOrEmpty(cEnv)) colorCode = int.Parse(cEnv, CultureInfo.InvariantCulture);

        int openPort = -1;
        for (int p = 0; p < 16; p++)
        {
            h = CreateFileW(@"\\.\Usbscan" + p, GENERIC_READ | GENERIC_WRITE, 3, IntPtr.Zero, OPEN_EXISTING, FILE_FLAG_OVERLAPPED, IntPtr.Zero);
            if (h != new IntPtr(-1)) { openPort = p; break; }
        }
        if (h == new IntPtr(-1)) { Log("Cannot open scanner device Usbscan0-15 (err=" + Marshal.GetLastWin32Error() + ")"); Environment.ExitCode = 1; return; }
        Log("Opened Usbscan" + openPort);
        bool success = false;
        try
        {
            Log("Preparing scanner...");
            StopAndHome();
            InitLamp(warmupMs);
            byte[] afe = new byte[] { 0x60, 0x60, 0x60, 0xF0, 0xD2, 0xD7 };
            string afeEnv = Environment.GetEnvironmentVariable("CANON_AFE");
            if (!string.IsNullOrEmpty(afeEnv))
            {
                string[] parts = afeEnv.Split(',');
                if (parts.Length == 6)
                    for (int i = 0; i < 6; i++) afe[i] = byte.Parse(parts[i].Trim(), NumberStyles.HexNumber, CultureInfo.InvariantCulture);
            }
            SetAfe(afe[0], afe[1], afe[2], afe[3], afe[4], afe[5]);
            UploadGammaIdentity();
            UploadNullShading();
            SetupScanTables(dpi, exp);

            byte[] cmd = new byte[29];
            cmd[0] = (byte)(exp & 0xFF); cmd[1] = (byte)((exp >> 8) & 0xFF);
            cmd[2] = (byte)(dpi & 0xFF); cmd[3] = (byte)((dpi >> 8) & 0xFF);
            cmd[4] = (byte)colorCode;
            cmd[5] = 0x40;
            cmd[6] = 0x01;
            cmd[7] = 0xE3;
            int btxl = width / 2;
            cmd[8] = (byte)(btxl & 0xFF); cmd[9] = (byte)((btxl >> 8) & 0xFF);
            cmd[10] = 0; cmd[11] = 0;
            cmd[12] = (byte)(row & 0xFF); cmd[13] = (byte)((row >> 8) & 0xFF);
            int wid = width * 1200 / dpi;
            cmd[14] = (byte)(wid & 0xFF); cmd[15] = (byte)((wid >> 8) & 0xFF);
            cmd[16] = 0x00; cmd[17] = 0x00;
            cmd[18] = (byte)speed;
            cmd[19] = 0x00;
            cmd[20] = 0x00; cmd[21] = 0x00;
            cmd[22] = (byte)(lines & 0xFF); cmd[23] = (byte)((lines >> 8) & 0xFF);
            cmd[24] = (byte)(ccdRes & 0xFF); cmd[25] = (byte)((ccdRes >> 8) & 0xFF);
            cmd[26] = (byte)motv;
            cmd[27] = 0; cmd[28] = 0;
            Log("Scanning " + width + " x " + lines + " pixels at " + dpi + " dpi (color)...");
            if (!CmdOut(0x0030, 0, cmd)) throw new Exception("Failed to start scan command.");

            int bytesPerLine = (colorCode == 3) ? width * 3 : width;
            long expected = (long)lines * bytesPerLine;
            MemoryStream ms = new MemoryStream((int)expected);
            const int maxChunk = 144384;
            DateTime t0 = DateTime.Now;
            while (ms.Length < expected)
            {
                int take = (int)Math.Min(maxChunk, expected - ms.Length);
                byte[] d; int err;
                if (!BulkRead(take, 5000, out d, out err) || d.Length != take)
                    throw new Exception("Scan data read failed at byte " + ms.Length + " of " + expected + " (err=" + err + ", got=" + d.Length + ").");
                ms.Write(d, 0, d.Length);
                int pct = (int)(ms.Length * 100 / expected);
                if (pct / 10 != (ms.Length - d.Length) * 100 / expected / 10) Console.WriteLine("  " + pct + "%");
            }
            double secs = (DateTime.Now - t0).TotalSeconds;
            Log("Scan captured " + ms.Length + " bytes in " + secs.ToString("0.0", CultureInfo.InvariantCulture) + "s.");
            string rawOut = Environment.GetEnvironmentVariable("CANON_RAW");
            if (!string.IsNullOrEmpty(rawOut)) File.WriteAllBytes(rawOut, ms.ToArray());
            if (colorCode == 3) WriteBmp(outPath, ms.ToArray(), width, lines);
            success = true;
            Log("Saved: " + outPath);
        }
        catch (Exception ex)
        {
            Log("ERROR: " + ex.Message);
            Environment.ExitCode = 1;
        }
        finally
        {
            try { StopAndHome(); } catch { }
            if (h != new IntPtr(-1)) CloseHandle(h);
        }
        if (!success && Environment.ExitCode == 0) Environment.ExitCode = 1;
    }
}
