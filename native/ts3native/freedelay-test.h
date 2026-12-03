// TestFreeDelay ([FreeDelay], freedelay.cpp, docs/913). Included by selftest.cpp. Fake EA chunks (uafcheck-test.h UafTChunk),
// a fake main heap pointer and a fake Free that clears the next chunk's in-use bit (as EA's free of a plain chunk does);
// FdFree is called directly: held without a byte changed, pass-throughs (other heap, not in use, too large, cap, pause),
// release by age at the next push, a double free skipped at release, the world quit / load drain and pause, a ring handed
// back at thread end and reused, Mode=0.
static DWORD g_fdTFreed[64];
static int g_fdTFreedN;
static void __fastcall FdTFree(void*, void*, void* p) {
    const DWORD q = (DWORD)(uintptr_t)p, ch = *(DWORD*)(uintptr_t)(q - 0xC) & 0x7FFFFFF8;
    *(DWORD*)(uintptr_t)(q - 0x10 + ch + 4) &= ~1u;
    g_fdTFreed[g_fdTFreedN++ & 63] = q;
}
static void TestFreeDelay() {
    void* const heap = (void*)0x5678;
    void* other = (void*)0x9ABC;
    void* const* const heapAt0 = g_fdHeapAt;
    g_fdHeapAt = &heap, g_fdFree = FdTFree, g_fdOn = true, g_fdMode = 1, g_fdHoldMs = 10000, g_fdMaxBytes = 1 << 20, g_fdMin = 0, g_fdMax = 0x100;
    g_fdLowVa = 0, g_fdPause = 0;
    u8* mem = (u8*)VirtualAlloc(NULL, 16 * 0x400, MEM_RESERVE | MEM_COMMIT, PAGE_READWRITE);
    assert(mem);
    u8* b[16];
    for (int i = 0; i < 16; i++) b[i] = UafTChunk(mem + i * 0x400, i == 15 ? 0x200 : 0x60);
    // held: EA's Free does not run, no byte changes, the bytes are counted
    for (int i = 0; i < 4; i++) assert(FdFree(heap, b[i]));
    assert(g_fdTFreedN == 0 && g_fdBytes == 4 * 0x70 && *(DWORD*)(b[2] + 0x10) == 0x11111111 && t_fdRing && t_fdRing->n == 4);
    // pass-throughs: other heap, NULL, a block not in use, a block over MaxSize
    u8* nu = UafTChunk(mem + 14 * 0x400, 0x60, false);
    assert(!FdFree(other, b[5]) && !FdFree(heap, NULL) && !FdFree(heap, nu) && !FdFree(heap, b[15]));
    // age: the four go back to EA (oldest first) at the next push
    for (DWORD i = 0, j = t_fdRing->head; i < t_fdRing->n; i++, j = (j + 1) % kFdRingN) t_fdRing->e[j].tick -= 20000;
    assert(FdFree(heap, b[4]));
    assert(g_fdTFreedN == 4 && g_fdTFreed[0] == (DWORD)(uintptr_t)b[0] && g_fdTFreed[3] == (DWORD)(uintptr_t)b[3] && t_fdRing->n == 1 && g_fdBytes == 0x70);
    // a double free while held: both entries stay, the second release is skipped (the block is no longer in use)
    const LONG dup0 = g_fdDup;
    assert(FdFree(heap, b[5]) && FdFree(heap, b[5]));
    FdDrainAll(NULL, 0);
    assert(g_fdTFreedN == 6 && g_fdDup == dup0 + 1 && g_fdBytes == 0 && t_fdRing->n == 0);
    // byte cap: near it the pushing thread releases its oldest first; a block that still does not fit passes through
    g_fdMaxBytes = 0x70;
    assert(FdFree(heap, b[6]) && FdFree(heap, b[7]) && g_fdTFreedN == 7 && g_fdTFreed[6] == (DWORD)(uintptr_t)b[6] && g_fdBytes == 0x70);
    g_fdMaxBytes = 0x60;
    assert(!FdFree(heap, b[11]) && g_fdTFreedN == 8 && g_fdBytes == 0);
    g_fdMaxBytes = 1 << 20;
    assert(FdFree(heap, b[12]));
    // world quit: drained and paused (frees pass through); world load: drained, holding again
    FdWorldEvent(true);
    assert(g_fdTFreedN == 9 && g_fdBytes == 0 && g_fdPause == 1 && !FdFree(heap, b[8]));
    FdWorldEvent(false);
    assert(g_fdPause == 0 && FdFree(heap, b[9]));
    FdDrainAll(NULL, 0);
    // thread end: the ring is handed back once empty and goes to the next new thread
    FdRing* const r0 = t_fdRing;
    assert(FdFree(heap, b[13]) && r0->n == 1);
    FdThreadGone(r0);
    assert(r0->state == 2);
    FdDrainAll(NULL, 0);
    assert(r0->state == 0 && r0->n == 0);
    t_fdRing = NULL;
    assert(FdMyRing() == r0 && r0->state == 1);
    // Mode=0 counts only
    g_fdMode = 0;
    const DWORD fr0 = t_fdRing->c.frees;
    assert(!FdFree(heap, b[10]) && t_fdRing->c.frees == fr0 + 1);
    g_fdOn = false, g_fdMode = 0, g_fdHeapAt = heapAt0, g_fdFree = NULL;
    VirtualFree(mem, 0, MEM_RELEASE);
}
