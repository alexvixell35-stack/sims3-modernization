// [SaveCommit] (2026-12-27, EA-176): a save whose file was not written to the end does not replace the good one. docs/2095.
//
// LoadSaveManager_Save 0xAB1030 writes the world into CurrentGame.sims3 (0xAAC110) and then commits the package (0xAB12C1, slot 7 of its
// vtable 0xFB2600: 0x4A8500). The commit stores the records that are still open and the index. The answer of every step is dropped: that
// of a record in 0x4A7910, that of the index at 0x4A8528, that of the commit at 0xAB12C3. So with a full disk the save goes on as if all
// was well: the old save becomes the backup and the broken file takes its place. [disassembly]
// Fix: after the commit, look at the file stream inside the package. WriteFile's error stays in it until the next open (+0x224, set at
// 0x4DB8D3). And the mark "index not written" (+0x2D8) must be off. If not, the save ends with EA's own error 12 (kWorldFileSaveFailure),
// before the old save is touched. Log "save commit:".
static const DWORD SCM_SITE = TS3A(0x00AB12C1);
static DWORD g_scmOk = TS3A(0x00AB12F6), g_scmFailed = TS3A(0x00AB12CA);  // where the game goes on; variables for the selftest
static const u8 SCM_WAS[9] = {0xFF, 0xD0, 0x85, 0xFF, 0x74, 0x2F, 0x8B, 0x4B, 0x18};  // call eax; test edi, edi; je 0xAB12F6; mov ecx, [ebx+18h]
struct SaveCommitCounters {
    volatile LONG mode;  // 1 = on; + 2 = test, for one save: the commit gets a file handle that may not write
    LONG commits, broken, stopped, lastIo, lastIndex;
};
extern "C" __declspec(dllexport) SaveCommitCounters ts3native_savecommit = {};

static DWORD __cdecl ScmCommit(u8* pkg, DWORD err) {
    SaveCommitCounters& c = ts3native_savecommit;
    HANDLE& file = *(HANDLE*)(pkg + 0x38);
    HANDLE full = NULL, reader = NULL;
    if (c.mode & 2 && DuplicateHandle(GetCurrentProcess(), file, GetCurrentProcess(), &reader, GENERIC_READ, FALSE, 0))
        full = file, file = reader;
    c.mode &= 1;
    const bool own = *(u8**)(pkg + 0x260) == pkg + 0x34;  // its own file stream, not one from outside
    (*(void(__fastcall***)(void*))pkg)[7](pkg);
    if (full) CloseHandle(full);
    c.commits++;
    c.lastIo = own ? *(const LONG*)(pkg + 0x258) : 0;
    c.lastIndex = pkg[0x2D8];
    if (err || !(c.lastIo || c.lastIndex)) return err;
    c.broken++;
    Log("save commit: the save file is not complete (Windows error %ld, index %s)%s", c.lastIo, c.lastIndex ? "not written" : "written",
        c.mode ? ": the save ends with error 12, the old one stays" : "; switch off, the game goes on");
    if (!c.mode) return err;
    c.stopped++;
    return 12;
}
static __declspec(naked) void ScmStub() {  // esi = the package, edi = the result so far, ebx = the LoadSaveManager
    __asm {
        push edi
        push esi
        call ScmCommit
        add esp, 8
        mov edi, eax
        test edi, edi
        jne failed
        jmp dword ptr [g_scmOk]
    failed:
        mov ecx, [ebx + 18h]
        jmp dword ptr [g_scmFailed]
    }
}
static bool ScmApply(u8* at) {
    if (!Matches(at, SCM_WAS, sizeof(SCM_WAS))) return Log("SKIP save commit: other code at 0x%08X, nothing written", SCM_SITE), false;
    u8 now[sizeof(SCM_WAS)];
    memset(now, 0x90, sizeof(now)), now[0] = 0xE9;
    *(DWORD*)(now + 1) = (DWORD)(uintptr_t)ScmStub - (DWORD)(uintptr_t)at - 5;
    if (!Write(at, now, sizeof(now))) return Log("FAIL save commit: VirtualProtect at 0x%08X (err %lu)", SCM_SITE, GetLastError()), false;
    return Log("OK   save commit at 0x%08X", SCM_SITE), true;
}
static void InstallSaveCommit(const wchar_t* ini) {
    const int on = GetPrivateProfileIntW(L"SaveCommit", L"Enabled", 1, ini);  // 2 = installed, switch off
    if (on && SCM_SITE && ScmApply((u8*)(uintptr_t)SCM_SITE)) ts3native_savecommit.mode = on == 1;
}
