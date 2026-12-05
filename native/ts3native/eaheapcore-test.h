// TestEaHeapCores ([EaHeap] ReleaseEmptyCores, eaheapcore.cpp, docs/945 §4). Included by selftest.cpp.
// A fake EA heap (bins, ring, cores reserved with VirtualAlloc): the first core and a top core are never released, an
// empty core goes only at its second empty scan, observe mode releases nothing, a broken bin link refuses, a core list
// that does not hold stops the walk; bins and the ring stay linked; the lock and its depth word come back.
static u8 g_ehtH[0x518];
static DWORD EhtP(const void* p) { return (DWORD)(uintptr_t)p; }
static DWORD& EhtD(u8* p) { return *(DWORD*)p; }
static DWORD& EhtD(DWORD p) { return *(DWORD*)(uintptr_t)p; }
// a core of `res` reserved / `com` committed; first chunk spans to the fencepost; free = in bin `bin` (0 = in use)
static u8* EhtCore(DWORD res, DWORD com, bool trimmable, int bin) {
    u8* c = (u8*)VirtualAlloc(NULL, res, MEM_RESERVE, PAGE_READWRITE); VirtualAlloc(c, com, MEM_COMMIT, PAGE_READWRITE);
    u8* f = (u8*)(((uintptr_t)c + 0x2F) & ~(uintptr_t)0xF);
    EhtD(c) = EhtP(f), EhtD(c + 4) = com, EhtD(c + 8) = res, c[0xC] = 0, c[0xD] = c[0xF] = trimmable, c[0xE] = 1, EhtD(c + 0x10) = EhtD(c + 0x14) = 0;
    u8* fp = c + com - 0x10; DWORD sz = (DWORD)(fp - f);
    EhtD(fp + 4) = bin ? 8 : 9, EhtD(fp) = bin ? sz : 0; EhtD(fp + 8) = 8, EhtD(fp + 12) = 9;
    EhtD(f + 4) = sz | 1;
    if (bin) { u8* b = g_ehtH + 0x28 + 8 * bin; EhtD(f + 8) = EhtD(b + 8); EhtD(f + 0xC) = EhtP(b); EhtD(EhtD(b + 8) + 0xC) = EhtP(f); EhtD(b + 8) = EhtP(f); }
    // ring insert at head (as 0x4E4E30)
    EhtD(c + 0x1C) = EhtP(g_ehtH + 0x448), EhtD(c + 0x18) = EhtD(g_ehtH + 0x460), EhtD(g_ehtH + 0x460) = EhtP(c), EhtD(EhtD(c + 0x18) + 0x1C) = EhtP(c);
    return c;
}
static bool EhtReleased(u8* c) { MEMORY_BASIC_INFORMATION m; VirtualQuery(c, &m, sizeof(m)); return m.State == MEM_FREE; }
static int EhtRing() { int n = 0; for (u8* c = (u8*)(uintptr_t)EhtD(g_ehtH + 0x460); c != g_ehtH + 0x448; c = (u8*)(uintptr_t)EhtD(c + 0x18)) { if (EhtD((u8*)(uintptr_t)EhtD(c + 0x18) + 0x1C) != EhtP(c)) return -1; n++; } return n; }
static void TestEaHeapCores() {
    const int savedMode = g_ehcMode;
    const DWORD savedMin = g_ehcMinScans;
    for (int i = 1; i < 128; i++) EhtD(g_ehtH + 0x30 + 8 * i) = EhtD(g_ehtH + 0x34 + 8 * i) = EhtP(g_ehtH + 0x28 + 8 * i);
    EhtD(g_ehtH + 0x448 + 0x18) = EhtP(g_ehtH + 0x448), EhtD(g_ehtH + 0x448 + 0x1C) = EhtP(g_ehtH + 0x448);  // empty ring
    EhtD(g_ehtH + 0x440) = EhtP(g_ehtH + 0x30), EhtD(g_ehtH + 0x444) = 0;
    static CRITICAL_SECTION cs[2]; InitializeCriticalSection(&cs[0]); EhtD(g_ehtH + 0x4E4) = EhtP(&cs[0]);
    u8* a = EhtCore(0x400000, 0x100000, false, 1);   // first core: empty but never trimmable
    u8* b = EhtCore(0x400000, 0x200000, true, 1);    // empty, unsorted bin
    u8* c = EhtCore(0x400000, 0x100000, true, 0);    // in use
    u8* d = EhtCore(0x200000, 0x200000, true, 70);   // empty, bin 70
    u8* e = EhtCore(0x400000, 0x100000, true, 0);    // will be top
    u8* ef = (u8*)(uintptr_t)EhtD(e); EhtD(ef + 4) = (EhtD(ef + 4) & ~1u) | 1; { u8* fp = e + 0x100000 - 0x10; EhtD(fp + 4) = 8; EhtD(fp) = (DWORD)(fp - ef); }
    EhtD(ef + 8) = EhtD(ef + 0xC) = EhtP(ef); EhtD(g_ehtH + 0x440) = EhtP(ef);
    static const u8* slot = g_ehtH; const u8* const* s0 = &slot;
    g_ehcMode = 1, g_ehcMinScans = 2, g_ehcSlot[0] = s0, g_ehcSlot[1] = s0;
    assert(EhtRing() == 5);
    EhcStat st; assert(EhcScan(st));
    assert(st.heaps == 1 && st.cores == 5 && st.empty == 3 && st.released == 0 && st.refused == 1);  // e refused (top)
    assert(EhcScan(st));
    assert(st.released == 2 && st.releasedKB == (0x400000 + 0x200000) >> 10 && EhtReleased(b) && EhtReleased(d) && !EhtReleased(a) && !EhtReleased(c) && !EhtReleased(e));
    assert(EhtRing() == 3 && st.cores == 3);
    // bin 1 still holds a's chunk only, its links agree
    { u8* bh = g_ehtH + 0x30; u8* af = (u8*)(uintptr_t)EhtD(a); assert(EhtD(bh + 8) == EhtP(af) && EhtD(bh + 0xC) == EhtP(af) && EhtD(af + 8) == EhtP(bh) && EhtD(af + 0xC) == EhtP(bh)); }
    assert(EhtD(g_ehtH + 0x28 + 8 * 70 + 8) == EhtP(g_ehtH + 0x28 + 8 * 70));
    assert(EhcScan(st) && st.released == 0 && g_ehcRelTotal == 2);
    // observe mode: counts, releases nothing; a broken bk link refuses
    u8* g = EhtCore(0x400000, 0x100000, true, 5);
    g_ehcMode = 2; assert(EhcScan(st) && EhcScan(st) && st.released == 0 && st.empty == 2 && !EhtReleased(g));
    g_ehcMode = 1; u8* gf = (u8*)(uintptr_t)EhtD(g); DWORD keep = EhtD(gf + 0xC); EhtD(gf + 0xC) = EhtP(g_ehtH + 0x100);
    assert(EhcScan(st) && st.released == 0 && st.refused >= 1 && !EhtReleased(g));
    EhtD(gf + 0xC) = keep; assert(EhcScan(st) && st.released == 1 && EhtReleased(g) && EhtRing() == 3);
    // a corrupt ring (committed > reserved) stops the walk, no write
    EhtD(c + 4) = 0x800000; assert(EhcScan(st) && st.released == 0); EhtD(c + 4) = 0x100000;
    assert(cs[0].OwningThread == NULL && *(LONG*)((u8*)&cs[0] + 0x18) == 0);
    VirtualFree(a, 0, MEM_RELEASE), VirtualFree(c, 0, MEM_RELEASE), VirtualFree(e, 0, MEM_RELEASE);
    g_ehcMode = savedMode, g_ehcMinScans = savedMin, g_ehcSlot[0] = g_ehcSlot[1] = NULL, g_ehcSeenN = 0;
    g_ehcScans = g_ehcRelTotal = g_ehcRelKBTotal = g_ehcRefusedTotal = 0, g_ehcPeakEmptyKB = 0;
    DeleteCriticalSection(&cs[0]);
    printf("EaHeap: empty cores released at the second empty scan, first / top / in-use / broken-link cores kept, observe mode, "
           "bad core list stops the walk, ring and bins stay linked, lock released ok\n");
}
