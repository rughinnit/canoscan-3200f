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
 */

#define WIN32_LEAN_AND_MEAN
#include <windows.h>
#include <stdio.h>
#include <stdlib.h>
#include <stdarg.h>
#include <string.h>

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

static HINSTANCE g_self = NULL;
static HMODULE g_real_module = NULL;
static REAL_DS_ENTRY g_real_entry = NULL;
static int g_initialized = 0;
static int g_estimate_red = 1;
static int g_dialog_choice = 1;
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

static int transform_pixel3(BYTE* p)
{
    int b = p[0];
    int g = p[1];
    int bw = (b * 237) >> 8;
    int r = (g + bw) >> 1;
    p[0] = (BYTE)bw;
    p[2] = (BYTE)r;
    return 1;
}

static int transform_dib(BYTE* p)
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
        for (int x = 0; x < w; x++) transform_pixel3(row + (size_t)x * 3);
    }
    return 1;
}

static int transform_mem_xfer(pTW_IMAGEMEMXFER xf)
{
    if (!xf || !xf->Memory.TheMem || xf->BytesWritten == 0) return 0;
    if (xf->Columns < 1 || xf->Rows < 1 || xf->BytesPerRow < (TW_UINT32)xf->Columns * 3) return 0;
    if ((unsigned __int64)xf->Rows * xf->BytesPerRow > xf->BytesWritten) return 0;
    BYTE* base = (BYTE*)xf->Memory.TheMem;
    for (TW_UINT32 r = 0; r < xf->Rows; r++) {
        BYTE* row = base + (size_t)r * xf->BytesPerRow;
        for (TW_UINT32 x = 0; x < xf->Columns; x++) transform_pixel3(row + (size_t)x * 3);
    }
    return 1;
}

static int transform_bmp_file(const char* path)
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
                            for (int x = 0; x < w; x++) transform_pixel3(row + (size_t)x * 3);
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
        SetForegroundWindow(hDlg);
        SetFocus(hDlg);
        return TRUE;
    case WM_COMMAND:
        if (LOWORD(wParam) == IDOK) {
            g_dialog_choice = (IsDlgButtonChecked(hDlg, 101) == BST_CHECKED) ? 1 : 0;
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

static int show_mode_dialog(HWND owner, int* estimate)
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
    dlg->cdit = 7;
    dlg->x = 0; dlg->y = 0; dlg->cx = 270; dlg->cy = 154;
    WORD* p = (WORD*)(dlg + 1);
    *p++ = 0; /* menu */
    *p++ = 0; /* default dialog class */
    p = append_wstr(p, L"CanoScan 3200F - Color Mode");
    p = add_dlg_item(p, WS_CHILD | WS_VISIBLE, 10, 7, 250, 10, 100, L"Static", L"Choose the color mode before ScanGear opens:");
    p = add_dlg_item(p, WS_CHILD | WS_VISIBLE | WS_TABSTOP | WS_GROUP | BS_AUTORADIOBUTTON, 12, 22, 246, 10, 101, L"Button", L"Estimated RGB (recommended - removes red-channel bands)");
    p = add_dlg_item(p, WS_CHILD | WS_VISIBLE | WS_TABSTOP | BS_AUTORADIOBUTTON, 12, 36, 246, 10, 102, L"Button", L"Raw RGB (untouched Canon output - red-channel fault visible)");
    p = add_dlg_item(p, WS_CHILD | WS_VISIBLE, 10, 54, 250, 22, 103, L"Static", L"Estimated RGB rebuilds missing red from green and blue; red-only ink appears neutral gray.");
    p = add_dlg_item(p, WS_CHILD | WS_VISIBLE, 10, 82, 250, 30, 104, L"Static", warning);
    p = add_dlg_item(p, WS_CHILD | WS_VISIBLE | WS_TABSTOP | BS_DEFPUSHBUTTON, 80, 124, 100, 16, IDOK, L"Button", L"Continue to ScanGear");
    p = add_dlg_item(p, WS_CHILD | WS_VISIBLE | WS_TABSTOP | BS_PUSHBUTTON, 188, 124, 68, 16, IDCANCEL, L"Button", L"Cancel");
    align_dword(p);
    proxy_log("mode dialog: panel_running=%d", panel);
    INT_PTR rc = DialogBoxIndirectParamW(g_self, dlg, IsWindow(owner) ? owner : NULL, ModeDialogProc, (LPARAM)(*estimate ? 1 : 0));
    if (rc == IDOK) {
        *estimate = g_dialog_choice;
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
        int selected = 1;
        if (!show_mode_dialog(owner, &selected)) {
            proxy_log("mode dialog cancelled");
            return TWRC_CANCEL;
        }
        g_estimate_red = selected;
        proxy_log("mode selected: %s", g_estimate_red ? "estimated RGB" : "raw RGB");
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

    if (g_estimate_red && pData) {
        if (DG == DG_IMAGE && DAT == DAT_IMAGENATIVEXFER && MSG == MSG_GET && (rc == TWRC_SUCCESS || rc == TWRC_XFERDONE)) {
            TW_HANDLE hDib = *(TW_HANDLE*)pData;
            if (hDib) {
                BYTE* p = (BYTE*)GlobalLock(hDib);
                if (p) {
                    int changed = transform_dib(p);
                    proxy_log("native DIB transform changed=%d", changed);
                    GlobalUnlock(hDib);
                }
            }
        } else if (DG == DG_IMAGE && DAT == DAT_IMAGEMEMXFER && MSG == MSG_GET && (rc == TWRC_SUCCESS || rc == TWRC_XFERDONE)) {
            transform_mem_xfer((pTW_IMAGEMEMXFER)pData);
        } else if (DG == DG_IMAGE && DAT == DAT_IMAGEFILEXFER && MSG == MSG_GET && (rc == TWRC_SUCCESS || rc == TWRC_XFERDONE)) {
            if (g_xfer_format == TWFF_BMP) {
                int changed = transform_bmp_file(g_xfer_path);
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
