// [GcWho] (docs/12585), log only, default OFF: which scripts use up the script heap, and what each forced collection cost.
// Included by ts3native.cpp after gcgrow.cpp (g_mx, GwRead, FbStackText).
//
// A stall sample names the script that asked for memory when the heap was full, not the ones that filled it. Here every
// SampleKB of allocated memory (GC_words_allocd_before_gc + GC_words_allocd) is charged to the script stack that runs when
// the next free list is refilled (GC_allocobj 0xE4A2B0) or a large block is asked for (GC_alloc_large 0xE4BA90).
// "gcwho: forced" = one line per GC_collect_or_expand 0xE4A120 of ForcedMs or longer: time, blocks asked, bytes since the last collection.
// All three run under the allocation lock [verified: callers GC_generic_malloc_inner / GC_generic_malloc], so the table needs none.
// Nothing about when or how the collector runs changes.

typedef void*(__cdecl* GcwObjFn)(DWORD sz, int kind);
typedef void*(__cdecl* GcwLargeFn)(DWORD words, int kind, DWORD flags);
typedef int(__cdecl* GcwCoeFn)(DWORD needed, int ignoreOffPage);
static GcwObjFn g_gcwObj;
static GcwLargeFn g_gcwLarge;
static GcwCoeFn g_gcwCoe;
static const u8 kGcwObjPro[5] = {0x53, 0x8B, 0x5C, 0x24, 0x08};          // push ebx; mov ebx,[esp+8]
static const u8 kGcwLargePro[6] = {0x51, 0x53, 0x8B, 0x5C, 0x24, 0x0C};  // push ecx; push ebx; mov ebx,[esp+0Ch]
static const u8 kGcwCoePro[7] = {0x83, 0x3D, 0x9C, 0x2F, 0x1F, 0x01, 0x00};  // cmp dword [GC_incremental],0

static const int GCW_ROWS = 4096, GCW_TEXT = 420;
struct GcwRow { DWORD hash, samples, large; char text[GCW_TEXT]; };
static GcwRow* g_gcwRows;       // open addressing on the text's hash; a full table counts into g_gcwLost
static DWORD g_gcwLost, g_gcwTotal, g_gcwUsed, g_gcwForced, g_gcwForcedMs, g_gcwDumps;
static DWORD g_gcwStep = 64 * 1024, g_gcwLast, g_gcwDumpAt;
static int g_gcwFrames = 7, g_gcwMinMs = 20, g_gcwEverySec = 300, g_gcwTop = 60;
static bool g_gcwPrimed;

static DWORD GcwHash(const char* s) {
    DWORD h = 2166136261u;
    for (; *s; s++) h = (h ^ (u8)*s) * 16777619u;
    return h ? h : 1;
}

static bool GcwCharge(GcwRow* rows, int n, const char* text, DWORD samples, bool large) {
    const DWORD h = GcwHash(text);
    for (int i = 0; i < 32; i++) {
        GcwRow& r = rows[(h + i) % n];
        if (r.hash && r.hash != h) continue;
        if (!r.hash) { r.hash = h; _snprintf_s(r.text, sizeof(r.text), _TRUNCATE, "%s", text); g_gcwUsed++; }
        r.samples += samples;
        if (large) r.large += samples;
        return true;
    }
    return false;
}

static void GcwDump() {
    static u8 taken[GCW_ROWS];
    memset(taken, 0, sizeof(taken));
    Log("gcwho: dump %lu: %lu MB allocated in samples of %lu KB, %lu stacks, %lu samples lost; %lu forced collections, %lu ms", ++g_gcwDumps,
        (DWORD)(((u64)g_gcwTotal * g_gcwStep) >> 20), g_gcwStep >> 10, g_gcwUsed, g_gcwLost, g_gcwForced, g_gcwForcedMs);
    for (int k = 0; k < g_gcwTop; k++) {
        int best = -1;
        for (int i = 0; i < GCW_ROWS; i++)
            if (g_gcwRows[i].hash && !taken[i] && (best < 0 || g_gcwRows[i].samples > g_gcwRows[best].samples)) best = i;
        if (best < 0) break;
        taken[best] = 1;
        const GcwRow& r = g_gcwRows[best];
        Log("gcwho: %lu KB (large %lu KB) %s", (DWORD)(((u64)r.samples * g_gcwStep) >> 10), (DWORD)(((u64)r.large * g_gcwStep) >> 10), r.text);
    }
}

static void GcwTake(bool large, DWORD extra) {
    const DWORD now = (GwRead(g_mx.wordsBefore) + GwRead(g_mx.wordsAllocd)) * 4 + extra;  // wraps, only differences are used
    if (!g_gcwPrimed) { g_gcwPrimed = true; g_gcwLast = now; g_gcwDumpAt = GetTickCount() + g_gcwEverySec * 1000; return; }
    const DWORD d = now - g_gcwLast;
    if ((LONG)d < (LONG)g_gcwStep) return;  // a large block counted ahead leaves it negative for a moment
    const DWORD samples = d / g_gcwStep;
    g_gcwLast += samples * g_gcwStep;
    char st[GCW_TEXT];
    if (FbStackText(st, sizeof(st), g_gcwFrames) <= 0) _snprintf_s(st, sizeof(st), _TRUNCATE, "(no script) thread %lu", GetCurrentThreadId());
    g_gcwTotal += samples;
    if (!GcwCharge(g_gcwRows, GCW_ROWS, st, samples, large)) g_gcwLost += samples;
    if ((LONG)(GetTickCount() - g_gcwDumpAt) >= 0) { g_gcwDumpAt = GetTickCount() + g_gcwEverySec * 1000; GcwDump(); }
}

static void* __cdecl GcwObj(DWORD sz, int kind) { GcwTake(false, 0); return g_gcwObj(sz, kind); }
static void* __cdecl GcwLarge(DWORD words, int kind, DWORD flags) { GcwTake(true, words * 4); return g_gcwLarge(words, kind, flags); }
static int __cdecl GcwCoe(DWORD needed, int ignoreOffPage) {
    const DWORD since = GwRead(g_mx.wordsAllocd), no = GwRead(g_mx.gcNo), heap = GwRead(g_mx.heapSize), lf = GwRead(g_gwLargeFree), t0 = GetTickCount();
    const int r = g_gcwCoe(needed, ignoreOffPage);
    const DWORD ms = GetTickCount() - t0;
    g_gcwForced++;
    g_gcwForcedMs += ms;
    if ((int)ms >= g_gcwMinMs) {
        char st[GCW_TEXT];
        if (FbStackText(st, sizeof(st), g_gcwFrames) <= 0) _snprintf_s(st, sizeof(st), _TRUNCATE, "(no script)");
        Log("gcwho: forced #%lu %lu ms, needed %lu KB, %lu KB since the last collection, heap %lu MB, large free %lu MB, gc %lu -> %lu, thread %lu: %s",
            g_gcwForced, ms, needed * 4, since >> 8, heap >> 20, lf >> 20, no, GwRead(g_mx.gcNo), GetCurrentThreadId(), st);
    }
    return r;
}

#ifdef TS3A_TABLE  // EA 1.69 and retail: no address rows yet
static bool GcwSteam() { return false; }
#else
static bool GcwSteam() { return true; }
#endif

static bool ApplyGcWho(const wchar_t* ini) {
    if (!GetPrivateProfileIntW(L"GcWho", L"Enabled", 0, ini)) return false;
    if (!GcwSteam()) { Log("SKIP gcwho: Steam 1.67 only, docs/12585"); return false; }
    if (GetPrivateProfileIntW(L"GC", L"SqrtHeapLimit", 0, ini)) { Log("SKIP gcwho: [GC] SqrtHeapLimit hooks the same function"); return false; }
    const int kb = GetPrivateProfileIntW(L"GcWho", L"SampleKB", 64, ini);
    g_gcwStep = (DWORD)(kb < 4 ? 4 : kb > 4096 ? 4096 : kb) * 1024;
    g_gcwFrames = GetPrivateProfileIntW(L"GcWho", L"Frames", 7, ini);
    g_gcwMinMs = GetPrivateProfileIntW(L"GcWho", L"ForcedMs", 20, ini);
    g_gcwEverySec = GetPrivateProfileIntW(L"GcWho", L"DumpSec", 300, ini);
    if (g_gcwEverySec < 10) g_gcwEverySec = 10;
    g_gcwTop = GetPrivateProfileIntW(L"GcWho", L"Top", 60, ini);
    g_gcwRows = (GcwRow*)VirtualAlloc(NULL, GCW_ROWS * sizeof(GcwRow), MEM_COMMIT | MEM_RESERVE, PAGE_READWRITE);
    if (!g_gcwRows) { Log("SKIP gcwho: no memory for its table"); return false; }
    g_gcwObj = (GcwObjFn)InstallDetour("GC_allocobj (GcWho)", 0x00E4A2B0, kGcwObjPro, sizeof(kGcwObjPro), (void*)GcwObj, &g_gcwObj);
    g_gcwLarge = (GcwLargeFn)InstallDetour("GC_alloc_large (GcWho)", 0x00E4BA90, kGcwLargePro, sizeof(kGcwLargePro), (void*)GcwLarge, &g_gcwLarge);
    g_gcwCoe = (GcwCoeFn)InstallDetour("GC_collect_or_expand (GcWho)", 0x00E4A120, kGcwCoePro, sizeof(kGcwCoePro), (void*)GcwCoe, &g_gcwCoe);
    Log("OK   gcwho: sample every %lu KB, %d frames, forced collections from %d ms, dump every %d s (installed: refill %d, large %d, forced %d)",
        g_gcwStep >> 10, g_gcwFrames, g_gcwMinMs, g_gcwEverySec, g_gcwObj != NULL, g_gcwLarge != NULL, g_gcwCoe != NULL);
    return true;
}
