// Copyright (C) 2026 rughinnit
// SPDX-License-Identifier: GPL-2.0-or-later

using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;

class StiList
{
    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    delegate int InitializeFn(IntPtr self, IntPtr hinst, uint ver);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    delegate int GetDeviceListFn(IntPtr self, uint type, uint flags, out uint count, out IntPtr buffer);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    delegate int GetDeviceInfoFn(IntPtr self, [MarshalAs(UnmanagedType.LPWStr)] string name, out IntPtr buf);

    [DllImport("sti.dll", CharSet = CharSet.Unicode, CallingConvention = CallingConvention.StdCall)]
    static extern int StiCreateInstanceW(IntPtr hinst, uint ver, out IntPtr ppSti, IntPtr punkOuter);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    static extern IntPtr GetModuleHandleW(string name);

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct STI_DEVICE_INFORMATIONW
    {
        public uint dwSize;
        public uint DeviceType;
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 128)]
        public char[] szDeviceInternalName;
        public uint DeviceCapabilities; // STI_DEV_CAPS union/struct 4 bytes? likely DWORD
        public uint dwHardwareConfiguration;
        public IntPtr pszVendorDescription;
        public IntPtr pszDeviceDescription;
        public IntPtr pszPortName;
        public IntPtr pszPropProvider;
        public IntPtr pszLocalName;
    }

    static T Fn<T>(IntPtr vtbl, int slot) where T : class
    {
        IntPtr p = Marshal.ReadIntPtr(vtbl, slot * IntPtr.Size);
        return (T)(object)Marshal.GetDelegateForFunctionPointer(p, typeof(T));
    }

    static void Main()
    {
        Console.WriteLine("Bitness=" + (IntPtr.Size == 4 ? "32-bit" : "64-bit"));
        IntPtr sti;
        IntPtr hinst = GetModuleHandleW(null);
        // STI_VERSION = STI_VERSION_REAL | STI_VERSION_FLAG_UNICODE
        int hr = StiCreateInstanceW(hinst, 0x01000002, out sti, IntPtr.Zero);
        Console.WriteLine("StiCreateInstanceW hr=0x" + hr.ToString("X8") + " sti=0x" + sti.ToInt64().ToString("X"));
        if (hr < 0 || sti == IntPtr.Zero) return;
        IntPtr vtbl = Marshal.ReadIntPtr(sti);
        InitializeFn init = Fn<InitializeFn>(vtbl, 3);
        hr = init(sti, hinst, 0x01000002);
        Console.WriteLine("Initialize hr=0x" + hr.ToString("X8"));
        GetDeviceListFn getlist = Fn<GetDeviceListFn>(vtbl, 4);
        uint count;
        IntPtr buf;
        hr = getlist(sti, 0, 0, out count, out buf);
        Console.WriteLine("GetDeviceList(type=0,flags=0) hr=0x" + hr.ToString("X8") + " count=" + count + " buf=0x" + buf.ToInt64().ToString("X"));
        if (hr < 0) return;
        List<string> names = new List<string>();
        int entrySize = Marshal.SizeOf(typeof(STI_DEVICE_INFORMATIONW));
        Console.WriteLine("  entrySize=" + entrySize);
        for (int i = 0; i < count; i++)
        {
            IntPtr ep = new IntPtr(buf.ToInt64() + i * entrySize);
            STI_DEVICE_INFORMATIONW e = (STI_DEVICE_INFORMATIONW)Marshal.PtrToStructure(ep, typeof(STI_DEVICE_INFORMATIONW));
            string name = new string(e.szDeviceInternalName).TrimEnd('\0');
            names.Add(name);
            Console.WriteLine("  Device[" + i + "] dwSize=" + e.dwSize + " DeviceType=0x" + e.DeviceType.ToString("X") + " InternalName=\"" + name + "\"");
        }
        GetDeviceInfoFn getinfo = Fn<GetDeviceInfoFn>(vtbl, 5);
        foreach (string name in names)
        {
            IntPtr infoPtr;
            hr = getinfo(sti, name, out infoPtr);
            Console.WriteLine("GetDeviceInfo(\"" + name + "\") hr=0x" + hr.ToString("X8") + " info=0x" + infoPtr.ToInt64().ToString("X"));
            if (hr < 0 || infoPtr == IntPtr.Zero) continue;
            STI_DEVICE_INFORMATIONW info = (STI_DEVICE_INFORMATIONW)Marshal.PtrToStructure(infoPtr, typeof(STI_DEVICE_INFORMATIONW));
            string internalName = new string(info.szDeviceInternalName).TrimEnd('\0');
            Console.WriteLine("    dwSize=" + info.dwSize + " DeviceType=0x" + info.DeviceType.ToString("X") + " InternalName=\"" + internalName + "\"");
            Console.WriteLine("    Caps=0x" + info.DeviceCapabilities.ToString("X") + " HwConfig=0x" + info.dwHardwareConfiguration.ToString("X"));
            Console.WriteLine("    Vendor=\"" + PtrStr(info.pszVendorDescription) + "\"");
            Console.WriteLine("    DeviceDesc=\"" + PtrStr(info.pszDeviceDescription) + "\"");
            Console.WriteLine("    Port=\"" + PtrStr(info.pszPortName) + "\"");
            Console.WriteLine("    PropProvider=\"" + PtrStr(info.pszPropProvider) + "\"");
            Console.WriteLine("    LocalName=\"" + PtrStr(info.pszLocalName) + "\"");
        }
        // Also test scanner type filter
        uint count2; IntPtr buf2;
        hr = getlist(sti, 1, 0, out count2, out buf2);
        Console.WriteLine("GetDeviceList(type=Scanner,flags=0) hr=0x" + hr.ToString("X8") + " count=" + count2);
        for (int i = 0; i < count2; i++)
        {
            IntPtr ep = new IntPtr(buf2.ToInt64() + i * entrySize);
            STI_DEVICE_INFORMATIONW e = (STI_DEVICE_INFORMATIONW)Marshal.PtrToStructure(ep, typeof(STI_DEVICE_INFORMATIONW));
            Console.WriteLine("  Scanner[" + i + "] InternalName=\"" + new string(e.szDeviceInternalName).TrimEnd('\0') + "\"");
        }
    }

    static string PtrStr(IntPtr p)
    {
        return p == IntPtr.Zero ? "(null)" : Marshal.PtrToStringUni(p);
    }
}
