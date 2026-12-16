// Copyright (C) 2026 rughinnit
// SPDX-License-Identifier: GPL-2.0-or-later

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

namespace TwainDirectHost
{
    [StructLayout(LayoutKind.Sequential, Pack = 2)]
    public unsafe struct TW_VERSION
    {
        public ushort MajorNum;
        public ushort MinorNum;
        public ushort Language;
        public ushort Country;
        public fixed byte Info[34];
    }

    [StructLayout(LayoutKind.Sequential, Pack = 2)]
    public unsafe struct TW_IDENTITY
    {
        public uint Id;
        public TW_VERSION Version;
        public ushort ProtocolMajor;
        public ushort ProtocolMinor;
        public uint SupportedGroups;
        public fixed byte Manufacturer[34];
        public fixed byte ProductFamily[34];
        public fixed byte ProductName[34];
    }

    [StructLayout(LayoutKind.Sequential, Pack = 2)]
    public struct TW_STATUS
    {
        public ushort ConditionCode;
        public ushort Data;
    }

    [StructLayout(LayoutKind.Sequential, Pack = 2)]
    public struct TW_CAPABILITY
    {
        public ushort Cap;
        public ushort ConType;
        public IntPtr hContainer;
    }

    [StructLayout(LayoutKind.Sequential, Pack = 2)]
    public struct TW_ONEVALUE
    {
        public ushort ItemType;
        public uint Item;
    }

    [StructLayout(LayoutKind.Sequential, Pack = 2)]
    public struct TW_RANGE
    {
        public ushort ItemType;
        public uint MinValue;
        public uint MaxValue;
        public uint StepSize;
        public uint DefaultValue;
        public uint CurrentValue;
    }

    [StructLayout(LayoutKind.Sequential, Pack = 2)]
    public struct TW_USERINTERFACE
    {
        public ushort ShowUI;
        public ushort ModalUI;
        public IntPtr hParent;
    }

    [StructLayout(LayoutKind.Sequential, Pack = 2)]
    public struct TW_PENDINGXFERS
    {
        public ushort Count;
        public uint EOJ;
    }

    [StructLayout(LayoutKind.Sequential, Pack = 2)]
    public unsafe struct TW_SETUPFILEXFER
    {
        public fixed byte FileName[256];
        public ushort Format;
        public short VRefNum;
    }

    [StructLayout(LayoutKind.Sequential, Pack = 2)]
    public struct TW_SETUPMEMXFER
    {
        public uint MinBufSize;
        public uint MaxBufSize;
        public uint Preferred;
    }

    [StructLayout(LayoutKind.Sequential, Pack = 2)]
    public struct TW_FIX32
    {
        public short Whole;
        public ushort Frac;
    }

    [StructLayout(LayoutKind.Sequential, Pack = 2)]
    public unsafe struct TW_IMAGEINFO
    {
        public TW_FIX32 XResolution;
        public TW_FIX32 YResolution;
        public int ImageWidth;
        public int ImageLength;
        public short SamplesPerPixel;
        public fixed short BitsPerSample[8];
        public short BitsPerPixel;
        public ushort Planar;
        public short PixelType;
        public ushort Compression;
    }

    [StructLayout(LayoutKind.Sequential, Pack = 2)]
    public struct TW_MEMORY
    {
        public uint Flags;
        public uint Length;
        public IntPtr TheMem;
    }

    [StructLayout(LayoutKind.Sequential, Pack = 2)]
    public struct TW_IMAGEMEMXFER
    {
        public ushort Compression;
        public uint BytesPerRow;
        public uint Columns;
        public uint Rows;
        public uint XOffset;
        public uint YOffset;
        public uint BytesWritten;
        public TW_MEMORY Memory;
    }

    [StructLayout(LayoutKind.Sequential, Pack = 2)]
    public struct TW_EVENT
    {
        public IntPtr pEvent;
        public ushort TWMessage;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct MSG
    {
        public IntPtr hwnd;
        public uint message;
        public IntPtr wParam;
        public IntPtr lParam;
        public uint time;
        public int ptX;
        public int ptY;
    }

    public static unsafe class Program
    {
        // Data groups
        const uint DG_CONTROL = 0x0001;
        const uint DG_IMAGE = 0x0002;
        const uint DG_AUDIO = 0x0004;

        // Data argument types
        const ushort DAT_NULL = 0x0000;
        const ushort DAT_CAPABILITY = 0x0001;
        const ushort DAT_EVENT = 0x0002;
        const ushort DAT_IDENTITY = 0x0003;
        const ushort DAT_PARENT = 0x0004;
        const ushort DAT_PENDINGXFERS = 0x0005;
        const ushort DAT_SETUPMEMXFER = 0x0006;
        const ushort DAT_SETUPFILEXFER = 0x0007;
        const ushort DAT_STATUS = 0x0008;
        const ushort DAT_USERINTERFACE = 0x0009;
        const ushort DAT_IMAGEINFO = 0x0101;
        const ushort DAT_IMAGEMEMXFER = 0x0103;
        const ushort DAT_IMAGENATIVEXFER = 0x0104;
        const ushort DAT_IMAGEFILEXFER = 0x0105;

        // Messages
        const ushort MSG_NULL = 0x0000;
        const ushort MSG_GET = 0x0001;
        const ushort MSG_GETFIRST = 0x0004;
        const ushort MSG_GETNEXT = 0x0005;
        const ushort MSG_SET = 0x0006;
        const ushort MSG_RESET = 0x0007;
        const ushort MSG_QUERYSUPPORT = 0x0008;
        const ushort MSG_XFERREADY = 0x0101;
        const ushort MSG_CLOSEDSREQ = 0x0102;
        const ushort MSG_CLOSEDSOK = 0x0103;
        const ushort MSG_DEVICEEVENT = 0x0104;
        const ushort MSG_OPENDSM = 0x0301;
        const ushort MSG_CLOSEDSM = 0x0302;
        const ushort MSG_OPENDS = 0x0401;
        const ushort MSG_CLOSEDS = 0x0402;
        const ushort MSG_DISABLEDS = 0x0501;
        const ushort MSG_ENABLEDS = 0x0502;
        const ushort MSG_ENABLEDSUIONLY = 0x0503;
        const ushort MSG_PROCESSEVENT = 0x0601;
        const ushort MSG_ENDXFER = 0x0701;

        // Return codes
        const ushort TWRC_SUCCESS = 0;
        const ushort TWRC_FAILURE = 1;
        const ushort TWRC_CHECKSTATUS = 2;
        const ushort TWRC_CANCEL = 3;
        const ushort TWRC_DSEVENT = 4;
        const ushort TWRC_NOTDSEVENT = 5;
        const ushort TWRC_XFERDONE = 6;
        const ushort TWRC_ENDOFLIST = 7;
        const ushort TWRC_INFONOTSUPPORTED = 8;
        const ushort TWRC_DATANOTAVAILABLE = 9;
        const ushort TWRC_BUSY = 10;
        const ushort TWRC_SCANNERLOCKED = 11;

        // Container types
        const ushort TWON_ARRAY = 3;
        const ushort TWON_ENUMERATION = 4;
        const ushort TWON_ONEVALUE = 5;
        const ushort TWON_RANGE = 6;

        // Item types
        const ushort TWTY_INT8 = 0x0000;
        const ushort TWTY_INT16 = 0x0001;
        const ushort TWTY_INT32 = 0x0002;
        const ushort TWTY_UINT8 = 0x0003;
        const ushort TWTY_UINT16 = 0x0004;
        const ushort TWTY_UINT32 = 0x0005;
        const ushort TWTY_BOOL = 0x0006;
        const ushort TWTY_FIX32 = 0x0007;
        const ushort TWTY_STR32 = 0x0009;

        // Capabilities
        const ushort CAP_XFERCOUNT = 0x0001;
        const ushort ICAP_COMPRESSION = 0x0100;
        const ushort ICAP_PIXELTYPE = 0x0101;
        const ushort ICAP_UNITS = 0x0102;
        const ushort ICAP_XFERMECH = 0x0103;
        const ushort CAP_UICONTROLLABLE = 0x100e;
        const ushort CAP_DEVICEONLINE = 0x100f;
        const ushort CAP_ENABLEDSUIONLY = 0x1014;
        const ushort CAP_SUPPORTEDCAPS = 0x1005;
        const ushort ICAP_BITDEPTH = 0x112b;
        const ushort ICAP_PLANARCHUNKY = 0x1120;
        const ushort ICAP_XRESOLUTION = 0x1118;
        const ushort ICAP_YRESOLUTION = 0x1119;
        const ushort ICAP_BITORDER = 0x111c;
        const ushort ICAP_IMAGEFILEFORMAT = 0x110c;

        [DllImport("twain_32.dll", EntryPoint = "DSM_Entry", CallingConvention = CallingConvention.StdCall)]
        static extern ushort DSM_Entry(IntPtr pOrigin, IntPtr pDest, uint dg, ushort dat, ushort msg, IntPtr pData);

        [DllImport("kernel32.dll")]
        static extern IntPtr GlobalLock(IntPtr hMem);

        [DllImport("kernel32.dll")]
        static extern bool GlobalUnlock(IntPtr hMem);

        [DllImport("kernel32.dll")]
        static extern IntPtr GlobalFree(IntPtr hMem);

        [DllImport("kernel32.dll")]
        static extern IntPtr GetConsoleWindow();

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        static extern IntPtr CreateWindowExW(uint exStyle, string className, string windowName, uint style, int x, int y, int w, int h, IntPtr parent, IntPtr menu, IntPtr instance, IntPtr param);

        [DllImport("user32.dll")]
        static extern bool DestroyWindow(IntPtr hwnd);

        [DllImport("kernel32.dll", SetLastError = true)]
        static extern bool VirtualProtect(IntPtr addr, UIntPtr size, uint newProt, out uint oldProt);

        [DllImport("kernel32.dll", SetLastError = true)]
        static extern bool FlushInstructionCache(IntPtr h, IntPtr addr, UIntPtr size);

        [DllImport("kernel32.dll")]
        static extern IntPtr GetCurrentProcess();

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern bool SetDllDirectoryW(string path);

        [DllImport("ole32.dll")]
        static extern int CoInitializeEx(IntPtr pvReserved, uint dwCoInit);

        [DllImport("ole32.dll")]
        static extern void CoUninitialize();

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern IntPtr LoadLibraryW(string path);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        static extern bool PeekMessageW(out MSG lpMsg, IntPtr hWnd, uint wMsgFilterMin, uint wMsgFilterMax, uint wRemoveMsg);

        [DllImport("user32.dll")]
        static extern bool TranslateMessage(ref MSG lpMsg);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        static extern IntPtr DispatchMessageW(ref MSG lpMsg);

        [DllImport("kernel32.dll", SetLastError = true)]
        static extern IntPtr GlobalAlloc(uint uFlags, UIntPtr dwBytes);

        [DllImport("kernel32.dll", SetLastError = true)]
        static extern UIntPtr GlobalSize(IntPtr hMem);

        static bool PatchStiLockRpc()
        {
            IntPtr hSti = LoadLibraryW("sti.dll");
            if (hSti == IntPtr.Zero) hSti = GetModuleHandle("sti.dll");
            if (hSti == IntPtr.Zero) return false;
            IntPtr fn = new IntPtr(hSti.ToInt64() + 0x2A67C);
            // sanity check first two bytes of RpcStiApiLockDevice: push 0x10
            byte b0 = Marshal.ReadByte(fn, 0);
            byte b1 = Marshal.ReadByte(fn, 1);
            if (b0 != 0x6A || b1 != 0x10) return false;
            byte[] stub = new byte[] { 0x31, 0xC0, 0xC2, 0x04, 0x00 }; // xor eax,eax; ret 4
            uint oldProt;
            if (!VirtualProtect(fn, (UIntPtr)stub.Length, 0x40, out oldProt)) return false;
            Marshal.Copy(stub, 0, fn, stub.Length);
            FlushInstructionCache(GetCurrentProcess(), fn, (UIntPtr)stub.Length);
            uint ignored;
            VirtualProtect(fn, (UIntPtr)stub.Length, oldProt, out ignored);
            return true;
        }

        static bool PatchIsWow64Process()
        {
            IntPtr fn = GetProcAddress(GetModuleHandle("kernel32.dll"), "IsWow64Process");
            if (fn == IntPtr.Zero) return false;
            byte[] stub = new byte[] { 0x8B, 0x4C, 0x24, 0x08, 0xC7, 0x01, 0x00, 0x00, 0x00, 0x00, 0xB8, 0x01, 0x00, 0x00, 0x00, 0xC2, 0x08, 0x00 };
            uint oldProt;
            if (!VirtualProtect(fn, (UIntPtr)stub.Length, 0x40, out oldProt)) return false;
            Marshal.Copy(stub, 0, fn, stub.Length);
            FlushInstructionCache(GetCurrentProcess(), fn, (UIntPtr)stub.Length);
            uint ignored;
            VirtualProtect(fn, (UIntPtr)stub.Length, oldProt, out ignored);
            return true;
        }

        static StreamWriter logWriter;
        static string logPath;
        static readonly object logLock = new object();

        static void Log(string s)
        {
            string line = DateTime.Now.ToString("HH:mm:ss.fff") + " " + s;
            lock (logLock)
            {
                Console.WriteLine(line);
                if (logWriter != null)
                {
                    logWriter.WriteLine(line);
                    logWriter.Flush();
                }
            }
        }

        static void LogHook(string s)
        {
            string line = DateTime.Now.ToString("HH:mm:ss.fff") + " [CNQL] " + s;
            lock (logLock)
            {
                Console.WriteLine(line);
                if (logWriter != null)
                {
                    logWriter.WriteLine(line);
                    logWriter.Flush();
                }
            }
        }

        [UnmanagedFunctionPointer(CallingConvention.StdCall, CharSet = CharSet.Ansi, SetLastError = true)]
        delegate IntPtr CreateFileADelegate(string lpFileName, uint dwDesiredAccess, uint dwShareMode, IntPtr lpSecurityAttributes, uint dwCreationDisposition, uint dwFlagsAndAttributes, IntPtr hTemplateFile);
        [UnmanagedFunctionPointer(CallingConvention.StdCall, SetLastError = true)]
        delegate bool DeviceIoControlDelegate(IntPtr hDevice, uint dwIoControlCode, IntPtr lpInBuffer, uint nInBufferSize, IntPtr lpOutBuffer, uint nOutBufferSize, out uint lpBytesReturned, IntPtr lpOverlapped);
        [UnmanagedFunctionPointer(CallingConvention.StdCall, SetLastError = true)]
        delegate bool ReadFileDelegate(IntPtr hFile, IntPtr lpBuffer, uint nNumberOfBytesToRead, out uint lpNumberOfBytesRead, IntPtr lpOverlapped);
        [UnmanagedFunctionPointer(CallingConvention.StdCall, SetLastError = true)]
        delegate bool WriteFileDelegate(IntPtr hFile, IntPtr lpBuffer, uint nNumberOfBytesToWrite, out uint lpNumberOfBytesWritten, IntPtr lpOverlapped);
        [UnmanagedFunctionPointer(CallingConvention.StdCall, SetLastError = true)]
        delegate bool GetOverlappedResultDelegate(IntPtr hFile, IntPtr lpOverlapped, out uint lpNumberOfBytesTransferred, bool bWait);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        delegate uint GetLastErrorDelegate();

        [DllImport("kernel32.dll", EntryPoint = "CreateFileA", CharSet = CharSet.Ansi, SetLastError = true)]
        static extern IntPtr RealCreateFileA(string lpFileName, uint dwDesiredAccess, uint dwShareMode, IntPtr lpSecurityAttributes, uint dwCreationDisposition, uint dwFlagsAndAttributes, IntPtr hTemplateFile);
        [DllImport("kernel32.dll", EntryPoint = "DeviceIoControl", SetLastError = true)]
        static extern bool RealDeviceIoControl(IntPtr hDevice, uint dwIoControlCode, IntPtr lpInBuffer, uint nInBufferSize, IntPtr lpOutBuffer, uint nOutBufferSize, out uint lpBytesReturned, IntPtr lpOverlapped);
        [DllImport("kernel32.dll", EntryPoint = "ReadFile", SetLastError = true)]
        static extern bool RealReadFile(IntPtr hFile, IntPtr lpBuffer, uint nNumberOfBytesToRead, out uint lpNumberOfBytesRead, IntPtr lpOverlapped);
        [DllImport("kernel32.dll", EntryPoint = "WriteFile", SetLastError = true)]
        static extern bool RealWriteFile(IntPtr hFile, IntPtr lpBuffer, uint nNumberOfBytesToWrite, out uint lpNumberOfBytesWritten, IntPtr lpOverlapped);
        [DllImport("kernel32.dll", EntryPoint = "GetOverlappedResult", SetLastError = true)]
        static extern bool RealGetOverlappedResult(IntPtr hFile, IntPtr lpOverlapped, out uint lpNumberOfBytesTransferred, bool bWait);
        [DllImport("kernel32.dll", EntryPoint = "GetLastError")]
        static extern uint RealGetLastError();
        [DllImport("kernel32.dll", EntryPoint = "SetLastError")]
        static extern void Win32SetLastError(uint dwErrCode);

        static CreateFileADelegate hookCreateFileA;
        static DeviceIoControlDelegate hookDeviceIoControl;
        static ReadFileDelegate hookReadFile;
        static WriteFileDelegate hookWriteFile;
        static GetOverlappedResultDelegate hookGetOverlappedResult;
        static GetLastErrorDelegate hookGetLastError;
        static IntPtr pendingCalReadBuf = IntPtr.Zero;
        static uint pendingCalReadSize = 0;
        static int calReadSeq = 0;
        static int mask09 = InitMask09();
        static int InitMask09()
        {
            string s = Environment.GetEnvironmentVariable("CANON_MASK09");
            int v;
            if (!string.IsNullOrEmpty(s) && int.TryParse(s, System.Globalization.NumberStyles.HexNumber, System.Globalization.CultureInfo.InvariantCulture, out v)) return v & 0xFF;
            return -1;
        }

        static IntPtr HookCreateFileA(string lpFileName, uint dwDesiredAccess, uint dwShareMode, IntPtr lpSecurityAttributes, uint dwCreationDisposition, uint dwFlagsAndAttributes, IntPtr hTemplateFile)
        {
            IntPtr r = RealCreateFileA(lpFileName, dwDesiredAccess, dwShareMode, lpSecurityAttributes, dwCreationDisposition, dwFlagsAndAttributes, hTemplateFile);
            int err = Marshal.GetLastWin32Error();
            LogHook("CreateFileA(\"" + lpFileName + "\", access=0x" + dwDesiredAccess.ToString("X8") + ", share=" + dwShareMode + ", disp=" + dwCreationDisposition + ", flags=0x" + dwFlagsAndAttributes.ToString("X") + ") -> 0x" + r.ToInt64().ToString("X") + " err=" + err);
            Win32SetLastError((uint)err);
            return r;
        }

        static string HexBytes(IntPtr p, int n)
        {
            if (p == IntPtr.Zero || n <= 0) return "";
            n = Math.Min(n, 32);
            byte[] b = new byte[n];
            Marshal.Copy(p, b, 0, n);
            return BitConverter.ToString(b);
        }

        static bool HookDeviceIoControl(IntPtr hDevice, uint dwIoControlCode, IntPtr lpInBuffer, uint nInBufferSize, IntPtr lpOutBuffer, uint nOutBufferSize, out uint lpBytesReturned, IntPtr lpOverlapped)
        {
            string pre = "";
            uint uOffset = 0, uLength = 0, uIndex = 0;
            IntPtr pbyData = IntPtr.Zero;
            if (nInBufferSize >= 16 && lpInBuffer != IntPtr.Zero)
            {
                uOffset = (uint)Marshal.ReadInt32(lpInBuffer, 0);
                uLength = (uint)Marshal.ReadInt32(lpInBuffer, 4);
                pbyData = Marshal.ReadIntPtr(lpInBuffer, 8);
                uIndex = (uint)Marshal.ReadInt32(lpInBuffer, 12);
                if ((dwIoControlCode & 0x3FFF) == 0x2010) // WRITE_REGISTERS
                    pre = " WRITE_REG off=0x" + uOffset.ToString("X") + " idx=0x" + uIndex.ToString("X") + " data=" + HexBytes(pbyData, (int)uLength);
                else if ((dwIoControlCode & 0x3FFF) == 0x200C) // READ_REGISTERS
                    pre = " READ_REG off=0x" + uOffset.ToString("X") + " idx=0x" + uIndex.ToString("X") + " len=" + uLength;
                else
                    pre = " IO_BLOCK off=0x" + uOffset.ToString("X8") + " len=" + uLength + " idx=0x" + uIndex.ToString("X8");
            }
            bool ok = RealDeviceIoControl(hDevice, dwIoControlCode, lpInBuffer, nInBufferSize, lpOutBuffer, nOutBufferSize, out lpBytesReturned, lpOverlapped);
            int err = Marshal.GetLastWin32Error();
            string maskNote = "";
            if (ok && (dwIoControlCode & 0x3FFF) == 0x200C && uOffset == 0x40 && uIndex == 0 && uLength == 2)
            {
                byte b0 = lpOutBuffer != IntPtr.Zero ? Marshal.ReadByte(lpOutBuffer, 0) : (byte)0;
                if (b0 != 0x09 && pbyData != IntPtr.Zero) { try { b0 = Marshal.ReadByte(pbyData, 0); } catch { } }
                if (b0 == 0x09 && mask09 >= 0)
                {
                    if (lpOutBuffer != IntPtr.Zero) Marshal.WriteByte(lpOutBuffer, 0, (byte)mask09);
                    if (pbyData != IntPtr.Zero) { try { Marshal.WriteByte(pbyData, 0, (byte)mask09); } catch { } }
                    maskNote = " [MASKED 09->" + mask09.ToString("X2") + "]";
                }
            }
            string post = "";
            if (ok && nOutBufferSize > 5 && lpOutBuffer != IntPtr.Zero)
                post = " out6=" + HexBytes(lpOutBuffer, 6);
            else if (ok && nOutBufferSize > 0 && lpOutBuffer != IntPtr.Zero)
                post = " out=" + HexBytes(lpOutBuffer, (int)Math.Min(nOutBufferSize, lpBytesReturned));
            post += maskNote;
            LogHook("DeviceIoControl(h=0x" + hDevice.ToInt64().ToString("X") + ", code=0x" + dwIoControlCode.ToString("X8") + ", inSize=" + nInBufferSize + ", outSize=" + nOutBufferSize + pre + ") -> " + ok + " ret=" + lpBytesReturned + " err=" + err + post);
            Win32SetLastError((uint)err);
            return ok;
        }

        static bool HookReadFile(IntPtr hFile, IntPtr lpBuffer, uint nNumberOfBytesToRead, out uint lpNumberOfBytesRead, IntPtr lpOverlapped)
        {
            bool ok = RealReadFile(hFile, lpBuffer, nNumberOfBytesToRead, out lpNumberOfBytesRead, lpOverlapped);
            int err = Marshal.GetLastWin32Error();
            if (lpBuffer != IntPtr.Zero && (nNumberOfBytesToRead == 15360 || nNumberOfBytesToRead == 144384 || nNumberOfBytesToRead == 30720)) { pendingCalReadBuf = lpBuffer; pendingCalReadSize = nNumberOfBytesToRead; }
            LogHook("ReadFile(h=0x" + hFile.ToInt64().ToString("X") + ", want=" + nNumberOfBytesToRead + ") -> " + ok + " got=" + lpNumberOfBytesRead + " err=" + err);
            Win32SetLastError((uint)err);
            return ok;
        }

        static bool HookWriteFile(IntPtr hFile, IntPtr lpBuffer, uint nNumberOfBytesToWrite, out uint lpNumberOfBytesWritten, IntPtr lpOverlapped)
        {
            bool ok = RealWriteFile(hFile, lpBuffer, nNumberOfBytesToWrite, out lpNumberOfBytesWritten, lpOverlapped);
            int err = Marshal.GetLastWin32Error();
            LogHook("WriteFile(h=0x" + hFile.ToInt64().ToString("X") + ", want=" + nNumberOfBytesToWrite + ") -> " + ok + " wrote=" + lpNumberOfBytesWritten + " err=" + err);
            Win32SetLastError((uint)err);
            return ok;
        }

        static bool HookGetOverlappedResult(IntPtr hFile, IntPtr lpOverlapped, out uint lpNumberOfBytesTransferred, bool bWait)
        {
            bool ok = RealGetOverlappedResult(hFile, lpOverlapped, out lpNumberOfBytesTransferred, bWait);
            int err = Marshal.GetLastWin32Error();
            LogHook("GetOverlappedResult(h=0x" + hFile.ToInt64().ToString("X") + ", wait=" + bWait + ") -> " + ok + " xfer=" + lpNumberOfBytesTransferred + " err=" + err);
            if (ok && pendingCalReadBuf != IntPtr.Zero && lpNumberOfBytesTransferred == pendingCalReadSize && pendingCalReadSize > 0)
            {
                try
                {
                    byte[] buf = new byte[pendingCalReadSize];
                    Marshal.Copy(pendingCalReadBuf, buf, 0, buf.Length);
                    calReadSeq++;
                    string dumpPath = Path.Combine(Path.GetDirectoryName(logPath), "cal-read-" + calReadSeq + "-" + pendingCalReadSize + ".bin");
                    File.WriteAllBytes(dumpPath, buf);
                    int[] mins = { 255, 255, 255 }; int[] maxs = { 0, 0, 0 }; long[] sums = { 0, 0, 0 }; int nonZero = 0;
                    for (int i = 0; i < buf.Length; i++) { int v = buf[i]; if (v != 0) nonZero++; int ch = i % 3; if (v < mins[ch]) mins[ch] = v; if (v > maxs[ch]) maxs[ch] = v; sums[ch] += v; }
                    double denom = Math.Max(1, buf.Length / 3);
                    LogHook("CALDATA seq=" + calReadSeq + " size=" + buf.Length + " nonzero=" + nonZero + " R[min=" + mins[0] + " max=" + maxs[0] + " avg=" + (sums[0] / denom).ToString("0.0") + "] G[min=" + mins[1] + " max=" + maxs[1] + " avg=" + (sums[1] / denom).ToString("0.0") + "] B[min=" + mins[2] + " max=" + maxs[2] + " avg=" + (sums[2] / denom).ToString("0.0") + "] first=" + HexBytes(pendingCalReadBuf, Math.Min(48, buf.Length)) + " dump=" + dumpPath);
                }
                catch (Exception ex) { LogHook("CALDATA dump error: " + ex.Message); }
                pendingCalReadBuf = IntPtr.Zero; pendingCalReadSize = 0;
            }
            Win32SetLastError((uint)err);
            return ok;
        }

        static uint HookGetLastError()
        {
            uint e = RealGetLastError();
            if (e != 0) LogHook("GetLastError -> " + e);
            return e;
        }

        static void InstallCnqlApiHooks()
        {
            try
            {
                IntPtr baseAddr = IntPtr.Zero;
                foreach (ProcessModule pm in Process.GetCurrentProcess().Modules)
                {
                    if (pm.ModuleName.Equals("CNQL1210.DLL", StringComparison.OrdinalIgnoreCase))
                    {
                        baseAddr = pm.BaseAddress;
                        break;
                    }
                }
                if (baseAddr == IntPtr.Zero)
                {
                    Log("CNQL API hook: CNQL1210.DLL not loaded");
                    return;
                }
                hookCreateFileA = new CreateFileADelegate(HookCreateFileA);
                hookDeviceIoControl = new DeviceIoControlDelegate(HookDeviceIoControl);
                hookReadFile = new ReadFileDelegate(HookReadFile);
                hookWriteFile = new WriteFileDelegate(HookWriteFile);
                hookGetOverlappedResult = new GetOverlappedResultDelegate(HookGetOverlappedResult);
                hookGetLastError = new GetLastErrorDelegate(HookGetLastError);
                IntPtr pCreateFileA = Marshal.GetFunctionPointerForDelegate(hookCreateFileA);
                IntPtr pDeviceIoControl = Marshal.GetFunctionPointerForDelegate(hookDeviceIoControl);
                IntPtr pReadFile = Marshal.GetFunctionPointerForDelegate(hookReadFile);
                IntPtr pWriteFile = Marshal.GetFunctionPointerForDelegate(hookWriteFile);
                IntPtr pGetOverlappedResult = Marshal.GetFunctionPointerForDelegate(hookGetOverlappedResult);
                IntPtr pGetLastError = Marshal.GetFunctionPointerForDelegate(hookGetLastError);

                int peOff = Marshal.ReadInt32(baseAddr, 0x3C);
                IntPtr nt = IntPtr.Add(baseAddr, peOff);
                IntPtr opt = IntPtr.Add(nt, 24);
                IntPtr dd = IntPtr.Add(opt, 96);
                int impRva = Marshal.ReadInt32(dd, 8);
                IntPtr desc = IntPtr.Add(baseAddr, impRva);
                int patched = 0;
                for (int i = 0; i < 128; i++)
                {
                    IntPtr d = IntPtr.Add(desc, i * 20);
                    int nameRva = Marshal.ReadInt32(d, 12);
                    int oft = Marshal.ReadInt32(d, 0);
                    int ft = Marshal.ReadInt32(d, 16);
                    if (nameRva == 0 && oft == 0 && ft == 0) break;
                    string dllName = Marshal.PtrToStringAnsi(IntPtr.Add(baseAddr, nameRva));
                    if (dllName == null || !dllName.Equals("KERNEL32.dll", StringComparison.OrdinalIgnoreCase)) continue;
                    int thunkRva = oft != 0 ? oft : ft;
                    for (int t = 0; t < 512; t++)
                    {
                        int nameEntryRva = Marshal.ReadInt32(IntPtr.Add(baseAddr, thunkRva), t * 4);
                        if (nameEntryRva == 0) break;
                        string fnName = Marshal.PtrToStringAnsi(IntPtr.Add(baseAddr, nameEntryRva + 2));
                        IntPtr newPtr = IntPtr.Zero;
                        if (fnName == "CreateFileA") newPtr = pCreateFileA;
                        else if (fnName == "DeviceIoControl") newPtr = pDeviceIoControl;
                        else if (fnName == "ReadFile") newPtr = pReadFile;
                        else if (fnName == "WriteFile") newPtr = pWriteFile;
                        else if (fnName == "GetOverlappedResult") newPtr = pGetOverlappedResult;
                        else if (fnName == "GetLastError") newPtr = pGetLastError;
                        if (newPtr == IntPtr.Zero) continue;
                        IntPtr slot = IntPtr.Add(baseAddr, ft + t * 4);
                        uint oldProt;
                        if (VirtualProtect(slot, (UIntPtr)4, 0x04, out oldProt))
                        {
                            Marshal.WriteIntPtr(slot, newPtr);
                            uint ignored;
                            VirtualProtect(slot, (UIntPtr)4, oldProt, out ignored);
                            patched++;
                            Log("CNQL API hook: " + fnName + " -> IAT slot 0x" + slot.ToInt64().ToString("X"));
                        }
                    }
                }
                Log("CNQL API hooks installed: " + patched + " entries");
            }
            catch (Exception ex)
            {
                Log("CNQL API hook install error: " + ex.Message);
            }
        }

        static string Hex(ushort v) { return "0x" + v.ToString("X4"); }

        static string RcName(ushort rc)
        {
            switch (rc)
            {
                case TWRC_SUCCESS: return "TWRC_SUCCESS";
                case TWRC_FAILURE: return "TWRC_FAILURE";
                case TWRC_CHECKSTATUS: return "TWRC_CHECKSTATUS";
                case TWRC_CANCEL: return "TWRC_CANCEL";
                case TWRC_DSEVENT: return "TWRC_DSEVENT";
                case TWRC_NOTDSEVENT: return "TWRC_NOTDSEVENT";
                case TWRC_XFERDONE: return "TWRC_XFERDONE";
                case TWRC_ENDOFLIST: return "TWRC_ENDOFLIST";
                case TWRC_INFONOTSUPPORTED: return "TWRC_INFONOTSUPPORTED";
                case TWRC_DATANOTAVAILABLE: return "TWRC_DATANOTAVAILABLE";
                case TWRC_BUSY: return "TWRC_BUSY";
                case TWRC_SCANNERLOCKED: return "TWRC_SCANNERLOCKED";
                default: return "TWRC_UNKNOWN(" + rc + ")";
            }
        }

        static string CcName(ushort cc)
        {
            switch (cc)
            {
                case 0: return "TWCC_SUCCESS";
                case 1: return "TWCC_BUMMER";
                case 2: return "TWCC_LOWMEMORY";
                case 3: return "TWCC_NODS";
                case 4: return "TWCC_MAXCONNECTIONS";
                case 5: return "TWCC_OPERATIONERROR";
                case 6: return "TWCC_BADCAP";
                case 9: return "TWCC_BADPROTOCOL";
                case 10: return "TWCC_BADVALUE";
                case 11: return "TWCC_SEQERROR";
                case 12: return "TWCC_BADDEST";
                case 13: return "TWCC_CAPUNSUPPORTED";
                case 14: return "TWCC_CAPBADOPERATION";
                case 15: return "TWCC_CAPSEQERROR";
                case 16: return "TWCC_DENIED";
                case 17: return "TWCC_FILEEXISTS";
                case 18: return "TWCC_FILENOTFOUND";
                case 19: return "TWCC_NOTEMPTY";
                case 20: return "TWCC_PAPERJAM";
                case 21: return "TWCC_PAPERDOUBLEFEED";
                case 22: return "TWCC_FILEWRITEERROR";
                case 23: return "TWCC_CHECKDEVICEONLINE";
                case 24: return "TWCC_INTERLOCK";
                case 25: return "TWCC_DAMAGEDCORNER";
                case 26: return "TWCC_FOCUSERROR";
                case 27: return "TWCC_DOCTOOLIGHT";
                case 28: return "TWCC_DOCTOODARK";
                case 29: return "TWCC_NOMEDIA";
                default: return "TWCC_UNKNOWN(0x" + cc.ToString("X4") + ")";
            }
        }

        static string CapName(ushort cap)
        {
            switch (cap)
            {
                case 0x0001: return "CAP_XFERCOUNT";
                case 0x0100: return "ICAP_COMPRESSION";
                case 0x0101: return "ICAP_PIXELTYPE";
                case 0x0102: return "ICAP_UNITS";
                case 0x0103: return "ICAP_XFERMECH";
                case 0x1005: return "CAP_SUPPORTEDCAPS";
                case 0x100e: return "CAP_UICONTROLLABLE";
                case 0x100f: return "CAP_DEVICEONLINE";
                case 0x1014: return "CAP_ENABLEDSUIONLY";
                case 0x110c: return "ICAP_IMAGEFILEFORMAT";
                case 0x1118: return "ICAP_XRESOLUTION";
                case 0x1119: return "ICAP_YRESOLUTION";
                case 0x111c: return "ICAP_BITORDER";
                case 0x1120: return "ICAP_PLANARCHUNKY";
                case 0x112b: return "ICAP_BITDEPTH";
                default: return "CAP_0x" + cap.ToString("X4");
            }
        }

        static string ItemTypeName(ushort t)
        {
            switch (t)
            {
                case TWTY_INT8: return "INT8";
                case TWTY_INT16: return "INT16";
                case TWTY_INT32: return "INT32";
                case TWTY_UINT8: return "UINT8";
                case TWTY_UINT16: return "UINT16";
                case TWTY_UINT32: return "UINT32";
                case TWTY_BOOL: return "BOOL";
                case TWTY_FIX32: return "FIX32";
                case TWTY_STR32: return "STR32";
                default: return "TYPE_" + t;
            }
        }

        static int ItemSize(ushort t)
        {
            switch (t)
            {
                case TWTY_INT8: case TWTY_UINT8: return 1;
                case TWTY_INT16: case TWTY_UINT16: case TWTY_BOOL: return 2;
                case TWTY_INT32: case TWTY_UINT32: case TWTY_FIX32: return 4;
                default: return 4;
            }
        }

        static string FormatItem(ushort t, IntPtr p)
        {
            switch (t)
            {
                case TWTY_INT8: return ((sbyte*)p)[0].ToString();
                case TWTY_UINT8: return ((byte*)p)[0].ToString();
                case TWTY_INT16: return ((short*)p)[0].ToString();
                case TWTY_UINT16: return ((ushort*)p)[0].ToString();
                case TWTY_BOOL: return (((ushort*)p)[0] != 0) ? "true" : "false";
                case TWTY_INT32: return ((int*)p)[0].ToString();
                case TWTY_UINT32: return ((uint*)p)[0].ToString();
                case TWTY_FIX32:
                    {
                        TW_FIX32 f = (TW_FIX32)Marshal.PtrToStructure(p, typeof(TW_FIX32));
                        double v = f.Whole + f.Frac / 65536.0;
                        return v.ToString("0.###") + " (" + f.Whole + "+" + f.Frac + "/65536)";
                    }
                default:
                    return "0x" + ((uint*)p)[0].ToString("X8");
            }
        }

        static string BytesToString(byte* p, int max)
        {
            int len = 0;
            while (len < max && p[len] != 0) len++;
            byte[] b = new byte[len];
            for (int i = 0; i < len; i++) b[i] = p[i];
            return Encoding.ASCII.GetString(b);
        }

        static void SetBytes(byte* dest, int max, string s)
        {
            byte[] b = Encoding.ASCII.GetBytes(s);
            for (int i = 0; i < max; i++) dest[i] = 0;
            int n = Math.Min(b.Length, max - 1);
            for (int i = 0; i < n; i++) dest[i] = b[i];
        }

        static void PrintStatus(TW_IDENTITY* app, TW_IDENTITY* ds)
        {
            TW_STATUS st = new TW_STATUS();
            ushort rc = DSM_Entry((IntPtr)app, IntPtr.Zero, DG_CONTROL, DAT_STATUS, MSG_GET, (IntPtr)(&st));
            Log("    DSM DAT_STATUS: rc=" + RcName(rc) + " condition=" + CcName(st.ConditionCode) + " data=" + st.Data);
            if (ds != null)
            {
                TW_STATUS st2 = new TW_STATUS();
                ushort rc2 = DSM_Entry((IntPtr)app, (IntPtr)ds, DG_CONTROL, DAT_STATUS, MSG_GET, (IntPtr)(&st2));
                Log("    DS  DAT_STATUS: rc=" + RcName(rc2) + " condition=" + CcName(st2.ConditionCode) + " data=" + st2.Data);
            }
        }

        static void PrintIdentity(string label, TW_IDENTITY* id)
        {
            Log(label + ":");
            Log("    Id=" + id->Id + " Protocol=" + id->ProtocolMajor + "." + id->ProtocolMinor + " SupportedGroups=0x" + id->SupportedGroups.ToString("X"));
            Log("    Manufacturer =\"" + BytesToString(id->Manufacturer, 34) + "\"");
            Log("    ProductFamily=\"" + BytesToString(id->ProductFamily, 34) + "\"");
            Log("    ProductName  =\"" + BytesToString(id->ProductName, 34) + "\"");
            Log("    Version=" + id->Version.MajorNum + "." + id->Version.MinorNum + " Lang=" + id->Version.Language + " Country=" + id->Version.Country);
        }

        static IntPtr LockContainer(IntPtr h)
        {
            IntPtr p = GlobalLock(h);
            if (p == IntPtr.Zero)
            {
                // Try DSM native memory functions if exported
                IntPtr dsm = GetModuleHandle("twain_32.dll");
                if (dsm != IntPtr.Zero)
                {
                    IntPtr fn = GetProcAddress(dsm, "DSM_MemLock");
                    if (fn != IntPtr.Zero)
                    {
                        LockFn lf = (LockFn)Marshal.GetDelegateForFunctionPointer(fn, typeof(LockFn));
                        p = lf(h);
                    }
                }
            }
            return p;
        }

        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        delegate IntPtr LockFn(IntPtr h);

        [DllImport("kernel32.dll", CharSet = CharSet.Ansi)]
        static extern IntPtr GetModuleHandle(string name);

        [DllImport("kernel32.dll", CharSet = CharSet.Ansi)]
        static extern IntPtr GetProcAddress(IntPtr module, string proc);

        static void ReadCapability(TW_IDENTITY* app, TW_IDENTITY* ds, ushort capId)
        {
            TW_CAPABILITY cap = new TW_CAPABILITY();
            cap.Cap = capId;
            cap.ConType = 0xFFFF; // TWON_DONTCARE16
            cap.hContainer = IntPtr.Zero;

            ushort rc = DSM_Entry((IntPtr)app, (IntPtr)ds, DG_CONTROL, DAT_CAPABILITY, MSG_GET, (IntPtr)(&cap));
            Log("  GET " + CapName(capId) + ": rc=" + RcName(rc) + " rcRaw=" + rc + " conType=" + cap.ConType + " hContainer=0x" + cap.hContainer.ToInt64().ToString("X"));
            if (rc != TWRC_SUCCESS)
            {
                PrintStatus(app, ds);
                return;
            }
            if (cap.ConType == 0 || cap.hContainer == IntPtr.Zero)
            {
                Log("    (no container)");
                return;
            }
            IntPtr p = LockContainer(cap.hContainer);
            if (p == IntPtr.Zero)
            {
                Log("    (could not lock container)");
                return;
            }
            try
            {
                byte* b = (byte*)p;
                ushort itemType = *(ushort*)(b);
                if (cap.ConType == TWON_ONEVALUE)
                {
                    TW_ONEVALUE* ov = (TW_ONEVALUE*)b;
                    Log("    container=ONEVALUE itemType=" + ItemTypeName(itemType) + " item=" + FormatItem(itemType, (IntPtr)(&ov->Item)));
                }
                else if (cap.ConType == TWON_RANGE)
                {
                    TW_RANGE* r = (TW_RANGE*)b;
                    Log("    container=RANGE itemType=" + ItemTypeName(itemType) +
                        " min=" + FormatItem(itemType, (IntPtr)(&r->MinValue)) +
                        " max=" + FormatItem(itemType, (IntPtr)(&r->MaxValue)) +
                        " step=" + FormatItem(itemType, (IntPtr)(&r->StepSize)) +
                        " default=" + FormatItem(itemType, (IntPtr)(&r->DefaultValue)) +
                        " current=" + FormatItem(itemType, (IntPtr)(&r->CurrentValue)));
                }
                else if (cap.ConType == TWON_ENUMERATION || cap.ConType == TWON_ARRAY)
                {
                    // TW_ENUMERATION header: ItemType(2), NumItems(4), CurrentIndex(4), DefaultIndex(4), ItemList at 14
                    uint numItems = *(uint*)(b + 2);
                    uint curIndex = *(uint*)(b + 6);
                    uint defIndex = *(uint*)(b + 10);
                    int isz = ItemSize(itemType);
                    Log("    container=" + (cap.ConType == TWON_ENUMERATION ? "ENUMERATION" : "ARRAY") +
                        " itemType=" + ItemTypeName(itemType) + " numItems=" + numItems +
                        " currentIndex=" + curIndex + " defaultIndex=" + defIndex);
                    StringBuilder sb = new StringBuilder();
                    uint limit = Math.Min(numItems, 64);
                    for (uint i = 0; i < limit; i++)
                    {
                        sb.Append(FormatItem(itemType, (IntPtr)(b + 14 + i * isz)));
                        if (i + 1 < limit) sb.Append(", ");
                    }
                    Log("    items=[" + sb.ToString() + "]");
                }
                else
                {
                    Log("    container=UNKNOWN(" + cap.ConType + ") itemType=" + ItemTypeName(itemType));
                }
            }
            finally
            {
                GlobalUnlock(cap.hContainer);
                GlobalFree(cap.hContainer);
            }
            PrintStatus(app, ds);
        }

        static void DumpCanonModules(string label)
        {
            Log("    [" + label + " loaded modules]");
            try
            {
                Process p = Process.GetCurrentProcess();
                foreach (ProcessModule m in p.Modules)
                {
                    string name = m.ModuleName;
                    if (name.IndexOf("CNQ", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        name.IndexOf("CNQL", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        name.IndexOf("CNQU", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        name.IndexOf("CNQA", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        name.IndexOf("SCAN", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        name.IndexOf("TPM", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        name.IndexOf("CSUI", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        name.IndexOf("SGUI", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        name.IndexOf("CANO", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        name.IndexOf("UCS32", StringComparison.OrdinalIgnoreCase) >= 0 ||
                        name.IndexOf("CISDS", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        Log("      " + name + " @ 0x" + m.BaseAddress.ToInt64().ToString("X") + " size=" + m.ModuleMemorySize);
                    }
                }
            }
            catch (Exception ex) { Log("      module dump error: " + ex.Message); }
        }

        static bool SetCapabilityOneValue(TW_IDENTITY* app, TW_IDENTITY* ds, ushort capId, ushort itemType, uint value)
        {
            IntPtr h = GlobalAlloc(0x0002 | 0x0040, (UIntPtr)sizeof(TW_ONEVALUE));
            if (h == IntPtr.Zero)
            {
                Log("  SET " + CapName(capId) + ": GlobalAlloc failed");
                return false;
            }
            IntPtr p = GlobalLock(h);
            if (p == IntPtr.Zero)
            {
                Log("  SET " + CapName(capId) + ": GlobalLock failed err=" + Marshal.GetLastWin32Error());
                GlobalFree(h);
                return false;
            }
            TW_ONEVALUE* ov = (TW_ONEVALUE*)p;
            ov->ItemType = itemType;
            ov->Item = value;
            GlobalUnlock(h);

            TW_CAPABILITY cap = new TW_CAPABILITY();
            cap.Cap = capId;
            cap.ConType = TWON_ONEVALUE;
            cap.hContainer = h;
            ushort rc = DSM_Entry((IntPtr)app, (IntPtr)ds, DG_CONTROL, DAT_CAPABILITY, MSG_SET, (IntPtr)(&cap));
            Log("  SET " + CapName(capId) + " itemType=" + ItemTypeName(itemType) + " value=0x" + value.ToString("X") + ": rc=" + RcName(rc) + " (" + rc + ")");
            if (rc != TWRC_SUCCESS) PrintStatus(app, ds);
            GlobalFree(h);
            return rc == TWRC_SUCCESS;
        }

        static bool SaveDibToBmp(IntPtr hDib, string path)
        {
            IntPtr p = GlobalLock(hDib);
            if (p == IntPtr.Zero)
            {
                Log("  GlobalLock(hDib) failed err=" + Marshal.GetLastWin32Error());
                return false;
            }
            try
            {
                int total = (int)GlobalSize(hDib).ToUInt64();
                if (total < 40)
                {
                    Log("  handle memory too small: " + total);
                    return false;
                }
                int biSize = Marshal.ReadInt32(p, 0);
                int biWidth = Marshal.ReadInt32(p, 4);
                int biHeight = Marshal.ReadInt32(p, 8);
                short biPlanes = Marshal.ReadInt16(p, 12);
                short biBitCount = Marshal.ReadInt16(p, 14);
                int biCompression = Marshal.ReadInt32(p, 16);
                int biSizeImage = Marshal.ReadInt32(p, 20);
                int biClrUsed = Marshal.ReadInt32(p, 32);
                Log("  native handle: memSize=" + total + " biSize=" + biSize + " " + biWidth + "x" + biHeight + " planes=" + biPlanes + " bpp=" + biBitCount + " comp=" + biCompression + " sizeImage=" + biSizeImage + " clrUsed=" + biClrUsed);
                if (biSize != 40 && biSize != 108 && biSize != 124)
                {
                    Log("  unrecognized native handle content (not a DIB header)");
                    return false;
                }
                if (biSize > total) return false;
                int paletteEntries = 0;
                if (biCompression == 0 && biBitCount <= 8)
                    paletteEntries = biClrUsed > 0 ? biClrUsed : (1 << biBitCount);
                else if (biCompression == 3 && biSize == 40)
                    paletteEntries = 3;
                int dataOffset = biSize + paletteEntries * 4;
                if (dataOffset > total)
                {
                    Log("  DIB data offset beyond handle size: " + dataOffset + " > " + total);
                    return false;
                }
                int bitsBytes = (biSizeImage > 0 && biSizeImage <= total - dataOffset) ? biSizeImage : (total - dataOffset);
                int dibBytes = dataOffset + bitsBytes;
                int fileSize = 14 + dibBytes;
                byte[] fh = new byte[14];
                fh[0] = (byte)'B';
                fh[1] = (byte)'M';
                fh[2] = (byte)(fileSize & 0xFF);
                fh[3] = (byte)((fileSize >> 8) & 0xFF);
                fh[4] = (byte)((fileSize >> 16) & 0xFF);
                fh[5] = (byte)((fileSize >> 24) & 0xFF);
                int offBits = 14 + dataOffset;
                fh[10] = (byte)(offBits & 0xFF);
                fh[11] = (byte)((offBits >> 8) & 0xFF);
                fh[12] = (byte)((offBits >> 16) & 0xFF);
                fh[13] = (byte)((offBits >> 24) & 0xFF);
                using (FileStream fs = new FileStream(path, FileMode.Create, FileAccess.Write))
                {
                    fs.Write(fh, 0, fh.Length);
                    byte[] buf = new byte[65536];
                    int remaining = dibBytes;
                    int off = 0;
                    while (remaining > 0)
                    {
                        int want = Math.Min(buf.Length, remaining);
                        Marshal.Copy(new IntPtr(p.ToInt64() + off), buf, 0, want);
                        fs.Write(buf, 0, want);
                        off += want;
                        remaining -= want;
                    }
                }
                Log("  Wrote BMP: " + path + " (" + fileSize + " bytes)");
                return true;
            }
            finally
            {
                GlobalUnlock(hDib);
            }
        }

        static bool RunScan(TW_IDENTITY* app, TW_IDENTITY* ds, IntPtr hwnd, string outPath, double dpi, bool showUi, int xferMode)
        {
            Log("");
            Log("=== Starting scan: dpi=" + dpi.ToString("0.##") + " showUI=" + showUi + " xfer=" + xferMode + " out=\"" + outPath + "\" ===");
            if (dpi > 0)
            {
                int whole = (int)Math.Floor(dpi);
                int frac = (int)Math.Round((dpi - whole) * 65536.0);
                if (frac > 65535) frac = 65535;
                uint fixVal = (uint)(ushort)whole | ((uint)(ushort)frac << 16);
                SetCapabilityOneValue(app, ds, ICAP_XRESOLUTION, TWTY_FIX32, fixVal);
                SetCapabilityOneValue(app, ds, ICAP_YRESOLUTION, TWTY_FIX32, fixVal);
                SetCapabilityOneValue(app, ds, ICAP_PIXELTYPE, TWTY_UINT16, 2); // RGB
                SetCapabilityOneValue(app, ds, ICAP_XFERMECH, TWTY_UINT16, (uint)xferMode);
            }
            else
            {
                Log("  using source default capabilities (no SET calls)");
            }

            if (xferMode == 1)
            {
                TW_SETUPFILEXFER sf = new TW_SETUPFILEXFER();
                for (int i = 0; i < 256; i++) sf.FileName[i] = 0;
                int n = Math.Min(255, outPath.Length);
                for (int i = 0; i < n; i++) sf.FileName[i] = (byte)outPath[i];
                sf.Format = 2; // TWFF_BMP
                sf.VRefNum = 0;
                ushort frc = DSM_Entry((IntPtr)app, (IntPtr)ds, DG_CONTROL, DAT_SETUPFILEXFER, MSG_SET, (IntPtr)(&sf));
                Log("SETUPFILEXFER(\"" + outPath + "\", format=BMP): rc=" + RcName(frc) + " (" + frc + ")");
                if (frc != TWRC_SUCCESS) PrintStatus(app, ds);
            }

            TW_USERINTERFACE ui = new TW_USERINTERFACE();
            ui.ShowUI = (ushort)(showUi ? 1 : 0);
            ui.ModalUI = 0;
            ui.hParent = hwnd;
            ushort rc = DSM_Entry((IntPtr)app, (IntPtr)ds, DG_CONTROL, DAT_USERINTERFACE, MSG_ENABLEDS, (IntPtr)(&ui));
            Log("ENABLEDS(showUI=" + ui.ShowUI + "): rc=" + RcName(rc) + " (" + rc + ")");
            if (rc != TWRC_SUCCESS)
            {
                PrintStatus(app, ds);
                return false;
            }

            bool xferReady = false;
            bool closeReq = false;
            Stopwatch sw = Stopwatch.StartNew();
            DateTime lastLog = DateTime.Now;
            while (sw.Elapsed.TotalSeconds < 150)
            {
                MSG msg;
                while (PeekMessageW(out msg, IntPtr.Zero, 0, 0, 1))
                {
                    TW_EVENT ev = new TW_EVENT();
                    ev.pEvent = (IntPtr)(&msg);
                    ev.TWMessage = MSG_NULL;
                    ushort erc = DSM_Entry((IntPtr)app, (IntPtr)ds, DG_CONTROL, DAT_EVENT, MSG_PROCESSEVENT, (IntPtr)(&ev));
                    if (erc == TWRC_DSEVENT)
                    {
                        if (ev.TWMessage == MSG_XFERREADY)
                        {
                            xferReady = true;
                            Log("Event MSG_XFERREADY after " + sw.Elapsed.TotalSeconds.ToString("0.00") + "s");
                            break;
                        }
                        if (ev.TWMessage == MSG_CLOSEDSREQ)
                        {
                            closeReq = true;
                            Log("Event MSG_CLOSEDSREQ after " + sw.Elapsed.TotalSeconds.ToString("0.00") + "s");
                            break;
                        }
                    }
                    else
                    {
                        TranslateMessage(ref msg);
                        DispatchMessageW(ref msg);
                    }
                }
                if (xferReady || closeReq) break;
                if ((DateTime.Now - lastLog).TotalSeconds >= 5)
                {
                    Log("  waiting for scan event... elapsed=" + sw.Elapsed.TotalSeconds.ToString("0.0") + "s");
                    lastLog = DateTime.Now;
                }
                Thread.Sleep(20);
            }

            if (!xferReady)
            {
                Log(closeReq ? "Source requested close; aborting scan." : "Timed out waiting for XFERREADY.");
                ushort drc = DSM_Entry((IntPtr)app, (IntPtr)ds, DG_CONTROL, DAT_USERINTERFACE, MSG_DISABLEDS, (IntPtr)(&ui));
                Log("DISABLEDS: rc=" + RcName(drc) + " (" + drc + ")");
                return false;
            }

            bool saved = false;
            if (xferMode == 0)
            {
                IntPtr hDib = IntPtr.Zero;
                rc = DSM_Entry((IntPtr)app, (IntPtr)ds, DG_IMAGE, DAT_IMAGENATIVEXFER, MSG_GET, (IntPtr)(&hDib));
                Log("IMAGENATIVEXFER GET: rc=" + RcName(rc) + " (" + rc + ") handle=0x" + hDib.ToInt64().ToString("X"));
                if (rc != TWRC_SUCCESS && rc != TWRC_XFERDONE) PrintStatus(app, ds);
                if (hDib != IntPtr.Zero)
                {
                    saved = SaveDibToBmp(hDib, outPath);
                    GlobalFree(hDib);
                }
            }
            else if (xferMode == 1)
            {
                rc = DSM_Entry((IntPtr)app, (IntPtr)ds, DG_IMAGE, DAT_IMAGEFILEXFER, MSG_GET, IntPtr.Zero);
                Log("IMAGEFILEXFER GET: rc=" + RcName(rc) + " (" + rc + ")");
                if (rc != TWRC_SUCCESS && rc != TWRC_XFERDONE) PrintStatus(app, ds);
                if (File.Exists(outPath))
                {
                    Log("  output file exists: " + new FileInfo(outPath).Length + " bytes");
                    saved = true;
                }
                else
                {
                    Log("  output file NOT created");
                }
            }
            else if (xferMode == 2)
            {
                TW_SETUPMEMXFER sm = new TW_SETUPMEMXFER();
                ushort mrc = DSM_Entry((IntPtr)app, (IntPtr)ds, DG_CONTROL, DAT_SETUPMEMXFER, MSG_GET, (IntPtr)(&sm));
                Log("SETUPMEMXFER: rc=" + RcName(mrc) + " min=" + sm.MinBufSize + " max=" + sm.MaxBufSize + " preferred=" + sm.Preferred);
                int bufSize = (int)sm.Preferred;
                if (bufSize < 65536) bufSize = 65536;
                if (bufSize > 16 * 1024 * 1024) bufSize = 16 * 1024 * 1024;
                IntPtr buf = Marshal.AllocHGlobal(bufSize);
                string rawPath = outPath + ".raw";
                int total = 0;
                int calls = 0;
                try
                {
                    using (FileStream fs = new FileStream(rawPath, FileMode.Create, FileAccess.Write))
                    {
                        TW_IMAGEMEMXFER xf = new TW_IMAGEMEMXFER();
                        xf.Memory.Flags = 0x0001 | 0x0008; // TWMF_APPOWNS | TWMF_POINTER
                        xf.Memory.Length = (uint)bufSize;
                        xf.Memory.TheMem = buf;
                        while (true)
                        {
                            xf.XOffset = 0; xf.YOffset = 0; xf.BytesWritten = 0;
                            xf.BytesPerRow = 0; xf.Columns = 0; xf.Rows = 0; xf.Compression = 0;
                            ushort erc = DSM_Entry((IntPtr)app, (IntPtr)ds, DG_IMAGE, DAT_IMAGEMEMXFER, MSG_GET, (IntPtr)(&xf));
                            calls++;
                            if (calls <= 3 || erc == TWRC_XFERDONE || erc != TWRC_SUCCESS)
                                Log("  MEMXFER call=" + calls + " rc=" + RcName(erc) + " (" + erc + ") bytes=" + xf.BytesWritten + " bpr=" + xf.BytesPerRow + " cols=" + xf.Columns + " rows=" + xf.Rows + " xoff=" + xf.XOffset + " yoff=" + xf.YOffset);
                            if (xf.BytesWritten > 0)
                            {
                                int n = (int)Math.Min(xf.BytesWritten, (uint)bufSize);
                                byte[] tmp = new byte[n];
                                Marshal.Copy(buf, tmp, 0, n);
                                fs.Write(tmp, 0, n);
                                total += n;
                            }
                            if (erc == TWRC_XFERDONE) { rc = TWRC_XFERDONE; break; }
                            if (erc != TWRC_SUCCESS) { rc = erc; PrintStatus(app, ds); break; }
                            if (calls > 100000) { Log("  too many memory xfer calls"); rc = TWRC_FAILURE; break; }
                        }
                    }
                }
                finally { Marshal.FreeHGlobal(buf); }
                Log("  memory transfer total " + total + " bytes, calls=" + calls + " raw=\"" + rawPath + "\"");
                if (total > 0) saved = true;
            }

            TW_PENDINGXFERS pending = new TW_PENDINGXFERS();
            ushort erc2 = DSM_Entry((IntPtr)app, (IntPtr)ds, DG_IMAGE, DAT_PENDINGXFERS, MSG_ENDXFER, (IntPtr)(&pending));
            Log("PENDINGXFERS ENDXFER: rc=" + RcName(erc2) + " (" + erc2 + ") count=" + pending.Count + " eoj=" + pending.EOJ);

            ushort drc2 = DSM_Entry((IntPtr)app, (IntPtr)ds, DG_CONTROL, DAT_USERINTERFACE, MSG_DISABLEDS, (IntPtr)(&ui));
            Log("DISABLEDS: rc=" + RcName(drc2) + " (" + drc2 + ")");
            if (drc2 != TWRC_SUCCESS) PrintStatus(app, ds);
            return saved;
        }

        static void CloseSource(TW_IDENTITY* app, TW_IDENTITY* ds)
        {
            ushort rc = DSM_Entry((IntPtr)app, IntPtr.Zero, DG_CONTROL, DAT_IDENTITY, MSG_CLOSEDS, (IntPtr)ds);
            Log("CLOSEDS: rc=" + RcName(rc) + " (" + rc + ")");
        }

        static int hostExitCode = 0;

        public static int Main(string[] args)
        {
            Thread t = new Thread(delegate()
            {
                hostExitCode = RunHost(args);
            });
            t.SetApartmentState(ApartmentState.STA);
            t.Start();
            t.Join();
            return hostExitCode;
        }

        static int RunHost(string[] args)
        {
            int initHr = CoInitializeEx(IntPtr.Zero, 2);
            int rc = RunHostInner(args);
            LogNoop("CoInitializeEx(STA) hr=0x" + initHr.ToString("X8") + "; host exit=" + rc);
            CoUninitialize();
            return rc;
        }

        static void LogNoop(string s)
        {
            try { Console.WriteLine(DateTime.Now.ToString("HH:mm:ss.fff") + " " + s); } catch { }
        }

        static int RunHostInner(string[] args)
        {
            string canonDir = @"C:\Windows\twain_32\CNQ3200";
            try
            {
                string oldPath = Environment.GetEnvironmentVariable("PATH") ?? "";
                if (oldPath.IndexOf(canonDir, StringComparison.OrdinalIgnoreCase) < 0)
                    Environment.SetEnvironmentVariable("PATH", canonDir + ";" + oldPath);
                SetDllDirectoryW(canonDir);
            }
            catch { }

            Console.OutputEncoding = Encoding.ASCII;
            logPath = Path.Combine(Path.GetTempPath(), "opencode", "twain-scan-host.log");
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(logPath));
                logWriter = new StreamWriter(new FileStream(logPath, FileMode.Create, FileAccess.Write, FileShare.ReadWrite), new UTF8Encoding(false));
                logWriter.AutoFlush = true;
            }
            catch (Exception ex)
            {
                Console.WriteLine("log setup failed: " + ex.Message);
            }

            string wantSource = "CanoScan";
            ushort protoMinor = 9;
            ushort protoMajor = 1;
            bool directOpen = false;
            bool patchWow64 = false;
            string scanPath = null;
            double scanDpi = 150;
            bool scanShowUi = false;
            int scanXfer = 0;
            for (int ai = 0; ai < args.Length; ai++)
            {
                if (args[ai] == "--source" && ai + 1 < args.Length) { wantSource = args[ai + 1]; ai++; }
                else if (args[ai] == "--direct") { directOpen = true; }
                else if (args[ai] == "--patch-wow64") { patchWow64 = true; }
                else if (args[ai] == "--scan" && ai + 1 < args.Length) { scanPath = args[ai + 1]; ai++; }
                else if (args[ai] == "--dpi" && ai + 1 < args.Length) { scanDpi = double.Parse(args[ai + 1], System.Globalization.CultureInfo.InvariantCulture); ai++; }
                else if (args[ai] == "--ui") { scanShowUi = true; }
                else if (args[ai] == "--xfer" && ai + 1 < args.Length)
                {
                    string xm = args[ai + 1].ToLowerInvariant();
                    if (xm == "native") scanXfer = 0; else if (xm == "file") scanXfer = 1; else if (xm == "memory") scanXfer = 2;
                    ai++;
                }
                else if (args[ai] == "--proto" && ai + 1 < args.Length)
                {
                    string[] parts = args[ai + 1].Split('.');
                    if (parts.Length == 2) { protoMajor = ushort.Parse(parts[0]); protoMinor = ushort.Parse(parts[1]); }
                    ai++;
                }
            }

            Log("=== TwainScanHost direct TWAIN diagnostic ===");
            Log("Bitness=" + (IntPtr.Size == 4 ? "32-bit" : "64-bit") + " OS=" + Environment.OSVersion.VersionString);
            Log("twain_32.dll=" + Path.Combine(Environment.SystemDirectory, "twain_32.dll"));
            Log("Options: sourceFilter=\"" + wantSource + "\" appProtocol=" + protoMajor + "." + protoMinor +
                (scanPath != null ? " scanOut=\"" + scanPath + "\" dpi=" + scanDpi + " showUI=" + scanShowUi : " scan=no"));

            IntPtr hwnd = CreateWindowExW(0, "STATIC", "TwainScanHost", 0, 0, 0, 0, 0, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero);
            bool createdWindow = true;
            Log("Created hidden STATIC parent window hwnd=0x" + hwnd.ToInt64().ToString("X") + " (console hwnd ignored)");

            TW_IDENTITY* app = (TW_IDENTITY*)Marshal.AllocHGlobal(sizeof(TW_IDENTITY));
            for (int i = 0; i < sizeof(TW_IDENTITY); i++) ((byte*)app)[i] = 0;
            app->Id = 0;
            app->Version.MajorNum = 1;
            app->Version.MinorNum = 0;
            app->Version.Language = 0x0409;
            app->Version.Country = 1;
            SetBytes(app->Version.Info, 34, "TwainScanHost 1.0");
            app->ProtocolMajor = protoMajor;
            app->ProtocolMinor = protoMinor;
            app->SupportedGroups = DG_CONTROL | DG_IMAGE | DG_AUDIO;
            SetBytes(app->Manufacturer, 34, "Local Diagnostic");
            SetBytes(app->ProductFamily, 34, "Direct TWAIN Host");
            SetBytes(app->ProductName, 34, "TwainScanHost");

            PrintIdentity("Application identity", app);

            IntPtr parent = hwnd;
            ushort rc = DSM_Entry((IntPtr)app, IntPtr.Zero, DG_CONTROL, DAT_PARENT, MSG_OPENDSM, (IntPtr)(&parent));
            Log("OPENDSM: rc=" + RcName(rc) + " (" + rc + ") parentOut=0x" + parent.ToInt64().ToString("X"));
            if (rc != TWRC_SUCCESS)
            {
                Log("OPENDSM failed; aborting.");
                return 1;
            }

            try
            {
                // Enumerate sources
                TW_IDENTITY* ds = (TW_IDENTITY*)Marshal.AllocHGlobal(sizeof(TW_IDENTITY));
                TW_IDENTITY* canonDs = (TW_IDENTITY*)Marshal.AllocHGlobal(sizeof(TW_IDENTITY));
                for (int i = 0; i < sizeof(TW_IDENTITY); i++) { ((byte*)ds)[i] = 0; ((byte*)canonDs)[i] = 0; }

                int count = 0;
                bool foundCanon = false;
                TW_IDENTITY* openReq = (TW_IDENTITY*)Marshal.AllocHGlobal(sizeof(TW_IDENTITY));
                for (int i = 0; i < sizeof(TW_IDENTITY); i++) ((byte*)openReq)[i] = 0;

                if (directOpen)
                {
                    Log("");
                    Log("=== Direct open mode (skip enumeration) ===");
                    SetBytes(openReq->ProductName, 34, "CanoScan 3200/3200F");
                    foundCanon = true;
                }
                else
                {
                    Log("");
                    Log("=== Enumerating TWAIN data sources ===");
                    rc = DSM_Entry((IntPtr)app, IntPtr.Zero, DG_CONTROL, DAT_IDENTITY, MSG_GETFIRST, (IntPtr)ds);
                    while (rc == TWRC_SUCCESS)
                    {
                        count++;
                        Log("Source #" + count + ":");
                        PrintIdentity("  identity", ds);
                        string prod = BytesToString(ds->ProductName, 34);
                        string mfg = BytesToString(ds->Manufacturer, 34);
                        if (!foundCanon && (prod.IndexOf(wantSource, StringComparison.OrdinalIgnoreCase) >= 0 || mfg.IndexOf(wantSource, StringComparison.OrdinalIgnoreCase) >= 0))
                        {
                            for (int i = 0; i < sizeof(TW_IDENTITY); i++) ((byte*)canonDs)[i] = ((byte*)ds)[i];
                            foundCanon = true;
                            Log("  -> selected as target (matches \"" + wantSource + "\")");
                        }
                        rc = DSM_Entry((IntPtr)app, IntPtr.Zero, DG_CONTROL, DAT_IDENTITY, MSG_GETNEXT, (IntPtr)ds);
                    }
                    Log("Enumeration ended: rc=" + RcName(rc) + " (" + rc + "), sources=" + count);
                    if (count == 0)
                    {
                        Log("No TWAIN sources found.");
                        return 2;
                    }
                    if (!foundCanon)
                    {
                        Log("No TWAIN source matching \"" + wantSource + "\" found.");
                        return 2;
                    }
                    // Per TWAIN sample practice: pass an identity with ONLY ProductName set (rest zeroed).
                    for (int i = 0; i < 34; i++) ((byte*)openReq)[122 + i] = ((byte*)canonDs)[122 + i]; // ProductName offset 122
                }

                Log("");
                Log("=== Opening selected TWAIN data source ===");
                if (!directOpen) PrintIdentity("Target source (from enumeration)", canonDs);
                Log("OPENDS request identity (ProductName only):");
                PrintIdentity("  request", openReq);
                if (patchWow64)
                {
                    bool okPatch = PatchIsWow64Process();
                    Log("In-process IsWow64Process patch (forces STI in-proc 32-bit USD path): " + (okPatch ? "applied" : "FAILED"));
                    bool okLock = PatchStiLockRpc();
                    Log("In-process RpcStiApiLockDevice patch (bypasses WIA lock-manager offline return): " + (okLock ? "applied" : "FAILED"));
                }
                DumpCanonModules("before OPENDS");
                rc = DSM_Entry((IntPtr)app, IntPtr.Zero, DG_CONTROL, DAT_IDENTITY, MSG_OPENDS, (IntPtr)openReq);
                Log("OPENDS: rc=" + RcName(rc) + " (" + rc + ")");
                DumpCanonModules("after OPENDS");
                if (rc != TWRC_SUCCESS)
                {
                    PrintStatus(app, openReq);
                    Log("OPENDS failed; aborting.");
                    return 3;
                }
                Log("OPENDS succeeded; identity returned by source:");
                PrintIdentity("  opened source", openReq);
                TW_IDENTITY* openDs = openReq;
                if (patchWow64) InstallCnqlApiHooks();

                Log("");
                Log("=== Querying capabilities ===");
                ushort[] caps = new ushort[] {
                    CAP_DEVICEONLINE, CAP_UICONTROLLABLE, CAP_ENABLEDSUIONLY,
                    ICAP_XFERMECH, ICAP_PIXELTYPE, ICAP_COMPRESSION, ICAP_BITDEPTH,
                    ICAP_XRESOLUTION, ICAP_YRESOLUTION, ICAP_UNITS, ICAP_BITORDER,
                    ICAP_PLANARCHUNKY, ICAP_IMAGEFILEFORMAT, CAP_XFERCOUNT, CAP_SUPPORTEDCAPS
                };
                foreach (ushort c in caps)
                {
                    ReadCapability(app, openDs, c);
                }

                if (scanPath != null)
                {
                    bool scanOk = RunScan(app, openDs, hwnd, scanPath, scanDpi, scanShowUi, scanXfer);
                    Log("Scan result: " + (scanOk ? "SUCCESS" : "FAILED"));
                }

                Log("");
                Log("=== Closing source ===");
                CloseSource(app, openDs);
            }
            finally
            {
                Log("");
                Log("=== Closing DSM ===");
                ushort crc = DSM_Entry((IntPtr)app, IntPtr.Zero, DG_CONTROL, DAT_PARENT, MSG_CLOSEDSM, (IntPtr)(&parent));
                Log("CLOSEDSM: rc=" + RcName(crc) + " (" + crc + ")");
                Marshal.FreeHGlobal((IntPtr)app);
                if (createdWindow && hwnd != IntPtr.Zero) DestroyWindow(hwnd);
                if (logWriter != null) { logWriter.Flush(); logWriter.Close(); }
            }
            return 0;
        }
    }
}
