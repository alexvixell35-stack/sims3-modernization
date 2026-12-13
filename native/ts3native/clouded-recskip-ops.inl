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
    if (!wcscmp(fmt, L"pick")) {
        wchar_t d[MAX_PATH];
        _snwprintf_s(d, MAX_PATH, _TRUNCATE, L"%srecskip", g_clRoot), CreateDirectoryW(d, NULL);
        return _snwprintf_s(out, MAX_PATH, _TRUNCATE, L"%s\\%S.txt", d, k) > 0;
    }
    if (!wcscmp(fmt, L"glob")) return _snwprintf_s(out, MAX_PATH, _TRUNCATE, L"%srecord-index-%S-*.bin", g_clRoot, k) > 0;
    return _snwprintf_s(out, MAX_PATH, _TRUNCATE, L"%srecord-index-%S-%016I64x.bin", g_clRoot, k, hash) > 0;
}
static void RkLoadIndex(const wchar_t* world) {
    wchar_t g[MAX_PATH], f[MAX_PATH];
    g_rkRowN = 0, g_rkMeasure = true, g_rkGen++;
    if (!RkPath(world, L"glob", 0, g)) return;
    WIN32_FIND_DATAW fd;
    HANDLE h = FindFirstFileW(g, &fd);
    if (h == INVALID_HANDLE_VALUE) return;
    do {
        _snwprintf_s(f, MAX_PATH, _TRUNCATE, L"%s%s", g_clRoot, fd.cFileName);
        DWORD n = 0;
        u8* p = ClReadAll(f, &n);
        const int rows = RkParseIndex(p, n, g_rkSize, g_rkTime, g_rkRow, RK_ROWS);
        free(p);
        if (rows > 0) g_rkRowN = rows, g_rkMeasure = false;
        else DeleteFileW(f);  // another version of the world file: measured again
    } while (g_rkMeasure && FindNextFileW(h, &fd));
    FindClose(h);
    g_rkGen++;
}
static void RkLoadPick(const wchar_t* world) {
    wchar_t f[MAX_PATH];
    DWORD n = 0;
    u8* p = RkPath(world, L"pick", 0, f) ? ClReadAll(f, &n) : NULL;
    g_rkPickN = p ? RkParsePick((const char*)p, n, g_rkSize, g_rkTime, g_rkPick, RK_PICK) : 0;
    if (g_rkPickN < 0) g_rkPickN = 0;
    g_rkCensusN = 0;
    for (size_t i = 0; p && i < n && g_rkCensusN < 64;) {  // "c <lot> <count> <xor32>" rows (harness census)
        ClU64 lot = 0;
        DWORD c = 0, x = 0;
        if (p[i] == 'c' && sscanf_s((const char*)p + i + 1, "%I64x %lx %lx", &lot, &c, &x) == 3 && lot) g_rkCensus[g_rkCensusN].lot = lot, g_rkCensus[g_rkCensusN].count = c, g_rkCensus[g_rkCensusN++].xor32 = x;
        while (i < n && p[i] != '\n') i++;
        i++;
    }
    free(p);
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
        if (ok) g_rkMeasure = false;
        Log("clouded: recskip index-%s rows=%d %S", ok ? "written" : "fail", g_rkRowN, ok ? ClRel(f) : L"");
    }
    Log("clouded: recskip open rows=%d measured=%ld skipped=%ld outstanding=%d mismatch=%ld layer-ms=%ld", g_rkRowN, (long)g_rkMeasured, (long)g_rkSkipped, g_rkOutN, (long)g_rkMismatch, ms);
}
static void RkQuit() { g_rkFor[0] = 0, g_rkOutN = 0, g_rkPickN = 0, g_rkCensusN = 0, g_rkRowN = 0, g_rkGen++, ClPairFree(g_rkIx); }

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
    if (g_clReq) return -6;
    const DWORD pkg = ClOpen(g_rkFor);
    if (!pkg) return -6;
    const LONG before = g_rkPagedIn;
    u8 ctxOk = 0;
    int err = 0;
    g_rkMadeN = 0, g_clReq = id;
    DWORD r = 0;
    __try {
        r = ClLayerRun(lot, id, pkg, 0, 2, &ctxOk, &err, NULL);
    } __finally {
        g_clReq = 0, g_rkWantN = 0, g_rkMadeN = 0;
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
static void RkSavePre() {
    if (!g_rkOn || !g_rkOutN) return;
    g_rkSaving = true;
    for (int guard = 0; g_rkOutN && guard < RK_PICK; guard++) {
        const ClU64 lot = g_rkOut[0].lot;
        const int left = g_rkOutN, rc = RkPageInImpl(lot, NULL, 0);
        InterlockedIncrement(&g_rkSavePageIns);
        if (rc < 0 || g_rkOutN == left) {
            Log("clouded: recskip save-pagein-fail lot=0x%016I64X rc=%d left=%d (these records are missing from this save)", lot, rc, g_rkOutN);
            break;
        }
    }
    g_rkSaving = false;
}

static int __cdecl RkIcPick(int op, DWORD lLo, DWORD lHi, DWORD a, DWORD b) {
    const ClU64 lot = RkU(lLo, lHi), obj = RkU(a, b);
    if (!g_rkOn) return -1;
    switch (op) {
    case 0: g_rkPickN = 0, g_rkCensusN = 0; return 0;
    case 1: return g_rkPickN < RK_PICK && lot && obj ? (g_rkPick[g_rkPickN].lot = lot, g_rkPick[g_rkPickN++].obj = obj, 1) : 0;
    case 2: {
        wchar_t f[MAX_PATH];
        static char buf[RK_PICK * 40 + 64 * 48 + 64];
        int o = sprintf_s(buf, sizeof buf, "# %I64x %I64x\n", g_rkSize, g_rkTime);
        for (int i = 0; i < g_rkPickN; i++) o += sprintf_s(buf + o, sizeof buf - o, "s %016I64x %016I64x\n", g_rkPick[i].lot, g_rkPick[i].obj);
        for (int i = 0; i < g_rkCensusN; i++) o += sprintf_s(buf + o, sizeof buf - o, "c %016I64x %lx %lx\n", g_rkCensus[i].lot, g_rkCensus[i].count, g_rkCensus[i].xor32);
        const bool ok = g_rkFor[0] && RkPath(g_rkFor, L"pick", 0, f) && ClWriteAll(f, buf, (DWORD)o);
        Log("clouded: recskip pick-%s rows=%d lots=%d", ok ? "written" : "fail", g_rkPickN, g_rkCensusN);
        return ok ? g_rkPickN : -2;
    }
    case 3: return RkFind(lot, obj) ? 1 : 0;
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
    const LONG v[] = {g_rkRowN, g_rkSkipped, g_rkOutN, g_rkPagedIn, g_rkSeeked, g_rkOn ? 1 : 0, g_rkRefused, g_rkMismatch};
    return what >= 0 && what < 8 ? (int)v[what] : -1;
}
// ts3native_clouded (Abi 1, appended): Atlas / any caller, sim thread only
static int __cdecl RkExportPageIn(DWORD lo, DWORD hi, const ClU64* ids, int n) { CL_GUARDED(RkPageInImpl(RkU(lo, hi), ids, n)) }
static int __cdecl RkExportPageOut(DWORD lo, DWORD hi, const ClU64* ids, int n) { CL_GUARDED(RkPageOutImpl(RkU(lo, hi), ids, n)) }
