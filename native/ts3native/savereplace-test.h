// Selftest of [SaveReplace] (savereplace.cpp, docs/2295): the hooks and stubs on real folders in the temp folder.
static wchar_t g_svxRoot[MAX_PATH];
static int g_svxCopies, g_svxOpens;
static DWORD g_svxBack, g_svxZero, g_svxSp;
static u8 g_svxFrame[0x3200];
static const wchar_t* const kSvxFiles[] = {L"1a5tf1l3.dat", L"Home.nhd", L"TravelDB.package"};
static const wchar_t* const kSvxDirs[] = {L"A.sims3", L"A.sims3.backup", L"A.sims3.new", L"A.sims3.old"};
static DWORD __fastcall SvxCopy(void*, void*, const wchar_t*, const wchar_t*, int) { return g_svxCopies++, 7; }
static DWORD __fastcall SvxOpen(void* self, void*, int one) { return g_svxOpens += self == (void*)0x1234 && one == 1, 0; }
static void __cdecl SvxFlush(const wchar_t* d) { assert(EndsWithI(d, L"\\A.sims3") && SvrFolder(d)); }
static void SvxPath(wchar_t (&p)[MAX_PATH], const wchar_t* dir, const wchar_t* file = NULL) {
    assert(file ? PathFmt(p, L"%s\\%s\\%s", g_svxRoot, dir, file) : PathFmt(p, L"%s\\%s", g_svxRoot, dir));
}
static void SvxWrite(const wchar_t* p, char what) {
    const HANDLE h = CreateFileW(p, GENERIC_WRITE, 0, NULL, CREATE_ALWAYS, 0, NULL);
    DWORD n;
    assert(h != INVALID_HANDLE_VALUE && WriteFile(h, &what, 1, &n, NULL) && CloseHandle(h));
}
static void SvxPut(const wchar_t* dir, char what) {  // a save: every file holds `what`
    wchar_t p[MAX_PATH];
    SvxPath(p, dir), CreateDirectoryW(p, NULL);
    for (const wchar_t* f : kSvxFiles) SvxPath(p, dir, f), SvxWrite(p, what);
}
static char SvxByte(const wchar_t* p) {
    const HANDLE h = CreateFileW(p, GENERIC_READ, FILE_SHARE_READ | FILE_SHARE_WRITE | FILE_SHARE_DELETE, NULL, OPEN_EXISTING, 0, NULL);
    char c = 0;
    DWORD n;
    if (h == INVALID_HANDLE_VALUE) return '-';
    ReadFile(h, &c, 1, &n, NULL), CloseHandle(h);
    return c;
}
static char SvxGet(const wchar_t* dir) {  // '-' = no folder, '?' = not whole, else what the save holds
    wchar_t p[MAX_PATH];
    SvxPath(p, dir);
    if (!SvrThere(p)) return '-';
    char c = 0;
    for (const wchar_t* f : kSvxFiles) {
        SvxPath(p, dir, f);
        const char x = SvxByte(p);
        if (x == '-' || (c && x != c)) return '?';
        c = x;
    }
    return c;
}
static bool SvxState(const char* want) {  // save, .backup, .new, .old
    char got[5] = {};
    for (int i = 0; i < 4; i++) got[i] = SvxGet(kSvxDirs[i]);
    if (strcmp(got, want)) printf("  save replace: have %s, want %s\n", got, want), fflush(stdout);
    return !strcmp(got, want);
}
static void SvxReset(char save = '2', char bak = '1') {
    wchar_t p[MAX_PATH];
    for (const wchar_t* d : kSvxDirs) SvxPath(p, d), RemoveTree(p);
    if (save) SvxPut(L"A.sims3", save);
    if (bak) SvxPut(L"A.sims3.backup", bak);
    SvxPut(L"CurrentGame.sims3", '3');
}
static DWORD SvxSave(bool backupStep = true) {
    wchar_t cur[MAX_PATH], save[MAX_PATH], bak[MAX_PATH];
    SvxPath(cur, L"CurrentGame.sims3"), SvxPath(save, L"A.sims3"), SvxPath(bak, L"A.sims3.backup");
    if (backupStep) assert(SvrBackupHook(NULL, NULL, save, bak, 0) == 1);
    return SvrCopyHook(NULL, NULL, cur, save, 0);
}
static HANDLE SvxHold(const wchar_t* dir, DWORD share) {
    wchar_t p[MAX_PATH];
    SvxPath(p, dir, L"Home.nhd");
    const HANDLE h = CreateFileW(p, GENERIC_READ, share, NULL, OPEN_EXISTING, 0, NULL);
    assert(h != INVALID_HANDLE_VALUE);
    return h;
}
#pragma warning(push)
#pragma warning(disable : 4740 4731)  // the jump back into the asm block is meant
static void SvxOpenRun() {  // the frame of 0xAB1030 on the real stack, the call at 0xAB1281 in it
    __asm {
        pushad
        mov g_svxSp, esp
        sub esp, 3200h
        mov esi, offset g_svxFrame
        mov edi, esp
        mov ecx, 0C80h
        cld
        rep movsd
        mov ecx, 1234h
        push 1
        call SvrOpenStub
        mov esp, g_svxSp
        popad
    }
}
static void SvxEndRun() {  // the same at 0xAB1319; g_svxBack: the result in edi
    __asm {
        pushad
        mov g_svxSp, esp
        sub esp, 3200h
        mov esi, offset g_svxFrame
        mov edi, esp
        mov ecx, 0C80h
        cld
        rep movsd
        mov edi, g_svxBack
        mov g_svxBack, 0FFFFh
        mov eax, offset back
        mov g_svrEndNext, eax
        jmp SvrEndStub
    back:
        setz al
        movzx eax, al
        mov g_svxZero, eax
        mov g_svxBack, edi
        mov esp, g_svxSp
        popad
    }
}
#pragma warning(pop)
static void SvxTrip(const wchar_t* nhd, char writes, DWORD result, bool travel) {
    memset(g_svxFrame, 0, sizeof(g_svxFrame));
    wcscpy_s((wchar_t*)(g_svxFrame + 0x1CF4), 520, nhd);
    g_svxFrame[0x315C] = travel;
    const int opens = g_svxOpens;
    SvxOpenRun();
    assert(g_svxOpens == opens + 1);
    if (writes) SvxWrite(nhd, writes);
    g_svxBack = result;
    SvxEndRun();
    assert(g_svxBack == result && g_svxZero == (travel ? 0u : 1u));
}
static void TestSaveReplace() {
    SaveReplaceCounters& c = ts3native_savereplace;
    const auto copy = g_svrCopyOrig;
    const auto flush = g_saveFlushOrig;
    const DWORD open = g_svrOpenOrig, next = g_svrEndNext;
    wchar_t tmp[MAX_PATH], p[MAX_PATH], q[MAX_PATH];
    QueryPerformanceFrequency(&g_qpf);
    assert(GetTempPathW(MAX_PATH, tmp) && PathFmt(g_svxRoot, L"%sts3svr-%lu", tmp, GetCurrentProcessId()));
    RemoveTree(g_svxRoot);
    assert(CreateDirectoryW(g_svxRoot, NULL));
    g_svrCopyOrig = SvxCopy, g_svrOpenOrig = (DWORD)(uintptr_t)SvxOpen, g_svrWait = 1, g_saveFlushOrig = SvxFlush;
    memset(&c, 0, sizeof(c));

    // the sites, on a copy: one wrong byte leaves all alone
    u8* const code = (u8*)VirtualAlloc(NULL, 4096, MEM_COMMIT | MEM_RESERVE, PAGE_EXECUTE_READWRITE);
    u8* at[SVR_SITES];
    for (int i = 0; i < SVR_SITES; i++) {
        SvrSite& s = g_svrSites[i];
        if (s.was[0] == 0xE8) *(DWORD*)(s.was + 1) = s.target - s.site - 5;
        memcpy(at[i] = code + 32 * i, s.was, s.n);
    }
    at[5][13] = 0x55;
    assert(!SvrApply(at) && !memcmp(at[0], g_svrSites[0].was, 5) && at[2][0] == 0x74);
    at[5][13] = 0xCC;
    assert(SvrApply(at) && at[2][0] == 0x90 && at[4][0] == 0xE9);
    // the mark, run: push esi; mov esi, ecx; the site, which ends with pop esi; ret
    u8 lsm[0x20];
    memcpy(code + 512, "\x56\x8B\xF1", 3), memcpy(code + 515, at[5], 14);
    memset(lsm, 0x7E, sizeof(lsm)), lsm[0x1D] = 1;
    assert((((DWORD(__fastcall*)(void*))(code + 512))(lsm) & 0xFF) == 1 && !lsm[0x1C] && !lsm[0x1D] && lsm[0x1E] == 1 && lsm[0x1F] == 0x7E);
    VirtualFree(code, 0, MEM_RELEASE);

    // good saves
    SvxReset(0, 0);
    assert(SvxSave() == 1 && SvxState("3---"));
    SvxReset('2', 0);
    assert(SvxSave() == 1 && SvxState("32--"));
    SvxReset();
    assert(SvxSave() == 1 && SvxState("32--") && c.saves == 3 && !c.failed && !g_svxCopies);
    SvxReset();
    assert(SvxSave(false) == 1 && SvxState("31--"));  // the backup step did not run (somebody keeps .backup): it stays
    SvxReset(), SvxPath(p, L"A.sims3", L"Home.nhd"), DeleteFileW(p);
    assert(SvxSave() == 1 && SvxState("31--"));  // a half deleted save does not become the backup
    SvxReset(0), SvxPut(L"A.sims3.new", '9'), SvxPut(L"A.sims3.old", '9');
    assert(SvxSave() == 1 && SvxState("31--"));  // the process ended between two renames last time

    // forced failures: 1 copy, 2 .backup -> .old, 3 save -> .backup, 4 .new -> save
    for (LONG f = 1; f <= 4; f++) {
        SvxReset(), c.fail = f;
        assert(SvxSave() == 0 && SvxState("21--") && !c.fail && c.failed == f);
        assert(SvxSave() == 1 && SvxState("32--"));  // pressed again
    }
    SvxReset(), c.fail = 4 | 8;
    assert(SvxSave() == 0 && SvxState("-231"));  // no way back: three whole ones, none under the save's name
    // real ones: a file held without delete sharing in the old save, in the backup, in the working copy
    SvxReset();
    HANDLE h = SvxHold(L"A.sims3", FILE_SHARE_READ);
    assert(SvxSave() == 0 && SvxState("21--") && SvxSave() == 0 && SvxState("21--"));
    CloseHandle(h);
    h = SvxHold(L"A.sims3.backup", FILE_SHARE_READ);
    assert(SvxSave() == 0 && SvxState("21--"));
    CloseHandle(h);
    h = SvxHold(L"CurrentGame.sims3", 0);
    assert(SvxSave() == 0 && SvxState("21--"));
    CloseHandle(h);
    // a program that allows deleting stops the rename of the folder, not the save
    h = SvxHold(L"A.sims3", FILE_SHARE_READ | FILE_SHARE_WRITE | FILE_SHARE_DELETE);
    assert(SvxSave() == 1 && SvxState("32--"));
    CloseHandle(h);
    // EA's way for its .bad copy
    SvxPath(p, L"CurrentGame.sims3"), SvxPath(q, L"A.sims3.bad");
    assert(SvrCopyHook(NULL, NULL, p, q, 0) == 7 && g_svxCopies == 1);

    // the travel save
    SvxReset(), SvxPath(p, L"CurrentGame.sims3", L"Home.nhd"), SvxPath(q, L"CurrentGame.sims3.old");
    SvxTrip(p, '4', 0, true);
    assert(SvxByte(p) == '4' && !SvrThere(q) && c.trips == 1 && !c.tripsBack);
    SvxTrip(p, '5', 12, true);
    assert(SvxByte(p) == '4' && !SvrThere(q) && c.trips == 2 && c.tripsBack == 1);
    SvxTrip(p, 0, 15, true);  // the open failed: no new file
    assert(SvxByte(p) == '4' && !SvrThere(q) && c.tripsBack == 2);
    SvxTrip(p, '6', 12, false);  // not a travel save
    assert(SvxByte(p) == '6' && c.trips == 3);
    h = SvxHold(L"CurrentGame.sims3", FILE_SHARE_READ);
    SvxTrip(p, 0, 15, true);  // in use: it cannot be moved and stays
    assert(SvxByte(p) == '6' && !SvrThere(q) && c.trips == 3);
    CloseHandle(h);
    DeleteFileW(p), SvxTrip(p, '8', 12, true);  // never saved before
    assert(SvxByte(p) == '8' && c.trips == 3);

    assert(RemoveTree(g_svxRoot));
    memset(&c, 0, sizeof(c));
    g_svrCopyOrig = copy, g_saveFlushOrig = flush, g_svrOpenOrig = open, g_svrEndNext = next, g_svrWait = 500;
    printf("save replace ok\n");
}
