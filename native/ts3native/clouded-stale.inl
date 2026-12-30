// A save can go out without its list (CloudedSaveManifest.cs): the load then reads an older one, and lots clouded since would load
// empty or with an older page, and the next prune would delete the newer page. Page files are the evidence: one no list names,
// written after the list and no later than the loaded save, is this save's page.
struct ClStaleLot { ClU64 id; int found; DWORD gen; ClPageHdr h; bool proven; ULONGLONG t; bool damaged; DWORD badGen; bool wait; ULONGLONG until; bool unknown; DWORD pGen; ULONGLONG pT; ClPageHdr ph; };  // wait: that page is locked; unknown: its mark is, the page may not be this save's; p*: the newest readable page of this save  // found: 1 restored, 2 kept only, 3 older than the newest
static ClStaleLot g_clStale[CL_MAX];
static int g_clStaleN;
static ULONGLONG g_clStaleList, g_clStaleSave;
static ClU64 g_clStaleClock;  // the clock of the save that bounds the scan (0: g_clTicks)
static const DWORD CL_STALE_HOLD_MS = 30000;  // the longest a lot waits for its locked newest page before the older one loads
static int g_clStaleWait;  // ms a whole scan may still wait for locked files
// "<page>.retry" (a load found the page locked): that load's list time and save time, then the clock of every later save written
// with the lot still behind it, so a load of any of them takes the page as its own. Goes with the .keep mark.
#define CL_RETRY_N 18  // 2 times + 16 clocks. shortcut: past 16 the oldest save's clock drops out
// 0 = read or no such file; -1 = there and busy, ask again; -2 = unreadable for good (denied 30 s): the caller assumes the mark is there.
static int ClMarkErr(const u8* b, DWORD err, const wchar_t* f) {
    const bool busy = ClBusy(err, f);  // every read: a good one restarts the denial clock
    return b || !err ? 0 : busy ? -1 : -2;
}
static int ClRetryRead(const wchar_t* f, ULONGLONG* m) {  // values read; 0 = no mark; < 0: ClMarkErr
    DWORD n = 0, err = 0;
    u8* b = ClReadAll(f, &n, &err);
    const int k = b && n >= 16 && n <= CL_RETRY_N * 8 && !(n % 8) ? (int)(n / 8) : 0;
    if (k) memcpy(m, b, n);
    const int e = ClMarkErr(b, err, f);
    free(b);
    return e ? e : k;
}
// "<page>.older" (the row's stamp, then the clocks of the saves that hold this older row): the row's page is not the newest, its
// page-in runs the older-page duplicate filter. A sibling save has another clock. Every later save of this session is added.
static ClU64 g_clStaleTicks;  // the loaded save's clock: what names its list
static void ClOlderName(const wchar_t* dir, ClU64 id, DWORD gen, wchar_t* f) {
    wchar_t name[40];
    ClPageName(name, 40, id, gen);
    _snwprintf_s(f, MAX_PATH, _TRUNCATE, L"%s\\%s.older", dir, name);
}
#define CL_OLDER_N 17  // the stamp + 16 clocks. shortcut: past 16 the oldest save's clock drops out, never the loaded one's
static int ClOlderRead(const wchar_t* f, DWORD seal, ClU64* v) {  // values read; 0: none, or another write's; < 0: ClMarkErr
    DWORD n = 0, err = 0;
    u8* b = ClReadAll(f, &n, &err);
    int k = b && n >= 16 && n <= CL_OLDER_N * 8 && !(n % 8) && *(const ClU64*)b == seal ? (int)(n / 8) : 0;
    if (k) memcpy(v, b, n);
    const int e = ClMarkErr(b, err, f);
    free(b);
    return e ? e : k;
}
// whether the save with clock `ticks` holds this older row; `add`: from now on the save with that clock does too
// quiet: the caller tries again, so a busy mark is not logged yet
static int ClOlderAt(const wchar_t* dir, const ClLot& r, ClU64 ticks, ClU64 add, bool quiet = false) {  // 1 / 0; -1: the mark is busy. Unreadable: nothing is written
    wchar_t f[MAX_PATH];
    ClOlderName(dir, r.id, r.gen, f);
    ClU64 v[CL_OLDER_N] = {r.seal};
    int k = ClOlderRead(f, r.seal, v), i = 1;
    if (k < 0) {
        if (add && !(quiet && k == -1)) Log("clouded: ERROR older mark %s, not written lot=0x%016I64X", k == -1 ? "busy" : "unreadable", r.id);
        else if (!add && k == -2) Log("clouded: ERROR older mark unreadable lot=0x%016I64X: taken as there, the page loads filtered and a damaged mark stays", r.id);
        // unreadable for good = held: the duplicate filter and a kept damaged mark lose nothing, and the lot is not held for ever
        return k == -2 ? 1 : -1;
    }
    while (i < k && v[i] != ticks) i++;
    const bool held = i < k;
    if (!add || (!held && ticks)) return held;
    for (i = 1; i < k; i++)
        if (v[i] == add) return held;
    if (!k) k = 1;
    if (k == CL_OLDER_N) {
        int drop = 1;
        while (drop < k - 1 && v[drop] == ticks) drop++;
        memmove(v + drop, v + drop + 1, (--k - drop) * sizeof *v);
    }
    v[k++] = add;
    if (!ClWriteAll(f, v, k * sizeof *v)) Log("clouded: ERROR older mark not written lot=0x%016I64X (error %lu): moved objects may load twice", r.id, GetLastError());
    return held;
}
static int ClOlderRow(const ClLot& r) {
    wchar_t dir[MAX_PATH];
    return ClDir(dir) ? ClOlderAt(dir, r, g_clStaleTicks, 0) : 0;
}
static void ClOlderCarry(const wchar_t* dir, const ClLot* rows, int n) {  // a save was written with `rows`
    if (!g_clStaleTicks) return;  // no loaded save: nothing is known to be older
    int wait = 40;  // a busy mark at save time never gets this save's clock: up to 2 s for all rows together. The save is never refused
    for (int i = 0; i < n; i++)
        while ((rows[i].flags & CL_PAGED) && ClOlderAt(dir, rows[i], g_clStaleTicks, g_clTicks, wait > 0) == -1 && wait-- > 0) Sleep(50);
}
// g_clStaleAll: clouded.cpp, beside g_clKeepAll
static int ClStaleObjsReal(ClU64 id) {
    const DWORD lot = ClFindLot(id);
    return lot ? ClLotObjects(lot) : -1;
}
static int (*g_clStaleObjs)(ClU64) = ClStaleObjsReal;  // selftest: no world
static void ClStaleSeen(const wchar_t* page, ClU64 id, DWORD gen) {
    wchar_t use[MAX_PATH];  // the file a load would read: the page, or its second copy
    ClCopyName(page, use);
    wchar_t again[MAX_PATH];
    _snwprintf_s(again, MAX_PATH, _TRUNCATE, L"%s.retry", page);
    ULONGLONG lo = g_clStaleList, m[CL_RETRY_N];
    int mn = ClRetryRead(again, m);
    while (mn == -1 && g_clStaleWait > 0) Sleep(50), g_clStaleWait -= 50, mn = ClRetryRead(again, m);
    bool mine = mn > 0 && g_clStaleSave && m[1] == g_clStaleSave;
    for (int i = 2; i < mn; i++) mine = mine || (g_clStaleTicks && m[i] == g_clStaleTicks);
    if (mine && m[0] < lo) lo = m[0];
    auto in = [lo](ULONGLONG t) { return t > lo && (!g_clStaleSave || t <= g_clStaleSave); };
    const bool ours = in(ClPageTime(page)) || in(ClPageTime(use));
    const bool unknown = !ours && mn == -1;  // the busy mark may make it this save's: it waits like a locked page
    const bool denied = !ours && mn == -2;  // nor can this one be ruled out: kept and told, never restored
    if (denied) Log("clouded: ERROR retry mark unreadable lot=0x%016I64X gen=%lu: the page is kept, it may be this save's", id, gen);
    if (!ours && !unknown && !denied && !g_clStaleAll) return;  // normal load: a page of an unsaved session, pruned as before
    wchar_t f[MAX_PATH];
    _snwprintf_s(f, MAX_PATH, _TRUNCATE, L"%s.keep", page);
    if (!ClKeepMarked(page) && !ClWriteAll(f, "", 0)) g_clKeepAll = true, Log("clouded: ERROR keep mark not written (error %lu): no page is pruned until the game quits", GetLastError());
    if (!ours && !unknown && !denied) return;
    int i = 0;
    while (i < g_clStaleN && g_clStale[i].id != id) i++;
    if (i == g_clStaleN) {
        if (i >= CL_MAX) return;
        g_clStale[g_clStaleN++] = ClStaleLot{id};
    }
    ClStaleLot& s = g_clStale[i];
    if (denied) {
        if (!s.gen) s.gen = gen, s.unknown = true;  // unknown without wait: any page really judged replaces it
        return;
    }
    ClCopyJob cj = ClCopyOf(page, id, gen, g_clGuid, ClWorldHash(), ClStamp());
    u8 *h = NULL, *p = NULL;
    DWORD pn;
    const char* why;
    for (;;) {  // the two reads alone say damaged or locked: a queued copy job (another lot's) says nothing about this one
        DWORD pe = 0, oe = 0, ce = 0;
        free(h), free(p);
        wcscpy_s(use, page);
        why = ClPairRead(page, cj, &h, &p, &pn, &pe);
        if (why && g_clCopyOn) {
            ClCopyJob c = cj;
            ClCopyName(page, f);
            u8* own = ClPageHdrRead(page, &oe);
            u8* seal = own ? NULL : ClPageHdrRead(f);
            c.seal = own || seal ? ((const ClPageHdr*)(own ? own : seal))->headerCrc : 0;
            u8 *ch, *cp;
            DWORD cn;
            const char* bad = ClPairRead(f, c, &ch, &cp, &cn, &ce);
            if (!bad) bad = ClCopyProof(own, ch, c.seal);
            if (!bad) free(h), free(p), h = ch, p = cp, why = NULL, wcscpy_s(use, f);
            else free(ch), free(cp);
            free(own), free(seal);
        }
        if (!why || !(pe || oe || ce)) break;  // not read = not judged: only bytes really read prove damage
        why = CL_COPY_BUSY;
        if (g_clStaleWait <= 0) break;
        Sleep(50), g_clStaleWait -= 50;
    }
    if (unknown) why = CL_COPY_BUSY;
    const ULONGLONG mark[2] = {lo, g_clStaleSave};
    if (why && why != CL_COPY_BUSY) {
        if (mine) DeleteFileW(again);  // another save's mark waits for that save
    } else if (why && !mine && mn >= 0 && !ClWriteAll(again, mark, sizeof mark)) Log("clouded: ERROR retry mark not written lot=0x%016I64X gen=%lu (error %lu)", id, gen, GetLastError());
    const ULONGLONG at = ClPageTime(use), t = at ? at : ClPageTime((ClCopyName(page, f), f));
    // busy may be good: it holds its place. Another build's or world's page is not damaged: kept and told, nothing gives way to it
    const bool damaged = why && why != CL_COPY_BUSY && !strstr(why, "another game");
    if (damaged && gen > s.badGen) s.badGen = gen;
    ClPageHdr hh = {};
    if (!why) memcpy(&hh, h, sizeof hh);
    const bool proven = !why && lo && g_clStaleSave && in(t) && hh.simTicks <= (g_clStaleClock ? g_clStaleClock : g_clTicks);  // no list: no lower bound, never restored
    if (proven && (t > s.pT || (t == s.pT && gen > s.pGen))) s.pGen = gen, s.pT = t, s.ph = hh;
    // a damaged page never displaces a readable one, and gives way to it: the older good page is restored
    // else the last write before the save is that save's: a higher generation written earlier is another session's (Save As, a quit)
    if (!s.gen || (s.unknown && !s.wait) || (damaged == s.damaged ? t > s.t || (t == s.t && gen > s.gen) : s.damaged)) {
        s.gen = gen, s.t = t, s.damaged = damaged, s.proven = proven, s.wait = why == CL_COPY_BUSY, s.unknown = unknown;
        if (!why) s.h = hh;
    }
    free(h), free(p);
}
static void ClStaleApply(const wchar_t* dir, ClStaleLot& s) {  // restore, keep or mark older, and say it
    const int c = g_clStaleObjs(s.id), at = ClFind(g_clSet, g_clSetN, s.id);
    const bool older = at < 0 || !(g_clSet[at].flags & CL_PAGED) || g_clSet[at].gen < s.gen;
    const bool deferred = at >= 0 && (g_clSet[at].defer & CL_SLDEF);
    s.found = 0;
    // shortcut: a lot that kept some objects (keep row) is not empty and is only told about, its page stays for a by-hand repair
    const bool may = g_clStaleOn && c == 0 && !deferred && (at >= 0 || g_clSetN < CL_MAX) && !ClBad(dir, s.id);  // a bad page is kept, told, never loaded
    auto take = [&](const ClPageHdr& ph, DWORD gen) {
        ClLot row = {s.id, ph.objectCount, ph.censusHash, 0, ClPageRowFlags(false), 0, 0, gen};
        row.seal = ph.headerCrc;  // the row now names this write
        if (at >= 0) g_clSet[at] = row, g_clGen++;
        else ClSetAdd(row);
        ClHistAdd(s.id, gen, ph.pkgCrc);
    };
    // the newest is locked: the lot takes the newest readable page of this save, so the hold has a row to retry from
    const bool waits = may && s.wait && s.pGen && (at < 0 || !(g_clSet[at].flags & CL_PAGED) || g_clSet[at].gen < s.pGen);
    if (waits) take(s.ph, s.pGen);
    if (may && s.proven && older) {
        take(s.h, s.gen);
        s.found = 1;
    } else if (older && (c == 0 || (s.proven && c > 0 && (DWORD)c < s.h.objectCount)))
        s.found = 2;
    // the lot loads a page behind a damaged newer one: this restore's, or the one the list already names
    const int now = ClFind(g_clSet, g_clSetN, s.id);
    const bool behind = now >= 0 && (g_clSet[now].flags & CL_PAGED) && !deferred && g_clSet[now].gen < s.badGen;
    // its row's page may not be the newest of this save: filtered
    if (s.unknown && !s.wait && now >= 0 && (g_clSet[now].flags & CL_PAGED) && !deferred && g_clSet[now].gen < s.gen) ClOlderAt(dir, g_clSet[now], 0, g_clStaleTicks);
    if (behind && (s.found == 1 || (s.damaged && c == 0))) {
        ClOlderAt(dir, g_clSet[now], 0, g_clStaleTicks);
        s.found = 3;
    }
    if (s.found) Log("clouded: stale list: lot=0x%016I64X gen=%lu %s (objects=%d)", s.id, s.gen, s.found == 1 ? "restored from its page" : s.found == 3 ? "restored from an older page, the newest is damaged" : waits ? "row restored from an older page, this newer one is locked: the lot waits for it" : "page kept, not restored", c);
}
// listT: write time of the list read (0 = none); saveT: of the loaded save (0 = not known); stale: the list may not be this save's
static void ClStaleScan(const wchar_t* dir, ULONGLONG listT, ULONGLONG saveT, bool stale) {
    g_clStaleN = 0, g_clStaleList = listT, g_clStaleSave = saveT, g_clStaleAll = stale, g_clStaleWait = 250;
    DWORD hash = 0;
    ClPruneRun(dir, g_clSet, g_clSetN, false, &hash, ClStaleSeen);
    for (int i = 0; i < g_clStaleN; i++) ClStaleApply(dir, g_clStale[i]);
    if (!stale && !g_clStaleN) return;
    wchar_t pat[MAX_PATH];
    _snwprintf_s(pat, MAX_PATH, _TRUNCATE, L"%s\\page.*.keep", dir);
    WIN32_FIND_DATAW d;
    const HANDLE h = FindFirstFileW(pat, &d);
    int kept = 0;
    if (h != INVALID_HANDLE_VALUE) {
        do kept++;
        while (FindNextFileW(h, &d));
        FindClose(h);
    }
    Log("clouded: stale list: kept pages=%d", kept);  // no cap
}
// `rows`: what the list just written really names. A kept page's mark goes once its lot's row is at that very page, or at a newer
// one after this session restored that page into the set (a later session knows no restore: kept). A newer page's object count is
// no proof it holds the old content (older save clouded again, a refurnished lot only told "may be missing").
// shortcut: a lot never clouded again, or whose kept page was never restored, keeps that page for good.
static bool ClStaleRestored(ClU64 id, DWORD gen) {
    for (int i = 0; i < g_clStaleN; i++)
        if (g_clStale[i].id == id) return (g_clStale[i].found == 1 || g_clStale[i].found == 3) && !g_clStale[i].damaged && g_clStale[i].gen == gen;  // a damaged page stays for a by-hand repair
    return false;
}
static void ClStaleRelease(const wchar_t* dir, const ClLot* rows, int n) {
    wchar_t pat[MAX_PATH], f[MAX_PATH];
    _snwprintf_s(pat, MAX_PATH, _TRUNCATE, L"%s\\page.*.keep", dir);
    WIN32_FIND_DATAW d;
    const HANDLE h = FindFirstFileW(pat, &d);
    if (h == INVALID_HANDLE_VALUE) return;
    do {
        ClU64 id = 0;
        DWORD gen = 0;
        if (swscanf_s(d.cFileName, L"page.%16I64x.%8lx.pkg.keep", &id, &gen) != 2) continue;
        const int at = ClFind(rows, n, id);
        if (at < 0 || !(rows[at].flags & CL_PAGED) || rows[at].gen < gen) continue;
        if (rows[at].gen > gen && !ClStaleRestored(id, gen)) continue;
        _snwprintf_s(f, MAX_PATH, _TRUNCATE, L"%s\\%s", dir, d.cFileName);
        DeleteFileW(f);
        wcscpy_s(f + wcslen(f) - 5, MAX_PATH - wcslen(f) + 5, L".retry"), DeleteFileW(f);
    } while (FindNextFileW(h, &d));
    FindClose(h);
}
// mutant: ["a locked newest page does not hold the page-in", "if (now < until) return true;", "if (now < until) return false;"]
// mutant: ["a written save drops the retry mark", "m[k++] = g_clTicks;", "m[k] = g_clTicks;"]
// mutant: ["the older page loads unfiltered after the ceiling", "ClOlderAt(dir, g_clSet[at], 0, g_clStaleTicks);  // its", "// its"]
// true = the lot's row names an older page while the newest is still locked: its page-in waits. Never a save, another lot or the
// player. Past the ceiling the older page loads; the newest stays kept and marked, a later load of a save without a re-cloud takes it.
static bool ClStaleHold(ClU64 id) {
    int i = 0;
    while (i < g_clStaleN && g_clStale[i].id != id) i++;
    const int at = ClFind(g_clSet, g_clSetN, id);
    wchar_t dir[MAX_PATH], name[40], page[MAX_PATH];
    if (!g_clStaleOn || i == g_clStaleN || !g_clStale[i].wait || at < 0 || g_clSet[at].gen >= g_clStale[i].gen || !ClDir(dir)) return false;
    ClStaleLot& s = g_clStale[i];
    const ClStaleLot was = s;
    const ULONGLONG now = GetTickCount64(), until = was.until ? was.until : now + CL_STALE_HOLD_MS;
    ClPageName(name, 40, id, was.gen);
    _snwprintf_s(page, MAX_PATH, _TRUNCATE, L"%s\\%s", dir, name);
    s = ClStaleLot{id}, s.badGen = was.badGen, g_clStaleWait = 0;
    ClStaleSeen(page, id, was.gen);  // one try, no wait
    if (!s.gen && !was.unknown) s = was;  // an unknown mark that now reads as another save's: no wait
    if (!s.wait) return ClStaleApply(dir, s), false;
    s.until = until;
    if (now < until) return true;
    s.wait = false, s.found = 3;
    if (g_clSet[at].flags & CL_PAGED) ClOlderAt(dir, g_clSet[at], 0, g_clStaleTicks);  // its page-in filters what moved to other lots since
    Log("clouded: ERROR stale list: lot=0x%016I64X gen=%lu still locked after %lu s: the older page loads, the newer one is kept", id, was.gen, CL_STALE_HOLD_MS / 1000);
    return false;
}
static void ClStaleCarry(const wchar_t* dir, const ClLot* rows, int n) {  // a save was written with `rows`
    int wait = 40;  // as ClOlderCarry
    for (int i = 0; i < g_clStaleN && g_clTicks; i++) {
        const ClStaleLot& s = g_clStale[i];
        const int at = ClFind(rows, n, s.id);
        if (at < 0 ? !s.wait : (rows[at].flags & CL_PAGED) && rows[at].gen >= s.gen) continue;  // a born row, or no row, waits for the page too
        wchar_t name[40], f[MAX_PATH];
        ClPageName(name, 40, s.id, s.gen);
        _snwprintf_s(f, MAX_PATH, _TRUNCATE, L"%s\\%s.retry", dir, name);
        ULONGLONG m[CL_RETRY_N];
        int k = ClRetryRead(f, m), j = 2;
        while (k == -1 && wait-- > 0) Sleep(50), k = ClRetryRead(f, m);
        while (j < k && m[j] != g_clTicks) j++;
        if (k <= 0 || j < k) continue;
        if (k == CL_RETRY_N) memmove(m + 2, m + 3, (--k - 2) * sizeof *m);
        m[k++] = g_clTicks;
        if (!ClWriteAll(f, m, k * sizeof *m)) Log("clouded: ERROR retry mark not written lot=0x%016I64X (error %lu)", s.id, GetLastError());
    }
}
static int ClStaleOf(ClU64 id) {
    for (int i = 0; i < g_clStaleN; i++)
        if (g_clStale[i].id == id) return g_clStale[i].found;
    return 0;
}
