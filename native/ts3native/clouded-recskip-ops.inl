// ---- record skip: load hook, index file, pick list, page-in / page-out, save (docs/370 §57) ----
// Included by clouded.cpp after the born page-in (needs ClLayerRun, ClOpen, ClFindLot). Sim thread only.
static ClU64 RkU(DWORD lo, DWORD hi) { return lo | (ClU64)hi << 32; }
struct RkCensusRow { ClU64 lot; DWORD count, xor32; };
static RkCensusRow g_rkCensus[64];
static int g_rkCensusN;
static bool g_rkSaving;
static LARGE_INTEGER g_rkLoadTicks;
static DWORD RkFold(ClU64 v) { return (DWORD)v ^ (DWORD)(v >> 32); }

static bool RkPath(const wchar_t* world, const wchar_t* fmt, ClU64 hash, wchar_t* out) {
    char n[MAX_PATH], k[128];
    ClNarrow(world, n, sizeof n), ClKey(n, k, sizeof k);
    if (!ClRoot()) return false;
    if (!wcscmp(fmt, L"pick") || !wcscmp(fmt, L"dead")) {
        wchar_t d[MAX_PATH];
        _snwprintf_s(d, MAX_PATH, _TRUNCATE, L"%srecskip", g_clRoot), CreateDirectoryW(d, NULL);
        return _snwprintf_s(out, MAX_PATH, _TRUNCATE, !wcscmp(fmt, L"dead") ? L"%s\\%S.dead.txt" : L"%s\\%S.txt", d, k) > 0;
    }
    if (!wcscmp(fmt, L"glob")) return _snwprintf_s(out, MAX_PATH, _TRUNCATE, L"%srecord-index-%S-*.bin", g_clRoot, k) > 0;
    return _snwprintf_s(out, MAX_PATH, _TRUNCATE, L"%srecord-index-%S-%016I64x.bin", g_clRoot, k, hash) > 0;
}
static void RkLoadIndex(const wchar_t* world) {
    wchar_t g[MAX_PATH], f[MAX_PATH];
    g_rkRowN = 0, g_rkMeasure = true, g_rkGen++, g_rkRecLotN = 0, g_rkDeadN = 0, g_rkDeadOk = false, memset(g_rkRowSt, 0, sizeof g_rkRowSt);
    if (!RkPath(world, L"glob", 0, g)) return;
    WIN32_FIND_DATAW fd;
    HANDLE h = FindFirstFileW(g, &fd);
    if (h == INVALID_HANDLE_VALUE) return;
    do {
        _snwprintf_s(f, MAX_PATH, _TRUNCATE, L"%s%s", g_clRoot, fd.cFileName);
        DWORD n = 0, err = 0;
        u8* p = ClReadAll(f, &n, &err);
        const int rows = RkParseIndex(p, n, g_rkSize, g_rkTime, g_rkRow, RK_ROWS);
        free(p);
        if (rows > 0) g_rkRowN = rows, g_rkMeasure = false;
        else if (!err) DeleteFileW(f);  // another version of the world file: measured again. A failed read judges nothing
    } while (g_rkMeasure && FindNextFileW(h, &fd));
    FindClose(h);
    g_rkGen++;
}
static void RkExeStamp(ClU64* size, ClU64* time) {
    wchar_t exe[MAX_PATH];
    if (!GetModuleFileNameW(NULL, exe, MAX_PATH) || !ClStat(exe, size, time)) *size = *time = 0;
}
// crash marker: there while a player list may have records out; found at a load = the last run did not end cleanly
static bool RkBusyPath(const wchar_t* world, wchar_t* out) {
    wchar_t f[MAX_PATH];
    return RkPath(world, L"pick", 0, f) && _snwprintf_s(out, MAX_PATH, _TRUNCATE, L"%s.busy", f) > 0;
}
static void RkLoadPick(const wchar_t* world) {
    wchar_t f[MAX_PATH];
    DWORD n = 0;
    u8* p = RkPath(world, L"pick", 0, f) ? ClReadAll(f, &n) : NULL;
    g_rkClosed = false;
    g_rkPickN = p ? RkParsePick((const char*)p, n, g_rkSize, g_rkTime, g_rkPick, RK_PICK, &g_rkClosed) : 0;
    if (g_rkPickN < 0) g_rkPickN = 0;
    if (g_rkPickN && !g_rkClosed) Log("clouded: recskip pick-unclosed rows=%d (not closed under parent / child, or written by an older ts3fixes / ts3native: erased, nothing is skipped)", g_rkPickN), g_rkPickN = 0, DeleteFileW(f);
    g_rkPlayer = false;
    ClU64 es = 0, et = 0;
    RkExeStamp(&es, &et);
    const int pl = RkPlayerList((const char*)p, n, es, et, CL_IC_VERSION, g_rkPickN, g_rkGates);
    if (pl < 0 && g_rkPickN) Log("clouded: recskip player-list-rejected rows=%d gates=%lx (other game or mod build, incomplete, or the gates are not in this session)", g_rkPickN, g_rkGates), g_rkPickN = 0;
    if (pl == 1) g_rkPlayer = true;
    ClReadList(world);  // once per world; EA's first lot comes through here before the lot list is asked
    if (RkMarkLoad(g_rkPlayer, g_rkPickN, g_clSkipN)) Log("clouded: recskip mark-load rows=%d (no lot list for this world: nothing is skipped in this load)", g_rkPickN), g_rkPickN = 0, g_rkPlayer = false;
    wchar_t busy[MAX_PATH];
    if (g_rkPlayer && g_rkPickN && RkBusyPath(world, busy)) {
        if (GetFileAttributesW(busy) != INVALID_FILE_ATTRIBUTES) {
            DeleteFileW(f), DeleteFileW(busy), g_rkPickN = 0;
            Log("clouded: recskip player-list-dropped (the last run with it did not end cleanly)");
        } else if (!g_rkSize || !ClWriteAll(busy, "1", 1, true)) g_rkPickN = 0;
    }
    g_rkCensusN = 0;
    for (size_t i = 0; p && i < n && g_rkCensusN < 64;) {  // "c <lot> <count> <xor32>" rows (harness census)
        ClU64 lot = 0;
        DWORD c = 0, x = 0;
        if (p[i] == 'c' && sscanf_s((const char*)p + i + 1, "%I64x %lx %lx", &lot, &c, &x) == 3 && lot) g_rkCensus[g_rkCensusN].lot = lot, g_rkCensus[g_rkCensusN].count = c, g_rkCensus[g_rkCensusN++].xor32 = x;
        while (i < n && p[i] != '\n') i++;
        i++;
    }
    free(p);
    n = 0, p = RkPath(world, L"dead", 0, f) ? ClReadAll(f, &n) : NULL;  // records dead in a vanilla load (DeadScan of the measuring load)
    const int d = p ? RkParseTagged((const char*)p, n, g_rkSize, g_rkTime, 'd', g_rkDead, RK_DEAD, NULL) : -1;
    if (d >= 0) g_rkDeadN = d, g_rkDeadOk = true;
    free(p);
    if (g_rkPlayer && !g_rkDeadOk) g_rkPickN = 0;  // the save check could not judge: skip nothing
}
// a world-file world load of a plain lot: the lot id (rows are taken / records skipped during its layer load), else 0
static ClU64 RkWorldLot(DWORD lot) {
    const DWORD wm = ClWorld();
    wchar_t src[MAX_PATH];
    if (!wm || !Readable((const void*)(uintptr_t)wm, 0xB4) || CL_RB(wm + 0x41)) return 0;
    if (!Readable((const void*)(uintptr_t)lot, 0x410) || CL_RD(lot) != CL_LOT_VT || !ClSource(lot, src) || !ClWorldFile(src)) return 0;
    if (_wcsicmp(src, g_rkFor)) {
        wcscpy_s(g_rkFor, src);
        if (!ClStat(src, &g_rkSize, &g_rkTime)) g_rkSize = g_rkTime = 0;
        RkLoadIndex(src), RkLoadPick(src), g_rkOutN = 0, g_rkLoadTicks.QuadPart = 0;
        Log("clouded: recskip world %S index rows %d%s pick %d", ClRel(src), g_rkRowN, g_rkMeasure ? " (measuring)" : "", g_rkPickN);
    }
    g_rkSkipOk = CL_RD(lot + 0x408) == 1 && !CL_RB(lot + 0xC1);  // community, not the active lot (household / unknown scope never skipped)
    return CL_RD(lot + 0x48) | (ClU64)CL_RD(lot + 0x4C) << 32;
}
static bool RkPickedLot(ClU64 lot) {
    for (int i = 0; i < g_rkPickN; i++)
        if (g_rkPick[i].lot == lot) return true;
    return false;
}
// EA's layer load with the gate in mode 1 (ClThunk's EA path)
static DWORD RkEaLoad(ClP lot, DWORD ctx, DWORD table, DWORD set, u8* flag) {
    ClU64 id = 0;
    __try {
        id = g_rkOn ? RkWorldLot((DWORD)(uintptr_t)lot) : 0;
    } __except (ClOurFault(GetExceptionInformation()) ? EXCEPTION_EXECUTE_HANDLER : EXCEPTION_CONTINUE_SEARCH) {
        id = 0;
    }
    if (!id) return CL_T4(CL_EA_LOAD, lot, ctx, table, set, flag);
    LARGE_INTEGER t0, t1;
    QueryPerformanceCounter(&t0);
    g_rkMode = 1, g_rkLot = id, g_rkBad = false, g_rkLotFirst = g_rkRowN, g_rkNext = 0;
    DWORD r = 0;
    __try {
        r = CL_T4(CL_EA_LOAD, lot, ctx, table, set, flag);
    } __finally {
        if (g_rkMeasure && g_rkBad) g_rkRowN = g_rkLotFirst, g_rkGen++;  // no rows for a lot EA did not read record by record
        g_rkMode = 0, g_rkLot = 0;
    }
    QueryPerformanceCounter(&t1), g_rkLoadTicks.QuadPart += t1.QuadPart - t0.QuadPart;
    return r;
}
// world open (ts3fixes ClIcOpen): write the index once per world file; one line with the layer-load time
static void RkOpen() {
    if (!g_rkOn || !g_rkFor[0]) return;
    LARGE_INTEGER fq;
    QueryPerformanceFrequency(&fq);
    const long ms = (long)(g_rkLoadTicks.QuadPart * 1000 / (fq.QuadPart ? fq.QuadPart : 1));
    if (g_rkMeasure && g_rkRowN > 0) {
        const DWORD cap = 28 + (DWORD)g_rkRowN * sizeof(RkRow);
        u8* b = (u8*)malloc(cap);
        wchar_t f[MAX_PATH];
        const DWORD n = b ? RkFormatIndex(b, cap, g_rkSize, g_rkTime, g_rkRow, g_rkRowN) : 0;
        const bool ok = n && RkPath(g_rkFor, L"index", RkIndexHash(g_rkRow, g_rkRowN), f) && ClWriteAll(f, b, n);
        free(b);
        if (ok) g_rkMeasure = false, g_rkMeasuredNow = true;
        Log("clouded: recskip index-%s rows=%d %S", ok ? "written" : "fail", g_rkRowN, ok ? ClRel(f) : L"");
    }
    Log("clouded: recskip open rows=%d measured=%ld skipped=%ld outstanding=%d mismatch=%ld layer-ms=%ld skipped-bytes=%ld", g_rkRowN, (long)g_rkMeasured, (long)g_rkSkipped, g_rkOutN, (long)g_rkMismatch, ms, (long)g_rkSkippedBytes);
}
static void RkQuit() {
    wchar_t busy[MAX_PATH];
    if (g_rkPlayer && !g_rkPageFail && g_rkFor[0] && RkBusyPath(g_rkFor, busy)) DeleteFileW(busy);
    g_rkPlayer = g_rkMeasuredNow = g_rkPageFail = false, g_rkSkipLotN = 0;
    g_rkRecLotN = 0, g_rkDeadN = 0, g_rkDeadOk = false, g_rkSaveLotN = 0, g_rkChecked = false, g_rkUnsafe = false, g_rkAsked = false, g_rkFor[0] = 0, g_rkOutN = 0, g_rkSkipped = 0, g_rkPickN = 0, g_rkCensusN = 0, g_rkRowN = 0, g_rkGen++, g_rkCopied.made = false, ClPairFree(g_rkIx); }

// rec2 1220: the page-in mark recskip may take. ~0 = busy; 0 = free; else the lot of a sliced page-in a native flush finished:
// its load is over, g_clReq only waits for its managed Done (ClDoneImpl), so the mark is borrowed and given back
static ClU64 RkHeldReq() {
    if (ClSlInFlight() || ClOutOpen()) return ~0ull;
    return !g_clReq || ClSlRcUnread(g_clReq) ? g_clReq : ~0ull;
}
// page every record of the lot that is not live now (ids: all of them when n = 0, else those of ids that are out)
static int RkPageInImpl(ClU64 id, const ClU64* ids, int n) {
    if (!g_rkOn || !g_rkFor[0]) return -1;
    if (!RkLotRows(id)) return InterlockedIncrement(&g_rkRefused), -2;  // records without rows cannot be stepped over
    const DWORD wm = ClWorld();
    if (!wm || !Readable((const void*)(uintptr_t)wm, 0xB4) || !CL_RB(wm + 0x41)) return -3;
    if (CL_RB(wm + 0x45) && !g_rkSaving) return -3;
    ClU64 size = 0, time = 0;
    if (!ClStat(g_rkFor, &size, &time) || size != g_rkSize || time != g_rkTime) return -4;
    g_rkWantN = 0;
    for (int i = 0; i < g_rkOutN; i++) {
        bool take = g_rkOut[i].lot == id;
        if (take && n > 0) {
            take = false;
            for (int j = 0; j < n; j++) take |= ids[j] == g_rkOut[i].obj;
        }
        if (take) g_rkWant[g_rkWantN++] = g_rkOut[i];
    }
    if (!g_rkWantN) return 0;
    const DWORD lot = ClFindLot(id);
    if (!lot || !CL_RD(lot + 0x2D0)) return -5;
    // docs/370 §57.9: a sliced born page-in keeps g_clReq across frames; finish it first as a lot load does (ClThunk), then the
    // shared busy test (g_clReq alone missed an open page-out). r1 1220: the pageout repro step hit -6 while one was in flight.
    if (!ClSlOnFiber()) ClSlFlush("recskip page-in");
    const ClU64 held = RkHeldReq();
    if (held == ~0ull) return -6;  // still busy (refused flush, nested load, page-out open): the caller retries
    const DWORD pkg = ClOpen(g_rkFor);
    if (!pkg) return -7;  // the world file did not open (was -6 too: busy and open failure were one code)
    const LONG before = g_rkPagedIn;
    u8 ctxOk = 0;
    int err = 0;
    g_rkMadeN = 0, g_clReq = id;
    DWORD r = 0;
    __try {
        r = ClLayerRun(lot, id, pkg, 0, 2, &ctxOk, &err, NULL);
    } __finally {
        g_clReq = held, g_rkWantN = 0, g_rkMadeN = 0;  // a flushed sliced lot gets its mark back for its managed Done
    }
    const int made = (int)(g_rkPagedIn - before);
    Log("clouded: recskip pagein lot=0x%016I64X io %d load 0x%X ctx %d created %d left %d", id, err, r & 0xFF, ctxOk, made, g_rkOutN);
    return err ? err : !(r & 1) || !ctxOk ? -20 : made;
}
// the caller destroyed the objects first (ts3fixes: managed teardown after its exemptions); they page back in from the record
static int RkPageOutImpl(ClU64 id, const ClU64* ids, int n) {
    if (!g_rkOn || !g_rkFor[0]) return -1;
    const DWORD svc = ((DWORD(__cdecl*)())(uintptr_t)TS3A(0x00938B50))();  // ObjectService_Get
    int k = 0;
    for (int i = 0; i < n; i++) {
        if (!RkFind(id, ids[i])) return -2;     // not a world-file record of this lot
        if (RkLive(svc, ids[i])) return -3;     // still live: destroy it first
        if (g_rkOutN >= RK_PICK) return -4;
        if (!RkHas(g_rkOut, g_rkOutN, id, ids[i])) g_rkOut[g_rkOutN].lot = id, g_rkOut[g_rkOutN++].obj = ids[i], k++;
    }
    return k;
}
// docs/370 §51.4 option a: before the save writer, every skipped / paged-out record is live again (vanilla-readable save)
static bool RkLiveNow(ClU64 lot, ClU64 obj) { (void)lot; return RkLive(((DWORD(__cdecl*)())(uintptr_t)TS3A(0x00938B50))(), obj); }
// reconcile every lot of the pick that is not yet, then judge every reconciled lot after the page-in. Returns the short lots (g_rkShortLot).
static int RkSaveCheckAll(RkLiveFn live) {
    g_rkShortN = g_rkSaveLotN = 0;
    for (int i = 0; !g_rkPlayer && i < g_rkPickN; i++) {
        const int rc = RkReconcileLot(g_rkPick[i].lot, live);
        if (rc == -2) { Log("clouded: recskip: save-unchecked lot=0x%016I64X (no vanilla-dead list for this world file: reconcile and the check cannot judge)", g_rkPick[i].lot); break; }
    }
    for (int i = 0; i < g_rkRecLotN && g_rkSaveLotN < RK_LOTS; i++) {
        ClU64 first[4] = {0};
        int lv = 0;
        const int miss = RkShortLot(g_rkRecLot[i], live, first, 4, &lv);
        g_rkSaveLot[g_rkSaveLotN] = g_rkRecLot[i], g_rkSaveBefore[g_rkSaveLotN++] = lv;
        if (!miss) continue;
        InterlockedIncrement(&g_rkSaveShort);
        RkAddShort(g_rkRecLot[i], miss);
        Log("clouded: recskip: save-short lot=0x%016I64X missing=%d first=0x%016I64X,0x%016I64X,0x%016I64X,0x%016I64X", g_rkRecLot[i], miss, first[0], first[1], first[2], first[3]);
    }
    for (int i = 0; i < g_rkOutN; i++) {  // a page-in that failed: short whatever the judge can say (no vanilla-dead list, not reconciled)
        bool seen = false;
        for (int j = 0; j < g_rkShortN && !seen; j++) seen = g_rkShortLot[j] == g_rkOut[i].lot;
        if (seen || !RkAddShort(g_rkOut[i].lot)) continue;
        InterlockedIncrement(&g_rkSaveShort);
        Log("clouded: recskip: save-short lot=0x%016I64X still out first=0x%016I64X", g_rkOut[i].lot, g_rkOut[i].obj);
    }
    Log("clouded: recskip: save-check lots=%d short=%d recskip_save_short=%ld orphans=%ld", g_rkSaveLotN, g_rkShortN, (long)g_rkSaveShort, (long)g_rkOrphans);
    return g_rkShortN;
}
// every skipped / paged-out record live again (page-in loop of RkSavePre); the check follows
static int (*g_rkPageInFn)(ClU64, const ClU64*, int) = RkPageInImpl;  // selftest: no world
static ClU64 RkNextOut(const ClU64* skip, int n) {  // the first lot with records out that is not in `skip`; 0 = none
    for (int i = 0; i < g_rkOutN; i++) {
        int j = 0;
        while (j < n && skip[j] != g_rkOut[i].lot) j++;
        if (j == n) return g_rkOut[i].lot;
    }
    return 0;
}
static void RkPageAllOut() {
    g_rkSaving = true;
    __try {
    static ClU64 failed[RK_LOTS];  // a lot that fails is passed over, the others still page in
    int nf = 0;
    for (int guard = 0; g_rkOutN && guard < RK_PICK && nf < RK_LOTS; guard++) {
        const ClU64 lot = RkNextOut(failed, nf);
        if (!lot) break;
        const int left = g_rkOutN, rc = g_rkPageInFn(lot, NULL, 0);
        InterlockedIncrement(&g_rkSavePageIns);
        if (rc < 0 || g_rkOutN == left) {
            Log("clouded: recskip save-pagein-fail lot=0x%016I64X rc=%d left=%d (these lots are reported short)", lot, rc, g_rkOutN);
            failed[nf++] = lot;
        }
    }
    } __finally {
        g_rkSaving = false;
    }
}
static void RkReconcileList() {
    for (int i = 0; g_rkPlayer && i < g_rkSkipLotN; i++) RkReconcileLot(g_rkSkipLot[i], RkLiveNow);
    for (int i = 0; !g_rkPlayer && i < g_rkPickN; i++) RkReconcileLot(g_rkPick[i].lot, RkLiveNow);
}
// managed barrier (before CslSaveRefuse): reconcile, page in, judge; the short lots go to the save guard (returns their count)
static int RkSaveCheckImpl() {
    g_rkChecked = false;  // still set when the last save was refused after its check
    if (!g_rkOn || !g_rkFor[0]) return -1;
    RkReconcileList();
    RkPageAllOut();
    const int n = RkSaveCheckAll(RkLiveNow);
    // only after it returned: a faulted check leaves RkSavePre to do it. Short or still out: the save may be refused after this, and the
    // flag would hide the records from a later save with no check. The accepted save copies again only if more is missing (RkCopyHolds)
    g_rkChecked = !n && !g_rkOutN;
    return n;
}
static void RkSavePre() {
    g_rkUnsafe = false;
    if (!g_rkOn || (!g_rkOutN && !g_rkRecLotN && !g_rkPickN)) { g_rkAsked = false; return; }
    if (!g_rkChecked) {
        g_rkUnsafe = true;  // stays set if the page-in or the check faults
        RkReconcileList();
        RkPageAllOut();
        g_rkUnsafe = RkSaveCheckAll(RkLiveNow) > 0 || g_rkOutN > 0;
        if (!g_rkUnsafe) g_rkAsked = false;
    }
    g_rkChecked = false;
}
// ClSavePost: a row live before the write and dead after is a second line (the write must not lose a record)
static void RkSavePost() {
    if (!g_rkOn) return;
    for (int i = 0; i < g_rkSaveLotN; i++) {
        int lv = 0;
        ClU64 first[1];
        RkShortLot(g_rkSaveLot[i], RkLiveNow, first, 0, &lv);
        if (lv < g_rkSaveBefore[i]) InterlockedIncrement(&g_rkSaveShort), Log("clouded: recskip: save-short-post lot=0x%016I64X before=%d after=%d", g_rkSaveLot[i], g_rkSaveBefore[i], lv);
    }
    g_rkSaveLotN = 0;
}

// one lot per call (ts3fixes RsTick, live and unpaused only): the lot asked for if it has records out, else the next one
static int RkDrainImpl(ClU64 want) {
    if (!g_rkPlayer) return 0;
    RkReconcileList();  // first call: before play can remove anything (removed later = not resurrected)
    if (g_rkOutN && !g_rkPageFail) {
        ClU64 lot = g_rkOut[0].lot;
        for (int i = 0; i < g_rkOutN; i++)
            if (g_rkOut[i].lot == want) lot = want;
        const int left = g_rkOutN, rc = RkPageInImpl(lot, NULL, 0);
        if (rc == -6) return g_rkOutN;  // busy: next tick
        if (rc < 0 || g_rkOutN == left) {
            g_rkPageFail = true;  // the save check pages in again and reports the lot short
            Log("clouded: recskip player-pagein-fail lot=0x%016I64X rc=%d left=%d", lot, rc, g_rkOutN);
        }
    }
    wchar_t busy[MAX_PATH];
    if (!g_rkOutN && !g_rkPageFail && g_rkFor[0] && RkBusyPath(g_rkFor, busy)) DeleteFileW(busy);
    return g_rkOutN;
}
static int RkDrainGuarded(ClU64 want) { CL_GUARDED(RkDrainImpl(want)) }
static int RkOutOf(ClU64 lot) {  // records not live now of one lot, 0 = every lot
    int k = 0;
    for (int i = 0; i < g_rkOutN; i++) k += !lot || g_rkOut[i].lot == lot;
    return k;
}
// before a player change (buy, build, bulldoze): page the lot (0 = every lot) in; records still out, -6 busy, < 0 failed
static int RkEnsureImpl(ClU64 want) {
    RkReconcileList();  // before play can remove anything
    for (int guard = 0; guard < RK_PICK; guard++) {
        ClU64 lot = 0;
        for (int i = 0; i < g_rkOutN && !lot; i++)
            if (!want || g_rkOut[i].lot == want) lot = g_rkOut[i].lot;
        if (!lot) break;
        const int left = g_rkOutN, rc = RkPageInImpl(lot, NULL, 0);
        if (rc < 0) return rc;
        if (g_rkOutN == left) return -20;
    }
    return RkOutOf(want);
}
static int RkEnsureGuarded(ClU64 want) { CL_GUARDED(RkEnsureImpl(want)) }
static void RkCopied() {
    g_rkCopied.made = true, WCpy(g_rkCopied.to, g_swNhd), WCpy(g_rkCopied.name, g_swKeepName);
    memcpy(g_rkCopied.out, g_rkOut, g_rkOutN * sizeof *g_rkOut), g_rkCopied.outN = g_rkOutN;
    memcpy(g_rkCopied.lot, g_rkShortLot, g_rkShortN * sizeof *g_rkShortLot), memcpy(g_rkCopied.miss, g_rkShortMiss, g_rkShortN * sizeof *g_rkShortMiss), g_rkCopied.lotN = g_rkShortN;
}
// true = same save, and nothing is missing now that was not then
// shortcut: a lot's lost rows are compared by count, one lost as another comes back goes unseen
static bool RkCopyHolds() {
    if (!g_rkCopied.made || wcscmp(g_rkCopied.to, g_swNhd) || wcscmp(g_rkCopied.name, g_swKeepName)) return false;
    for (int i = 0; i < g_rkOutN; i++)
        if (!RkHas(g_rkCopied.out, g_rkCopied.outN, g_rkOut[i].lot, g_rkOut[i].obj)) return false;
    for (int i = 0; i < g_rkShortN; i++) {
        int j = 0;
        while (j < g_rkCopied.lotN && g_rkCopied.lot[j] != g_rkShortLot[i]) j++;
        if (j == g_rkCopied.lotN || g_rkShortMiss[i] > g_rkCopied.miss[j]) return false;
    }
    return true;
}
// SaveInfoHook, for a save no managed check saw: 0 write as it is, 1 full copy first if one can be made, then write. Never refused: a town
// move looks like a normal save here, EA ignores its refusal and goes on to the new town without the save.
// Gets here whenever the save's records stay missing (the managed check found them, or none ran): one copy per save and missing set.
static int RkSaveBackstop(bool travel) {
    const bool unsafe = g_rkUnsafe;
    g_rkUnsafe = false;
    // a complete save ends the last copy's cover: the same records missing again must not overwrite it uncopied
    if (!unsafe) return g_rkCopied.made = false, 0;
    if (travel && !g_swKeepName[0]) {  // no managed code named the save: the folder of the loaded world file, if that is a save
        wchar_t up[MAX_PATH];
        WCpy(up, g_rkFor);
        CutLast(up);
        const wchar_t* n = wcsrchr(up, L'\\');
        if (n && EndsWithI(n, L".sims3")) WCpy(g_swKeepName, n + 1);
    }
    if (RkCopyHolds()) {
        Log("clouded: recskip: records missing, nothing new since the last full copy of this save: written with a warning, no new copy");
        return 0;
    }
    Log("clouded: recskip: records missing (%d still out, %d short lots): %s save is written with a warning, after a full copy if one can be made", g_rkOutN, g_rkShortN, travel ? "travel" : "this");
    return 1;
}
static int RkSaveCheckGuarded() { CL_GUARDED(RkSaveCheckImpl()) }
static int __cdecl RkIcPick(int op, DWORD lLo, DWORD lHi, DWORD a, DWORD b) {
    const ClU64 lot = RkU(lLo, lHi), obj = RkU(a, b);
    if (!g_rkOn) return -1;
    switch (op) {
    case 0: g_rkPickN = 0, g_rkCensusN = 0, g_rkClosed = false, g_rkPlayer = false; return 0;
    case 1: return g_rkPickN < RK_PICK && lot && obj ? (g_rkPick[g_rkPickN].lot = lot, g_rkPick[g_rkPickN++].obj = obj, 1) : 0;
    case 2: {
        wchar_t f[MAX_PATH];
        static char buf[RK_PICK * 40 + 64 * 48 + 64];
        int o = sprintf_s(buf, sizeof buf, "# %I64x %I64x\n", g_rkSize, g_rkTime);
        if (g_rkClosed) o += sprintf_s(buf + o, sizeof buf - o, "k 2\n");
        for (int i = 0; i < g_rkPickN; i++) o += sprintf_s(buf + o, sizeof buf - o, "s %016I64x %016I64x\n", g_rkPick[i].lot, g_rkPick[i].obj);
        for (int i = 0; i < g_rkCensusN; i++) o += sprintf_s(buf + o, sizeof buf - o, "c %016I64x %lx %lx\n", g_rkCensus[i].lot, g_rkCensus[i].count, g_rkCensus[i].xor32);
        if (g_rkPlayer) {
            ClU64 es = 0, et = 0;
            RkExeStamp(&es, &et);
            o += sprintf_s(buf + o, sizeof buf - o, "p %I64x %I64x %d %d %lx\ne %d\n", es, et, CL_IC_VERSION, RK_VERSION, g_rkGates, g_rkPickN);
        }
        const bool ok = g_rkSize && g_rkFor[0] && RkPath(g_rkFor, L"pick", 0, f) && ClWriteAll(f, buf, (DWORD)o, true);
        const unsigned long bytes = RkKeyBytes(g_rkPick, g_rkPickN);  // what a later new game would skip, counted before anything is skipped
        Log("clouded: recskip pick-%s rows=%d lots=%d bytes=%lu", ok ? "written" : "fail", g_rkPickN, g_rkCensusN, bytes);
        return ok ? g_rkPickN : -2;
    }
    case 15:  // player writer: only after a measuring load with nothing skipped; then 1 per record and 2, as the harness pick
        if (!g_rkMeasuredNow || !g_rkSize || RkIcPick(8, 0, 0, 0, 0) < 0 || RkIcPick(9, 0, 0, 0, 0) < 0) return -1;
        g_rkMeasuredNow = false;
        g_rkPickN = 0, g_rkCensusN = 0, g_rkClosed = true, g_rkPlayer = true;
        return 0;
    case 16: return RkDrainGuarded(lot);
    case 17: return RkEnsureGuarded(lot);
    case 18: return RkOutOf(lot);
    case 3: return RkFind(lot, obj) ? 1 : 0;
    case 8: return RkDeadScan(RkLiveNow);  // vanilla (measuring) load only: rows not live now are dead in a vanilla load
    case 9: {  // write the vanilla-dead list of this world file
        wchar_t f[MAX_PATH];
        static char buf[RK_DEAD * 40 + 64];
        int o = sprintf_s(buf, sizeof buf, "# %I64x %I64x\n", g_rkSize, g_rkTime);
        for (int i = 0; i < g_rkDeadN; i++) o += sprintf_s(buf + o, sizeof buf - o, "d %016I64x %016I64x\n", g_rkDead[i].lot, g_rkDead[i].obj);
        const bool ok = g_rkFor[0] && g_rkDeadN >= 0 && RkPath(g_rkFor, L"dead", 0, f) && ClWriteAll(f, buf, (DWORD)o);
        if (ok) g_rkDeadOk = true;
        Log("clouded: recskip dead-%s rows=%d", ok ? "written" : "fail", g_rkDeadN);
        return ok ? g_rkDeadN : -2;
    }
    case 10: return RkReconcileLot(lot, RkLiveNow);  // once per lot, at the first settled point after a skip load
    case 11: return g_rkClosed = a >= 20, 1;  // the picker declares its list closed under parent / child; a = its IC version, an older one passes 0
    case 12: return RkSaveCheckGuarded();  // before the write: reconcile, page in, judge; the short lots are 13 / 14; -99 = a fault, nothing judged
    case 13: return a < (DWORD)g_rkShortN ? (int)(DWORD)g_rkShortLot[a] : 0;
    case 14: return a < (DWORD)g_rkShortN ? (int)(DWORD)(g_rkShortLot[a] >> 32) : 0;
    case 4: return RkLotRows(lot);
    case 5: return g_rkCensusN < 64 ? (g_rkCensus[g_rkCensusN].lot = lot, g_rkCensus[g_rkCensusN].count = a, g_rkCensus[g_rkCensusN++].xor32 = b, 1) : 0;
    case 6:
    case 7:
        for (int i = 0; i < g_rkCensusN; i++) {
            if (g_rkCensus[i].lot != lot) continue;
            int c = (int)g_rkCensus[i].count;
            DWORD x = g_rkCensus[i].xor32;
            for (int j = 0; j < g_rkOutN; j++)
                if (g_rkOut[j].lot == lot) c--, x ^= RkFold(g_rkOut[j].obj);
            return op == 6 ? c : (int)x;
        }
        return op == 6 ? -1 : 0;
    }
    return -1;
}
static int __cdecl RkIcPageIn(DWORD lo, DWORD hi) { CL_GUARDED(RkPageInImpl(RkU(lo, hi), NULL, 0)) }
static int __cdecl RkIcOut(DWORD lLo, DWORD lHi, DWORD oLo, DWORD oHi) {
    const ClU64 obj = RkU(oLo, oHi);
    CL_GUARDED(RkPageOutImpl(RkU(lLo, lHi), &obj, 1))
}
static int __cdecl RkIcStat(int what) {
    const LONG v[] = {g_rkRowN, g_rkSkipped, g_rkOutN, g_rkPagedIn, g_rkSeeked, g_rkOn ? 1 : 0, g_rkRefused, g_rkMismatch, g_rkOrphans, g_rkSaveShort, g_rkSkippedBytes};
    return what >= 0 && what < 11 ? (int)v[what] : -1;
}
// ts3native_clouded (Abi 1, appended): Atlas / any caller, sim thread only
static int __cdecl RkExportPageIn(DWORD lo, DWORD hi, const ClU64* ids, int n) { CL_GUARDED(RkPageInImpl(RkU(lo, hi), ids, n)) }
static int __cdecl RkExportPageOut(DWORD lo, DWORD hi, const ClU64* ids, int n) { CL_GUARDED(RkPageOutImpl(RkU(lo, hi), ids, n)) }
