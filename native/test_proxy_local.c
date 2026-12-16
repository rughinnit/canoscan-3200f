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

    // Multiple manual strips + strength above 100 percent should not crash and should repair both bands.
    int wm = 2480;
    BYTE* row2 = (BYTE*)malloc((size_t)wm * 3);
    for (int x = 0; x < wm; x++) { row2[x * 3] = 100; row2[x * 3 + 1] = 100; row2[x * 3 + 2] = 100; }
    int bandA[3] = { 100, 102, 0 };
    int bandB[3] = { 200, 202, 0 };
    for (int k = 0; k < 3; k++) {
        row2[bandA[k] * 3] = 0; row2[bandA[k] * 3 + 1] = 0;
        row2[bandB[k] * 3] = 0; row2[bandB[k] * 3 + 1] = 0;
    }
    ScanSettings sm;
    settings_defaults(&sm);
    sm.ColorFineEnabled = 0;
    sm.StripRepairEnabled = 1;
    sm.StripMode = 1;
    sm.StripStrength = 150;
    sm.StripBandCount = 2;
    sm.StripBandX[0] = 100; sm.StripBandW[0] = 3;
    sm.StripBandX[1] = 200; sm.StripBandW[1] = 3;
    transform_row(row2, wm, 0, &sm);
    int pass2 = row2[101 * 3] >= 99 && row2[101 * 3 + 1] >= 99 &&
                row2[201 * 3] >= 99 && row2[201 * 3 + 1] >= 99;
    printf("manual multi-strip strength150 bgr_a=%u,%u bgr_b=%u,%u pass=%d\n",
        row2[101 * 3], row2[101 * 3 + 1], row2[201 * 3], row2[201 * 3 + 1], pass2);
    free(row2);

    // Manual mode option: calibrated columns can be applied together with manual strips.
    int wn = 1273;
    BYTE* row3 = (BYTE*)malloc((size_t)wn * 3);
    int pass3 = 1;
    for (int passIdx = 0; passIdx < 2; passIdx++) {
        for (int x = 0; x < wn; x++) { row3[x * 3] = 100; row3[x * 3 + 1] = 100; row3[x * 3 + 2] = 100; }
        for (int x = 28; x <= 31; x++) row3[x * 3] = 0;      // native calibrated blue span
        for (int x = 513; x <= 514; x++) row3[x * 3 + 1] = 0; // manual strip at ref x=1000 width=3, green plane
        ScanSettings sc;
        settings_defaults(&sc);
        sc.ColorFineEnabled = 0;
        sc.StripRepairEnabled = 1;
        sc.StripMode = 1;
        sc.StripStrength = 100;
        sc.StripManualUseCalibrated = passIdx;
        sc.StripBandCount = 1;
        sc.StripBandX[0] = 1000; sc.StripBandW[0] = 3;
        transform_row(row3, wn, 0, &sc);
        if (passIdx == 0) {
            pass3 &= (row3[29 * 3] == 0 && row3[514 * 3 + 1] >= 99);
        } else {
            pass3 &= (row3[29 * 3] >= 99 && row3[514 * 3 + 1] >= 99);
        }
        printf("manual calibrated=%d cal=%u manualG=%u pass=%d\n",
            passIdx, row3[29 * 3], row3[514 * 3 + 1], pass3);
    }
    free(row3);
    return pass && pass2 && pass3;
}

int main(int argc, char** argv)
{
    build_log_path();
    int ok = 1;
    {
        ScanSettings ps;
        settings_defaults(&ps);
        parse_strip_bands(L"100:5;500:20;1000:12", &ps);
        int pass = ps.StripBandCount == 3 && ps.StripBandX[0] == 100 && ps.StripBandW[0] == 5 &&
                   ps.StripBandX[1] == 500 && ps.StripBandW[1] == 20 &&
                   ps.StripBandX[2] == 1000 && ps.StripBandW[2] == 12;
        printf("parse multi-bands count=%d pass=%d\n", ps.StripBandCount, pass);
        ok &= pass;
    }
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
