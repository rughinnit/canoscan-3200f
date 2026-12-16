/*
 * CanoScan 3200F TWAIN proxy data source for cisds.ds
 *
 * This DLL replaces the installed Canon cisds.ds data source. It forwards every
 * TWAIN call to the original Canon data source (renamed cisds_original.ds),
 * after applying the Windows 11 x64 compatibility fixes in the calling
 * process, and shows a color-mode dialog before ScanGear is enabled.
 *
 * This program is free software; you can redistribute it and/or modify
 * it under the terms of the GNU General Public License as published by
 * the Free Software Foundation; either version 2 of the License, or
 * (at your option) any later version.
 *
 * Copyright (C) 2026 rughinnit
 * SPDX-License-Identifier: GPL-2.0-or-later
 */

#define WIN32_LEAN_AND_MEAN
#include <windows.h>
#include <stdio.h>
#include <stdlib.h>
#include <stdarg.h>
#include <string.h>
#include <wchar.h>

/* Minimal local TWAIN data-source ABI definitions (written for this project). */
typedef unsigned short TW_UINT16;
typedef unsigned int TW_UINT32;
typedef short TW_INT16;
typedef void* TW_HANDLE;
typedef void* TW_MEMREF;
typedef struct TW_IDENTITY_TAG *pTW_IDENTITY;
typedef struct TW_IDENTITY_TAG { unsigned int Id; } TW_IDENTITY;
#define TW_CALLINGSTYLE __stdcall
#define TWRC_SUCCESS 0
#define TWRC_FAILURE 1
#define TWRC_CANCEL 3
#define TWRC_XFERDONE 6
#define DG_CONTROL 0x0001
#define DG_IMAGE 0x0002
#define DAT_SETUPFILEXFER 0x0007
#define DAT_USERINTERFACE 0x0009
#define DAT_IMAGEMEMXFER 0x0103
#define DAT_IMAGENATIVEXFER 0x0104
#define DAT_IMAGEFILEXFER 0x0105
#define MSG_GET 0x0001
#define MSG_SET 0x0006
#define MSG_ENABLEDS 0x0502
#define MSG_ENABLEDSUIONLY 0x0503
#define TWFF_BMP 2

#pragma pack(push, 2)
typedef struct TW_MEMORY_TAG {
    TW_UINT32 Flags;
    TW_UINT32 Length;
    TW_MEMREF TheMem;
} TW_MEMORY;

typedef struct TW_IMAGEMEMXFER_TAG {
    TW_UINT16 Compression;
    TW_UINT32 BytesPerRow;
    TW_UINT32 Columns;
    TW_UINT32 Rows;
    TW_UINT32 XOffset;
    TW_UINT32 YOffset;
    TW_UINT32 BytesWritten;
    TW_MEMORY Memory;
} TW_IMAGEMEMXFER, *pTW_IMAGEMEMXFER;

typedef struct TW_SETUPFILEXFER_TAG {
    char FileName[256];
    TW_UINT16 Format;
    TW_INT16 VRefNum;
} TW_SETUPFILEXFER, *pTW_SETUPFILEXFER;

typedef struct TW_USERINTERFACE_TAG {
    TW_UINT16 ShowUI;
    TW_UINT16 ModalUI;
    TW_HANDLE hParent;
} TW_USERINTERFACE, *pTW_USERINTERFACE;
#pragma pack(pop)

typedef TW_UINT16 (TW_CALLINGSTYLE *REAL_DS_ENTRY)(pTW_IDENTITY, TW_UINT32, TW_UINT16, TW_UINT16, TW_MEMREF);

typedef struct {
    int DefaultColorMode;
    int ColorFineEnabled;
    int ColorStrength;
    int RedBlend;
    int TintMG;
    int TintBY;
    int Brightness;
    int Contrast;
    int StaggerAlign;
    int StripRepairEnabled;
    int StripMode;
    int StripX;
    int StripWidth;
    int StripStrength;
    int StripManualUseCalibrated;
    int StripBandCount;
    int StripBandX[64];
    int StripBandW[64];
} ScanSettings;

static HINSTANCE g_self = NULL;
static HMODULE g_real_module = NULL;
static REAL_DS_ENTRY g_real_entry = NULL;
static int g_initialized = 0;
static int g_estimate_red = 1;
static int g_dialog_choice = 1;
static int g_dialog_color_fine = 1;
static int g_dialog_strip_repair = 1;
static ScanSettings g_settings;
static char g_proxy_dir[MAX_PATH] = { 0 };
static wchar_t g_proxy_dir_w[MAX_PATH] = { 0 };
static char g_log_path[MAX_PATH] = { 0 };
static char g_xfer_path[260] = { 0 };
static int g_xfer_format = 0;

static void proxy_log(const char* fmt, ...)
{
    if (g_log_path[0] == 0) return;
    FILE* f = fopen(g_log_path, "a");
    if (!f) return;
    SYSTEMTIME st;
    GetLocalTime(&st);
    fprintf(f, "%02u:%02u:%02u.%03u ", st.wHour, st.wMinute, st.wSecond, st.wMilliseconds);
    va_list ap;
    va_start(ap, fmt);
    vfprintf(f, fmt, ap);
    va_end(ap);
    fputc('\n', f);
    fclose(f);
}

static void build_log_path(void)
{
    char temp[MAX_PATH] = { 0 };
    DWORD n = GetTempPathA(sizeof(temp), temp);
    if (n > 0 && n < sizeof(temp))
    {
        _snprintf(g_log_path, sizeof(g_log_path) - 1, "%scanoscan3200f-twain-proxy.log", temp);
        g_log_path[sizeof(g_log_path) - 1] = 0;
    }
}

static int patch_bytes(void* addr, const unsigned char* bytes, size_t len)
{
    DWORD oldProt = 0;
    if (!VirtualProtect(addr, len, PAGE_EXECUTE_READWRITE, &oldProt)) return 0;
    memcpy(addr, bytes, len);
    FlushInstructionCache(GetCurrentProcess(), addr, len);
    DWORD ignored = 0;
    VirtualProtect(addr, len, oldProt, &ignored);
    return 1;
}

static int patch_is_wow64(void)
{
    HMODULE k32 = GetModuleHandleW(L"kernel32.dll");
    FARPROC fn = k32 ? GetProcAddress(k32, "IsWow64Process") : NULL;
    if (!fn) { proxy_log("patch: IsWow64Process not found"); return 0; }
    static const unsigned char stub[] = {
        0x8B, 0x4C, 0x24, 0x08,             /* mov ecx, [esp+8] */
        0xC7, 0x01, 0x00, 0x00, 0x00, 0x00, /* mov dword [ecx], 0 */
        0xB8, 0x01, 0x00, 0x00, 0x00,       /* mov eax, 1 */
        0xC2, 0x08, 0x00                    /* ret 8 */
    };
    int ok = patch_bytes((void*)fn, stub, sizeof(stub));
    proxy_log("patch: IsWow64Process at %p ok=%d", (void*)fn, ok);
    return ok;
}

static int patch_sti_lock(void)
{
    HMODULE sti = LoadLibraryA("sti.dll");
    if (!sti) { proxy_log("patch: LoadLibrary(sti.dll) failed err=%lu", GetLastError()); return 0; }
    unsigned char* fn = (unsigned char*)sti + 0x2A67C;
    if (fn[0] != 0x6A || fn[1] != 0x10) {
        proxy_log("patch: RpcStiApiLockDevice signature mismatch at %p bytes=%02X %02X", (void*)fn, fn[0], fn[1]);
        return 0;
    }
    static const unsigned char stub[] = { 0x31, 0xC0, 0xC2, 0x04, 0x00 }; /* xor eax,eax; ret 4 */
    int ok = patch_bytes((void*)fn, stub, sizeof(stub));
    proxy_log("patch: RpcStiApiLockDevice at %p ok=%d", (void*)fn, ok);
    return ok;
}

static void ensure_proxy_dir_in_path(void)
{
    DWORD n = GetEnvironmentVariableW(L"PATH", NULL, 0);
    if (n == 0) return;
    wchar_t* oldPath = (wchar_t*)malloc((n + 2) * sizeof(wchar_t));
    if (!oldPath) return;
    if (GetEnvironmentVariableW(L"PATH", oldPath, n + 1) == 0) { free(oldPath); return; }
    if (wcsstr(oldPath, g_proxy_dir_w) == NULL) {
        size_t need = wcslen(g_proxy_dir_w) + 1 + wcslen(oldPath) + 1;
        wchar_t* newPath = (wchar_t*)malloc(need * sizeof(wchar_t));
        if (newPath) {
            _snwprintf(newPath, need, L"%s;%s", g_proxy_dir_w, oldPath);
            newPath[need - 1] = 0;
            SetEnvironmentVariableW(L"PATH", newPath);
            free(newPath);
        }
    }
    free(oldPath);
}

static void init_proxy(void)
{
    if (g_initialized) return;
    g_initialized = 1;

    build_log_path();
    wchar_t selfPath[MAX_PATH] = { 0 };
    if (GetModuleFileNameW(g_self, selfPath, MAX_PATH) > 0) {
        wchar_t* slash = wcsrchr(selfPath, L'\\');
        if (slash) {
            *slash = 0;
            wcscpy(g_proxy_dir_w, selfPath);
            WideCharToMultiByte(CP_ACP, 0, g_proxy_dir_w, -1, g_proxy_dir, MAX_PATH, NULL, NULL);
            SetDllDirectoryW(g_proxy_dir_w);
            ensure_proxy_dir_in_path();
        }
        wchar_t realPath[MAX_PATH] = { 0 };
        if (slash) {
            _snwprintf(realPath, MAX_PATH, L"%s\\cisds_original.ds", g_proxy_dir_w);
            realPath[MAX_PATH - 1] = 0;
            g_real_module = LoadLibraryW(realPath);
        }
    }
    if (!g_real_module) {
        HMODULE fallback = LoadLibraryExW(L"cisds_original.ds", NULL, LOAD_WITH_ALTERED_SEARCH_PATH);
        g_real_module = fallback;
    }
    if (g_real_module) {
        g_real_entry = (REAL_DS_ENTRY)GetProcAddress(g_real_module, "DS_Entry");
    }
    proxy_log("init: self=%p real=%p real_entry=%p dir=%s", (void*)g_self, (void*)g_real_module, (void*)g_real_entry, g_proxy_dir);
    if (!g_real_entry) proxy_log("init: original cisds_original.ds not loaded err=%lu", GetLastError());

    int w = patch_is_wow64();
    int l = patch_sti_lock();
    proxy_log("init: patches wow64=%d sti_lock=%d", w, l);
}

static void settings_defaults(ScanSettings* s)
{
    s->DefaultColorMode = 1;
    s->ColorFineEnabled = 1;
    s->ColorStrength = 75;
    s->RedBlend = 50;
    s->TintMG = 0;
    s->TintBY = 0;
    s->Brightness = 0;
    s->Contrast = 100;
    s->StaggerAlign = 1;
    s->StripRepairEnabled = 1;
    s->StripMode = 0;
    s->StripX = 426;
    s->StripWidth = 3;
    s->StripStrength = 100;
    s->StripManualUseCalibrated = 0;
    s->StripBandCount = 1;
    s->StripBandX[0] = 426;
    s->StripBandW[0] = 3;
}

static int reg_read_setting(HKEY root, const wchar_t* subkey, const wchar_t* name, int* out)
{
    HKEY k;
    if (RegOpenKeyExW(root, subkey, 0, KEY_READ | KEY_WOW64_64KEY, &k) != ERROR_SUCCESS) return 0;
    DWORD type = 0, size = sizeof(DWORD), v = 0;
    int ok = (RegQueryValueExW(k, name, NULL, &type, (BYTE*)&v, &size) == ERROR_SUCCESS &&
              type == REG_DWORD && size == sizeof(DWORD));
    RegCloseKey(k);
    if (!ok) return 0;
    *out = (int)v;
    return 1;
}

static int reg_read_string(HKEY root, const wchar_t* subkey, const wchar_t* name, wchar_t* out, int outChars)
{
    HKEY k;
    if (!out || outChars <= 0) return 0;
    if (RegOpenKeyExW(root, subkey, 0, KEY_READ | KEY_WOW64_64KEY, &k) != ERROR_SUCCESS) return 0;
    DWORD type = 0, size = (DWORD)(outChars * sizeof(wchar_t));
    LONG rc = RegQueryValueExW(k, name, NULL, &type, (BYTE*)out, &size);
    RegCloseKey(k);
    if (rc != ERROR_SUCCESS || (type != REG_SZ && type != REG_EXPAND_SZ)) return 0;
    out[outChars - 1] = 0;
    return 1;
}

static void parse_strip_bands(const wchar_t* text, ScanSettings* s)
{
    s->StripBandCount = 0;
    const wchar_t* p = text;
    while (p && *p && s->StripBandCount < 64) {
        wchar_t* end = NULL;
        long x = wcstol(p, &end, 10);
        if (end == p || !end || *end != ':') {
            while (*p && *p != ';') p++;
            if (*p == ';') p++;
            continue;
        }
        p = end + 1;
        long w = wcstol(p, &end, 10);
        if (end == p || !end) {
            while (*p && *p != ';') p++;
            if (*p == ';') p++;
            continue;
        }
        p = end;
        if (*p == ';') p++;
        else if (*p) {
            while (*p && *p != ';') p++;
            if (*p == ';') p++;
        }
        if (x < 1) x = 1;
        if (x > 2478) x = 2478;
        if (w < 1) w = 1;
        if (w > 2478) w = 2478;
        if (x + w > 2479) {
            w = 2479 - x;
            if (w < 1) w = 1;
        }
        s->StripBandX[s->StripBandCount] = (int)x;
        s->StripBandW[s->StripBandCount] = (int)w;
        s->StripBandCount++;
    }
}

static int setting_get(const wchar_t* name, int def, int lo, int hi)
{
    int v = def;
    if (!reg_read_setting(HKEY_CURRENT_USER, L"Software\\CanoScan3200F\\ScanSettings", name, &v)) {
        if (!reg_read_setting(HKEY_LOCAL_MACHINE, L"Software\\CanoScan3200F\\Defaults", name, &v)) v = def;
    }
    if (v < lo) v = lo;
    if (v > hi) v = hi;
    return v;
}

static void load_scan_settings(ScanSettings* s)
{
    settings_defaults(s);
    s->DefaultColorMode = setting_get(L"DefaultColorMode", s->DefaultColorMode, 0, 1);
    s->ColorFineEnabled = setting_get(L"ColorFineEnabled", s->ColorFineEnabled, 0, 1);
    s->ColorStrength = setting_get(L"ColorStrength", s->ColorStrength, 0, 1000);
    s->RedBlend = setting_get(L"RedBlend", s->RedBlend, 0, 100);
    s->TintMG = setting_get(L"TintMG", s->TintMG, -255, 255);
    s->TintBY = setting_get(L"TintBY", s->TintBY, -255, 255);
    s->Brightness = setting_get(L"Brightness", s->Brightness, -255, 255);
    s->Contrast = setting_get(L"Contrast", s->Contrast, 0, 500);
    s->StaggerAlign = setting_get(L"StaggerAlign", s->StaggerAlign, 0, 1);
    s->StripRepairEnabled = setting_get(L"StripRepairEnabled", s->StripRepairEnabled, 0, 1);
    s->StripMode = setting_get(L"StripMode", s->StripMode, 0, 2);
    s->StripX = setting_get(L"StripX", s->StripX, 1, 2478);
    s->StripWidth = setting_get(L"StripWidth", s->StripWidth, 1, 2478);
    s->StripStrength = setting_get(L"StripStrength", s->StripStrength, 0, 1000);
    s->StripManualUseCalibrated = setting_get(L"StripManualUseCalibrated", s->StripManualUseCalibrated, 0, 1);
    {
        wchar_t bands[2048];
        int have = 0;
        if (reg_read_string(HKEY_CURRENT_USER, L"Software\\CanoScan3200F\\ScanSettings", L"StripBands", bands, 2048)) have = 1;
        else if (reg_read_string(HKEY_LOCAL_MACHINE, L"Software\\CanoScan3200F\\Defaults", L"StripBands", bands, 2048)) have = 1;
        if (have) {
            parse_strip_bands(bands, s);
        } else {
            s->StripBandCount = 1;
            s->StripBandX[0] = s->StripX;
            s->StripBandW[0] = s->StripWidth;
        }
    }
}

static int save_setting_dword(const wchar_t* name, int value)
{
    HKEY k;
    if (RegCreateKeyExW(HKEY_CURRENT_USER, L"Software\\CanoScan3200F\\ScanSettings", 0, NULL, 0,
            KEY_SET_VALUE | KEY_WOW64_64KEY, NULL, &k, NULL) != ERROR_SUCCESS) return 0;
    DWORD v = (DWORD)value;
    LONG rc = RegSetValueExW(k, name, 0, REG_DWORD, (const BYTE*)&v, sizeof(v));
    RegCloseKey(k);
    return rc == ERROR_SUCCESS;
}

static void save_proxy_dialog_settings(const ScanSettings* s)
{
    save_setting_dword(L"ColorFineEnabled", s->ColorFineEnabled ? 1 : 0);
    save_setting_dword(L"StripRepairEnabled", s->StripRepairEnabled ? 1 : 0);
}

static int clamp255(int v)
{
    if (v < 0) return 0;
    if (v > 255) return 255;
    return v;
}

static int interp_table(const int* pts, int nPairs, int g)
{
    if (g <= pts[0]) return pts[1];
    for (int i = 1; i < nPairs; i++) {
        int x0 = pts[(i - 1) * 2], y0 = pts[(i - 1) * 2 + 1];
        int x1 = pts[i * 2], y1 = pts[i * 2 + 1];
        if (g <= x1) {
            if (x1 == x0) return y1;
            return y0 + ((y1 - y0) * (g - x0)) / (x1 - x0);
        }
    }
    return pts[(nPairs - 1) * 2 + 1];
}

static const int NativeHPoints[] = {
    0,52, 20,52, 44,60, 57,70, 71,82, 87,95, 103,111, 119,128, 135,145,
    152,161, 168,179, 184,198, 203,218, 216,232, 230,244, 243,254, 255,255
};
static const int NativeBlueSpans[] = { 28,31, 81,83, 86,86, 88,89, 302,302, 380,381 };
static const int NativeGreenSpans[] = { 38,39, 80,86 };

static void repair_interp_channel(BYTE* row, int w, int ch, const int* spans, int nPairs, int refW, int strength)
{
    if (strength <= 0) return;
    for (int i = 0; i < nPairs; i++) {
        int x0 = spans[i * 2], x1 = spans[i * 2 + 1];
        if (refW != w) {
            x0 = x0 * w / refW;
            x1 = x1 * w / refW;
        }
        if (x0 < 1) x0 = 1;
        if (x1 > w - 2) x1 = w - 2;
        if (x1 < x0) continue;
        int left = row[(x0 - 1) * 3 + ch];
        int right = row[(x1 + 1) * 3 + ch];
        int n = x1 - x0 + 2;
        for (int x = x0; x <= x1; x++) {
            int t = x - x0 + 1;
            int interp = (left * (n - 1 - t) + right * t) / (n - 1);
            int idx = x * 3 + ch;
            int orig = row[idx];
            row[idx] = (BYTE)clamp255((orig * (100 - strength) + interp * strength + 50) / 100);
        }
    }
}

static void repair_manual_channel(BYTE* row, int w, int ch, int strength, const ScanSettings* s)
{
    if (strength <= 0) return;
    for (int bi = 0; bi < s->StripBandCount; bi++) {
        int x0 = (s->StripBandX[bi] * w + 1240) / 2480;
        int width = (s->StripBandW[bi] * w + 1240) / 2480;
        if (width < 1) width = 1;
        if (x0 < 1) x0 = 1;
        if (x0 + width > w - 1) {
            width = w - 1 - x0;
            if (width < 1) continue;
        }
        int x1 = x0 + width - 1;
        int left = row[(x0 - 1) * 3 + ch];
        int right = row[(x1 + 1) * 3 + ch];
        int n = x1 - x0 + 2;
        for (int x = x0; x <= x1; x++) {
            int t = x - x0 + 1;
            int interp = (left * (n - 1 - t) + right * t) / (n - 1);
            int idx = x * 3 + ch;
            int orig = row[idx];
            row[idx] = (BYTE)clamp255((orig * (100 - strength) + interp * strength + 50) / 100);
        }
    }
}

static void repair_auto_channel(BYTE* row, int w, int ch, int strength)
{
    if (strength <= 0 || w < 3) return;
    BYTE* orig = (BYTE*)malloc((size_t)w);
    if (!orig) return;
    for (int x = 0; x < w; x++) orig[x] = row[x * 3 + ch];
    for (int x = 1; x < w - 1; x++) {
        int l = orig[x - 1], c = orig[x], r = orig[x + 1];
        int dl = c - l; if (dl < 0) dl = -dl;
        int dr = c - r; if (dr < 0) dr = -dr;
        int d0 = l - r; if (d0 < 0) d0 = -d0;
        if (dl > 24 && dr > 24 && d0 <= 12) {
            int interp = (l + r) / 2;
            row[x * 3 + ch] = (BYTE)clamp255((c * (100 - strength) + interp * strength + 50) / 100);
        }
    }
    free(orig);
}

static void repair_row_native(BYTE* row, int w, const ScanSettings* s)
{
    if (!s->StripRepairEnabled || w < 3) return;
    if (s->StripMode == 1) {
        if (s->StripManualUseCalibrated) {
            repair_interp_channel(row, w, 0, NativeBlueSpans, 6, 1273, s->StripStrength);
            repair_interp_channel(row, w, 1, NativeGreenSpans, 2, 1273, s->StripStrength);
        }
        repair_manual_channel(row, w, 0, s->StripStrength, s);
        repair_manual_channel(row, w, 1, s->StripStrength, s);
        return;
    }
    if (s->StripMode == 2) {
        repair_auto_channel(row, w, 0, s->StripStrength);
        repair_auto_channel(row, w, 1, s->StripStrength);
        return;
    }
    repair_interp_channel(row, w, 0, NativeBlueSpans, 6, 1273, s->StripStrength);
    repair_interp_channel(row, w, 1, NativeGreenSpans, 2, 1273, s->StripStrength);
}

static int apply_contrast_brightness(int c, const ScanSettings* s)
{
    int v = ((c - 128) * s->Contrast) / 100 + 128 + s->Brightness;
    return clamp255(v);
}

static int transform_pixel3(BYTE* p, int estimate, const ScanSettings* s)
{
    if (!estimate) return 1;
    int b = p[0];
    int g = p[1];
    if (!s->ColorFineEnabled) {
        int bw = (b * 237) >> 8;
        int r = (g + bw) >> 1;
        p[0] = (BYTE)bw;
        p[2] = (BYTE)r;
        return 1;
    }
    int k = (s->ColorStrength * 256) / 100;
    int alpha = (s->RedBlend * 256) / 100;
    int d = b - interp_table(NativeHPoints, 17, g);
    int deltaB = (k * d + 128) >> 8;
    int deltaR = (alpha * k * d + 32768) >> 16;
    int b0 = g + deltaB + s->TintMG + s->TintBY;
    int r0 = g + deltaR + s->TintMG - (s->TintBY >> 1);
    int g0 = g;
    p[0] = (BYTE)apply_contrast_brightness(clamp255(b0), s);
    p[1] = (BYTE)apply_contrast_brightness(clamp255(g0), s);
    p[2] = (BYTE)apply_contrast_brightness(clamp255(r0), s);
    return 1;
}

static void transform_row(BYTE* row, int w, int estimate, const ScanSettings* s)
{
    if (s->StripRepairEnabled) repair_row_native(row, w, s);
    if (estimate) {
        for (int x = 0; x < w; x++) transform_pixel3(row + (size_t)x * 3, 1, s);
    }
}

static int transform_dib(BYTE* p, int estimate, const ScanSettings* s)
{
    if (!p) return 0;
    BITMAPINFOHEADER* bi = (BITMAPINFOHEADER*)p;
    if (bi->biSize != 40 || bi->biPlanes != 1 || bi->biBitCount != 24 || bi->biCompression != BI_RGB) return 0;
    int w = bi->biWidth;
    int h = bi->biHeight;
    if (w < 400 || w > 12000) return 0;
    int rows = h < 0 ? -h : h;
    if (rows < 400 || rows > 20000) return 0;
    size_t stride = ((size_t)w * 3 + 3) & ~(size_t)3;
    BYTE* px = p + bi->biSize;
    for (int y = 0; y < rows; y++) {
        BYTE* row = px + (size_t)y * stride;
        transform_row(row, w, estimate, s);
    }
    return 1;
}

static int transform_mem_xfer(pTW_IMAGEMEMXFER xf, int estimate, const ScanSettings* s)
{
    if (!xf || !xf->Memory.TheMem || xf->BytesWritten == 0) return 0;
    if (xf->Columns < 1 || xf->Rows < 1 || xf->BytesPerRow < (TW_UINT32)xf->Columns * 3) return 0;
    if ((unsigned __int64)xf->Rows * xf->BytesPerRow > xf->BytesWritten) return 0;
    BYTE* base = (BYTE*)xf->Memory.TheMem;
    for (TW_UINT32 r = 0; r < xf->Rows; r++) {
        BYTE* row = base + (size_t)r * xf->BytesPerRow;
        transform_row(row, (int)xf->Columns, estimate, s);
    }
    return 1;
}

static int transform_bmp_file(const char* path, int estimate, const ScanSettings* s)
{
    if (!path || !path[0]) return 0;
    FILE* f = fopen(path, "rb+");
    if (!f) return 0;
    unsigned char fileHdr[14];
    unsigned char dibHdr[40];
    int ok = 0;
    if (fread(fileHdr, 1, 14, f) == 14 && fread(dibHdr, 1, 40, f) == 40 && fileHdr[0] == 'B' && fileHdr[1] == 'M') {
        BITMAPINFOHEADER* bi = (BITMAPINFOHEADER*)dibHdr;
        DWORD offBits = (DWORD)fileHdr[10] | ((DWORD)fileHdr[11] << 8) | ((DWORD)fileHdr[12] << 16) | ((DWORD)fileHdr[13] << 24);
        if (bi->biSize == 40 && bi->biPlanes == 1 && bi->biBitCount == 24 && bi->biCompression == BI_RGB) {
            int w = bi->biWidth;
            int h = bi->biHeight;
            int rows = h < 0 ? -h : h;
            if (w >= 400 && w <= 12000 && rows >= 400 && rows <= 20000) {
                size_t stride = ((size_t)w * 3 + 3) & ~(size_t)3;
                unsigned __int64 total64 = (unsigned __int64)stride * rows;
                if (total64 > 0 && total64 <= 400000000ULL) {
                    size_t total = (size_t)total64;
                    BYTE* data = (BYTE*)malloc(total);
                    if (data && fseek(f, (long)offBits, SEEK_SET) == 0 && fread(data, 1, total, f) == total) {
                        for (int y = 0; y < rows; y++) {
                            BYTE* row = data + (size_t)y * stride;
                            transform_row(row, w, estimate, s);
                        }
                        if (fseek(f, (long)offBits, SEEK_SET) == 0) {
                            ok = (fwrite(data, 1, total, f) == total);
                            fflush(f);
                        }
                    }
                    if (data) free(data);
                }
            }
        }
    }
    fclose(f);
    return ok;
}

static WORD* align_dword(WORD* p)
{
    while ((((ULONG_PTR)p) & 3) != 0) { *p++ = 0; }
    return p;
}

static WORD* append_wstr(WORD* p, const wchar_t* s)
{
    while (*s) { *p++ = (WORD)(*s++); }
    *p++ = 0;
    return p;
}

static WORD* add_dlg_item(WORD* p, DWORD style, short x, short y, short cx, short cy, WORD id, const wchar_t* cls, const wchar_t* text)
{
    p = align_dword(p);
    DLGITEMTEMPLATE* item = (DLGITEMTEMPLATE*)p;
    item->style = style;
    item->dwExtendedStyle = 0;
    item->x = x; item->y = y; item->cx = cx; item->cy = cy;
    item->id = id;
    p = (WORD*)(item + 1);
    p = append_wstr(p, cls);
    p = append_wstr(p, text);
    *p++ = 0; /* no creation data */
    return p;
}

static INT_PTR CALLBACK ModeDialogProc(HWND hDlg, UINT msg, WPARAM wParam, LPARAM lParam)
{
    switch (msg) {
    case WM_INITDIALOG:
        CheckRadioButton(hDlg, 101, 102, lParam ? 101 : 102);
        CheckDlgButton(hDlg, 105, g_dialog_color_fine ? BST_CHECKED : BST_UNCHECKED);
        CheckDlgButton(hDlg, 106, g_dialog_strip_repair ? BST_CHECKED : BST_UNCHECKED);
        SetForegroundWindow(hDlg);
        SetFocus(hDlg);
        return TRUE;
    case WM_COMMAND:
        if (LOWORD(wParam) == IDOK) {
            g_dialog_choice = (IsDlgButtonChecked(hDlg, 101) == BST_CHECKED) ? 1 : 0;
            g_dialog_color_fine = (IsDlgButtonChecked(hDlg, 105) == BST_CHECKED) ? 1 : 0;
            g_dialog_strip_repair = (IsDlgButtonChecked(hDlg, 106) == BST_CHECKED) ? 1 : 0;
            EndDialog(hDlg, IDOK);
            return TRUE;
        }
        if (LOWORD(wParam) == IDCANCEL) {
            EndDialog(hDlg, IDCANCEL);
            return TRUE;
        }
        break;
    case WM_CLOSE:
        EndDialog(hDlg, IDCANCEL);
        return TRUE;
    }
    return FALSE;
}

static int panel_running(void)
{
    return FindWindowW(NULL, L"CanoScan 3200F Control Panel") != NULL;
}

static int show_mode_dialog(HWND owner, int* estimate, ScanSettings* s)
{
    BYTE buf[2048];
    memset(buf, 0, sizeof(buf));
    int panel = panel_running();
    const wchar_t* warning = panel
        ? L"WARNING: CanoScanControlPanel is currently running. Close it before continuing; only one program can use the scanner at a time."
        : L"Before scanning, close CanoScanControlPanel if it is open. Only one program can use the scanner at a time.";
    DLGTEMPLATE* dlg = (DLGTEMPLATE*)buf;
    dlg->style = DS_MODALFRAME | DS_CENTER | WS_POPUP | WS_CAPTION | WS_SYSMENU | WS_VISIBLE;
    dlg->dwExtendedStyle = 0;
    dlg->cdit = 10;
    dlg->x = 0; dlg->y = 0; dlg->cx = 270; dlg->cy = 184;
    WORD* p = (WORD*)(dlg + 1);
    *p++ = 0; /* menu */
    *p++ = 0; /* default dialog class */
    p = append_wstr(p, L"CanoScan 3200F - Color Mode");
    p = add_dlg_item(p, WS_CHILD | WS_VISIBLE, 10, 7, 250, 10, 100, L"Static", L"Choose the color mode before ScanGear opens:");
    p = add_dlg_item(p, WS_CHILD | WS_VISIBLE | WS_TABSTOP | WS_GROUP | BS_AUTORADIOBUTTON, 12, 22, 246, 10, 101, L"Button", L"Estimated RGB (recommended - removes red-channel bands)");
    p = add_dlg_item(p, WS_CHILD | WS_VISIBLE | WS_TABSTOP | BS_AUTORADIOBUTTON, 12, 36, 246, 10, 102, L"Button", L"Raw RGB (untouched Canon output - red-channel fault visible)");
    p = add_dlg_item(p, WS_CHILD | WS_VISIBLE, 10, 52, 250, 22, 103, L"Static", L"Estimated RGB rebuilds missing red from green and blue; red-only ink appears neutral gray.");
    p = add_dlg_item(p, WS_CHILD | WS_VISIBLE, 10, 78, 250, 22, 104, L"Static", warning);
    p = add_dlg_item(p, WS_CHILD | WS_VISIBLE | WS_TABSTOP | BS_AUTOCHECKBOX, 10, 104, 250, 10, 105, L"Button", L"Enable fine color controls (Estimated RGB)");
    p = add_dlg_item(p, WS_CHILD | WS_VISIBLE | WS_TABSTOP | BS_AUTOCHECKBOX, 10, 118, 250, 10, 106, L"Button", L"Enable vertical strip repair");
    p = add_dlg_item(p, WS_CHILD | WS_VISIBLE, 10, 134, 250, 20, 107, L"Static", L"Fine values are edited in Control Panel > Advanced settings and shared with ScanGear.");
    p = add_dlg_item(p, WS_CHILD | WS_VISIBLE | WS_TABSTOP | BS_DEFPUSHBUTTON, 80, 160, 100, 16, IDOK, L"Button", L"Continue to ScanGear");
    p = add_dlg_item(p, WS_CHILD | WS_VISIBLE | WS_TABSTOP | BS_PUSHBUTTON, 188, 160, 68, 16, IDCANCEL, L"Button", L"Cancel");
    align_dword(p);
    g_dialog_choice = *estimate ? 1 : 0;
    g_dialog_color_fine = s->ColorFineEnabled ? 1 : 0;
    g_dialog_strip_repair = s->StripRepairEnabled ? 1 : 0;
    proxy_log("mode dialog: panel_running=%d color_fine=%d strip=%d", panel, s->ColorFineEnabled, s->StripRepairEnabled);
    INT_PTR rc = DialogBoxIndirectParamW(g_self, dlg, IsWindow(owner) ? owner : NULL, ModeDialogProc, (LPARAM)(*estimate ? 1 : 0));
    if (rc == IDOK) {
        *estimate = g_dialog_choice;
        s->ColorFineEnabled = g_dialog_color_fine;
        s->StripRepairEnabled = g_dialog_strip_repair;
        return 1;
    }
    return 0;
}

static int warn_if_panel_running(HWND owner)
{
    while (panel_running()) {
        int r = MessageBoxW(IsWindow(owner) ? owner : NULL,
            L"CanoScanControlPanel is currently running.\n\n"
            L"Close the control panel before scanning with ScanGear or another TWAIN application. "
            L"Only one program can use the scanner at a time.\n\n"
            L"Close it now, then click Retry. Click Cancel to abort the scan.",
            L"CanoScan 3200F - Close Control Panel",
            MB_RETRYCANCEL | MB_ICONWARNING | MB_SETFOREGROUND | MB_TOPMOST);
        proxy_log("panel running warning result=%d", r);
        if (r != IDRETRY) return 0;
    }
    return 1;
}

TW_UINT16 TW_CALLINGSTYLE DS_Entry(pTW_IDENTITY pOrigin, TW_UINT32 DG, TW_UINT16 DAT, TW_UINT16 MSG, TW_MEMREF pData)
{
    if (!g_initialized) init_proxy();
    if (!g_real_entry) return TWRC_FAILURE;

    if (DG == DG_CONTROL && DAT == DAT_USERINTERFACE && (MSG == MSG_ENABLEDS || MSG == MSG_ENABLEDSUIONLY)) {
        HWND owner = NULL;
        if (pData) owner = (HWND)((pTW_USERINTERFACE)pData)->hParent;
        if (!warn_if_panel_running(owner)) {
            proxy_log("mode dialog cancelled: control panel still running");
            return TWRC_CANCEL;
        }
        load_scan_settings(&g_settings);
        int selected = g_settings.DefaultColorMode ? 1 : 0;
        if (!show_mode_dialog(owner, &selected, &g_settings)) {
            proxy_log("mode dialog cancelled");
            return TWRC_CANCEL;
        }
        g_estimate_red = selected;
        save_proxy_dialog_settings(&g_settings);
        proxy_log("mode selected: %s fine=%d strength=%d blend=%d strip=%d mode=%d x=%d w=%d",
            g_estimate_red ? "estimated RGB" : "raw RGB", g_settings.ColorFineEnabled,
            g_settings.ColorStrength, g_settings.RedBlend, g_settings.StripRepairEnabled,
            g_settings.StripMode, g_settings.StripX, g_settings.StripWidth);
    }

    if (DG == DG_CONTROL && DAT == DAT_SETUPFILEXFER && MSG == MSG_SET && pData) {
        pTW_SETUPFILEXFER sf = (pTW_SETUPFILEXFER)pData;
        size_t n = strnlen(sf->FileName, 255);
        memcpy(g_xfer_path, sf->FileName, n);
        g_xfer_path[n] = 0;
        g_xfer_format = sf->Format;
        proxy_log("setup file xfer: format=%u path=%s", (unsigned)g_xfer_format, g_xfer_path);
    }

    TW_UINT16 rc = g_real_entry(pOrigin, DG, DAT, MSG, pData);

    if ((g_estimate_red || g_settings.StripRepairEnabled) && pData) {
        if (DG == DG_IMAGE && DAT == DAT_IMAGENATIVEXFER && MSG == MSG_GET && (rc == TWRC_SUCCESS || rc == TWRC_XFERDONE)) {
            TW_HANDLE hDib = *(TW_HANDLE*)pData;
            if (hDib) {
                BYTE* p = (BYTE*)GlobalLock(hDib);
                if (p) {
                    int changed = transform_dib(p, g_estimate_red, &g_settings);
                    proxy_log("native DIB transform changed=%d", changed);
                    GlobalUnlock(hDib);
                }
            }
        } else if (DG == DG_IMAGE && DAT == DAT_IMAGEMEMXFER && MSG == MSG_GET && (rc == TWRC_SUCCESS || rc == TWRC_XFERDONE)) {
            int changed = transform_mem_xfer((pTW_IMAGEMEMXFER)pData, g_estimate_red, &g_settings);
            proxy_log("mem xfer transform changed=%d", changed);
        } else if (DG == DG_IMAGE && DAT == DAT_IMAGEFILEXFER && MSG == MSG_GET && (rc == TWRC_SUCCESS || rc == TWRC_XFERDONE)) {
            if (g_xfer_format == TWFF_BMP) {
                int changed = transform_bmp_file(g_xfer_path, g_estimate_red, &g_settings);
                proxy_log("BMP file transform changed=%d path=%s", changed, g_xfer_path);
            }
        }
    }
    return rc;
}

BOOL WINAPI DllMain(HINSTANCE hinst, DWORD reason, LPVOID reserved)
{
    (void)reserved;
    if (reason == DLL_PROCESS_ATTACH) {
        g_self = hinst;
        DisableThreadLibraryCalls(hinst);
    }
    return TRUE;
}
