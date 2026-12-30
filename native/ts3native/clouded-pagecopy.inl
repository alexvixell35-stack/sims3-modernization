// lot-page-copy-1228 [Clouded] PageCopy=1 (default 1): a second, verified copy of each re-cloud page (copy.<id>.<gen>.pkg + .hdr),
// written on a pool thread. A generation number can come again (an asi without PageCopy prunes the page and keeps the copy), so the
// copy is used only when its header is the page's own, byte for byte, or, with the page's header unreadable or gone, when its CRC is
// the one the lot's manifest row holds (seal). No seal (older manifest, or one an older asi wrote): refused.
// A damaged page is kept aside and written again from the copy. Included by clouded.cpp before ClPruneRun.
static int g_clCopyOn = 1;
static ClU64 g_clCopyCap = 1024ull << 20;  // per world and game-guid folder; over it no new copy is written (nothing is ever deleted for room)
static volatile LONG g_clCopyFull;         // "over the cap" logged
static volatile LONG g_clCopyPending;      // jobs queued or running: they hold files open
struct ClCopyJob {
    ClU64 id, guid;
    DWORD gen, world, stamp, seal;
    bool renew;
    wchar_t page[MAX_PATH];
};
static ClCopyJob ClCopyOf(const wchar_t* page, ClU64 id, DWORD gen, ClU64 guid, DWORD world, DWORD stamp, DWORD seal = 0) {
    ClCopyJob j = {id, guid, gen, world, stamp, seal, false};
    wcscpy_s(j.page, page);
    return j;
}
static void ClCopyName(const wchar_t* page, wchar_t* out) {  // ...\page.X -> ...\copy.X (out[MAX_PATH])
    wcscpy_s(out, MAX_PATH, page);
    wchar_t* s = wcsrchr(out, L'\\');
    memcpy(s ? s + 1 : out, L"copy", 4 * sizeof(wchar_t));
}
// NULL = file and file.hdr are this job's page; *h / *p are the bytes read (the caller frees both)
static const char* ClPairRead(const wchar_t* file, const ClCopyJob& j, u8** h, u8** p, DWORD* pn, DWORD* err = NULL) {  // err: a file is there but could not be read
    wchar_t hdr[MAX_PATH];
    DWORD hn = 0;
    *pn = 0;
    _snwprintf_s(hdr, MAX_PATH, _TRUNCATE, L"%s.hdr", file);
    DWORD he = 0, pe = 0;
    *h = ClReadAll(hdr, &hn, &he);
    *p = *h ? ClReadAll(file, pn, &pe) : NULL;
    if (err) *err = he ? he : pe;
    return ClPageCheck(*h, hn, *p, *pn, j.id, j.gen, j.guid, j.world, j.stamp);
}
static const char* ClPairCheck(const wchar_t* file, const ClCopyJob& j) {
    u8 *h, *p;
    DWORD pn;
    const char* why = ClPairRead(file, j, &h, &p, &pn);
    free(h), free(p);
    return why;
}
// mutant: ["the cap counts only the last copy found", "do n += ((ClU64)", "do n = ((ClU64)"]
static ClU64 ClCopyBytes(const wchar_t* page, const wchar_t* what, int* count) {  // bytes and number of `what` in the page's folder
    *count = 0;
    wchar_t pat[MAX_PATH];
    wcscpy_s(pat, page);
    wchar_t* s = wcsrchr(pat, L'\\');
    if (!s) return 0;
    wcscpy_s(s + 1, MAX_PATH - (s + 1 - pat), what);
    ClU64 n = 0;
    WIN32_FIND_DATAW d;
    HANDLE f = FindFirstFileW(pat, &d);
    if (f == INVALID_HANDLE_VALUE) return 0;
    do n += ((ClU64)d.nFileSizeHigh << 32) | d.nFileSizeLow, ++*count;
    while (FindNextFileW(f, &d));
    FindClose(f);
    return n;
}
// mutant: ["only the first damaged file gets a name", "for (int i = 1; i <= 9; i++) {", "for (int i = 1; i <= 1; i++) {"]
// mutant: ["a missing page is not written again from its copy", "if (e == ERROR_FILE_NOT_FOUND) return true;", "if (e == ERROR_FILE_NOT_FOUND) return false;"]
// the page is damaged and its copy is used: its bytes get a second name (.damaged, then .damaged2..9; all taken: .damaged9 is replaced) so the page can be written again
static bool ClKeepDamaged(const wchar_t* file) {
    wchar_t keep[MAX_PATH];
    for (int i = 1; i <= 9; i++) {
        _snwprintf_s(keep, MAX_PATH, _TRUNCATE, i == 1 ? L"%s.damaged" : L"%s.damaged%d", file, i);
        if (CreateHardLinkW(keep, file, NULL)) return true;
        const DWORD e = GetLastError();
        if (e == ERROR_FILE_NOT_FOUND) return true;  // no page at all: nothing to keep
        if (e != ERROR_ALREADY_EXISTS) return false;
    }
    return DeleteFileW(keep) && CreateHardLinkW(keep, file, NULL);
}
// mutant: ["the page header's own CRC is not checked", "p->headerCrc == ClCrc32(h, 60)", "true"]
static bool ClHdrOk(const u8* h) {  // a sealed page header, whole
    const ClPageHdr* p = (const ClPageHdr*)h;
    return h && p->magic == CL_HDR_MAGIC && p->version == 1 && p->size == sizeof *p && p->headerCrc == ClCrc32(h, 60);
}
static u8* ClPageHdrRead(const wchar_t* page, DWORD* err = NULL) {  // NULL = no readable header (the caller frees)
    wchar_t hdr[MAX_PATH];
    DWORD n = 0;
    _snwprintf_s(hdr, MAX_PATH, _TRUNCATE, L"%s.hdr", page);
    u8* h = ClReadAll(hdr, &n, err);
    if (h && n == sizeof(ClPageHdr) && ClHdrOk(h)) return h;
    return free(h), (u8*)NULL;
}
// a readable header whose stamp is not the lot row's: a good page, but of another write (another save's). seal 0 = older manifest
static bool ClOtherWrite(const u8* h, DWORD seal) { return seal && h && ((const ClPageHdr*)h)->headerCrc != seal; }
static const char CL_OTHER_WRITE[] = "the page is of another write than the lot row's";
// mutant: ["a copy of another write of the generation is taken", "return memcmp(own, h, sizeof(ClPageHdr)) ?", "return false ?"]
// mutant: ["the row's stamp is not compared", "->headerCrc == seal ? NULL", "->headerCrc || seal ? NULL"]
// mutant: ["a copy is taken only when it does not match the stamp", "->headerCrc == seal ? NULL", "->headerCrc != seal ? NULL"]
// NULL = the copy header h (checked) is this page's: the page's own header bytes, or the row's seal when those are lost or another write's
static const char* ClCopyProof(const u8* own, const u8* h, DWORD seal) {
    if (own && !ClOtherWrite(own, seal)) return memcmp(own, h, sizeof(ClPageHdr)) ? "the copy is of another write of this generation" : NULL;
    if (!seal) return "the page header is unreadable and the lot row holds no stamp, nothing proves the copy is this page";
    return ((const ClPageHdr*)h)->headerCrc == seal ? NULL : "the page header is unreadable and the copy does not match the row's stamp";
}
// a page's last write time says when it was made (docs/1074 orders pages by it), so the copy and a renewed page keep it
static void ClSameTime(const wchar_t* from, const wchar_t* to) {
    WIN32_FILE_ATTRIBUTE_DATA a;
    if (!GetFileAttributesExW(from, GetFileExInfoStandard, &a)) return;
    HANDLE f = CreateFileW(to, FILE_WRITE_ATTRIBUTES, FILE_SHARE_READ | FILE_SHARE_WRITE | FILE_SHARE_DELETE, NULL, OPEN_EXISTING, 0, NULL);
    if (f == INVALID_HANDLE_VALUE) return;
    SetFileTime(f, NULL, NULL, &a.ftLastWriteTime);
    CloseHandle(f);
}
// mutant: ["a good copy is written again", "if (!bad && !same && !other) {", "if (!bad && !other) {"]
// mutant: ["the cap leaves out the new copy's size", "&n) + pn > g_clCopyCap", "&n) > g_clCopyCap"]
// mutant: ["the page is written again without a renewal job", "} else if (bad && same && j.renew && !pe) {", "} else if (bad && same && !pe) {"]
// mutant: ["a page that is only locked is written again", "} else if (bad && same && j.renew && !pe) {", "} else if (bad && same && j.renew) {"]
// mutant: ["the damaged page gets no second name", "rc = ClKeepDamaged(j.page) && ClKeepDamaged(hdr) &&", "rc = ClKeepDamaged(hdr) &&"]
// 1 written and read back, 0 nothing to do, -1 the page is not good (and no renewal can help), -2 over the cap, -3 write or
// read-back failed, -4 the page is another write's. A good page decides what the copy holds; with `renew` (the copy was used) the copy writes the page again.
// shortcut: a prune between the read and the write leaves an orphan or stale copy (the header compare refuses it)
static int ClCopyMake(const ClCopyJob& j) {
    wchar_t copy[MAX_PATH], hdr[MAX_PATH];
    ClCopyName(j.page, copy);
    u8 *h, *p, *ch, *cp;
    DWORD pn, cn;
    DWORD pe = 0;  // the page is there but could not be read: not proven damaged, never renamed
    const char* bad = ClPairRead(j.page, j, &h, &p, &pn, &pe);
    const bool copyGood = !ClPairRead(copy, j, &ch, &cp, &cn);
    u8* own = ClPageHdrRead(j.page);
    const bool same = copyGood && !ClCopyProof(own, ch, j.seal);
    const bool other = !bad && ClOtherWrite(h, j.seal);  // another save's page: never copied over the copy, never renewed
    int rc = same ? 0 : other ? -4 : -1;
    if (!bad && !same && !other) {
        _snwprintf_s(hdr, MAX_PATH, _TRUNCATE, L"%s.hdr", copy);
        int n;
        if (ClCopyBytes(j.page, L"copy.*.pkg", &n) + pn > g_clCopyCap) rc = -2;
        else rc = ClWriteAll(copy, p, pn, true) && ClWriteAll(hdr, h, sizeof(ClPageHdr), true) && !ClPairCheck(copy, j) ? 1 : -3;
        if (rc == 1) ClSameTime(j.page, copy);
    } else if (bad && same && j.renew && !pe) {
        _snwprintf_s(hdr, MAX_PATH, _TRUNCATE, L"%s.hdr", j.page);
        rc = ClKeepDamaged(j.page) && ClKeepDamaged(hdr) && ClWriteAll(j.page, cp, cn, true) && ClWriteAll(hdr, ch, sizeof(ClPageHdr), true) &&
                     !ClPairCheck(j.page, j)
                 ? 1
                 : -3;
        if (rc == 1) ClSameTime(copy, j.page);
    }
    free(own), free(h), free(p), free(ch), free(cp);
    return rc;
}
// mutant: ["a failed write is not tried again", "if (rc == -2 || rc == -3) ClCopyAgain(*j);", "if (rc == -2) ClCopyAgain(*j);"]
// mutant: ["a copy over the cap is not tried again", "if (rc == -2 || rc == -3) ClCopyAgain(*j);", "if (rc == -3) ClCopyAgain(*j);"]
static void ClCopyAgain(const ClCopyJob& j);
static void CALLBACK ClCopyRun(PTP_CALLBACK_INSTANCE, void* arg) {
    ClCopyJob* j = (ClCopyJob*)arg;
    const int rc = ClCopyMake(*j);
    if (rc == -2 || rc == -3) ClCopyAgain(*j);
    if (rc == -4) Log("clouded: recloud page-copy not written lot=0x%016I64X gen=%lu: the page is from another save or write", j->id, j->gen);
    if (rc == -1 || rc == -3) Log("clouded: recloud page-copy not written lot=0x%016I64X gen=%lu: %s", j->id, j->gen, rc == -1 ? "the page fails its check" : "write or read-back failed");
    if (rc == 1 && j->renew) Log("clouded: recloud page-copy renewed lot=0x%016I64X gen=%lu: page written again from the copy", j->id, j->gen);
    if (rc == -2 && !InterlockedExchange(&g_clCopyFull, 1)) {
        int copies, pages;
        ClCopyBytes(j->page, L"copy.*.pkg", &copies), ClCopyBytes(j->page, L"page.*.pkg", &pages);
        Log("clouded: recloud page-copy cap %I64u MB reached: %d copies for %d pages, no new copies", g_clCopyCap >> 20, copies, pages);
    }
    free(j);
    InterlockedDecrement(&g_clCopyPending);
}
// One job at a time (each holds a whole page and copy in memory): an own pool of one thread, so a backlog is queued items, not
// threads blocked on a lock. Never closed: the asi stays loaded. Made by the sim thread only.
// mutant: ["copy jobs run side by side", "SetThreadpoolThreadMaximum(pool, 1);", "SetThreadpoolThreadMaximum(pool, 8);"]
static PTP_CALLBACK_ENVIRON ClCopyEnv() {
    static TP_CALLBACK_ENVIRON env;
    static PTP_POOL pool;
    if (!pool && (pool = CreateThreadpool(NULL)) != NULL) {
        SetThreadpoolThreadMaximum(pool, 1);
        InitializeThreadpoolEnvironment(&env);
        SetThreadpoolCallbackPool(&env, pool);
    }
    return pool ? &env : NULL;
}
static void ClCopyPost(const ClCopyJob& j) {  // never a wait: the sim thread only queues it
    if (!g_clCopyOn) return;
    ClCopyJob* c = (ClCopyJob*)malloc(sizeof j);
    if (!c) return;
    *c = j;
    InterlockedIncrement(&g_clCopyPending);
    PTP_CALLBACK_ENVIRON env = ClCopyEnv();
    if (!env || !TrySubmitThreadpoolCallback(ClCopyRun, c, env)) free(c), InterlockedDecrement(&g_clCopyPending);
}
// Any other failed open gets -8 once per page: the lock may be gone before the probe, or the probe accepts a holder EA's open rejects
// shortcut: 16 pages remembered, more failing in turns are never marked; keep it per row if that shows up
static DWORD g_clOpenFailed[16];
static int g_clOpenFailedAt;
static void ClOpenOk(const wchar_t* page) {
    const DWORD h = CoNameHash(2166136261u, page);
    for (DWORD& f : g_clOpenFailed)
        if (f == h) f = 0;
}
// mutant: ["a world-file open failure reads as a retry", "if (!page) return -6;", "if (!page && !g_clCopyPending) return -6;"]
// an open that failed while a copy job or another process held the page is a retry, not a lost page (page NULL = not paged)
static int ClOpenFail(const wchar_t* page) {
    if (!page) return -6;
    if (g_clCopyPending) return -8;
    DWORD n = 0, err = 0;
    free(ClReadAll(page, &n, &err));  // a cached good verdict read nothing: only a read tells a lock
    if (ClBusy(err, page)) return -8;
    const DWORD h = CoNameHash(2166136261u, page);
    for (DWORD& f : g_clOpenFailed)
        if (f == h) return f = 0, -6;
    g_clOpenFailed[g_clOpenFailedAt++ % 16] = h;
    return -8;
}
// per (lot, generation): a good page posts its copy once (again after a failed write), a busy or damaged copy is not re-read
// on every retry. Sim thread only, but for `again`.
struct ClCopyDone {
    ClU64 id, guid;
    DWORD gen, world, stamp, seal;
    int copy;  // 0 read it, -1 proven damaged (a usable copy is checked again every time)
    int busy;  // reads in a row that could not open a file
    ULONGLONG retryAt;  // no new read before this tick
    volatile LONG again;  // the copy was not written: post it again
};
static const ULONGLONG CL_COPY_RETRY_MS = 5000;
static const int CL_COPY_BUSY_MAX = 12;  // then the page's own verdict stands; reads go on
static const char CL_COPY_BUSY[] = "the page or its copy cannot be read yet";
static ClCopyDone g_clCopyDone[64];
static int g_clCopyDoneAt;
// mutant: ["another generation's verdict is used", "d.gen == j.gen && d.world == j.world && d.stamp == j.stamp", "d.world == j.world && d.stamp == j.stamp"]
// mutant: ["another lot's verdict is used", "if (d.id == j.id && d.guid == j.guid && d.gen == j.gen && d.world == j.world && d.stamp", "if (d.guid == j.guid && d.gen == j.gen && d.world == j.world && d.stamp"]
static ClCopyDone* ClCopySeen(const ClCopyJob& j, bool* fresh) {
    *fresh = false;
    for (ClCopyDone& d : g_clCopyDone)
        if (d.id == j.id && d.guid == j.guid && d.gen == j.gen && d.world == j.world && d.stamp == j.stamp && d.seal == j.seal) return &d;
    // a slot counting locked reads is not taken: its count is what ends the asking
    // shortcut: with all 64 slots counting, the ring takes one anyway; with 65 or more counting lots the overflow lots evict
    // each other from that slot, so they get CL_COPY_BUSY as long as the locks last (extra reads only, nothing deleted).
    // Keep the count per row if that shows up
    ClCopyDone* d;
    int tries = 0;
    do d = &g_clCopyDone[g_clCopyDoneAt++ % 64];
    while (d->busy && ++tries < 64);
    const ClCopyDone n = {j.id, j.guid, j.gen, j.world, j.stamp, j.seal, 0};
    *d = n, *fresh = true;
    return d;
}
static void ClCopyAgain(const ClCopyJob& j) {  // pool thread; a slot reused meanwhile only costs one extra post
    for (ClCopyDone& d : g_clCopyDone)
        if (d.id == j.id && d.guid == j.guid && d.gen == j.gen && d.world == j.world) InterlockedExchange(&d.again, 1);
}
// mutant: ["a page just written posts no copy", "d->retryAt = 0;\n    ClCopyPost(j);", "d->retryAt = 0;"]
static void ClCopyNewPage(const ClCopyJob& j) {  // a page just written: whatever was known of this generation is gone
    bool fresh;
    ClCopyDone* d = ClCopySeen(j, &fresh);
    d->copy = d->busy = 0, d->retryAt = 0;
    ClCopyPost(j);
}
// mutant: ["a good page is replaced by its copy", "if (!why) {", "if (false) {"]
// mutant: ["a posted-again copy is not posted", "if (InterlockedExchange(&d->again, 0) || fresh) ClCopyPost(j);", "if (fresh) ClCopyPost(j);"]
// mutant: ["a locked page header writes the copy off", "const bool locked = bad && (ce || (!own && oe));", "const bool locked = bad && ce;"]
// mutant: ["a locked copy is written off", "const bool locked = bad && (ce || (!own && oe));", "const bool locked = bad && !own && oe;"]
// mutant: ["a missing copy is written off", "const bool missing = bad && !locked && !whole && (", "const bool missing = false && ("]
// mutant: ["a copy without its header is written off", "|| GetFileAttributesW(chdr) == INVALID_FILE_ATTRIBUTES);", ");"]
// mutant: ["no retry window", "d->retryAt = locked || missing ? GetTickCount64() + CL_COPY_RETRY_MS : 0;", "d->retryAt = 0;"]
// mutant: ["a copy that fails is loaded", "        if (bad) {\n            Log(", "        if (false) {\n            Log("]
// mutant: ["a locked copy is asked for without end", "d->busy && d->busy < CL_COPY_BUSY_MAX) ? CL_COPY_BUSY", "d->busy >= 0) ? CL_COPY_BUSY"]
// mutant: ["a slot counting locked reads is taken for another lot", "while (d->busy && ++tries < 64);", "while (d->busy && ++tries < 0);"]
// the page check's verdict `why` -> the file to load: a good page gets its copy queued (pages written earlier too); a bad one is
// read from the copy when that passes and carries the page's header, `page` then names the copy. CL_COPY_BUSY = ask again
static const char* ClPageOrCopy(const char* why, const ClCopyJob& j, wchar_t* page) {
    if (!g_clCopyOn) return why;
    bool fresh;
    ClCopyDone* d = ClCopySeen(j, &fresh);
    const bool pending = g_clCopyPending != 0;  // sampled before the reads: a job may be half-way through a rewrite
    if (!why) {
        d->copy = d->busy = 0;  // the page is good: an earlier verdict on its copy and the locked reads are dropped
        if (InterlockedExchange(&d->again, 0) || fresh) ClCopyPost(j);
        return why;
    }
    wchar_t copy[MAX_PATH], chdr[MAX_PATH];
    ClCopyName(j.page, copy), _snwprintf_s(chdr, MAX_PATH, _TRUNCATE, L"%s.hdr", copy);
    if (!d->copy && GetTickCount64() >= d->retryAt) {  // a good verdict is not kept: the copy can rot or vanish
        DWORD oe = 0, ce = 0;
        u8* own = ClPageHdrRead(j.page, &oe);
        u8 *h, *p;
        DWORD pn;
        const char* bad = ClPairRead(copy, j, &h, &p, &pn, &ce);
        const bool whole = h && p;
        if (!bad) bad = ClCopyProof(own, h, j.seal);
        // only files read whole (or empty) prove damage; a missing or locked one is read again later
        const bool locked = bad && (ce || (!own && oe));
        const bool missing = bad && !locked && !whole && (GetFileAttributesW(copy) == INVALID_FILE_ATTRIBUTES || GetFileAttributesW(chdr) == INVALID_FILE_ATTRIBUTES);
        free(own), free(h), free(p);
        d->busy = locked ? d->busy + 1 : 0;
        d->retryAt = locked || missing ? GetTickCount64() + CL_COPY_RETRY_MS : 0;
        d->copy = !bad || locked || missing || pending ? 0 : -1;  // nothing is written off while a job writes
        if (bad) {
            Log("clouded: recloud page-copy unusable lot=0x%016I64X gen=%lu: %s (page: %s)", j.id, j.gen, bad, why);
        } else {
            ClCopyJob r = j;
            r.renew = true, ClCopyPost(r);
            Log("clouded: recloud page-copy used lot=0x%016I64X gen=%lu: page %s; damaged file kept", j.id, j.gen, why);
            wcscpy_s(page, MAX_PATH, copy);
            return NULL;
        }
    }
    return pending || (!d->copy && d->busy && d->busy < CL_COPY_BUSY_MAX) ? CL_COPY_BUSY : why;
}
