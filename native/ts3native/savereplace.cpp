// [SaveReplace] (2027-01-01): a save that fails half way leaves a whole save on the disk. docs/2295.
//
// 1. LoadSaveManager_Save 0xAB1030 replaces a save with two folder copies by 0xAAFC50, which deletes the target first: the old save to
//    .backup (call 0xAB101C in 0xAB0F80), the working copy to <name>.sims3 (call 0xAB0F5D in 0xAB0E80). Here the working copy goes to
//    <name>.sims3.new, and only when it is whole the folders change their names: .backup -> .old, save -> .backup, .new -> save, .old
//    deleted. The backup step then only notes that .backup may be replaced. It now runs for every old save: EA skips it when the current
//    world is not in the old save yet (je at 0xAB1342).
// 2. A travel save empties the home world's .nhd in CurrentGame.sims3 and writes it anew (open at 0xAB1293). The old file is moved beside
//    the folder before (0xAB1281) and comes back when the save ends with an error (0xAB1319).
// 3. 0xAAF450 sets "the save folder is bad" (+0x1D) when CurrentGame.sims3 cannot be emptied; a later success did not take it back.
static const DWORD SVR_COPY_SITE = TS3A(0x00AB0F5D), SVR_BACKUP_SITE = TS3A(0x00AB101C), SVR_COPY = TS3A(0x00AAFC50);
static const DWORD SVR_GATE_SITE = TS3A(0x00AB1342), SVR_OPEN_SITE = TS3A(0x00AB1281), SVR_OPEN = TS3A(0x005169D0);
static const DWORD SVR_END_SITE = TS3A(0x00AB1319), SVR_END_NEXT = TS3A(0x00AB1321), SVR_MARK_SITE = TS3A(0x00AAF49C);
typedef DWORD(__fastcall* SvrCopyFn)(void* lsm, void* edx, const wchar_t* src, const wchar_t* dst, int files);  // ret 0Ch; EA's path type is a plain buffer
static SvrCopyFn g_svrCopyOrig = (SvrCopyFn)(uintptr_t)SVR_COPY;
static DWORD g_svrOpenOrig = SVR_OPEN, g_svrEndNext = SVR_END_NEXT;  // variables for the selftest
struct SaveReplaceCounters {
    volatile LONG fail;  // test, for one save: 1 the copy breaks off, 2 / 3 / 4 the rename of .backup / the old save / .new fails; + 8 the way back too
    LONG saves, failed, backupDropped, trips, tripsBack, lastCopyMs, lastSwapMs;
};
extern "C" __declspec(dllexport) SaveReplaceCounters ts3native_savereplace = {};
static DWORD g_svrWait = 500;  // as 0xAAFC50: 10 tries, this far apart
static bool g_svrRotate;       // the backup step ran: the old save may take the place of .backup
static wchar_t g_svrTrip[MAX_PATH], g_svrTripOld[MAX_PATH];  // the home world's file and where the old one waits; "" = none

static bool SvrThere(const wchar_t* p) { return GetFileAttributesW(p) != INVALID_FILE_ATTRIBUTES; }
static bool SvrFolder(const wchar_t* p) {
    const DWORD a = GetFileAttributesW(p);
    return a != INVALID_FILE_ATTRIBUTES && a & FILE_ATTRIBUTE_DIRECTORY;
}
static bool SvrGone(const wchar_t* p) {
    for (int i = 0; SvrThere(p); i++) {
        if (i == 10) return false;
        if (i) Sleep(g_svrWait);
        if (SvrFolder(p)) RemoveTree(p);
        else SetFileAttributesW(p, FILE_ATTRIBUTE_NORMAL), DeleteFileW(p);
    }
    return true;
}
// Windows refuses to rename a folder while a file in it is open, even by a program that allows deleting (cloud sync). Its files can be
// moved one by one then. When one cannot, all go back.
static bool SvrMoveFiles(const wchar_t* from, const wchar_t* to) {
    wchar_t pat[MAX_PATH], a[MAX_PATH], b[MAX_PATH];
    if (!SvrFolder(from) || !CreateDirectoryW(to, NULL)) return false;
    bool ok = true;
    for (int back = 0; back < 2; back++) {
        const wchar_t *src = back ? to : from, *dst = back ? from : to;
        WIN32_FIND_DATAW fd = {};
        const HANDLE h = Join(pat, src, L"*") ? FindFirstFileW(pat, &fd) : INVALID_HANDLE_VALUE;
        if (h == INVALID_HANDLE_VALUE) ok = false;
        else {
            do {
                if (IsDots(fd.cFileName)) continue;
                if (!Join(a, src, fd.cFileName) || !Join(b, dst, fd.cFileName) || !MoveFileExW(a, b, 0)) ok = false;
            } while ((ok || back) && FindNextFileW(h, &fd));
            FindClose(h);
        }
        if (RemoveDirectoryW(src) && ok) return true;  // fails too when a file was missed
        ok = false;
    }
    if (SvrThere(to)) Log("save replace: WARNING, %ls is split: a part of its files is in %ls", Tail(from), Tail(to));
    return false;
}
static bool SvrMove(const wchar_t* from, const wchar_t* to, bool fail = false) {
    DWORD err = 0;
    for (int i = 0; i < 10 && !fail; i++) {
        if (i) Sleep(g_svrWait);
        if (MoveFileExW(from, to, 0)) return true;
        err = GetLastError();
        if (SvrMoveFiles(from, to)) return true;
    }
    Log("save replace: %ls cannot be renamed to %ls (err %lu)", Tail(from), Tail(to), err);
    return false;
}
static bool SvrHasWorld(const wchar_t* dir) {  // a folder left half deleted by EA's code must not become the backup
    wchar_t pat[MAX_PATH];
    WIN32_FIND_DATAW fd = {};
    const HANDLE h = Join(pat, dir, L"*.nhd") ? FindFirstFileW(pat, &fd) : INVALID_HANDLE_VALUE;
    if (h == INVALID_HANDLE_VALUE) return false;
    bool yes = false;
    do yes = fd.nFileSizeLow || fd.nFileSizeHigh;
    while (!yes && FindNextFileW(h, &fd));
    FindClose(h);
    return yes;
}
struct SvrNames { wchar_t save[MAX_PATH], neu[MAX_PATH], bak[MAX_PATH], old[MAX_PATH]; };
// False = EA's way: names too long, EA's own .bad copy, a save from before saves were folders
static bool SvrPaths(const wchar_t* save, SvrNames* n) {
    return wcsnlen(save, MAX_PATH) < 248 - 7 && EndsWithI(save, L".sims3") && (!SvrThere(save) || SvrFolder(save)) && PathFmt(n->save, L"%s", save) &&
           PathFmt(n->neu, L"%s.new", save) && PathFmt(n->bak, L"%s.backup", save) && PathFmt(n->old, L"%s.old", save);
}

static DWORD __fastcall SvrBackupHook(void* lsm, void*, const wchar_t* src, const wchar_t* dst, int files) {
    static SvrNames n;  // 2 KB, the saving thread only
    g_svrRotate = false;
    if (!SvrFolder(src)) return 1;  // EA does not come here without an old save
    if (!SvrPaths(src, &n)) return g_svrCopyOrig(lsm, NULL, src, dst, files);
    g_svrRotate = SvrHasWorld(src);
    return 1;
}

static bool SvrReplace(const wchar_t* cur, const SvrNames& n, bool rotate, LONG fail) {
    SaveReplaceCounters& c = ts3native_savereplace;
    LARGE_INTEGER t;
    QueryPerformanceCounter(&t);
    if (!SvrGone(n.neu) || !SvrGone(n.old)) return Log("save replace: %ls or .old of an earlier save cannot be deleted", Tail(n.neu)), false;
    // EA deletes before it copies, so it needs room for one save less. Without that room .backup goes first, as with EA; the save itself is whole.
    u64 h, need = 0, had = 0;
    ULARGE_INTEGER room;
    wchar_t saves[MAX_PATH];
    WCpy(saves, n.save), CutLast(saves);
    if (rotate && SvrFolder(n.bak) && TreeHashOf(cur, &h, &need) && TreeHashOf(n.bak, &h, &had) && GetDiskFreeSpaceExW(saves, &room, NULL, NULL) &&
        room.QuadPart < need && room.QuadPart + had >= need) {
        c.backupDropped++;
        Log("save replace: only %lu MB free, the backup is deleted first", (DWORD)(room.QuadPart >> 20));
        if (!SvrGone(n.bak)) return false;
    }
    if (!CopyTree(cur, n.neu, false) || (fail & 7) == 1) {
        Log("save replace: the new save could not be copied (err %lu), the old one stays", GetLastError());
        return SvrGone(n.neu), false;
    }
    c.lastCopyMs = UsSince(t) / 1000;
    QueryPerformanceCounter(&t);
    const bool hadSave = SvrThere(n.save), hadBak = hadSave && rotate && SvrThere(n.bak);
    const wchar_t* aside = rotate ? n.bak : n.old;
    if (hadBak && !SvrMove(n.bak, n.old, (fail & 7) == 2)) return SvrGone(n.neu), false;
    if (hadSave && !SvrMove(n.save, aside, (fail & 7) == 3)) {
        if (hadBak) SvrMove(n.old, n.bak);
        return SvrGone(n.neu), false;
    }
    if (!SvrMove(n.neu, n.save, (fail & 7) == 4)) {
        if (hadSave && !SvrMove(aside, n.save, (fail & 8) != 0)) {
            Log("save replace: WARNING, there is no %ls now: the new save is %ls, the one before is %ls", Tail(n.save), Tail(n.neu), Tail(aside));
            return false;
        }
        if (hadBak) SvrMove(n.old, n.bak);
        return SvrGone(n.neu), false;
    }
    SaveFlushHook(n.save);  // now, or after the save on the worker of [SaveFlush]; the old save was flushed when it was made
    if (!SvrGone(n.old)) Log("save replace: %ls cannot be deleted now, the next save tries again", Tail(n.old));
    c.lastSwapMs = UsSince(t) / 1000;
    Log("save replace: %ls: copied in %ld ms, names changed in %ld ms%s", Tail(n.save), c.lastCopyMs, c.lastSwapMs,
        !hadSave ? "" : rotate ? ", the old save is the backup" : ", the backup was left as it is");
    return true;
}
static DWORD __fastcall SvrCopyHook(void* lsm, void*, const wchar_t* src, const wchar_t* dst, int files) {
    static SvrNames n;
    SaveReplaceCounters& c = ts3native_savereplace;
    const bool rotate = g_svrRotate;
    g_svrRotate = false;
    if (!SvrPaths(dst, &n)) return g_svrCopyOrig(lsm, NULL, src, dst, files);
    const bool ok = SvrReplace(src, n, rotate, InterlockedExchange(&c.fail, 0));
    ok ? c.saves++ : c.failed++;
    return ok;  // 0: EA's error 16, and it copies the working copy to <name>.sims3.bad
}

// --- the travel save ---
static void __cdecl SvrTripStart(const wchar_t* nhd) {
    g_svrTrip[0] = 0;
    if (wcsnlen(nhd, MAX_PATH) >= MAX_PATH - 8 || !EndsWithI(nhd, L".nhd") || !SvrThere(nhd)) return;  // never saved: nothing to keep
    wchar_t dir[MAX_PATH];
    WCpy(dir, nhd), CutLast(dir);
    PathFmt(g_svrTripOld, L"%s.old", dir);  // CurrentGame.sims3.old, beside the folder: no save copies it
    CutLast(dir);
    WIN32_FILE_ATTRIBUTE_DATA a;
    ULARGE_INTEGER room;
    // no room for both files: the move would make a save fail that works in EA's way
    const bool two = SvrGone(g_svrTripOld) && GetFileAttributesExW(nhd, GetFileExInfoStandard, &a) && GetDiskFreeSpaceExW(dir, &room, NULL, NULL) &&
                     room.QuadPart >= (((u64)a.nFileSizeHigh << 32) | a.nFileSizeLow);
    if (two && MoveFileExW(nhd, g_svrTripOld, 0)) {
        WCpy(g_svrTrip, nhd);
        ts3native_savereplace.trips++;
    } else Log("save replace: travel save, %ls is written over in place (%s, err %lu)", Tail(nhd), two ? "it is in use" : "no room for two", GetLastError());
}
static void __cdecl SvrTripEnd(DWORD result) {
    if (!g_svrTrip[0]) return;
    if (!result) SvrGone(g_svrTripOld);
    else {
        const bool ok = SvrGone(g_svrTrip) && SvrMove(g_svrTripOld, g_svrTrip);
        ts3native_savereplace.tripsBack += ok;
        Log("save replace: the travel save ended with %lu, %ls %s", result, Tail(g_svrTrip), ok ? "is the one from before again" : "could NOT be put back");
    }
    g_svrTrip[0] = 0;
}
static __declspec(naked) void SvrOpenStub() {  // in place of the call to 0x5169D0 (thiscall, one argument): the caller's esp is 8 higher
    __asm {
        cmp byte ptr [esp + 3164h], 0
        je go
        push ecx
        lea eax, [esp + 1D00h]
        push eax
        call SvrTripStart
        add esp, 4
        pop ecx
    go:
        jmp dword ptr [g_svrOpenOrig]
    }
}
static __declspec(naked) void SvrEndStub() {  // edi = the result; the jne after the site reads the flags
    __asm {
        cmp byte ptr [esp + 315Ch], 0
        je go
        pushad
        push edi
        call SvrTripEnd
        add esp, 4
        popad
        cmp byte ptr [esp + 315Ch], 0
    go:
        jmp dword ptr [g_svrEndNext]
    }
}

struct SvrSite { DWORD site; int n; u8 was[16], now[16]; DWORD target; void* hook; };  // target: of EA's call; hook: where ours goes
static SvrSite g_svrSites[] = {
    {SVR_COPY_SITE, 5, {0xE8}, {0xE8}, SVR_COPY, (void*)SvrCopyHook},
    {SVR_BACKUP_SITE, 5, {0xE8}, {0xE8}, SVR_COPY, (void*)SvrBackupHook},
    {SVR_GATE_SITE, 2, {0x74, 0x13}, {0x90, 0x90}},
    {SVR_OPEN_SITE, 5, {0xE8}, {0xE8}, SVR_OPEN, (void*)SvrOpenStub},
    {SVR_END_SITE, 8, {0x80, 0xBC, 0x24, 0x5C, 0x31, 0, 0, 0}, {0xE9, 0, 0, 0, 0, 0x90, 0x90, 0x90}, 0, (void*)SvrEndStub},
    // mov byte [esi+1Ch], 0 becomes mov word: +1Dh too. Two bytes longer, into the padding after the ret
    {SVR_MARK_SITE, 14, {0xC6, 0x46, 0x1C, 0, 0xC6, 0x46, 0x1E, 1, 0xB0, 1, 0x5E, 0xC3, 0xCC, 0xCC}, {0x66, 0xC7, 0x46, 0x1C, 0, 0, 0xC6, 0x46, 0x1E, 1, 0xB0, 1, 0x5E, 0xC3}},
};
static const int SVR_SITES = sizeof(g_svrSites) / sizeof(g_svrSites[0]);
static bool SvrApply(u8* const* at) {
    for (int i = 0; i < SVR_SITES; i++) {
        SvrSite& s = g_svrSites[i];
        if (s.was[0] == 0xE8) *(DWORD*)(s.was + 1) = s.target - s.site - 5;
        if (s.hook) *(DWORD*)(s.now + 1) = (DWORD)(uintptr_t)s.hook - (DWORD)(uintptr_t)at[i] - 5;
        if (!Matches(at[i], s.was, s.n)) return Log("SKIP save replace: other code at 0x%08X, nothing written", s.site), false;
    }
    for (int i = 0; i < SVR_SITES; i++)
        if (!Write(at[i], g_svrSites[i].now, g_svrSites[i].n)) {
            Log("FAIL save replace: VirtualProtect at 0x%08X (err %lu)", g_svrSites[i].site, GetLastError());
            while (i--) Write(at[i], g_svrSites[i].was, g_svrSites[i].n);
            return false;
        }
    return Log("OK   save replace: %d sites", SVR_SITES), true;
}
static void InstallSaveReplace(const wchar_t* ini) {
    u8* at[SVR_SITES];
    for (int i = 0; i < SVR_SITES; i++)
        if (!(at[i] = (u8*)(uintptr_t)g_svrSites[i].site)) return;
    if (!GetPrivateProfileIntW(L"SaveReplace", L"Enabled", 1, ini)) return;
    QueryPerformanceFrequency(&g_qpf);
    g_svrOn = SvrApply(at);
}
