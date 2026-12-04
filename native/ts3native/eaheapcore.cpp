// [EaHeap] ReleaseEmptyCores (docs/945 §4): give a wholly free EA heap core's address space back. Default 0 (off).
// Included by ts3native.cpp after memdiag.cpp (g_mdEaCoreSlot) and apex.cpp (g_apexFound / g_apexStandDown); the test asi
// (docs/945 §6) includes it with its own shims and builds it without __try: every read below happens under the heap's own
// lock on lists the heap keeps consistent under that lock, and a list that does not hold ends the walk (no write); the
// MSVC build also wraps each heap's walk in __try (a fault there leaves the lock taken by the walk: it is released below).
//
// EA's GeneralAllocator (dlmalloc 2.7 shape) [verified disassembly, docs/945 §3]: cores in a ring through core +0x18 next /
// +0x1C prev, head node heap +0x448 (first core [heap+0x460]); a core reserves +8 bytes, commits +4, its first chunk is
// [core+0] = (core + 0x2F) & ~0xF and its last chunk ends at the 16-byte fencepost core + committed - 0x10. New core
// 0x4E4E30: one MEM_RESERVE + MEM_COMMIT, flags +0xC (1 = fallback full commit), +0xD/+0xF trimmable (every core but the
// first), +0xE = 1, +0x10/+0x14 = 0 (an outside block added through 0x4E5320 carries the caller's values there). Free
// 0x4E51B0 coalesces into bins (lists at heap +0x28 + 8*i, chunk +8 fd / +0xC bk), the top [heap+0x440] or fastbins;
// its trim 0x4E4F90 only DECOMMITS a core's free tail (VirtualFree MEM_DECOMMIT): no EA code ever releases a core, so
// every core stays reserved to the session's end and the heap's address space only grows to each new peak (docs/201
// §12.2). Malloc 0x4E5E40 clears a bin's binmap bit when it finds the bin empty (its empty-bin branch), so taking a chunk off a bin
// needs no binmap write.
// A core is released when: trimmable, own (+0xC = 0, +0x10 = +0x14 = 0), its first chunk is free (fencepost bit 0
// clear, prev_size = the whole span), plain (no direct / fastbin / flag bits), not the top, not the last remainder
// [heap+0x444], its fd/bk links agree, the whole reservation is exactly the core (VirtualQuery), and it was seen empty
// at the previous scan too (MinScans). Then, under the heap lock: the chunk leaves its bin, the core leaves the ring;
// after the lock: VirtualFree(core, 0, MEM_RELEASE).
// Mode 2 = observe: the same scan and lines, nothing released.

struct EhcStat {
    DWORD heaps, cores, comKB, resKB;   // this scan
    DWORD empty, emptyKB;               // cores wholly free now (all checks but MinScans)
    DWORD released, releasedKB;         // this scan
    DWORD refused;                      // empty-looking cores refused by a later check (top, remainder, links, VirtualQuery)
    DWORD us;                           // longest lock hold of the scan
};
static int g_ehcMode;                   // 0 off, 1 release, 2 observe
static DWORD g_ehcEveryMs = 10000, g_ehcLogEveryMs = 300000, g_ehcMinScans = 2;
static const u8* const* g_ehcSlot[2];   // heap slots: main [0x11CB864], shared Mono / script [0x11D4BC8]
static const DWORD EHC_MAX_CORES = 4096, EHC_SEEN = 64;
static DWORD g_ehcSeen[EHC_SEEN], g_ehcSeenN;  // cores seen empty at the last scan (address)
static LONG g_ehcScans, g_ehcRelTotal, g_ehcRelKBTotal, g_ehcRefusedTotal;
static DWORD g_ehcPeakEmptyKB;
static volatile LONG g_ehcStop;

static bool EhcSeenBefore(DWORD c) {
    for (DWORD i = 0; i < g_ehcSeenN; i++)
        if (g_ehcSeen[i] == c) return true;
    return false;
}
// the whole reservation at c is exactly `bytes` long (one allocation, nothing after it inside the same reservation)
static bool EhcOwnReservation(const u8* c, DWORD bytes) {
    MEMORY_BASIC_INFORMATION a, b, z;
    if (!VirtualQuery(c, &a, sizeof(a)) || a.AllocationBase != c || a.State == MEM_FREE) return false;
    if (!VirtualQuery(c + bytes - 1, &b, sizeof(b)) || b.AllocationBase != c) return false;
    if (VirtualQuery(c + bytes, &z, sizeof(z)) && z.State != MEM_FREE && z.AllocationBase == c) return false;
    return true;
}
// One heap, under its lock. Released cores go to rel[] (VirtualFree after the lock). seen[] collects this scan's empty cores.
static void EhcHeap(u8* h, EhcStat& st, DWORD* rel, DWORD& nrel, DWORD relCap, DWORD* seen, DWORD& nseen) {
    const u8* head = h + 0x448;
    const u8* top = *(u8* const*)(h + 0x440);
    const u8* rem = *(u8* const*)(h + 0x444);
    DWORD n = 0;
    u8* c = *(u8**)(h + 0x460);
    while (c && c != head) {
        if (++n > EHC_MAX_CORES) return;
        u8* next = *(u8**)(c + 0x18);
        const DWORD com = *(const DWORD*)(c + 4), res = *(const DWORD*)(c + 8);
        if (com > res || com < 0x40) return;  // not a core list we know: stop, write nothing
        st.cores++, st.comKB += com >> 10, st.resKB += res >> 10;
        const u8* f = *(u8* const*)c;
        const DWORD* fp = (const DWORD*)(c + com - 0x10);
        const bool own = c[0xD] && !c[0xC] && !*(const DWORD*)(c + 0x10) && !*(const DWORD*)(c + 0x14);
        if (own && f == (const u8*)(((uintptr_t)c + 0x2F) & ~(uintptr_t)0xF) && !(fp[1] & 1) &&
            fp[0] == (DWORD)((const u8*)fp - f) && (*(const DWORD*)(f + 4) & 0x7FFFFFF8) == fp[0] &&
            !(*(const DWORD*)(f + 4) & 0x80000006)) {
            st.empty++, st.emptyKB += res >> 10;
            if (nseen < EHC_SEEN) seen[nseen++] = (DWORD)(uintptr_t)c;
            u8* fd = *(u8**)(f + 8);
            u8* bk = *(u8**)(f + 0xC);
            bool ok = f != top && f != rem && fd && bk && *(u8**)(fd + 0xC) == f && *(u8**)(bk + 8) == f;
            u8* prev = *(u8**)(c + 0x1C);
            ok = ok && prev && *(u8**)(prev + 0x18) == c && next && *(u8**)(next + 0x1C) == c;
            if (!ok) st.refused++;
            else if (g_ehcMode == 1 && (g_ehcMinScans == 1 || EhcSeenBefore((DWORD)(uintptr_t)c)) && nrel < relCap) {
                if (!EhcOwnReservation(c, res)) st.refused++;
                else {
                    *(u8**)(fd + 0xC) = bk, *(u8**)(bk + 8) = fd;          // chunk off its bin (EA's unlink, 0x4E4FF4)
                    *(u8**)(prev + 0x18) = next, *(u8**)(next + 0x1C) = prev;  // core off the ring
                    rel[nrel++] = (DWORD)(uintptr_t)c;
                    st.released++, st.releasedKB += res >> 10;
                    st.cores--, st.comKB -= com >> 10, st.resKB -= res >> 10;
                }
            }
        }
        c = next;
    }
}
// One scan of every heap. Returns false when no heap was readable.
static bool EhcScan(EhcStat& st) {
    memset(&st, 0, sizeof(st));
    DWORD rel[32], nrel = 0, seen[EHC_SEEN], nseen = 0;
    u8* done[2] = {NULL, NULL};
    for (int i = 0; i < 2; i++) {
        if (!g_ehcSlot[i]) continue;
        u8* h = (u8*)*g_ehcSlot[i];
        if (!h || h == done[0]) continue;
        done[i] = h;
        CRITICAL_SECTION* lk = *(CRITICAL_SECTION**)(h + 0x4E4);
        LARGE_INTEGER f, a, b;
        QueryPerformanceFrequency(&f), QueryPerformanceCounter(&a);
        if (lk) EnterCriticalSection(lk), ++*(LONG*)((u8*)lk + 0x18);  // EA's lock + depth word, as Malloc 0x4E69D0 takes it
#if defined(_MSC_VER) && !defined(__clang__)
        __try { EhcHeap(h, st, rel, nrel, 32, seen, nseen); } __except (EXCEPTION_EXECUTE_HANDLER) { st.refused++; }  // a fault ends this heap's walk
#else
        EhcHeap(h, st, rel, nrel, 32, seen, nseen);  // test asi (clang-cl x86: no SEH for direct faults)
#endif
        if (lk) --*(LONG*)((u8*)lk + 0x18), LeaveCriticalSection(lk);
        QueryPerformanceCounter(&b);
        const DWORD us = (DWORD)((b.QuadPart - a.QuadPart) * 1000000 / f.QuadPart);
        if (us > st.us) st.us = us;
        st.heaps++;
    }
    for (DWORD i = 0; i < nrel; i++) VirtualFree((void*)(uintptr_t)rel[i], 0, MEM_RELEASE);
    memcpy(g_ehcSeen, seen, nseen * sizeof(DWORD)), g_ehcSeenN = nseen;
    g_ehcScans++;
    g_ehcRelTotal += (LONG)st.released, g_ehcRelKBTotal += (LONG)st.releasedKB, g_ehcRefusedTotal += (LONG)st.refused;
    if (st.emptyKB > g_ehcPeakEmptyKB) g_ehcPeakEmptyKB = st.emptyKB;
    return st.heaps > 0;
}
static void EhcLine(const EhcStat& st, const char* tag) {
    Log("eaheap: %s mode=%d scans=%ld heaps=%lu cores=%lu comMB=%.1f resMB=%.1f empty=%lu emptyMB=%.1f released=%lu (%.1f MB) "
        "total released=%ld (%.1f MB) refused=%ld peakEmptyMB=%.1f lockUs=%lu",
        tag, g_ehcMode, g_ehcScans, st.heaps, st.cores, st.comKB / 1024.0, st.resKB / 1024.0, st.empty, st.emptyKB / 1024.0,
        st.released, st.releasedKB / 1024.0, g_ehcRelTotal, g_ehcRelKBTotal / 1024.0, g_ehcRefusedTotal, g_ehcPeakEmptyKB / 1024.0, st.us);
}
static DWORD WINAPI EhcThread(LPVOID) {
    DWORD lastLog = GetTickCount();
    bool logged = false;
    while (!g_ehcStop) {
        Sleep(g_ehcEveryMs);
        if (g_ehcStop) break;
        if (g_apexFound && g_apexStandDown) {
            if (!logged) logged = true, Log("eaheap: stood down: Apex Radiance loaded (its FastMemory owns the EA heap)");
            continue;
        }
        EhcStat st;
        if (!EhcScan(st)) continue;
        const DWORD now = GetTickCount();
        if (st.released || now - lastLog >= g_ehcLogEveryMs) lastLog = now, EhcLine(st, st.released ? "release" : "periodic");
    }
    return 0;
}
static int EhcClamp(int v, int lo, int hi) { return v < lo ? lo : v > hi ? hi : v; }
static void ApplyEaHeapCores(const wchar_t* ini, const u8* const* slot0, const u8* const* slot1) {
    g_ehcMode = GetPrivateProfileIntW(L"EaHeap", L"ReleaseEmptyCores", 0, ini);
    if (g_ehcMode < 1 || g_ehcMode > 2) { g_ehcMode = 0; return; }
    g_ehcEveryMs = (DWORD)EhcClamp(GetPrivateProfileIntW(L"EaHeap", L"EverySec", 10, ini), 1, 600) * 1000;
    g_ehcMinScans = (DWORD)EhcClamp(GetPrivateProfileIntW(L"EaHeap", L"MinScans", 2, ini), 1, 2);
    g_ehcLogEveryMs = (DWORD)EhcClamp(GetPrivateProfileIntW(L"EaHeap", L"LogEverySec", 300, ini), 10, 3600) * 1000;
#ifdef TS3A_TABLE  // EA 1.69 / retail 1.67 builds: the heap code addresses are not mapped for them (docs/945 §4)
    Log("SKIP eaheap ([EaHeap] ReleaseEmptyCores): Steam 1.67 only");
    g_ehcMode = 0;
    (void)slot0, (void)slot1, (void)&EhcThread;  // referenced: no C4505 in the table builds
#else
    // new core 0x4E4E30 and trim 0x4E4F90 as read for this layout (Steam 1.67 bytes); another exe: not installed
    static const u8 kNew[16] = {0x8B, 0x44, 0x24, 0x04, 0x53, 0x55, 0x56, 0x57, 0x8B, 0xF9, 0x8B, 0x8F, 0xD4, 0x04, 0x00, 0x00};
    static const u8 kTrim[16] = {0x83, 0xEC, 0x10, 0x53, 0x55, 0x56, 0x8B, 0xE9, 0x57, 0x8B, 0xBD, 0xE4, 0x04, 0x00, 0x00, 0x85};
    if (memcmp((const void*)(uintptr_t)0x004E4E30, kNew, 16) || memcmp((const void*)(uintptr_t)0x004E4F90, kTrim, 16)) {
        Log("SKIP eaheap ([EaHeap] ReleaseEmptyCores): EA heap code at 0x4E4E30 / 0x4E4F90 not as expected (other build)");
        g_ehcMode = 0;
        return;
    }
    g_ehcSlot[0] = slot0, g_ehcSlot[1] = slot1;
    HANDLE t = CreateThread(NULL, 64 * 1024, EhcThread, NULL, STACK_SIZE_PARAM_IS_A_RESERVATION, NULL);
    if (!t) { Log("FAIL eaheap: no thread"); g_ehcMode = 0; return; }
    CloseHandle(t);
    Log("eaheap: on, mode %d (%s), scan every %lu s, release after %lu empty scans (docs/945 §4)", g_ehcMode,
        g_ehcMode == 1 ? "release wholly free cores" : "observe only", g_ehcEveryMs / 1000, g_ehcMinScans);
#endif
}
