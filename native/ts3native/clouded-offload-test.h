// TestClOffload ([Clouded] Offload, docs/395, clouded-offload.inl). Included by clouded-test.h, run by TestClouded.
// Host checks on a temp folder: table CRC-32 = the old bit loop; each worker step run directly (flush + its verify, snapshot
// copy + pin, page check verdict + stable flag, prune dry run = run); the verdict cache rules (every input and both files'
// size / time); then the real worker: FIFO apply order, drain, the page-flush hold, counters, sync and offload writes equal.
#ifndef TS3A_TABLE
static DWORD TcoCrcBits(const u8* p, size_t n) {  // the CRC-32 bit loop clouded.cpp had before the table
    DWORD c = 0xFFFFFFFF;
    for (size_t i = 0; i < n; i++) {
        c ^= p[i];
        for (int k = 0; k < 8; k++) c = (c >> 1) ^ (0xEDB88320 & (0 - (c & 1)));
    }
    return ~c;
}
static void TcoPut(const wchar_t* p, const void* d, DWORD n) {
    HANDLE f = CreateFileW(p, GENERIC_WRITE, 0, NULL, CREATE_ALWAYS, 0, NULL);
    assert(f != INVALID_HANDLE_VALUE);
    DWORD w = 0;
    assert(WriteFile(f, d, n, &w, NULL) && w == n);
    CloseHandle(f);
}
static bool TcoHas(const wchar_t* p) { return GetFileAttributesW(p) != INVALID_FILE_ATTRIBUTES; }
static void TcoTouch(const wchar_t* p) {  // a write time one second later, same bytes
    HANDLE f = CreateFileW(p, FILE_WRITE_ATTRIBUTES, FILE_SHARE_READ | FILE_SHARE_WRITE, NULL, OPEN_EXISTING, 0, NULL);
    FILETIME t = {};
    assert(f != INVALID_HANDLE_VALUE && GetFileTime(f, NULL, NULL, &t));
    ((ULARGE_INTEGER*)&t)->QuadPart += 10000000;
    assert(SetFileTime(f, NULL, NULL, &t));
    CloseHandle(f);
}
static int g_tcoOrder[8], g_tcoOrderN;
static void TcoSnapApply(CoJob* j) { g_tcoOrder[g_tcoOrderN++] = (int)j->size; }
// a valid page (100 bytes) and header for lot 0x31 gen 4, game 0x77, world 0xAB, stamp 0x52DEC247
static void TcoPage(const wchar_t* dir, ClU64 id, DWORD gen, u8 fill) {
    wchar_t name[40], page[MAX_PATH], hdr[MAX_PATH];
    ClPageName(name, 40, id, gen);
    _snwprintf_s(page, MAX_PATH, _TRUNCATE, L"%s\\%s", dir, name), _snwprintf_s(hdr, MAX_PATH, _TRUNCATE, L"%s.hdr", page);
    u8 pkg[100];
    memset(pkg, fill, sizeof pkg);
    ClPageHdr h;
    memset(&h, 0, sizeof h);
    h.lotId = id, h.generation = gen, h.worldHash = 0xAB, h.gameGuid = 0x77, h.linkStamp = 0x52DEC247, h.pkgLength = sizeof pkg, h.pkgCrc = ClCrc32(pkg, sizeof pkg);
    ClHdrSeal(&h);
    TcoPut(page, pkg, sizeof pkg), TcoPut(hdr, &h, sizeof h);
}
static LONG g_tcoSum, g_tcoOk, g_tcoDiff, g_tcoFail, g_tcoTimeout, g_tcoPool, g_tcoNet, g_tcoWaits, g_tcoSaved, g_tcoFull;
static char g_tcoNetLine[400];
static void TcoTap(const char* l) {  // counts the offload's log lines (the cadence and caps are behaviour the queue's regexes rely on)
    if (!strncmp(l, "cloudoff summary pagein", 23)) g_tcoSum++;
    else if (!strncmp(l, "cloudoff verify ok", 18)) g_tcoOk++;
    else if (!strncmp(l, "cloudoff verify diff", 20)) g_tcoDiff++;
    else if (!strncmp(l, "cloudoff io flush-fail", 22)) g_tcoFail++;
    else if (!strncmp(l, "cloudoff: drain timeout", 23)) g_tcoTimeout++;
    else if (!strncmp(l, "cloudoff: flush list full", 25)) g_tcoFull++;
    else if (!strncmp(l, "cloudoff readpool ", 18)) g_tcoPool++;
    else if (!strncmp(l, "cloudoff net ", 13)) g_tcoNet++, strncpy_s(g_tcoNetLine, l, _TRUNCATE);
    else if (!strncmp(l, "cloudoff waits ", 15)) g_tcoWaits++;
    else if (!strncmp(l, "cloudoff saved ", 15)) g_tcoSaved++;
}
static void TestClOffload() {
    void (*const tap0)(const char*) = g_logTap;
    g_logTap = TcoTap;
    // table CRC = bit loop (check value, odd sizes, steps)
    static u8 rnd[4099];
    DWORD x = 12345;
    for (size_t i = 0; i < sizeof rnd; i++) x = x * 1103515245 + 12345, rnd[i] = (u8)(x >> 16);
    assert(ClCrc32((const u8*)"123456789", 9) == 0xCBF43926);
    for (size_t n : {(size_t)0, (size_t)1, (size_t)7, (size_t)255, (size_t)4099}) assert(ClCrc32(rnd, n) == TcoCrcBits(rnd, n));
    assert(~CoCrcStep(CoCrcStep(0xFFFFFFFF, rnd, 1000), rnd + 1000, 3099) == TcoCrcBits(rnd, 4099));
    assert(CoNameHash(2166136261u, L"a") != CoNameHash(2166136261u, L"b") && CoNameHash(CoNameHash(2166136261u, L"a"), L"b") != CoNameHash(2166136261u, L"ab"));

    wchar_t dir[MAX_PATH], f1[MAX_PATH], f2[MAX_PATH], src[MAX_PATH], dst[MAX_PATH];
    GetTempPathW(MAX_PATH, dir);
    wchar_t t[40];
    _snwprintf_s(t, 40, _TRUNCATE, L"ts3co-%lu", GetCurrentProcessId()), wcscat_s(dir, t), CreateDirectoryW(dir, NULL);
    _snwprintf_s(f1, MAX_PATH, _TRUNCATE, L"%s\\a.txt", dir), _snwprintf_s(f2, MAX_PATH, _TRUNCATE, L"%s\\b.txt", dir);
    _snwprintf_s(src, MAX_PATH, _TRUNCATE, L"%s\\src.nhd", dir), _snwprintf_s(dst, MAX_PATH, _TRUNCATE, L"%s\\dst.nhd", dir);

    // off (no worker): the old paths, nothing posted
    assert(!g_coThread && !CoFlushOn() && !CoSnapOn() && !CoPrunePost(dir, NULL, 0) && !CoPostCheckAt(dir, 1, 1, 0, 0, 0, false) && !CoPostCheckAt(dir, 1, 1, 0, 0, 0, true));
    const char* w0 = NULL;
    assert(CoCheckTake(1, 1, f1, f2, 0, 0, 0, &w0) == 0 && w0 == NULL && g_coSt.misses == 0);
    CoDrain("test"), CoPoll();  // no worker: no-ops
    assert(ClWriteAll(f1, "sync", 4));
    DWORD n = 0;
    u8* p = ClReadAll(f1, &n);
    assert(p && n == 4 && !memcmp(p, "sync", 4));
    free(p);

    // flush step, run directly: verify equal / differs / skipped (changed since), missing file fails
    CoJob j;
    memset(&j, 0, sizeof j);
    wcscpy_s(j.a, f1), j.bytes = (u8*)"sync", j.n = 4, ClStat(f1, &j.size, &j.time);
    CoRunFlush(&j);
    assert(j.ok == 1 && j.ver == 1);
    j.bytes = (u8*)"sYnc", j.ver = 0, CoRunFlush(&j);
    assert(j.ok == 1 && j.ver == 2);
    j.n = 3, j.ver = 0, CoRunFlush(&j);
    assert(j.ver == 2);
    j.n = 4, j.size = 5, j.ver = 0, CoRunFlush(&j);
    assert(j.ver == 3);
    ClStat(f1, &j.size, &j.time), j.time++, j.ver = 0, CoRunFlush(&j);
    assert(j.ver == 3);
    j.bytes = NULL, j.ver = 0, CoRunFlush(&j);
    assert(j.ok == 1 && j.ver == 0);
    wcscpy_s(j.a, f2), CoRunFlush(&j);
    assert(j.ok == 0);

    // snapshot step: pin holds -> copy equal (verify CRCs); pin size or time off -> no copy, dst removed
    TcoPut(src, rnd, sizeof rnd);
    memset(&j, 0, sizeof j);
    wcscpy_s(j.a, src), wcscpy_s(j.b, dst), ClStat(src, &j.size, &j.time);
    g_coVerify = 1;
    CoRunSnap(&j);
    assert(j.ok == 1 && j.ver == 1 && j.r[3] == 1 && j.r[0] == sizeof rnd && j.r[1] == sizeof rnd && j.crcA == j.crcB && j.crcA == TcoCrcBits(rnd, sizeof rnd));
    ClU64 cs = 0, ct = 0;
    assert(ClStat(dst, &cs, &ct) && cs == sizeof rnd && ct == j.r[2]);
    g_coVerify = 0, j.ver = 0, CoRunSnap(&j);
    assert(j.ok == 1 && j.ver == 0);
    j.size++, CoRunSnap(&j);
    assert(j.ok == 0 && j.r[3] == 0 && TcoHas(dst));  // pin off: the old copy is not touched (sync path: no delete without a pin)
    j.size--, j.time++, CoRunSnap(&j);
    assert(j.ok == 0 && j.r[3] == 0);
    j.time--, j.b[0] = 0, CoRunSnap(&j);
    assert(j.ok == 0 && j.r[3] == 1);  // no snapshot path: pinned, not copied
    wcscpy_s(j.b, dst);
    { DWORD cc = 0; ClU64 bn = 0; assert(CoCrcFile(src, &cc, &bn) && cc == TcoCrcBits(rnd, sizeof rnd) && bn == sizeof rnd && !CoCrcFile(f2, &cc, &bn)); }

    // page check step: good page; each header input; a changed page; stable flag
    TcoPage(dir, 0x31, 4, 0x5A);
    memset(&j, 0, sizeof j);
    {
        wchar_t name[40];
        ClPageName(name, 40, 0x31, 4);
        _snwprintf_s(j.a, MAX_PATH, _TRUNCATE, L"%s\\%s", dir, name), _snwprintf_s(j.b, MAX_PATH, _TRUNCATE, L"%s.hdr", j.a);
    }
    j.id = 0x31, j.gen = 4, j.guid = 0x77, j.world = 0xAB, j.stamp = 0x52DEC247;
    CoRunCheck(&j);
    assert(j.ok == 1 && j.why == NULL && j.r[5] == 1 && j.r[4] == 164 && j.r[2] == 100 && j.r[0] == 64);
    j.gen = 5, CoRunCheck(&j);
    assert(j.why && !strcmp(j.why, "header of another lot or generation"));
    j.gen = 4, j.guid = 0x78, CoRunCheck(&j);
    assert(j.why && !strcmp(j.why, "header of another game or world"));
    j.guid = 0x77, j.world = 0xAC, CoRunCheck(&j);
    assert(j.why && !strcmp(j.why, "header of another game or world"));
    j.world = 0xAB, j.stamp = 1, CoRunCheck(&j);
    assert(j.why && !strcmp(j.why, "written by another game build"));
    j.stamp = 0x52DEC247;
    { u8 bad[100]; memset(bad, 0x5B, sizeof bad); TcoPut(j.a, bad, sizeof bad); }
    CoRunCheck(&j);
    assert(j.why && !strcmp(j.why, "page missing, or its length or crc differ") && j.r[5] == 1);
    TcoPage(dir, 0x31, 4, 0x5A);
    CoRunCheck(&j);
    assert(!j.why);

    // the verdict cache: a hit only for the same lot, generation, game, world, build and both files unchanged
    CoJob v = j;
    g_coCheck = 1, g_coThread = (HANDLE)1;  // CoCheckTake's gate only; no worker yet (CoPoll returns on an empty done list)
    InitializeCriticalSection(&g_coCs);
    g_coVerN = 0, CoVerPut(&v);
    assert(g_coVerN == 1);
    CoVerPut(&v);
    assert(g_coVerN == 1);  // same lot: replaced
    const char* why = "x";
    assert(CoCheckTake(0x31, 4, j.a, j.b, 0x77, 0xAB, 0x52DEC247, &why) == 1 && why == NULL);
    assert(CoCheckTake(0x31, 5, j.a, j.b, 0x77, 0xAB, 0x52DEC247, &why) == 0);
    assert(CoCheckTake(0x31, 4, j.a, j.b, 0x78, 0xAB, 0x52DEC247, &why) == 0);
    assert(CoCheckTake(0x31, 4, j.a, j.b, 0x77, 0xAC, 0x52DEC247, &why) == 0);
    assert(CoCheckTake(0x31, 4, j.a, j.b, 0x77, 0xAB, 1, &why) == 0);
    assert(CoCheckTake(0x32, 4, j.a, j.b, 0x77, 0xAB, 0x52DEC247, &why) == 0);
    assert(CoCheckTake(0x31, 4, j.b, j.a, 0x77, 0xAB, 0x52DEC247, &why) == 0);  // sizes swapped: not the files it read
    TcoTouch(j.a);
    assert(CoCheckTake(0x31, 4, j.a, j.b, 0x77, 0xAB, 0x52DEC247, &why) == 0);  // page write time moved
    TcoPage(dir, 0x31, 4, 0x5A), CoRunCheck(&j), v = j, CoVerPut(&v);
    TcoTouch(j.b);
    assert(CoCheckTake(0x31, 4, j.a, j.b, 0x77, 0xAB, 0x52DEC247, &why) == 0);  // header write time moved
    TcoPage(dir, 0x31, 4, 0x5A), CoRunCheck(&j), v = j, CoVerPut(&v);
    assert(CoCheckTake(0x31, 4, j.a, j.b, 0x77, 0xAB, 0x52DEC247, &why) == 1);
    v.id = 0x33, v.why = "header crc", CoVerPut(&v);
    assert(g_coVerN == 2 && CoCheckTake(0x33, 4, j.a, j.b, 0x77, 0xAB, 0x52DEC247, &why) == 1 && !strcmp(why, "header crc"));
    assert(g_coSt.hits == 3 && g_coSt.misses == 8);
    g_coVerN = 0, g_coThread = NULL;
    DeleteCriticalSection(&g_coCs);

    // prune: manifest names lot 0xA gen 1; live row lot 0xC gen 2; page 0xB gen 1 is an orphan; a dry run lists it, the run deletes it
    {
        static char buf[4096];
        ClLot man[1] = {{0xA, 3, 0, 0, CL_PAGED, 0, 0, 1}}, live[2] = {{0xC, 3, 0, 0, CL_PAGED, 0, 0, 2}, {0x31, 3, 0, 0, CL_PAGED, 0, 0, 4}};
        const int k = ClFormat(buf, sizeof buf, 0x77, 0x10, 0, 0, L"-", man, 1);
        wchar_t mf[MAX_PATH], pa[MAX_PATH], pb[MAX_PATH], pc[MAX_PATH], name[40];
        _snwprintf_s(mf, MAX_PATH, _TRUNCATE, L"%s\\born.%016I64x.txt", dir, 0x10ull);
        assert(k > 0), TcoPut(mf, buf, (DWORD)k);
        TcoPage(dir, 0xA, 1, 1), TcoPage(dir, 0xB, 1, 2), TcoPage(dir, 0xC, 2, 3), TcoPage(dir, 0xD, 7, 4);
        ClPageName(name, 40, 0xA, 1), _snwprintf_s(pa, MAX_PATH, _TRUNCATE, L"%s\\%s", dir, name);
        ClPageName(name, 40, 0xB, 1), _snwprintf_s(pb, MAX_PATH, _TRUNCATE, L"%s\\%s", dir, name);
        ClPageName(name, 40, 0xC, 2), _snwprintf_s(pc, MAX_PATH, _TRUNCATE, L"%s\\%s", dir, name);
        DWORD h1 = 0, h2 = 0, h3 = 0;
        assert(ClPruneRun(dir, live, 2, false, &h1) == 2 && TcoHas(pb));  // 0xB and 0xD; dry run deletes nothing
        assert(ClPruneRun(dir, live, 0, false, &h3) == 4 && h3 != h1);    // without the live rows 0xC and 0x31 go too
        assert(ClPruneRun(dir, live, 1, false, &h3) == 3 && h3 != h1);
        assert(ClPruneRun(dir, live, 2, true, &h2) == 2 && h2 == h1 && !TcoHas(pb) && TcoHas(pa) && TcoHas(pc));
        wcscat_s(pb, L".hdr");
        assert(!TcoHas(pb));
        assert(ClPruneRun(dir, live, 2, false, &h1) == 0 && h1 == 2166136261u);
        TcoPut(mf, "garbage", 7);  // an unreadable manifest keeps every page (fails safe)
        TcoPage(dir, 0xB, 1, 2);
        assert(ClPruneRun(dir, live, 2, true, &h1) == 0 && TcoHas(pb));
        assert(k > 0), TcoPut(mf, buf, (DWORD)k);
    }

    // the real worker: on, verify on
    memset(&g_coSt, 0, sizeof g_coSt);
    g_coOn = g_coFlush = g_coSnap = g_coPrune = g_coCheck = g_coPrefetch = g_coVerify = 1;
    g_coPoolN = 3, g_coReadPage = 1;  // the read pool starts with the worker; off again until its own block (the FIFO tests first)
    assert(CoStart() && CoStart() && CoFlushOn() && CoSnapOn() && g_coPoolThr == 3);
    g_coReadPage = 0;
    assert(!CoPoolOn());
    // writes: same file bytes as the sync path; the flush runs on the worker, verified
    assert(ClWriteAll(f2, "offload", 7) && ClWriteAll(f2, "offload2", 8));
    p = ClReadAll(f2, &n);
    assert(p && n == 8 && !memcmp(p, "offload2", 8));
    free(p);
    CoDrain("test");
    assert(g_coSt.flushes == 2 && g_coSt.flushFails == 0 && g_coSt.verDiff == 0 && g_coSt.verOk + g_coSt.verSkip == 2 && g_coFlushPathN == 0);
    {   // the manifest before a save is flushed here, not on the worker: the save writes over the old file next
        g_clOwed = g_clKeepAll = false;  // left by the unreadable-list tests
        wchar_t r0[MAX_PATH], d[MAX_PATH], pend[MAX_PATH], txt[MAX_PATH];
        char world0[sizeof g_clWorld];
        const ClU64 gu0 = g_clGuid, tk0 = g_clTicks;
        const int sn0 = g_clSetN;
        wcscpy_s(r0, g_clRoot), strcpy_s(world0, g_clWorld);
        GetTempPathW(MAX_PATH, g_clRoot), wcscat_s(g_clRoot, L"ts3n-clpendsync-test\\"), CreateDirectoryW(g_clRoot, NULL);
        strcpy_s(g_clWorld, "Sync Test.world"), g_clGuid = 0x1234, g_clTicks = 0x77, g_clSetN = 0;
        assert(ClDir(d)), ClPendPath(d, pend, txt), ClLedger(true), CoDrain("test");
        const LONG f0 = g_coSt.flushes;
        assert(ClManifestPrepare() == 1 && g_coFlushPathN == 0), CoDrain("test");
        assert(g_coSt.flushes == f0 && GetFileAttributesW(pend) != INVALID_FILE_ATTRIBUTES);
        RemoveTree(g_clRoot), memset(&g_coSt, 0, sizeof g_coSt), g_coSt.flushes = 2, g_clPend = 0;
        wcscpy_s(g_clRoot, r0), strcpy_s(g_clWorld, world0), g_clGuid = gu0, g_clTicks = tk0, g_clSetN = sn0;
    }
    // snapshots apply in post order, after the worker ran them; drain waits for both
    for (int i = 0; i < 3; i++) {
        CoJob* s = CoNew(CO_SNAP);
        wcscpy_s(s->a, src), wcscpy_s(s->b, dst), s->apply = TcoSnapApply;
        ClStat(src, &s->size, &s->time);
        if (i == 1) s->size = 1;  // the middle one fails its pin
        CoPost(s);
    }
    assert(g_coSnapLeft >= 0);
    CoDrain("test");
    assert(g_coSnapLeft == 0 && g_tcoOrderN == 3 && g_tcoOrder[0] == sizeof rnd && g_tcoOrder[1] == 1 && g_tcoOrder[2] == sizeof rnd);
    assert(g_coSt.snaps == 3 && g_coSt.snapFails == 1 && g_coSt.snapBytes == 2 * sizeof rnd && g_coSt.verDiff == 0);
    // checks: posted once per lot until applied; prefetch counts; the cache serves the page-in
    TcoPage(dir, 0x31, 4, 0x5A);
    assert(CoPostCheckAt(dir, 0x31, 4, 0x77, 0xAB, 0x52DEC247, false) && !CoPostCheckAt(dir, 0x31, 4, 0x77, 0xAB, 0x52DEC247, true));
    assert(CoPostCheckAt(dir, 0xA, 1, 0x77, 0xAB, 0x52DEC247, true) && g_coSt.prefetches == 1 && g_coPendN == 2);
    g_coPrefetch = 0;
    assert(!CoPostCheckAt(dir, 0xC, 2, 0x77, 0xAB, 0x52DEC247, true));
    g_coPrefetch = 1;
    CoDrain("test");
    assert(g_coPendN == 0 && g_coSt.checks == 2 && g_coSt.checkBytes == 328 && g_coVerN == 2);
    why = "x";
    assert(CoCheckTake(0x31, 4, j.a, j.b, 0x77, 0xAB, 0x52DEC247, &why) == 1 && why == NULL);
    // check off: the worker still reads (prefetch) but keeps no verdict
    g_coCheck = 0, g_coVerN = 0;
    assert(CoPostCheckAt(dir, 0xA, 1, 0x77, 0xAB, 0x52DEC247, true));
    CoDrain("test");
    assert(g_coVerN == 0 && CoCheckTake(0xA, 1, j.a, j.b, 0x77, 0xAB, 0x52DEC247, &why) == 0);
    g_coCheck = 1;
    // prune on the worker = the sync dry run (verify ok)
    {
        ClLot live[1] = {{0xC, 3, 0, 0, CL_PAGED, 0, 0, 2}};
        const LONG ok0 = g_coSt.verOk;
        TcoPage(dir, 0xB, 1, 2);
        assert(CoPrunePost(dir, live, 1) && g_coPruneLeft >= 0);
        CoDrain("test");
        assert(g_coPruneLeft == 0 && g_coSt.prunes == 1 && g_coSt.pruneDeleted == 2 && g_coSt.verOk == ok0 + 1 && g_coSt.verDiff == 0);
        g_coPrune = 0;
        assert(!CoPrunePost(dir, live, 1));
        g_coPrune = 1;
    }
    // the page-flush hold: a page-in of that lot drains first; another lot does not wait
    {
        wchar_t name[40], pg[MAX_PATH];
        ClPageName(name, 40, 0x31, 4), _snwprintf_s(pg, MAX_PATH, _TRUNCATE, L"%s\\%s", dir, name);
        g_coPageFor = pg, g_coPageId = 0x31, CoPostFlush(pg, NULL, 0), g_coPageFor = NULL;
        CoPostFlush(f2, NULL, 0);  // not a page: no hold
        assert(g_coFlushIdN == 1 && g_coFlushIds[0] == 0x31);
        CoPageReady(0x99);
        assert(g_coFlushIdN == 1);
        CoPageReady(0x31);
        assert(g_coFlushIdN == 0);
        CoDrain("test");
    }
    // a worker fault is caught and counted (live rows on reserved, uncommitted memory: the copy loop faults)
    {
        u8* res = (u8*)VirtualAlloc(NULL, 65536, MEM_RESERVE, PAGE_NOACCESS);
        CoJob* bad = CoNew(CO_PRUNE);
        wcscpy_s(bad->a, dir), bad->bytes = res, bad->n = 1;
        assert(res && CoRunGuarded(bad) == 1 && bad->ok == -99);
        bad->bytes = NULL, CoApply(bad);
        assert(g_coSt.faults == 1 && g_coSt.prunes == 1);
        VirtualFree(res, 0, MEM_RELEASE);
        // a faulted check or flush job leaves no lot held
        for (int kind : {CO_CHECK, CO_FLUSH}) {
            CoJob* dead = CoNew(kind);
            dead->id = 0x77, dead->ok = -99, dead->ph = 0x1234;
            if (kind == CO_CHECK) g_coPend[g_coPendN++] = 0x77;
            else g_coFlushIds[g_coFlushIdN++] = 0x77, g_coFlushPath[g_coFlushPathN++] = 0x1234;
            assert(CoPageHeld(0x77));
            CoApply(dead);
            assert(!CoPageHeld(0x77) && g_coPendN == 0 && g_coFlushIdN == 0 && g_coFlushPathN == 0);
        }
        g_coSt.faults = 1;
        CoJob ok;
        memset(&ok, 0, sizeof ok), ok.kind = CO_FLUSH, wcscpy_s(ok.a, f2);
        assert(CoRunGuarded(&ok) == 0 && ok.ok == 1);
    }
    // edge cases ------------------------------------------------------------------------------------------------------------
    // an empty write: verify equal (ClReadAll answers NULL for an empty file)
    {
        const LONG ok0 = g_coSt.verOk, d0 = g_coSt.verDiff;
        assert(ClWriteAll(f1, "", 0));
        CoDrain("test");
        assert(g_coSt.verOk == ok0 + 1 && g_coSt.verDiff == d0);
        memset(&j, 0, sizeof j), wcscpy_s(j.a, f1), j.bytes = (u8*)"", ClStat(f1, &j.size, &j.time);
        TcoPut(f1, "z", 1), ClStat(f1, &j.size, &j.time), j.n = 0, CoRunFlush(&j);
        assert(j.ver == 2);  // the file is not empty: differs
    }
    // rewrites of one path while its flush is in flight: every rename lands (CoBeforeRewrite), last bytes win
    for (int i = 0; i < 40; i++) {
        char b[16];
        const int k = _snprintf_s(b, sizeof b, _TRUNCATE, "v%d", i);
        assert(ClWriteAll(f2, b, (DWORD)k));
    }
    p = ClReadAll(f2, &n);
    assert(p && n == 3 && !memcmp(p, "v39", 3));
    free(p);
    CoDrain("test");
    assert(g_coFlushPathN == 0 && g_coSt.verDiff == 0);
    // a huge page (over ClReadAll's 16 MB): the worker and the sim thread give the same verdict
    {
        wchar_t name[40], pg[MAX_PATH], hd[MAX_PATH];
        TcoPage(dir, 0x40, 1, 7);
        ClPageName(name, 40, 0x40, 1), _snwprintf_s(pg, MAX_PATH, _TRUNCATE, L"%s\\%s", dir, name), _snwprintf_s(hd, MAX_PATH, _TRUNCATE, L"%s.hdr", pg);
        u8* big = (u8*)calloc(1, 0x1000001);
        assert(big);
        TcoPut(pg, big, 0x1000001);
        free(big);
        assert(CoPostCheckAt(dir, 0x40, 1, 0x77, 0xAB, 0x52DEC247, false));
        CoDrain("test");
        DWORD hn = 0, pn = 0;
        u8* hb = ClReadAll(hd, &hn);
        u8* pb = ClReadAll(pg, &pn);
        const char* sync = ClPageCheck(hb, hn, pb, pn, 0x40, 1, 0x77, 0xAB, 0x52DEC247);
        free(hb), free(pb);
        why = "x";
        assert(CoCheckTake(0x40, 1, pg, hd, 0x77, 0xAB, 0x52DEC247, &why) == 1 && sync && why && !strcmp(why, sync));
        DeleteFileW(pg), DeleteFileW(hd);
    }
    // an empty lot's page (0-byte package): same verdict both ways
    {
        wchar_t name[40], pg[MAX_PATH], hd[MAX_PATH];
        TcoPage(dir, 0x41, 1, 7);
        ClPageName(name, 40, 0x41, 1), _snwprintf_s(pg, MAX_PATH, _TRUNCATE, L"%s\\%s", dir, name), _snwprintf_s(hd, MAX_PATH, _TRUNCATE, L"%s.hdr", pg);
        TcoPut(pg, "", 0);
        assert(CoPostCheckAt(dir, 0x41, 1, 0x77, 0xAB, 0x52DEC247, false));
        CoDrain("test");
        DWORD hn = 0, pn = 0;
        u8* hb = ClReadAll(hd, &hn);
        u8* pb = ClReadAll(pg, &pn);
        const char* sync = ClPageCheck(hb, hn, pb, pn, 0x41, 1, 0x77, 0xAB, 0x52DEC247);
        free(hb), free(pb);
        assert(CoCheckTake(0x41, 1, pg, hd, 0x77, 0xAB, 0x52DEC247, &why) == 1 && sync && !strcmp(why, sync));
    }
    // a read that fails (another process holds the header or the page) is no verdict, the next check accepts the page; a page read
    // whole with a wrong checksum is refused and the verdict kept
    {
        wchar_t name[40], pg[MAX_PATH], hd[MAX_PATH];
        TcoPage(dir, 0x43, 1, 7);
        ClPageName(name, 40, 0x43, 1), _snwprintf_s(pg, MAX_PATH, _TRUNCATE, L"%s\\%s", dir, name), _snwprintf_s(hd, MAX_PATH, _TRUNCATE, L"%s.hdr", pg);
        for (const wchar_t* locked : {(const wchar_t*)hd, (const wchar_t*)pg}) {
            HANDLE lk = CreateFileW(locked, GENERIC_READ, 0, NULL, OPEN_EXISTING, 0, NULL);
            assert(lk != INVALID_HANDLE_VALUE && CoPostCheckAt(dir, 0x43, 1, 0x77, 0xAB, 0x52DEC247, false));
            CoDrain("test");
            CloseHandle(lk);
            assert(CoCheckTake(0x43, 1, pg, hd, 0x77, 0xAB, 0x52DEC247, &why) == 0);
        }
        assert(CoPostCheckAt(dir, 0x43, 1, 0x77, 0xAB, 0x52DEC247, false));
        CoDrain("test");
        assert(CoCheckTake(0x43, 1, pg, hd, 0x77, 0xAB, 0x52DEC247, &why) == 1 && why == NULL);
        TcoPage(dir, 0x44, 1, 7);
        ClPageName(name, 40, 0x44, 1), _snwprintf_s(pg, MAX_PATH, _TRUNCATE, L"%s\\%s", dir, name), _snwprintf_s(hd, MAX_PATH, _TRUNCATE, L"%s.hdr", pg);
        { u8 bad[100]; memset(bad, 8, sizeof bad); TcoPut(pg, bad, sizeof bad); }
        assert(CoPostCheckAt(dir, 0x44, 1, 0x77, 0xAB, 0x52DEC247, false));
        CoDrain("test");
        for (int twice = 0; twice < 2; twice++)
            assert(CoCheckTake(0x44, 1, pg, hd, 0x77, 0xAB, 0x52DEC247, &why) == 1 && why && !strcmp(why, "page missing, or its length or crc differ"));
    }
    // page-in right after its prefetch (concurrent page-in): the pending check holds the page-in until it is applied, then hits
    {
        TcoPage(dir, 0x42, 3, 9);
        assert(CoPostCheckAt(dir, 0x42, 3, 0x77, 0xAB, 0x52DEC247, true) && CoPageHeld(0x42) && !CoPageHeld(0x43));
        CoPageReady(0x42);
        assert(!CoPageHeld(0x42) && g_coPendN == 0);
        wchar_t name[40], pg[MAX_PATH], hd[MAX_PATH];
        ClPageName(name, 40, 0x42, 3), _snwprintf_s(pg, MAX_PATH, _TRUNCATE, L"%s\\%s", dir, name), _snwprintf_s(hd, MAX_PATH, _TRUNCATE, L"%s.hdr", pg);
        assert(CoCheckTake(0x42, 3, pg, hd, 0x77, 0xAB, 0x52DEC247, &why) == 1 && why == NULL);
        // a page-out that rewrote the lot (new generation) after the check: the old verdict never serves it
        TcoPage(dir, 0x42, 4, 9);
        ClPageName(name, 40, 0x42, 4), _snwprintf_s(pg, MAX_PATH, _TRUNCATE, L"%s\\%s", dir, name), _snwprintf_s(hd, MAX_PATH, _TRUNCATE, L"%s.hdr", pg);
        assert(CoCheckTake(0x42, 4, pg, hd, 0x77, 0xAB, 0x52DEC247, &why) == 0);
    }
    // a flush of a file removed before the worker ran (a page-out abort): counted as a failed flush, nothing else
    {
        const LONG f0 = g_coSt.flushFails;
        wchar_t gone[MAX_PATH];
        _snwprintf_s(gone, MAX_PATH, _TRUNCATE, L"%s\\gone.txt", dir);
        CoPostFlush(gone, NULL, 0);
        CoDrain("test");
        assert(g_coSt.flushFails == f0 + 1 && g_coFlushPathN == 0);
    }
    // the save-load snapshot through ClSnapTake / ClSnapApply / ClSnapDrop: drop during the copy waits, then removes it
    {
        wcscpy_s(g_clDefSrc, src), ClStat(src, &g_clDefSize, &g_clDefTime);
        const ClU64 s0 = g_clDefSize;
        g_clSnap[0] = 0, g_clDefFrom[0] = 0;
        wchar_t root[MAX_PATH];
        wcscpy_s(root, g_clRoot), _snwprintf_s(g_clRoot, MAX_PATH, _TRUNCATE, L"%s\\", dir);
        ClSnapTake();
        ClSnapTake();  // one copy at a time
        assert(g_coSnapLeft <= 1);
        CoDrain("test");
        wchar_t want[MAX_PATH];
        _snwprintf_s(want, MAX_PATH, _TRUNCATE, L"%ssaveload-source.nhd", g_clRoot);
        assert(!wcscmp(g_clSnap, want) && !wcscmp(g_clDefFrom, want) && g_clDefSize == s0 && TcoHas(want));
        ClSnapDrop();
        assert(!g_clSnap[0] && !TcoHas(want));
        for (int i = 0; i < 3; i++) {  // a finished copy of another load (source, size or time differs): not taken
            wcscpy_s(g_clDefSrc, src), wcscpy_s(g_clDefFrom, src), ClStat(src, &g_clDefSize, &g_clDefTime);
            static CoJob sj;
            wcscpy_s(sj.a, src), wcscpy_s(sj.b, want), sj.size = g_clDefSize, sj.time = g_clDefTime, sj.ok = 1, sj.r[1] = 1, sj.r[2] = 2, sj.r[3] = 1;
            if (i == 0) wcscat_s(g_clDefSrc, L"x");
            else if (i == 1) g_clDefSize++;
            else g_clDefTime++;
            const ClU64 s1 = g_clDefSize, t1 = g_clDefTime;
            ClSnapApply(&sj);
            assert(!g_clSnap[0] && !wcscmp(g_clDefFrom, src) && g_clDefSize == s1 && g_clDefTime == t1);
        }
        wcscpy_s(g_clDefSrc, src), ClStat(src, &g_clDefSize, &g_clDefTime);
        g_clDefSize++, ClSnapTake(), ClSnapDrop();  // pin off (the .nhd changed): no copy, nothing left
        assert(!g_clSnap[0] && !TcoHas(want) && g_coSnapLeft == 0);
        wcscpy_s(g_clRoot, root), g_clDefSrc[0] = 0, g_clDefFrom[0] = 0, g_clDefSize = g_clDefTime = 0;
    }
    // world quit with work in flight: the drain runs it all, the verdict cache and the pending lists are empty after
    {
        TcoPage(dir, 0x44, 1, 1);
        assert(CoPostCheckAt(dir, 0x44, 1, 0x77, 0xAB, 0x52DEC247, false));
        ClLot live[1] = {{0xC, 3, 0, 0, CL_PAGED, 0, 0, 2}};
        assert(CoPrunePost(dir, live, 1));
        CoDrain("world quit"), CoQuit();
        assert(g_coVerN == 0 && g_coPendN == 0 && g_coPruneLeft == 0 && g_coSnapLeft == 0 && WaitForSingleObject(g_coIdle, 0) == WAIT_OBJECT_0);
    }
    // a save while jobs run: the save's drain leaves nothing for the worker (same rule as world quit)
    {
        for (int i = 0; i < 8; i++) CoPostFlush(f2, NULL, 0);
        CoDrain("native save");
        assert(g_coFlushPathN == 0 && WaitForSingleObject(g_coIdle, 0) == WAIT_OBJECT_0);
    }
    // ini read-back: Offload=0 leaves every switch as it is; Offload=1 reads each part key (default 1) and OffloadVerify (default 0)
    {
        const int s0[7] = {g_coOn, g_coFlush, g_coSnap, g_coPrune, g_coCheck, g_coPrefetch, g_coVerify};
        wchar_t ini[MAX_PATH];
        _snwprintf_s(ini, MAX_PATH, _TRUNCATE, L"%s\\t.ini", dir);
        TcoPut(ini, "[Clouded]\r\nOffload=0\r\nOffloadVerify=1\r\n", (DWORD)strlen("[Clouded]\r\nOffload=0\r\nOffloadVerify=1\r\n"));
        g_coOn = 0, CoApplyIni(ini);
        assert(g_coOn == 0);
        TcoPut(ini, "[Clouded]\r\nOffload=1\r\nOffloadPrefetch=0\r\n", (DWORD)strlen("[Clouded]\r\nOffload=1\r\nOffloadPrefetch=0\r\n"));
        g_coVerify = 1, CoApplyIni(ini);
        assert(g_coOn == 1 && g_coFlush && g_coSnap && g_coPrune && g_coCheck && !g_coPrefetch && !g_coVerify);
        TcoPut(ini, "[Clouded]\r\nOffload=1\r\nOffloadFlush=0\r\nOffloadSnap=0\r\nOffloadPrune=0\r\nOffloadCheck=0\r\nOffloadVerify=1\r\n", (DWORD)strlen("[Clouded]\r\nOffload=1\r\nOffloadFlush=0\r\nOffloadSnap=0\r\nOffloadPrune=0\r\nOffloadCheck=0\r\nOffloadVerify=1\r\n"));
        CoApplyIni(ini);
        assert(!g_coFlush && !g_coSnap && !g_coPrune && !g_coCheck && g_coPrefetch && g_coVerify);  // OffloadPrefetch unset: default 1
        g_coPrefetch = 0;
        // switch off, a post is refused before any folder is touched
        assert(!CoPostCheck(0x45, 1, false) && !CoPostCheck(0x45, 1, true) && g_coPendN == 0);
        DeleteFileW(ini);
        g_coOn = s0[0], g_coFlush = s0[1], g_coSnap = s0[2], g_coPrune = s0[3], g_coCheck = s0[4], g_coPrefetch = s0[5], g_coVerify = s0[6];
    }
    // the Prefetch icall: -1 off; 0 for a lot not in the set, not paged, save-load deferred or no folder; 1 = posted once per lot
    {
        const bool live0 = g_clLive;
        const int n0 = g_clSetN, pf0 = g_coPrefetch;
        const ClU64 guid0 = g_clGuid;
        ClLot keep[4];
        memcpy(keep, g_clSet, sizeof keep);
        wchar_t root[MAX_PATH];
        char world[sizeof g_clWorld];
        wcscpy_s(root, g_clRoot), _snwprintf_s(g_clRoot, MAX_PATH, _TRUNCATE, L"%s\\", dir);
        memcpy(world, g_clWorld, sizeof world);
        g_clLive = false, g_coPrefetch = 1;
        assert(ClIcPrefetch(0x50, 0) == -1);
        g_clLive = true, g_coPrefetch = 0;
        assert(ClIcPrefetch(0x50, 0) == -1);
        g_coPrefetch = 1;
        const ClLot rows[4] = {{0x50, 3, 0, 0, CL_PAGED, 0, 0, 2}, {0x51, 3, 0, 0, 0, 0, 0, 0}, {0x52, 3, 0, 0, CL_PAGED, CL_SLDEF, 0, 2}, {0x53, 3, 0, 0, CL_PAGED, 0, 0, 1}};
        memcpy(g_clSet, rows, sizeof rows), g_clSetN = 4;
        g_clGuid = 0;
        assert(ClIcPrefetch(0x50, 0) == 0);  // no game folder (ClDir)
        g_clGuid = 0x99;
        strcpy_s(g_clWorld, "TcoWorld");
        const LONG pre = g_coSt.prefetches;
        assert(ClIcPrefetch(0x49, 0) == 0 && ClIcPrefetch(0x51, 0) == 0 && ClIcPrefetch(0x52, 0) == 0);
        assert(ClIcPrefetch(0x50, 0) == 1 && g_coSt.prefetches == pre + 1);
        CoDrain("test");
        assert(g_coPendN == 0 && g_coSt.prefetches == pre + 1);
        wchar_t made[MAX_PATH];
        assert(ClDir(made));
        RemoveDirectoryW(made), *wcsrchr(made, L'\\') = 0, RemoveDirectoryW(made);  // <dir>\<world key>\<guid>
        memcpy(g_clSet, keep, sizeof keep), g_clSetN = n0, g_clLive = live0, g_coPrefetch = pf0, g_clGuid = guid0;
        memcpy(g_clWorld, world, sizeof world), wcscpy_s(g_clRoot, root);
        g_coVerN = 0;
    }
    // limits: CL_MAX flushes in flight drain first (no list overflow); a full verdict cache drops new verdicts (a miss later, never wrong)
    {
        wchar_t gone[MAX_PATH];
        _snwprintf_s(gone, MAX_PATH, _TRUNCATE, L"%s\\gone2.txt", dir);
        for (int i = 0; i < CL_MAX + 3; i++) CoPostFlush(gone, NULL, 0);
        assert(g_coFlushPathN <= CL_MAX);
        CoBeforeRewrite(f1);  // another path in flight: no wait
        CoDrain("test");
        assert(g_coFlushPathN == 0);
        CoJob vj;
        memset(&vj, 0, sizeof vj);
        for (int i = 0; i < CL_MAX + 2; i++) vj.id = 0x1000 + i, CoVerPut(&vj);
        assert(g_coVerN == CL_MAX);
        const char* w2 = "x";
        assert(CoCheckTake(0x1000 + CL_MAX + 1, 0, f1, f1, 0, 0, 0, &w2) == 0);
        g_coVerN = 0;
    }
    // the drain times out with the lists full: the next flushes run here at once, nothing goes past the lists, one log line
    {
        wchar_t gone[MAX_PATH];
        _snwprintf_s(gone, MAX_PATH, _TRUNCATE, L"%s\\gone4.txt", dir);
        CoDrain("test");
        const LONG fl = g_coSt.flushes, ff = g_coSt.flushFails, to = g_tcoTimeout, wt = g_coSt.waits;
        const DWORD ms = g_coDrainMs;
        assert(ms == 120000 && g_coFlushPathN == 0 && g_coFlushIdN == 0);
        g_coDrainMs = 30, g_coSt.fullFlushes = 0, g_tcoFull = 0;
        EnterCriticalSection(&g_coCs);  // holds the worker: it cannot take a job (this thread may enter again)
        CoPostFlush(f2, NULL, 0);  // one flush that is not a page: the path list fills first
        for (int i = 1; i < CL_MAX; i++) g_coPageFor = f2, g_coPageId = 0x9000 + i, CoPostFlush(f2, NULL, 0);
        assert(g_coFlushPathN == CL_MAX && g_coFlushIdN == CL_MAX - 1 && g_coSt.waits == wt && g_coSt.flushes == fl);  // exactly full: no drain yet
        g_coPageId = 0x9FFF, CoPostFlush(f2, NULL, 0), g_coPageFor = NULL;
        assert(g_coFlushPathN == CL_MAX && g_coFlushIdN == CL_MAX - 1 && g_coFlushIds[CL_MAX - 2] == 0x9000 + CL_MAX - 1 && !CoPageHeld(0x9FFF));
        assert(g_coSt.waits == wt + 1 && g_tcoTimeout == to + 1 && g_tcoFull == 1);
        assert(g_coSt.flushes == fl + 1 && g_coSt.flushFails == ff);  // it ran, and on the file
        CoPostFlush(gone, NULL, 0);
        assert(g_coSt.flushes == fl + 2 && g_coSt.flushFails == ff + 1 && g_coFlushPathN == CL_MAX && g_tcoFull == 1 && g_coSt.fullFlushes == 2);
        LeaveCriticalSection(&g_coCs);
        g_coDrainMs = ms;
        CoDrain("test");
        assert(g_coFlushPathN == 0 && g_coFlushIdN == 0 && g_coSt.flushes == fl + 2 + CL_MAX && g_coSt.flushFails == ff + 1);
        // only the page list full (entries with no job behind them)
        for (int i = 0; i < CL_MAX; i++) g_coFlushIds[i] = 0x9000 + i;
        g_coFlushIdN = CL_MAX, g_coPageFor = f2, CoPostFlush(f2, NULL, 0), g_coPageFor = NULL;
        assert(g_coFlushIdN == CL_MAX && g_coFlushPathN == 0 && g_coSt.flushes == fl + 3 + CL_MAX);
        g_coFlushIdN = 0, g_coSt.fullFlushes = 0, g_coSt.flushFails = ff, g_tcoTimeout = to;
    }
    // the worker hangs: a page-in and a page-out are refused (-8) after one full wait, nothing changes, and both go on once it is idle
    {
        static u8 wm[0xB4], lot[0x430];
        static DWORD wpp, wl[1], ov[1];
        const DWORD W = (DWORD)(uintptr_t)wm, L = (DWORD)(uintptr_t)lot, pp0 = CL_WM_PP, ms = g_coDrainMs;
        const LONG to = g_tcoTimeout, wt = g_coSt.waits, ff = g_coSt.flushFails;
        const bool live0 = g_clLive;
        const int n0 = g_clSetN;
        const ClU64 guid0 = g_clGuid;
        const ClLot row0 = g_clSet[0];
        char wn0[sizeof g_clWorld];
        wchar_t rt0[MAX_PATH];
        memcpy(wn0, g_clWorld, sizeof wn0), wcscpy_s(rt0, g_clRoot);
        _snwprintf_s(g_clRoot, MAX_PATH, _TRUNCATE, L"%s\\", dir), strcpy_s(g_clWorld, "n1"), g_clGuid = 7;
        wpp = W, CL_WM_PP = (DWORD)(uintptr_t)&wpp, wm[0x41] = 1, wl[0] = L, CL_RD(W + 0x9C) = (DWORD)(uintptr_t)wl, CL_RD(W + 0xA0) = (DWORD)(uintptr_t)(wl + 1);
        CL_RD(L) = CL_LOT_VT, CL_RD(L + 0x48) = 0x51, CL_RD(L + 0x2D0) = 1, CL_RD(L + 0x14) = (DWORD)(uintptr_t)ov, CL_RD(L + 0x18) = (DWORD)(uintptr_t)(ov + 1);
        memset(&g_clSet[0], 0, sizeof g_clSet[0]), g_clSet[0].id = 0x50, g_clSet[0].flags = CL_PAGED, g_clSet[0].gen = 1, g_clSetN = 1, g_clLive = true, ClLmDrop();
        ClPrep pp = {};
        CoDrain("test"), g_coDrainMs = 200;
        assert(!g_coStuck);
        EnterCriticalSection(&g_coCs);  // holds the worker
        g_coPageFor = f2, g_coPageId = 0x50, CoPostFlush(f2, NULL, 0), g_coPageFor = NULL;
        assert(CoPageHeld(0x50) && ClPageInPrep(0x50, pp) == -8 && g_coStuck && g_tcoTimeout == to + 1 && g_coSt.waits == wt + 1);
        for (int i = 0; i < 3; i++) assert(ClPageInPrep(0x50, pp) == -8);
        g_clSet[0].flags = 0, g_clSet[0].defer = CL_SLDEF, g_coSnapLeft++;
        assert(ClPageInPrep(0x50, pp) == -8);
        g_clInLoad = true, assert(ClPageInPrep(0x50, pp) == -4), g_clInLoad = false;  // load-now goes on (here: no source file)
        g_coSnapLeft--, g_clSet[0].flags = CL_PAGED, g_clSet[0].defer = 0;
        g_coPruneLeft++;
        assert(ClOutBeginImpl(0x51) == -8 && !g_clOut.pkg && ClFind(g_clSet, g_clSetN, 0x51) < 0 && ClLotObjects(L) == 1);
        g_coPruneLeft--;
        assert(g_tcoTimeout == to + 1 && g_coSt.waits == wt + 1);  // no second wait
        assert(!ClRowEnds(-8, 0) && ClExportRc(0, -8) == -8 && ClExportRc(5, 0) == 0 && ClExportRc(-1, 0) == -1);
        assert(g_clSetN == 1 && g_clSet[0].id == 0x50 && g_clSet[0].gen == 1 && !g_clReq);
        LeaveCriticalSection(&g_coCs);
        g_coDrainMs = ms;
        assert(CoDrain("test") && !g_coStuck && !CoPageHeld(0x50));
        {   // the source question applies what is done first
            CoJob* done = CoNew(CO_FLUSH);
            done->id = 0x50, done->ok = 1, g_coFlushIds[g_coFlushIdN++] = 0x50;
            EnterCriticalSection(&g_coCs);
            g_coDoneHead = g_coDoneTail = done;
            LeaveCriticalSection(&g_coCs);
            ClSourceAsk(0x50, CL_ASK_CURRENT, false);
            assert(!CoPageHeld(0x50) && !g_coDoneHead);
        }
        assert(ClPageInPrep(0x50, pp) == -4);  // it gets to its page now (none here)
        g_coFlushIds[g_coFlushIdN++] = 0x50;  // an entry with no job behind it: no timeout, so no refusal
        assert(ClPageInPrep(0x50, pp) == -4), g_coFlushIdN = 0;
        g_clSet[0] = row0, g_clSetN = n0, g_clLive = live0, g_clGuid = guid0, CL_WM_PP = pp0, ClLmDrop();
        memcpy(g_clWorld, wn0, sizeof wn0), wcscpy_s(g_clRoot, rt0), g_tcoTimeout = to, g_coSt.flushFails = ff;
    }
    // a snapshot copy that cannot be written (folder gone): not ok, no copy left, the source untouched
    {
        CoJob s;
        memset(&s, 0, sizeof s), s.kind = CO_SNAP, wcscpy_s(s.a, src), ClStat(src, &s.size, &s.time);
        _snwprintf_s(s.b, MAX_PATH, _TRUNCATE, L"%s\\no-such-dir\\copy.nhd", dir);
        CoRunSnap(&s);
        assert(s.ok == 0 && s.r[3] == 1 && TcoHas(src) && !TcoHas(s.b));
    }
    // log cadence: ok lines for the first 8 then every 100th, diff lines up to 64; the counters count every one
    {
        const LONG o = g_coSt.verOk, d = g_coSt.verDiff;
        g_coSt.verOk = 0, g_coSt.verDiff = 0, g_tcoOk = 0, g_tcoDiff = 0;
        memset(g_coVerK, 0, sizeof g_coVerK), g_coVerK[0][0] = 501;  // write past its first 8, between hundreds
        CoVerLine("snap", 1, "first of its kind");  // logged although write is past its first 8
        assert(g_tcoOk == 1);
        g_coSt.verOk = 0, g_tcoOk = 0, memset(g_coVerK, 0, sizeof g_coVerK);
        for (int i = 0; i < 250; i++) CoVerLine("write", 1, "cadence");
        for (int i = 0; i < 70; i++) CoVerLine("write", 2, "cadence");
        assert(g_coSt.verOk == 250 && g_coSt.verDiff == 70 && g_tcoOk == 10 && g_tcoDiff == 64);  // ok: 1-8, 100, 200
        g_coSt.verOk = o + 250, g_coSt.verDiff = d;  // the end-of-test check wants no diff from real jobs
        // flush-fail lines stop at 16, the counter goes on
        wchar_t gone[MAX_PATH];
        _snwprintf_s(gone, MAX_PATH, _TRUNCATE, L"%s\\gone3.txt", dir);
        const LONG f0 = g_coSt.flushFails;
        g_coSt.flushFails = 0, g_tcoFail = 0;
        for (int i = 0; i < 20; i++) CoPostFlush(gone, NULL, 0);
        CoDrain("test");
        assert(g_coSt.flushFails == 20 && g_tcoFail == 16 && g_tcoTimeout == 0);
        g_coSt.flushFails = f0 + 20;
        // check switched off: a cached verdict is never served
        const int c0 = g_coCheck;
        TcoPage(dir, 0x46, 1, 1);
        g_coCheck = 1;
        assert(CoPostCheckAt(dir, 0x46, 1, 0x77, 0xAB, 0x52DEC247, false));
        CoDrain("test");
        wchar_t name[40], pg[MAX_PATH], hd[MAX_PATH];
        ClPageName(name, 40, 0x46, 1), _snwprintf_s(pg, MAX_PATH, _TRUNCATE, L"%s\\%s", dir, name), _snwprintf_s(hd, MAX_PATH, _TRUNCATE, L"%s.hdr", pg);
        const char* w3 = "x";
        g_coCheck = 0;
        assert(CoCheckTake(0x46, 1, pg, hd, 0x77, 0xAB, 0x52DEC247, &w3) == 0);
        g_coCheck = 1;
        assert(CoCheckTake(0x46, 1, pg, hd, 0x77, 0xAB, 0x52DEC247, &w3) == 1);
        g_coCheck = c0, g_coVerN = 0;
    }
    // a skipped verify (ver 3) is counted, never logged as ok or diff
    {
        const LONG s = g_coSt.verSkip, o = g_coSt.verOk, d = g_coSt.verDiff;
        CoVerLine("write", 3, "x");
        assert(g_coSt.verSkip == s + 1 && g_coSt.verOk == o && g_coSt.verDiff == d);
    }
    // read pool (docs/395 s8): checks on 3 threads in parallel give the same verdicts as the sim thread; byte caps; drop; late
    {
        const int c0 = g_coCheck, pf0 = g_coPrefetch;
        g_coCheck = g_coPrefetch = 1, g_coReadPage = 1;
        assert(CoPoolOn());
        const CoPoolStats p0 = g_coPs;
        for (int i = 0; i < 12; i++) TcoPage(dir, 0x60 + i, 1, (u8)(i + 1));
        for (int i = 0; i < 12; i++) assert(CoPostCheckAt(dir, 0x60 + i, 1, 0x77, 0xAB, 0x52DEC247, (i & 1) != 0));
        assert(g_coPendN == 12 && g_coPs.issued == p0.issued + 12);
        CoDrain("test");
        assert(g_coPendN == 0 && g_coPBytes == 0 && WaitForSingleObject(g_coPIdle, 0) == WAIT_OBJECT_0);
        for (int i = 0; i < 12; i++) {
            wchar_t name[40], pg[MAX_PATH], hd[MAX_PATH];
            ClPageName(name, 40, 0x60 + i, 1), _snwprintf_s(pg, MAX_PATH, _TRUNCATE, L"%s\\%s", dir, name), _snwprintf_s(hd, MAX_PATH, _TRUNCATE, L"%s.hdr", pg);
            DWORD hn = 0, pn = 0;
            u8* hb = ClReadAll(hd, &hn);
            u8* pb = ClReadAll(pg, &pn);
            const char* sync = ClPageCheck(hb, hn, pb, pn, 0x60 + i, 1, 0x77, 0xAB, 0x52DEC247);
            free(hb), free(pb);
            const char* w = "x";
            assert(CoCheckTake(0x60 + i, 1, pg, hd, 0x77, 0xAB, 0x52DEC247, &w) == 1 && w == sync);
        }
        assert(g_coPs.hit == p0.hit + 12 && g_coPs.bytes > p0.bytes && g_coPs.warm == p0.warm);
        assert(CoVerHas(0x60, 1) && !CoVerHas(0x60, 2) && !CoVerHas(0x5F, 1));  // a repeated prefetch of the same generation reads nothing
        // over the job cap: cache warm only, no verdict (the page-in checks it itself: a miss)
        {
            wchar_t name[40], pg[MAX_PATH], hd[MAX_PATH];
            TcoPage(dir, 0x70, 1, 3);
            ClPageName(name, 40, 0x70, 1), _snwprintf_s(pg, MAX_PATH, _TRUNCATE, L"%s\\%s", dir, name), _snwprintf_s(hd, MAX_PATH, _TRUNCATE, L"%s.hdr", pg);
            u8* big = (u8*)calloc(1, CO_POOL_JOB + 1);
            assert(big);
            TcoPut(pg, big, CO_POOL_JOB + 1);
            free(big);
            assert(CoPostCheckAt(dir, 0x70, 1, 0x77, 0xAB, 0x52DEC247, true));
            CoDrain("test");
            const char* w = "x";
            assert(g_coPs.warm == p0.warm + 1 && CoCheckTake(0x70, 1, pg, hd, 0x77, 0xAB, 0x52DEC247, &w) == 0 && g_coPs.miss == p0.miss + 1 && g_coPBytes == 0);
            DeleteFileW(pg), DeleteFileW(hd);
        }
        // a cancelled (world quit) or stale prediction is dropped before any read
        {
            CoJob d;
            memset(&d, 0, sizeof d), d.kind = CO_CHECK, d.pool = 1, d.epoch = g_coPEpoch - 1;
            CoRunPoolCheck(&d);
            assert(d.warm == 2 && d.r[4] == 0 && d.ok == 1);
            memset(&d, 0, sizeof d), d.kind = CO_CHECK, d.pool = 1, d.epoch = g_coPEpoch, d.pf = 1, d.posted = GetTickCount() - CO_POOL_TTL - 1000;
            CoRunPoolCheck(&d);
            assert(d.warm == 2);
            d.pf = 0, d.warm = 0;  // a world-open check never goes stale
            TcoPut(f1, "abc", 3), wcscpy_s(d.a, f1), wcscpy_s(d.b, f1);
            CoRunPoolCheck(&d);
            assert(d.warm == 0 && g_coPBytes == 0);
            // the in-flight cap: with the budget used up the job only warms
            g_coPBytes = CO_POOL_BYTES;
            memset(&d, 0, sizeof d), d.kind = CO_CHECK, d.pool = 1, d.epoch = g_coPEpoch, wcscpy_s(d.a, f1), wcscpy_s(d.b, f1);
            CoRunPoolCheck(&d);
            assert(d.warm == 1 && g_coPBytes == CO_POOL_BYTES);
            g_coPBytes = 0;
        }
        // late: the page-in asks while its check is still pending: it waits (counted under pagein), and the verdict is late, not a hit
        {
            TcoPage(dir, 0x71, 1, 4);
            wchar_t name[40], pg[MAX_PATH], hd[MAX_PATH];
            ClPageName(name, 40, 0x71, 1), _snwprintf_s(pg, MAX_PATH, _TRUNCATE, L"%s\\%s", dir, name), _snwprintf_s(hd, MAX_PATH, _TRUNCATE, L"%s.hdr", pg);
            assert(CoPostCheckAt(dir, 0x71, 1, 0x77, 0xAB, 0x52DEC247, true));
            CoDrain("test");
            g_coPend[g_coPendN++] = 0x71;  // as if still running (the real timing is a race)
            CoPageReady(0x71);
            assert(g_coLateId == 0x71);
            g_coPendN--;
            const LONG h0 = g_coPs.hit, l0 = g_coPs.late, sn = g_coSt.savedN[CO_CHECK];
            const char* w = "x";
            assert(CoCheckTake(0x71, 1, pg, hd, 0x77, 0xAB, 0x52DEC247, &w) == 1 && w == NULL);
            assert(g_coPs.late == l0 + 1 && g_coPs.hit == h0 && g_coSt.savedN[CO_CHECK] == sn && g_coLateId == 0);
            g_coLateId = 0x72;  // a late lot with no verdict: cleared, a miss
            assert(CoCheckTake(0x72, 1, pg, hd, 0x77, 0xAB, 0x52DEC247, &w) == 0 && g_coLateId == 0);
        }
        // the readpool line and the net line
        g_tcoPool = 0, g_tcoNet = 0, g_tcoWaits = 0, g_tcoSaved = 0;
        CoNetLines("test");
        assert(g_tcoPool == 1 && g_tcoNet == 1 && g_tcoSaved == 4 && g_tcoWaits >= 1 && strstr(g_tcoNetLine, "cloudoff net saved_ms="));
        g_coCheck = c0, g_coPrefetch = pf0, g_coReadPage = 0, g_coVerN = 0;
    }
    // net verdict: saving when waits are under a quarter of the moved work, else moved-waits
    {
        const CoStats s0 = g_coSt;
        CoWait wb0[8];
        memcpy(wb0, g_coWait, sizeof wb0);
        memset(g_coSt.savedUs, 0, sizeof g_coSt.savedUs), g_coSt.savedUs[CO_FLUSH] = 4000, g_coSt.waitUs = 999;
        CoNetLines("test");
        assert(strstr(g_tcoNetLine, "saved_ms=4.000 waited_ms=0.999 net_ms=3.001 when=test verdict=saving"));
        g_coSt.waitUs = 1000;
        CoNetLines("test");
        assert(strstr(g_tcoNetLine, "verdict=moved-waits"));
        g_coSt.waitUs = 5000;
        CoNetLines("test");
        assert(strstr(g_tcoNetLine, "net_ms=0.000 ") && strstr(g_tcoNetLine, "verdict=moved-waits"));
        g_coSt = s0, memcpy(g_coWait, wb0, sizeof wb0);
        // the drain point buckets
        assert(CoWaitIdx("deferred page-in") == 0 && CoWaitIdx("paged page-in") == 0 && CoWaitIdx("rewrite") == 1 && CoWaitIdx("page-out") == 2 && CoWaitIdx("world open") == 3 &&
               CoWaitIdx("world quit") == 4 && CoWaitIdx("native save") == 5 && CoWaitIdx("snapshot drop") == 6 && CoWaitIdx("flush list full") == 7);
        // a forced drain is counted in its bucket with its time and max
        const CoWait q0 = g_coWait[5];
        for (int i = 0; i < 4; i++) CoPostFlush(f2, NULL, 0);
        CoDrain("native save");
        assert(g_coWait[5].n >= q0.n && g_coWait[5].max >= q0.max && g_coWait[5].us >= q0.us);
        // per kind saved time: flush jobs count their own flush time
        assert(g_coSt.savedN[CO_FLUSH] > s0.savedN[CO_FLUSH]);
    }
    // page-in summary cadence: first 8 page-ins, then every 16th
    {
        g_coPageIns = 0, g_tcoSum = 0;
        for (int i = 0; i < 40; i++) CoPageInDone();
        assert(g_coPageIns == 40 && g_tcoSum == 10 && g_tcoTimeout == 0);  // 1-8, 16, 32
    }
    assert(g_coSt.verDiff == 0 && WaitForSingleObject(g_coIdle, 0) == WAIT_OBJECT_0);
    CoSummary("test");
    g_logTap = tap0;
    CoQuit();
    assert(g_coVerN == 0 && g_coPendN == 0);
    // off again for the rest of the selftest (the thread stays parked on its wake event)
    g_coOn = g_coFlush = g_coSnap = g_coPrune = g_coCheck = g_coPrefetch = g_coVerify = 0;
    assert(!CoFlushOn() && !CoSnapOn());
    WIN32_FIND_DATAW d;
    wchar_t pat[MAX_PATH], q[MAX_PATH];
    _snwprintf_s(pat, MAX_PATH, _TRUNCATE, L"%s\\*", dir);
    HANDLE h = FindFirstFileW(pat, &d);
    if (h != INVALID_HANDLE_VALUE) {
        do {
            if (d.cFileName[0] == L'.') continue;
            _snwprintf_s(q, MAX_PATH, _TRUNCATE, L"%s\\%s", dir, d.cFileName);
            DeleteFileW(q);
        } while (FindNextFileW(h, &d));
        FindClose(h);
    }
    RemoveDirectoryW(dir);
}
#else
static void TestClOffload() {}
#endif
