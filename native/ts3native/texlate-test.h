// Selftest of texlate.cpp: a texture is packed by the worker's code and stored in order, room by the packed size, the same key twice,
// a closed package, a tile locked one frame late.
static char g_txltDid[64];
static LONG g_txltRoom, g_txltRefs, g_txltLocks;
static DWORD g_txltIdx[7], g_txltStored[4], g_txltPkgVt[64], g_txltIdxVt[16], g_txltStVt[16], g_txltRefVt[2], g_txltHeapVt[4];
static u8 g_txltPkg[0x3A0], g_txltCache[0x40], g_txltStream[0x30], g_txltHeap[4], g_txltOut[8];
static TxlInfo g_txltInfo;
static void TxltDid(char c) { const size_t n = strlen(g_txltDid); if (n + 1 < sizeof(g_txltDid)) g_txltDid[n] = c, g_txltDid[n + 1] = 0; }
static DWORD __fastcall TxltCommit(void*, void*, DWORD, DWORD) { TxltDid('C'); return 1; }
static DWORD __fastcall TxltPack(void*, void*, DWORD, DWORD len, DWORD out, DWORD outLen, DWORD flag) {
    TxltDid('p'), *(u8**)(uintptr_t)out = g_txltOut, *(DWORD*)(uintptr_t)outLen = len / 4, *(WORD*)(uintptr_t)flag = 0xFFFF;
    return 1;
}
static DWORD __fastcall TxltAlloc(void*, void*, DWORD at, DWORD size, DWORD) {
    if ((LONG)size > g_txltRoom) return 0;
    TxltDid('a'), *(LONG*)(uintptr_t)at = 1000, g_txltRoom -= size;
    return 1;
}
static DWORD __fastcall TxltFree(void*, void*, DWORD, DWORD size, DWORD) { TxltDid('f'), g_txltRoom += size; return 1; }
static DWORD __fastcall TxltPut(void*, void*, DWORD src, DWORD at, DWORD) { TxltDid('w'); assert(at == 1000 && src == (DWORD)(uintptr_t)g_txltOut); return 1; }
static DWORD __fastcall TxltLock(void*, void*, DWORD) { g_txltLocks++; return 0; }
static DWORD __fastcall TxltUnlock(void*) { g_txltLocks--; return 0; }
static DWORD __fastcall TxltRoom(void*) { return g_txltRoom; }
static DWORD __fastcall TxltEvict(void*, void*, DWORD n) { TxltDid('e'), g_txltRoom += n; return n; }
static DWORD __fastcall TxltList(void*, void*, DWORD) { TxltDid('l'); return 1; }
static bool __cdecl TxltPick(u8*, DWORD lo, DWORD hi, DWORD group, DWORD* out) {  // counts on when the package has the key
    out[0] = lo, out[1] = hi, out[2] = 0xB2D882, out[3] = group;
    if (!memcmp(out, g_txltStored, 16)) out[3]++;
    return true;
}
static DWORD __fastcall TxltVoid(void*) { return 1; }
static DWORD __fastcall TxltRef(void*) { return ++g_txltRefs; }
static DWORD __fastcall TxltUnref(void*) { return --g_txltRefs; }
static DWORD __fastcall TxltHas(void*, void*, DWORD key, DWORD info) { if (memcmp((void*)(uintptr_t)key, g_txltStored, 16)) return 0; *(TxlInfo*)(uintptr_t)info = g_txltInfo; return 1; }
static DWORD __fastcall TxltIndex(void*, void*, DWORD key, DWORD info) { TxltDid('i'), memcpy(g_txltStored, (void*)(uintptr_t)key, 16), g_txltInfo = *(TxlInfo*)(uintptr_t)info; return 1; }
static DWORD __fastcall TxltLen(void*) { return 4000; }
static DWORD __fastcall TxltSeek(void*, void*, DWORD, DWORD) { return 1; }
static DWORD __fastcall TxltRead(void*, void*, DWORD to, DWORD n) { memset((void*)(uintptr_t)to, 7, n); return n; }
static DWORD __fastcall TxltDrop(void*, void*, DWORD p, DWORD) { assert(p == (DWORD)(uintptr_t)g_txltOut); TxltDid('x'); return 0; }
static DWORD __fastcall TxltCopy(void*, void*, DWORD) { TxltDid('g'); return 0; }
static DWORD __fastcall TxltTileLock(void* job, void*, DWORD ctx) {  // 0x5FDBF0
    const DWORD r = TxlCopy((u8*)job, NULL, 0);
    if (r) return r;
    TxltDid('k'), *(DWORD*)(uintptr_t)(ctx + 0xC) = 1;
    return 0;
}
static int __fastcall TxltStep(u8* job, void*, void* ctx) {
    DWORD& s = *(DWORD*)(job + 0x74);
    if (s == 2) { s = 3; return (int)TxltTileLock(job, NULL, (DWORD)(uintptr_t)ctx); }
    assert(s == 3 && *(DWORD*)((u8*)ctx + 0xC)), TxltDid('3');
    return *(DWORD*)((u8*)ctx + 0xC) = 0, s = 2, 0;
}
#define TXLT_VT(t, at, f) t[(at) / 4] = (DWORD)(uintptr_t)(f)
static void TestTexLate() {
    static_assert(sizeof(TxlInfo) == 16 && offsetof(TxlInfo, packed) == 12 && offsetof(TxlInfo, stored) == 14, "the index entry of 0x4A8AA0");
    static_assert(offsetof(Ts3nCounters, scqLate) == 0x4ED8, "hgSpare's last slot");
    const LONG late0 = ts3native_counters.scqLate;
    g_txlG = {TxltCommit, TxltPack, TxltAlloc, TxltFree, TxltPut, TxltLock, TxltUnlock, TxltRoom, TxltEvict, TxltList, TxltPick, TxltCopy, TxltTileLock, NULL};
    TXLT_VT(g_txltPkgVt, 0x24, TxltVoid), TXLT_VT(g_txltPkgVt, 0x9C, TxltVoid), TXLT_VT(g_txltIdxVt, 0x2C, TxltIndex), TXLT_VT(g_txltIdxVt, 0x30, TxltHas);
    TXLT_VT(g_txltStVt, 0x1C, TxltLen), TXLT_VT(g_txltStVt, 0x28, TxltSeek), TXLT_VT(g_txltStVt, 0x30, TxltRead), TXLT_VT(g_txltRefVt, 0, TxltRef), TXLT_VT(g_txltRefVt, 4, TxltUnref), TXLT_VT(g_txltHeapVt, 0xC, TxltDrop);
    *(DWORD**)g_txltPkg = g_txltPkgVt, *(DWORD**)(g_txltPkg + 4) = g_txltRefVt, *(u8**)(g_txltPkg + 0x10) = g_txltHeap, *(DWORD**)g_txltHeap = g_txltHeapVt;
    *(DWORD*)(g_txltPkg + 0x14) = 3, *(DWORD*)(g_txltPkg + 0x20) = 3, *(u8**)(g_txltPkg + 0x2D0) = (u8*)g_txltIdx, g_txltIdx[0] = (DWORD)(uintptr_t)g_txltIdxVt;
    *(u8**)(g_txltCache + 0x30) = g_txltPkg, *(DWORD*)(g_txltCache + 0x38) = 1 << 20, *(DWORD**)(g_txltStream + 0x28) = g_txltStVt;
    g_txlWake = CreateEventW(NULL, FALSE, FALSE, NULL), g_txlMain = GetCurrentThreadId(), g_txlWant = 3, ts3native_counters.scqLate = 1;
    DWORD key[4] = {1, 2, 0xB2D882, 0x4B00000}, other[4] = {9, 9, 9, 9}, out[4];
    // no write under way, or another entry (the list): the game's commit
    assert(TxlCommit(g_txltPkg, NULL, g_txltStream, key) == 1 && !strcmp(g_txltDid, "C"));
    g_txlKey = key, g_txlCache = g_txltCache, g_txltDid[0] = 0;
    assert(TxlRoom(g_txltPkg) == 0x7FFFFFFF && TxlCommit(g_txltPkg, NULL, g_txltStream, other) == 1 && !strcmp(g_txltDid, "C"));
    // the entry: packed, room made by the packed size (1000, not 4000), stored
    g_txltDid[0] = 0, g_txltRoom = 900;
    assert(TxlCommit(g_txltPkg, NULL, g_txltStream, key) == 1 && !g_txltDid[0] && g_txltRefs == 1);
    g_txlKey = NULL, assert(TxlRoom(g_txltPkg) == 900);
    TxlFrame(), assert(!g_txltDid[0]);  // not packed yet
    TxlWork(), assert(!strcmp(g_txltDid, "p"));
    TxlFrame(), assert(!strcmp(g_txltDid, "pe") && g_txltRoom == 4900);
    TxlWork(), assert(!strcmp(g_txltDid, "peawix") && !memcmp(g_txltStored, key, 16));
    assert(g_txltInfo.at == 1000 && g_txltInfo.size == 1000 && g_txltInfo.mem == 4000 && g_txltInfo.packed == 0xFFFF && g_txltInfo.stored == 1);
    TxlFrame(), assert(!g_txltRefs && !g_txltLocks && g_txlS.stored == 1 && TxlSlot());
    // a waiting entry with the key just picked is stored first, and the pick counts on
    key[0] = 5, g_txlKey = key, g_txlCache = g_txltCache, TxlCommit(g_txltPkg, NULL, g_txltStream, key), g_txlKey = NULL;
    TxlWork(), g_txltDid[0] = 0;
    assert(TxlPick(g_txltPkg, 5, 2, 0x4B00000, out) && out[3] == 0x4B00001 && !strcmp(g_txltDid, "awix") && g_txlS.flushed == 1 && !g_txltRefs);
    // a package that was closed meanwhile gets nothing; the buffer still goes back
    key[0] = 6, g_txlKey = key, TxlCommit(g_txltPkg, NULL, g_txltStream, key), g_txlKey = NULL;
    TxlWork(), *(DWORD*)(g_txltPkg + 0x14) = 0, *(u8**)(g_txltCache + 0x30) = NULL, g_txltDid[0] = 0;
    TxlFrame(), TxlWork(), TxlFrame();
    assert(!strcmp(g_txltDid, "x") && g_txlS.lost == 1 && !g_txltRefs && !g_txltLocks);
    // too many bytes waiting: no job
    assert(TxlTake(TXL_MAXBYTES) && !TxlTake(TXL_MAXBYTES + 1));
    // tiles: copy, enough for this frame, lock on the next; the direct path locks at once
    u8 job[0x98] = {}, dev[0x90] = {}, *devp = dev;
    g_txlDev = &devp;
    DWORD ctx[8] = {};
    *(DWORD*)(job + 0x74) = 2, *(DWORD*)(job + 0x88) = *(DWORD*)(dev + 0x44) = 4;
    g_txltDid[0] = 0;
    assert(TxlStep(job, ctx, TxltStep, false) == 0 && ctx[3] && !strcmp(g_txltDid, "gk"));
    assert(TxlStep(job, ctx, TxltStep, false) == 0 && !strcmp(g_txltDid, "gk3"));
    g_txltDid[0] = 0;
    assert(TxlStep(job, ctx, TxltStep, true) == 2 && !ctx[3] && !strcmp(g_txltDid, "g"));
    assert(TxlStep(job, ctx, TxltStep, true) == 0 && !ctx[3] && !strcmp(g_txltDid, "gk3") && g_txlS.tiles == 1);
    g_txlDev = NULL;
    g_txlConf = [](DWORD, const wchar_t*, int) -> int { return 256; }, g_txlTile = 512;
    assert(TxlConf(0, L"RttSizeSmall", 256) == 512);
    g_txlTile = 128, assert(TxlConf(0, L"RttSizeSmall", 256) == 256);
    for (TxlJob& j : g_txlJob) if (j.buf) VirtualFree(j.buf, 0, MEM_RELEASE);
    CloseHandle(g_txlWake), g_txlWake = NULL, g_txlConf = NULL, g_txlTile = 0, g_txlWant = 0, g_txlBytes = 0, ts3native_counters.scqLate = late0;
    memset(g_txlJob, 0, sizeof(g_txlJob)), memset(&g_txlS, 0, sizeof(g_txlS)), memset(&g_txlG, 0, sizeof(g_txlG));
    printf("tex late: packed and stored by the worker, room by packed size, same key, closed package, late tile lock\n");
}
