#define WIN32_LEAN_AND_MEAN
#include <windows.h>
#include <stdio.h>
#include <stdlib.h>
#include <string.h>
#include "twain_proxy.c"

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
    int ok = transform_dib(buf);
    int pass = ok && px[0] == 92 && px[1] == 50 && px[2] == 71 &&
               px[stride + 100 * 3] == 92 && px[stride + 100 * 3 + 1] == 50 && px[stride + 100 * 3 + 2] == 71 &&
               px[stride - 1] == 0x5A;
    printf("dib transform=%d first=%u,%u,%u row1=%u,%u,%u pass=%d\n",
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
    int ok = transform_mem_xfer(&xf);
    int pass = ok && data[0] == 92 && data[1] == 50 && data[2] == 71 && data[stride + 300] == 92;
    printf("mem transform=%d pass=%d\n", ok, pass);
    free(data);
    return pass;
}

int main(int argc, char** argv)
{
    build_log_path();
    int ok = 1;
    if (argc > 1 && strcmp(argv[1], "--dialog") == 0) {
        g_self = GetModuleHandleW(NULL);
        int sel = 1;
        int r = show_mode_dialog(NULL, &sel);
        printf("dialog_ok=%d sel=%d\n", r, sel);
        fflush(stdout);
        return 0;
    }
    ok &= test_dib();
    ok &= test_mem();
    printf("LOCAL RESULT=%s\n", ok ? "PASS" : "FAIL");
    return ok ? 0 : 1;
}
