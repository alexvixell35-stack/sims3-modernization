// [CacheFlush] (2026-12-25): the picture caches no longer make a frame wait for the disk. docs/2086.
//
// Each finished Sim or object texture is written to its cache at once (WorldCaches\<town>_sims.package and <town>_objects.package,
// simCompositorCache.package and compositorCache.package where there is no town): the package commit
// 0x4A9B70 writes the record and the index, then 0x4A7630 calls FlushFileBuffers through the file stream (0x4DB8E0) on the main
// thread. [measured, Icopolis 1225br: 6 commits a minute, 75 of 122 waited 3 ms or more, up to 14 ms; 3 % of all frames over 25 ms.
// 1225ca, by file: <town>_sims.package 114 of 118 waits in 11 minutes, 285 ms, up to 13 ms]
// The written data is in Windows' file cache before the flush, so a crash of the game loses nothing; only a power cut in the next few
// seconds can. The caches hold nothing the game cannot make again. Fix: no flush for them. Saves and every other package keep theirs.
// Log "cache flush:". Runtime switch: export ts3native_cacheflush (--ab cacheflush).
static const DWORD CLF_SITE = TS3A(0x004A9BF7), CLF_FLUSH = TS3A(0x004A7630), CLF_STREAMVT = TS3A(0x00FB8300);
struct CacheFlushCounters { volatile LONG mode; LONG left, done, doneUs, doneMaxUs; };
extern "C" __declspec(dllexport) CacheFlushCounters ts3native_cacheflush = {};
typedef bool(__fastcall* ClfFlushFn)(u8* package, void*);
static ClfFlushFn g_clfFlush;
static volatile LONG g_clfLogAt;
struct ClfName { volatile LONG n; LONG us, maxUs; wchar_t name[48]; };
static ClfName g_clfNames[12];  // the packages that still wait, by file name; the last row takes the rest

static const wchar_t* ClfFile(const wchar_t* path) {
    const wchar_t* const slash = wcsrchr(path, L'\\');
    return slash ? slash + 1 : path;
}
static void ClfNote(const wchar_t* path, LONG us) {
    const wchar_t* const name = ClfFile(path);
    int i = 0;
    for (; i < 11; i++) {
        if (!g_clfNames[i].name[0]) wcsncpy_s(g_clfNames[i].name, name, _TRUNCATE);  // shortcut: two threads may take the same row, only a log
        if (!_wcsnicmp(g_clfNames[i].name, name, 47)) break;
    }
    InterlockedIncrement(&g_clfNames[i].n), InterlockedExchangeAdd(&g_clfNames[i].us, us), Max(&g_clfNames[i].maxUs, us);
}

static bool ClfCache(const wchar_t* path) {
    const wchar_t* const name = ClfFile(path);
    static const wchar_t folder[] = L"\\WorldCaches\\";
    const size_t len = _countof(folder) - 1;
    if ((size_t)(name - path) >= len && !_wcsnicmp(name - len, folder, len)) return true;  // directly in the folder of the town caches
    return !_wcsicmp(name, L"simCompositorCache.package") || !_wcsicmp(name, L"compositorCache.package");
}
static bool __fastcall ClfFlush(u8* package, void*) {
    CacheFlushCounters& c = ts3native_cacheflush;
    const u8* const stream = *(u8**)(package + 0x260);  // the open file: vtable, handle, path (wchar_t[260])
    const bool cache = c.mode && stream && *(DWORD*)stream == CLF_STREAMVT && ClfCache((const wchar_t*)(stream + 8));
    bool ok = true;
    if (cache) InterlockedIncrement(&c.left);
    else {
        LARGE_INTEGER t0;
        QueryPerformanceCounter(&t0);
        ok = g_clfFlush(package, NULL);
        const LONG us = UsSince(t0);
        InterlockedIncrement(&c.done), InterlockedExchangeAdd(&c.doneUs, us), Max(&c.doneMaxUs, us);
        ClfNote(stream && *(DWORD*)stream == CLF_STREAMVT ? (const wchar_t*)(stream + 8) : L"(other stream)", us);
    }
    const LONG at = g_clfLogAt, now = (LONG)GetTickCount();
    if (now - at >= 60000 && InterlockedCompareExchange(&g_clfLogAt, now, at) == at) {
        for (const ClfName& f : g_clfNames)
            if (f.n) Log("cache flush: waited for %ls: %ld in %ld ms (max %ld.%ld)", f.name[0] ? f.name : L"(others)", f.n, f.us / 1000, f.maxUs / 1000, f.maxUs / 100 % 10);  // log-path: ok the file name alone (ClfFile)
        Log("cache flush: mode %ld, cache writes without a wait %ld; flushed to disk %ld in %ld ms (max %ld.%ld)", c.mode, c.left, c.done, c.doneUs / 1000, c.doneMaxUs / 1000, c.doneMaxUs / 100 % 10);
    }
    return ok;
}

static void InstallCacheFlush(const wchar_t* ini) {
    const int on = GetPrivateProfileIntW(L"CacheFlush", L"Enabled", 1, ini);  // 2 = installed, switch off
    if (!on || !CLF_SITE) return;
    g_clfFlush = (ClfFlushFn)(uintptr_t)CLF_FLUSH;
    const CallSite s[] = {{CLF_SITE, CLF_FLUSH, (void*)ClfFlush}};
    if (!PatchCalls("cache flush", s, 1)) return;
    ts3native_cacheflush.mode = on == 1 ? 1 : 0;
    Log("cache flush: the picture caches are written without waiting for the disk (switch %ld)", ts3native_cacheflush.mode);
}
