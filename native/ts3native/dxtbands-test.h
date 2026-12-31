// TestDxtBands ([DxtBands], dxtbands.cpp). Included by selftest.cpp. The encoders are stand-ins with the game's row layout.
static volatile LONG g_dxTCalls, g_dxTOther, g_dxTBadFpu, g_dxTCarry;
static DWORD g_dxTTid;
static unsigned short g_dxTCw;
static unsigned int g_dxTCsr;
static void DxTEncode(const DbDst* d, const DbSrc* s, DWORD bytes) {
    InterlockedIncrement(&g_dxTCalls);
    if (GetCurrentThreadId() != g_dxTTid) {
        InterlockedIncrement(&g_dxTOther);
        if (GetX87() != g_dxTCw || (_mm_getcsr() & 0xFFC0) != (g_dxTCsr & 0xFFC0)) InterlockedIncrement(&g_dxTBadFpu);
    }
    DWORD carry = 0;  // g_dxTCarry: a value handed from block to block, which bands must break
    for (DWORD y = 0; y < d->h; y += 4)
        for (DWORD x = 0; x < d->w; x += 4) {
            DWORD h = 0x811C9DC5 + (g_dxTCarry ? carry++ : 0);
            for (DWORD r = 0; r < 4; r++)
                for (DWORD c = 0; c < 16; c++) h = (h ^ s->bits[(y + r) * s->pitch + x * 4 + c]) * 0x01000193;
            for (DWORD i = 0; i < bytes; i++) d->bits[y / 4 * d->pitch + x / 4 * bytes + i] = (u8)(h >> (i % 4 * 8)) ^ (u8)i;
        }
}
static void __cdecl DxTEncode1(const DbDst* d, const DbSrc* s) { DxTEncode(d, s, 8); }
static void __cdecl DxTEncode5(const DbDst* d, const DbSrc* s) { DxTEncode(d, s, 16); }

static u8 g_dxTSrc[264 * 4 * 260], g_dxTA[(66 * 16 + 24) * 65], g_dxTB[(66 * 16 + 24) * 65];
// one picture through the stand-in and through DbEncode: same bytes, padding untouched
static void DxTSame(int kind, DWORD w, DWORD h) {
    const DWORD pitch = w / 4 * DbBlockBytes(kind) + 24;
    const DbSrc s = {g_dxTSrc, 0, 0, w * 4 + 32, 0x3D};
    DbDst a = {g_dxTA, w, h, pitch}, b = {g_dxTB, w, h, pitch};
    assert((SIZE_T)pitch * (h / 4) <= sizeof(g_dxTA) && (SIZE_T)s.pitch * h <= sizeof(g_dxTSrc));
    memset(g_dxTA, 0x77, sizeof(g_dxTA));
    memset(g_dxTB, 0x77, sizeof(g_dxTB));
    g_dbOrig[kind](&a, &s);
    DbEncode(kind, &b, &s);
    assert(!memcmp(g_dxTA, g_dxTB, sizeof(g_dxTA)));
}
static DWORD WINAPI DxTThread(LPVOID arg) {  // a second caller at the same time: busy or banded, always the right bytes
    u8* const out = (u8*)arg;
    const DbSrc s = {g_dxTSrc, 0, 0, 256 * 4, 0};
    const DbDst d = {out, 256, 256, 64 * 8};
    for (int i = 0; i < 200; i++) memset(out, 0, 64 * 8 * 64), DbEncode(0, &d, &s);
    return 0;
}

static void TestDxtBands() {
    DbEncodeFn const orig0 = g_dbOrig[0], orig1 = g_dbOrig[1];
    const int mode0 = g_dbMode, want0 = g_dbWant;
    const DWORD min0 = g_dbMinBlocks;
    g_dbOrig[0] = DxTEncode1, g_dbOrig[1] = DxTEncode5;
    g_dbWant = 3, g_dbLogAt = GetTickCount();
    g_dxTTid = GetCurrentThreadId(), g_dxTCw = GetX87(), g_dxTCsr = _mm_getcsr();
    for (DWORD i = 0; i < sizeof(g_dxTSrc); i++) g_dxTSrc[i] = (u8)(i * 2654435761u >> 13);

    // 1. what may be cut
    u8* const p = g_dxTA;
    const DbDst d = {p, 128, 128, 256};
    const DbSrc s = {g_dxTSrc, 0, 0, 512, 0};
    DbDst x = d;
    DbSrc y = s;
    assert(DbFits(0, d, s) && !DbFits(1, d, s));  // DXT5: format 0
    y.format = 0x3E, x.pitch = 512;
    assert(DbFits(1, x, y));
    x.pitch = 511;
    assert(!DbFits(1, x, y));
    x = d, x.w = 126;
    assert(!DbFits(0, x, s));
    x = d, x.h = 130;
    assert(!DbFits(0, x, s));
    x = d, x.h = 4;
    assert(!DbFits(0, x, s));  // one block row
    x = d, x.h = 0;
    assert(!DbFits(0, x, s));
    x = d, x.pitch = 0xFFFFFF00;
    assert(!DbFits(0, x, s));  // bottom-up
    y = s, y.pitch = 508;
    assert(!DbFits(0, d, y));
    y = s, y.bits = p + 256 * 32 - 1;
    assert(!DbFits(0, d, y));  // overlap by one byte

    // 2. the limit: fixed first, then from the measured cost, inside its bounds
    const DbStats all0 = g_dbAll;
    g_dbMinBlocks = 0;
    memset(&g_dbAll, 0, sizeof(g_dbAll));
    assert(DbLimit(0) == DB_FIRST_LIMIT);
    g_dbAll.serial[0].blocks = 10000, g_dbAll.serial[0].cycles = 10000 * 1200;
    assert(DbLimit(0) == 1000 && DbLimit(1) == DB_FIRST_LIMIT);
    g_dbAll.serial[0].cycles = 1;
    assert(DbLimit(0) == DB_LIMIT_HI);
    g_dbAll.serial[0].cycles = (LONG64)10000 * 1000000;
    assert(DbLimit(0) == DB_LIMIT_LO);
    g_dbAll = all0;

    // 3. same bytes for sizes around the band split, small ones on the caller alone
    g_dbMode = 1, g_dbMinBlocks = 64;
    g_dxTCalls = 0;
    DxTSame(0, 16, 16);
    assert(g_dxTCalls == 2 && !g_dbTried);  // no thread for a small picture
    static const DWORD sizes[][2] = {{256, 256}, {256, 8}, {264, 60}, {128, 68}, {8, 256}, {4, 256}, {260, 132}};
    for (int k = 0; k < 2; k++)
        for (int i = 0; i < (int)(sizeof(sizes) / sizeof(sizes[0])); i++)
            for (int n = 0; n < 20; n++) DxTSame(k, sizes[i][0], sizes[i][1]);
    assert(g_dbTried && g_dbHelpers == 3 && !g_dbBusy && !g_dbActive && !g_dbRunning);

    // 4. helpers do take part, with the caller's control words
    const unsigned short cw = GetX87();
    const unsigned int csr = _mm_getcsr();
    SetX87(0x007F);
    _mm_setcsr(csr | 0x8000);
    g_dxTCw = 0x007F, g_dxTCsr = csr | 0x8000, g_dxTOther = 0, g_dxTBadFpu = 0;
    for (int n = 0; n < 2000 && !g_dxTOther; n++) DxTSame(0, 256, 256);
    SetX87(cw);
    _mm_setcsr(csr);
    assert(g_dxTOther > 0 && g_dxTBadFpu == 0);
    g_dxTCw = cw, g_dxTCsr = csr;

    // 5. busy: the game's path, one call with the whole picture
    g_dbBusy = 1, g_dxTCalls = 0;
    const LONG busy0 = g_dbAll.busy;
    DxTSame(0, 256, 256);
    assert(g_dxTCalls == 2 && g_dbAll.busy == busy0 + 1 && g_dbBusy == 1);
    g_dbBusy = 0;

    // 6. shadow: equal pictures count as same; a value carried across blocks is caught and the game's bytes are kept
    g_dbMode = 2;
    const LONG ok0 = g_dbAll.shadowOk, bad0 = g_dbAll.shadowBad;
    DxTSame(0, 256, 256);
    DxTSame(1, 256, 256);
    assert(g_dbAll.shadowOk == ok0 + 2 && g_dbAll.shadowBad == bad0);
    g_dxTCarry = 1;
    DxTSame(1, 256, 256);
    g_dxTCarry = 0;
    assert(g_dbAll.shadowOk == ok0 + 2 && g_dbAll.shadowBad == bad0 + 1);

    // 7. in turns: one of two big pictures is banded
    g_dbMode = 3;
    const LONG64 b0 = g_dbAll.banded[0].pics, s0 = g_dbAll.serial[0].pics;
    for (int n = 0; n < 10; n++) DxTSame(0, 256, 256);
    assert(g_dbAll.banded[0].pics == b0 + 5 && g_dbAll.serial[0].pics == s0 + 5);

    // 8. three callers at once
    g_dbMode = 1;
    static u8 out[3][64 * 8 * 64];
    HANDLE t[3];
    for (int i = 0; i < 3; i++) t[i] = CreateThread(NULL, 0, DxTThread, out[i], 0, NULL), assert(t[i]);
    WaitForMultipleObjects(3, t, TRUE, INFINITE);
    for (int i = 0; i < 3; i++) CloseHandle(t[i]);
    const DbSrc fs = {g_dxTSrc, 0, 0, 256 * 4, 0};
    const DbDst fd = {g_dxTA, 256, 256, 64 * 8};
    DxTEncode1(&fd, &fs);
    for (int i = 0; i < 3; i++) assert(!memcmp(out[i], g_dxTA, sizeof(out[i])));
    assert(!g_dbBusy && !g_dbActive && !g_dbRunning);

    g_dbOrig[0] = orig0, g_dbOrig[1] = orig1;
    g_dbMode = mode0, g_dbWant = want0, g_dbMinBlocks = min0;
    puts("dxt bands ok");
}
