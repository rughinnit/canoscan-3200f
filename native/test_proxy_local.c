/*
 * Copyright (C) 2026 rughinnit
 * SPDX-License-Identifier: GPL-2.0-or-later
 */

#define WIN32_LEAN_AND_MEAN
#include <windows.h>
#include <stdio.h>
#include <stdlib.h>
#include <string.h>
#include "twain_proxy.c"

static void legacy_off_settings(ScanSettings* s)
{
    settings_defaults(s);
    s->ColorFineEnabled = 0;
    s->StripRepairEnabled = 0;
}

static int test_dib(void)
{
    int w = 601, h = 401;
    size_t stride = ((size_t)w * 3 + 3) & ~(size_t)3;
    size_t total = 40 + stride * h;
    BYTE* buf = (BYTE*)calloc(1, total);
    if (!buf) return 0;
    BITMAPINFOHEADER* bi = (BITMAPINFOHEADER*)buf;
    bi->biSize = 40; bi->biWidth = w; bi->biHeight = h; bi->biPlanes = 1; bi->biBitCount = 24;
    BYTE* px = buf + 40;
    for (int y = 0; y < h; y++) {
        BYTE* row = px + y * stride;
        for (int x = 0; x < w; x++) { row[x * 3] = 100; row[x * 3 + 1] = 50; row[x * 3 + 2] = 0; }
        row[stride - 1] = 0x5A; /* row padding marker */
    }
    ScanSettings s;
    legacy_off_settings(&s);
    int ok = transform_dib(buf, 1, &s);
    int pass = ok && px[0] == 92 && px[1] == 50 && px[2] == 71 &&
               px[stride + 100 * 3] == 92 && px[stride + 100 * 3 + 1] == 50 && px[stride + 100 * 3 + 2] == 71 &&
               px[stride - 1] == 0x5A;
    printf("dib legacy transform=%d first=%u,%u,%u row1=%u,%u,%u pass=%d\n",
        ok, px[0], px[1], px[2], px[stride + 100 * 3], px[stride + 100 * 3 + 1], px[stride + 100 * 3 + 2], pass);
    free(buf);
    return pass;
}

static int test_mem(void)
{
    int w = 601, rows = 2;
    size_t stride = ((size_t)w * 3 + 3) & ~(size_t)3;
    BYTE* data = (BYTE*)malloc(stride * rows);
    for (size_t i = 0; i < stride * rows; i++) data[i] = 0;
    for (int y = 0; y < rows; y++) {
        BYTE* row = data + y * stride;
        for (int x = 0; x < w; x++) { row[x * 3] = 100; row[x * 3 + 1] = 50; }
    }
    TW_IMAGEMEMXFER xf;
    memset(&xf, 0, sizeof(xf));
    xf.Columns = w; xf.Rows = rows; xf.BytesPerRow = (TW_UINT32)stride; xf.BytesWritten = (TW_UINT32)(stride * rows);
    xf.Memory.TheMem = data;
    ScanSettings s;
    legacy_off_settings(&s);
    int ok = transform_mem_xfer(&xf, 1, &s);
    int pass = ok && data[0] == 92 && data[1] == 50 && data[2] == 71 && data[stride + 300] == 92;
    printf("mem legacy transform=%d pass=%d\n", ok, pass);
    free(data);
    return pass;
}

static int test_fine_color(void)
{
    ScanSettings s;
    settings_defaults(&s);
    s.ColorFineEnabled = 1;
    s.StripRepairEnabled = 0;
    BYTE p[3] = { 100, 50, 0 };
    int ok = transform_pixel3(p, 1, &s);
    int pass = ok && p[0] == 77 && p[1] == 50 && p[2] == 64;
    printf("fine color=%d bgr=%u,%u,%u pass=%d\n", ok, p[0], p[1], p[2], pass);
    return pass;
}

static int test_strip_repair(void)
{
    int w = 601;
    BYTE* row = (BYTE*)malloc((size_t)w * 3);
    for (int x = 0; x < w; x++) { row[x * 3] = 100; row[x * 3 + 1] = 100; row[x * 3 + 2] = 100; }
    row[300 * 3] = 0;
    row[300 * 3 + 1] = 0;
    row[300 * 3 + 2] = 0;
    ScanSettings s;
    settings_defaults(&s);
    s.ColorFineEnabled = 0;
    s.StripRepairEnabled = 1;
    s.StripMode = 2;
    s.StripStrength = 100;
    transform_row(row, w, 0, &s);
    int pass = row[300 * 3] == 100 && row[300 * 3 + 1] == 100 && row[300 * 3 + 2] == 0;
    printf("auto strip raw bgr=%u,%u,%u pass=%d\n", row[300 * 3], row[300 * 3 + 1], row[300 * 3 + 2], pass);
    free(row);
    return pass;
}

int main(int argc, char** argv)
{
    build_log_path();
    int ok = 1;
    if (argc > 1 && strcmp(argv[1], "--dialog") == 0) {
        g_self = GetModuleHandleW(NULL);
        ScanSettings s;
        settings_defaults(&s);
        int sel = 1;
        int r = show_mode_dialog(NULL, &sel, &s);
        printf("dialog_ok=%d sel=%d fine=%d strip=%d\n", r, sel, s.ColorFineEnabled, s.StripRepairEnabled);
        fflush(stdout);
        return 0;
    }
    ok &= test_dib();
    ok &= test_mem();
    ok &= test_fine_color();
    ok &= test_strip_repair();
    printf("LOCAL RESULT=%s\n", ok ? "PASS" : "FAIL");
    return ok ? 0 : 1;
}
