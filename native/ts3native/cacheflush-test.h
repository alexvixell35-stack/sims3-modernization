// TestCacheFlush ([CacheFlush], docs/12761): a fake package with a real lock at +0x270, stand-ins for EA's open, file flush and file close, and
// real files for the cache and its marker. The main thread is the test's own thread; a second thread asks.
static u8 g_txftPkg[0x398];
static DWORD g_txftVt[1];
static wchar_t g_txftPath[MAX_PATH], g_txftMark[MAX_PATH + 16];
static volatile LONG g_txftFlushes, g_txftCloses, g_txftOpens, g_txftFlushOk = 1, g_txftOrder, g_txftMarkAtFlush, g_txftFileAtOpen, g_txftOpenOk = 1;
static HANDLE g_txftAsked;
static DWORD g_txftSimTid;  // the asker is the sim thread
static bool TxftExists(const wchar_t* p) { return GetFileAttributesW(p) != INVALID_FILE_ATTRIBUTES; }
static void TxftPut(const wchar_t* p, const char* text) {
    const HANDLE f = CreateFileW(p, GENERIC_WRITE, 0, NULL, CREATE_ALWAYS, 0, NULL);
    assert(f != INVALID_HANDLE_VALUE);
    DWORD n = 0;
    assert(WriteFile(f, text, (DWORD)strlen(text), &n, NULL));
    CloseHandle(f);
}
static DWORD __fastcall TxftFlush(u8*, void*) {  // 0x4A7630
    g_txftFlushes++;
    g_txftMarkAtFlush = TxftExists(g_txftMark);
    g_txftOrder = g_txftOrder * 10 + 1;
    return g_txftFlushOk ? 1 : 0xFFFFFF00;  // al = 0, the rest is rubbish as in the game
}
static DWORD __fastcall TxftClose(u8* pkg, void*) {  // 0x4A75C0
    g_txftCloses++;
    g_txftOrder = g_txftOrder * 10 + 2;
    *(DWORD*)(pkg + 0x14) = 0;
    return 1;
}
static DWORD __fastcall TxftOpen(u8* pkg, void*, DWORD access, DWORD, DWORD) {  // 0x4A76E0, file made when it is not there
    g_txftOpens++;
    if (!g_txftOpenOk) return 0;  // another program has the file
    g_txftFileAtOpen = TxftExists(g_txftPath);
    if (!g_txftFileAtOpen) TxftPut(g_txftPath, "new");
    *(DWORD*)(pkg + 0x14) = access;
    return 1;
}
static LONG __fastcall TxftAcq(void* lock, void*, const DWORD*) { EnterCriticalSection((CRITICAL_SECTION*)lock); return 1; }  // 0x4E16F0
static DWORD WINAPI TxftAskThread(void*) {  // 0x4A94C0 up to its lock call, through the stub as the patched call does
    static const DWORD forEver = 0x7FFFFFFF;
    g_txftSimTid = GetCurrentThreadId();
    SetEvent(g_txftAsked);
    const LONG r = TxfAskStub(g_txftPkg + 0x270, NULL, &forEver);
    assert(r == 1);
    LeaveCriticalSection((CRITICAL_SECTION*)(g_txftPkg + 0x270));
    return 0;
}
static DWORD __fastcall TxftSlowFlush(u8* pkg, void* edx) {  // somebody asks while the disk works
    const HANDLE t = CreateThread(NULL, 0, TxftAskThread, NULL, 0, NULL);
    assert(t && WaitForSingleObject(g_txftAsked, 5000) == WAIT_OBJECT_0);
    CloseHandle(t);
    Sleep(60);
    return TxftFlush(pkg, edx);
}
static DWORD TxftFlushAll() {  // 0x4A9B70: the flush under the package lock
    CRITICAL_SECTION* const c = (CRITICAL_SECTION*)(g_txftPkg + 0x270);
    EnterCriticalSection(c);
    const DWORD r = TxfFlushHook(g_txftPkg, NULL);
    LeaveCriticalSection(c);
    return (u8)r;
}
static void TxftMark(const TxfStamp& s) {
    char b[128];
    _snprintf_s(b, sizeof(b), _TRUNCATE, "%s%s %llx %llx\r\n", kTxfSign, s.boot, s.now, s.start);
    TxftPut(g_txftMark, b);
}
static DWORD WINAPI TxftOtherThread(void*) { return TxftFlushAll(); }

static void TestCacheFlush() {
    CacheFlushCounters& k = ts3native_cacheflush;
    const CacheFlushCounters was = k;
    const DWORD tid = g_mainTid, vt = g_txfPkgVt;
    const TxfFileFn fl = g_txfFlush, cl = g_txfClose;
    const TxfOpenFn op = g_txfOpen;
    const LockAcquireFn aq = g_txfAcq;
    const auto sim = g_rtSimTidSlot;
    g_rtSimTidSlot = &g_txftSimTid;
    memset(&k, 0, sizeof(k));
    g_txftFlushes = g_txftCloses = g_txftOpens = 0;
    QueryPerformanceFrequency(&g_qpf);
    g_mainTid = GetCurrentThreadId(), g_txfPkgVt = (DWORD)(uintptr_t)g_txftVt;
    g_txfFlush = TxftFlush, g_txfClose = TxftClose, g_txfOpen = TxftOpen, g_txfAcq = TxftAcq;
    g_txftAsked = CreateEventW(NULL, FALSE, FALSE, NULL);
    u8* const p = g_txftPkg;
    memset(p, 0, sizeof(g_txftPkg));
    InitializeCriticalSection((CRITICAL_SECTION*)(p + 0x270));
    GetTempPathW(MAX_PATH, g_txftPath);
    wchar_t leaf[64];
    swprintf_s(leaf, L"TxfT%lu_Sims.package", GetCurrentProcessId());
    wcscat_s(g_txftPath, leaf);
    wcscpy_s(g_txftMark, g_txftPath), wcscat_s(g_txftMark, L".unflushed");
    DeleteFileW(g_txftPath), DeleteFileW(g_txftMark);
    *(DWORD*)p = g_txfPkgVt, *(DWORD*)(p + 0x33C) = 0x12, *(const wchar_t**)(p + 0x24) = g_txftPath, *(void**)(p + 0x260) = p;

    // which packages
    wchar_t path[MAX_PATH];
    char name[80];
    const struct { const wchar_t* path; bool yes; } names[] = {
        {L"C:\\a\\simCompositorCache.package", true}, {L"C:\\a/compositorCache.package", true}, {L"C:\\a\\Sunset Valley_sims.package", true},
        {L"x_objects.package", true}, {L"C:\\a\\_sims.package", false}, {L"C:\\b_sims.package\\save.nhd", false}, {L"C:\\a\\scriptCache.package", false},
        {L"C:\\a\\mycompositorCache.package", false}, {L"C:\\a\\x_sims.package.bak", false}, {L"", false}};
    for (const auto& n : names) {
        *(const wchar_t**)(p + 0x24) = n.path;
        assert(TxfIsCache(p, path, MAX_PATH, name, sizeof(name)) == n.yes);
    }
    *(const wchar_t**)(p + 0x24) = g_txftPath;
    *(DWORD*)(p + 0x33C) = 0x02;  // another kind of package with such a name: EA's own way
    k.mode = 1;
    TxfOpenHook(p, NULL, 3, 4, 0);
    assert(g_txftOpens == 1 && !TxftExists(g_txftMark) && !k.opened);
    assert(TxftFlushAll() && g_txftFlushes == 1 && !k.m[1].calls);
    TxfCloseHook(p, NULL);
    assert(g_txftCloses == 1 && g_txftFlushes == 1);
    *(DWORD*)(p + 0x33C) = 0x12;

    // mode 0: the real flush, and who waited behind it
    k.mode = 0;
    TxfOpenHook(p, NULL, 3, 4, 0);
    assert(k.opened == 1 && !k.markers && !TxftExists(g_txftMark));
    g_txfFlush = TxftSlowFlush, k.testDelayMs = 30;
    g_txftFlushes = 0;
    assert(TxftFlushAll() && g_txftFlushes == 1);
    for (int i = 0; i < 500 && !k.m[0].waits20Sim; i++) Sleep(2);
    assert(k.m[0].calls == 1 && k.m[0].real == 1 && k.m[0].waits == 1 && k.m[0].waits20 == 1 && k.m[0].waits20Sim == 1 && k.m[0].waitMaxUs >= 20000 && k.m[0].realMaxUs >= 80000 && !g_txfLock);
    g_txfFlush = TxftFlush;
    // switched on while the cache is open: no marker on the disk, so nothing is left out
    k.mode = 1, k.testDelayMs = 0;
    assert(TxftFlushAll() && g_txftFlushes == 2 && k.m[1].noMarker == 1 && k.m[1].real == 1 && !k.m[1].skipped);
    g_txftOrder = 0;
    TxfCloseHook(p, NULL);
    assert(g_txftOrder == 2 && !k.closeFlushes);  // EA's own close, nothing owed

    // mode 1: marker before the open, flush left out, real flush before the close, marker gone
    TxfOpenHook(p, NULL, 3, 4, 0);
    assert(k.markers == 1 && TxftExists(g_txftMark));
    g_txftFlushes = 0;
    for (int i = 0; i < 5; i++) assert(TxftFlushAll() == 1);
    assert(!g_txftFlushes && k.m[1].skipped == 5);
    const HANDLE t = CreateThread(NULL, 0, TxftOtherThread, NULL, 0, NULL);  // another thread: EA's flush
    WaitForSingleObject(t, INFINITE), CloseHandle(t);
    assert(g_txftFlushes == 1 && k.m[1].calls == 6);
    k.mode = 0;  // switched off: the next one is real again, and the close still pays what is owed
    assert(TxftFlushAll() && g_txftFlushes == 2);
    g_txftOrder = 0;
    TxfCloseHook(p, NULL);
    assert(g_txftOrder == 12 && g_txftMarkAtFlush && k.closeFlushes == 1 && !TxftExists(g_txftMark));
    TxfCloseHook(p, NULL);  // closed twice: nothing of ours the second time
    assert(k.closeFlushes == 1);

    // the last flush fails: the marker stays; next opening in the same run of the system: the cache is used as it is
    k.mode = 1;
    TxfOpenHook(p, NULL, 3, 4, 0);
    assert(TxftFlushAll() && (g_txftFlushOk = 0, true));
    TxfCloseHook(p, NULL);
    assert(k.closeFails == 1 && TxftExists(g_txftMark));
    g_txftFlushOk = 1;
    TxfOpenHook(p, NULL, 3, 4, 0);
    assert(k.keptCaches == 1 && !k.droppedCaches && g_txftFileAtOpen && k.markers == 2);
    g_txftFlushes = 0;
    assert(TxftFlushAll() && !g_txftFlushes);  // the old marker serves this opening too

    // the same, but the system was started anew: the cache is deleted before the game opens it, in mode 0 as well
    TxfStamp now, old;
    TxfStampNow(&now);
    for (int mode = 0; mode < 2; mode++) {
        TxfSlot lost;
        *(DWORD*)(p + 0x14) = 0, TxfForget(p, &lost);  // the game died: no close
        old = now;
        if (now.boot[0] != '-') strcpy_s(old.boot, "00000000-0000-0000-0000-000000000000");
        else old.now = now.start - kTxfMinute, old.start = old.now - 60 * kTxfMinute;
        TxftMark(old);
        k.mode = mode, k.droppedCaches = 0;
        TxfOpenHook(p, NULL, 3, 4, 0);
        assert(k.droppedCaches == 1 && !g_txftFileAtOpen && TxftExists(g_txftPath) && TxftExists(g_txftMark) == (mode == 1));
    }
    TxfCloseHook(p, NULL);
    assert(!TxftExists(g_txftMark));
    // a file that is not ours under the marker's name: no reason to delete a cache
    TxftPut(g_txftMark, "something else");
    k.droppedCaches = 0;
    TxfOpenHook(p, NULL, 3, 4, 0);
    assert(!k.droppedCaches && g_txftFileAtOpen && TxftExists(g_txftMark));
    TxfCloseHook(p, NULL);
    // no marker possible (a folder is in its place): every flush stays real
    DeleteFileW(g_txftMark);
    assert(CreateDirectoryW(g_txftMark, NULL));
    TxfOpenHook(p, NULL, 3, 4, 0);
    g_txftFlushes = 0;
    assert(TxftFlushAll() && g_txftFlushes == 1);
    TxfCloseHook(p, NULL);
    RemoveDirectoryW(g_txftMark);

    // the game cannot open the file: a marker written just now goes again, one that was there before stays
    DeleteFileW(g_txftMark);
    k.markers = 0, g_txftOpenOk = 0;
    TxfOpenHook(p, NULL, 3, 4, 0);
    assert(k.markers == 1 && !TxftExists(g_txftMark));
    TxftMark(now);
    k.keptCaches = 0;
    TxfOpenHook(p, NULL, 3, 4, 0);
    assert(k.keptCaches == 1 && k.markers == 1 && TxftExists(g_txftMark));
    g_txftOpenOk = 1;
    // the quit: one cache still open, then none
    k.on = 1;
    TxfOpenHook(p, NULL, 3, 4, 0);
    assert(TxfExit() == 1 && TxftExists(g_txftMark));
    TxfCloseHook(p, NULL);
    assert(!TxfExit() && !TxftExists(g_txftMark));
    // what the marker says survives the disk, the start time too
    TxfStamp back;
    assert(TxfMarkWrite(g_txftMark, now) && TxfMarkRead(g_txftMark, &back) && !strcmp(back.boot, now.boot) && back.now == now.now && back.start == now.start);

    // when was the system started?
    TxfStamp a = {"-", 1000 * kTxfMinute, 900 * kTxfMinute}, b = {"-", 1200 * kTxfMinute, 900 * kTxfMinute};
    assert(!TxfRestarted(a, b));
    b.start = 1100 * kTxfMinute;
    assert(TxfRestarted(a, b));
    b.start = 1 * kTxfMinute, b.now = 5 * kTxfMinute;  // the clock was lost
    assert(TxfRestarted(a, b));
    a.now = 1005 * kTxfMinute, a.start = 905 * kTxfMinute;  // the clock was 5 minutes fast, power cut 1 minute later, new start with the right time
    b.start = 1002 * kTxfMinute, b.now = 1003 * kTxfMinute;
    assert(TxfRestarted(a, b));
    b.start = 904 * kTxfMinute, b.now = 1004 * kTxfMinute;  // the same start, the clock was set back by one minute
    assert(!TxfRestarted(a, b));
    a.start = 1000 * kTxfMinute, a.now = a.start + kTxfMinute / 2;  // on for half a minute only, then a new start at once
    b.start = a.now + kTxfMinute / 2, b.now = b.start + kTxfMinute;
    assert(TxfRestarted(a, b));
    strcpy_s(a.boot, "x"), strcpy_s(b.boot, "x");  // same boot id: the clock does not matter
    assert(!TxfRestarted(a, b));
    strcpy_s(b.boot, "y");
    assert(TxfRestarted(a, b));

    DeleteFileW(g_txftPath), DeleteFileW(g_txftMark);
    DeleteCriticalSection((CRITICAL_SECTION*)(p + 0x270));
    CloseHandle(g_txftAsked);
    g_mainTid = tid, g_txfPkgVt = vt, g_txfFlush = fl, g_txfClose = cl, g_txfOpen = op, g_txfAcq = aq, g_rtSimTidSlot = sim;
    k = was;
    printf("CacheFlush: ok\n");
}
