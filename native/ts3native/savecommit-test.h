// Selftest of [SaveCommit] (savecommit.cpp, docs/2095): the real stub on a copy of the site, with a package whose commit really writes to a file.
static DWORD g_scxOut, g_scxResult, g_scxCount, g_scxSp;
static u8* g_scxSite;
static bool g_scxIndex;  // the stand-in commit cannot build its index
static __declspec(naked) void ScxOk() { __asm { mov g_scxOut, 1 } __asm { mov g_scxResult, edi } __asm { jmp dword ptr [g_scxSp] } }
static __declspec(naked) void ScxFailed() { __asm { mov g_scxOut, 2 } __asm { mov g_scxResult, edi } __asm { mov g_scxCount, ecx } __asm { jmp dword ptr [g_scxSp] } }
static void __fastcall ScxCommit(u8* pkg) {  // as 0x4A8500: write, keep the error in the stream, close, no answer
    DWORD done = 0;
    if (g_scxIndex) return;
    if (!WriteFile(*(HANDLE*)(pkg + 0x38), "index", 5, &done, NULL)) *(DWORD*)(pkg + 0x258) = GetLastError();
    pkg[0x2D8] = 0;
    CloseHandle(*(HANDLE*)(pkg + 0x38));
}
#pragma warning(push)
#pragma warning(disable : 4740 4731)  // the jump back into the asm block is meant
static DWORD ScxRun(void* pkg, void* manager, DWORD result) {
    DWORD before = 0, after = 0;
    g_scxOut = g_scxResult = g_scxCount = 0;
    __asm {
        pushad
        mov edi, result
        mov esi, pkg
        mov ecx, manager
        mov before, esp
        mov eax, offset back
        mov g_scxSp, eax
        mov ebx, ecx
        jmp dword ptr [g_scxSite]
    back:
        mov after, esp
        popad
    }
    assert(before == after);
    return g_scxOut;
}
#pragma warning(pop)
static void TestSaveCommit() {
    SaveCommitCounters& c = ts3native_savecommit;
    const DWORD ok = g_scmOk, failed = g_scmFailed;
    assert(!ok || (ok == SCM_SITE + 6 + SCM_WAS[5] && failed == SCM_SITE + 9));  // the jump of the game's code, and the code after the site
    u8* const code = (u8*)VirtualAlloc(NULL, 4096, MEM_COMMIT | MEM_RESERVE, PAGE_EXECUTE_READWRITE);
    memcpy(code, SCM_WAS, 9), code[8] ^= 1;
    assert(!ScmApply(code) && code[0] == 0xFF);  // other code: left alone
    memcpy(code, SCM_WAS, 9);
    assert(ScmApply(code) && code[0] == 0xE9 && code[8] == 0x90);
    g_scxSite = code, g_scmOk = (DWORD)(uintptr_t)ScxOk, g_scmFailed = (DWORD)(uintptr_t)ScxFailed;

    wchar_t dir[MAX_PATH], path[MAX_PATH];
    assert(GetTempPathW(MAX_PATH, dir) && GetTempFileNameW(dir, L"scm", 0, path));
    static u8 pkg[0x400];
    static void* vt[8];
    DWORD manager[8] = {};
    vt[7] = (void*)ScxCommit, manager[6] = 0x77;
    const auto save = [&](bool breakIt, DWORD result) {
        if (breakIt) c.mode |= 2;
        memset(pkg, 0, sizeof(pkg));
        *(void**)pkg = vt, *(u8**)(pkg + 0x260) = pkg + 0x34, pkg[0x2D8] = 1;
        *(HANDLE*)(pkg + 0x38) = CreateFileW(path, GENERIC_READ | GENERIC_WRITE, 0, NULL, CREATE_ALWAYS, 0, NULL);
        return ScxRun(pkg, manager, result);
    };
    const auto size = [&]() {  // also proves that no handle stays open: the file is not shared
        const HANDLE h = CreateFileW(path, GENERIC_READ, 0, NULL, OPEN_EXISTING, 0, NULL);
        assert(h != INVALID_HANDLE_VALUE);
        const DWORD n = GetFileSize(h, NULL);
        CloseHandle(h);
        return n;
    };
    memset(&c, 0, sizeof(c)), c.mode = 1;
    assert(save(false, 0) == 1 && g_scxResult == 0 && size() == 5 && !c.broken);  // a good save goes on
    assert(save(false, 13) == 2 && g_scxResult == 13 && g_scxCount == 0x77);     // an error from before stays that error
    assert(save(true, 0) == 2 && g_scxResult == 12 && g_scxCount == 0x77 && size() == 0 && c.lastIo == ERROR_ACCESS_DENIED && c.stopped == 1);
    assert(save(false, 0) == 1 && size() == 5);                                    // only that one save
    c.mode = 0;
    assert(save(true, 0) == 1 && g_scxResult == 0 && size() == 0 && c.broken == 2 && c.stopped == 1);  // EA: nothing written, "saved"
    c.mode = 1, g_scxIndex = true;
    assert(save(false, 0) == 2 && g_scxResult == 12 && c.lastIo == 0 && c.lastIndex == 1);  // the index could not be built
    CloseHandle(*(HANDLE*)(pkg + 0x38));
    g_scxIndex = false;
    DeleteFileW(path);
    memset(&c, 0, sizeof(c));
    g_scmOk = ok, g_scmFailed = failed;
    VirtualFree(code, 0, MEM_RELEASE);
}
