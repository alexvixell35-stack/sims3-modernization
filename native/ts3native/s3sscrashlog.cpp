// Included after s3sscompat.cpp (kS3cBuggy: the known S3SS 1.6.3 file sha256 rows). Own ini section, so its unresolved EA / retail
// address (0x4D7550) leaves [S3SSCompat] StaleWriteGuard on there (tools/ea-ini.ts zeroes a section by its source files).
// [S3SSCrashLog] (docs/980, default 0): S3SS 1.6.3 ExpandedCrashLogs calls EA's crash-log writeLine (writer vtable +0x20,
// Steam 0x4D7550: thiscall (text, bool newline), `ret 8` [verified disassembly]) with one argument at its three call sites in
// WriteS3SSSectionsInCrashLog (S3SS+0x4E320). Each call pops 4 bytes too many; the function's epilogue then restores esi from the
// wrong slot (esi = 0x4D7550, ebx = 0x4D7500: the saved writeLine / openSection pointers) and HookedEndOfExceptionReportSections
// faults at S3SS+0x4E313 reading [esi]+0x14 (eax 0x8BF18B56 = the bytes at 0x4D7550) [verified: 35 harness logs, registers
// identical]. It runs only inside EA's unhandled-exception filter, after the real crash, so it causes no crash: it hides the
// real fault behind an S3SS line and kills the filter before EA's minidump (same bug as S3SS PR #77, not merged as of 1.6.3).
// Fix without touching S3SS memory: a 7-byte detour on EA's writeLine entry. A call whose return address is one of the three S3SS
// sites (sha256 of the known 1.6.3 builds + `call eax` bytes before each) gets the missing `newline = 1` argument inserted
// under the text, so `ret 8` balances; every other caller runs EA's bytes unchanged. Off: nothing written.
static const DWORD kS3cWlRet[3] = {0x4E37A, 0x4E3C5, 0x4E401};  // S3SS 1.6.3: return addresses after `call eax` (FF D0) to writeLine
static const u8 kS3cWlPro[] = {0x56, 0x8B, 0xF1, 0x8B, 0x4C, 0x24, 0x08};  // 0x4D7550: push esi; mov esi,ecx; mov ecx,[esp+8]
static DWORD g_s3cWlRet[3];
static DWORD g_s3cWlCont;  // 0x4D7557
static volatile LONG g_s3cWlFix;
static __declspec(naked) void S3cWlThunk() {
    __asm {
        mov eax, [esp]
        cmp eax, g_s3cWlRet[0]
        je fix
        cmp eax, g_s3cWlRet[4]
        je fix
        cmp eax, g_s3cWlRet[8]
        je fix
    orig:
        push esi
        mov esi, ecx
        mov ecx, [esp + 8]
        jmp dword ptr [g_s3cWlCont]
    fix:
        lock inc g_s3cWlFix
        pop eax                 // return address
        pop edx                 // text
        push 1                  // newline, as EA's own section lines
        push edx
        push eax
        jmp orig
    }
}

static bool S3cWlInstall(u8* base, const char* sha, u8* wl) {
    bool known = false;
    for (const S3cBuild& k : kS3cBuggy)
        known |= !_stricmp(sha, k.sha);
    if (!known) {
        Log("s3ss crash log stand aside (S3SS %.8s not in the known-buggy list)", sha);
        return false;
    }
    static const u8 kCallEax[] = {0xFF, 0xD0};
    for (DWORD r : kS3cWlRet)
        if (!Matches(base + r - 2, kCallEax, 2)) {
            Log("s3ss crash log stand aside (S3SS sha %.8s: no `call eax` before +0x%lX)", sha, r);
            return false;
        }
    if (!Matches(wl, kS3cWlPro, sizeof(kS3cWlPro))) {
        Log("s3ss crash log stand aside (EA writeLine 0x%08lX bytes differ: another hook or another exe)", (DWORD)(uintptr_t)wl);
        return false;
    }
    for (int i = 0; i < 3; i++) g_s3cWlRet[i] = (DWORD)(uintptr_t)base + kS3cWlRet[i];
    g_s3cWlCont = (DWORD)(uintptr_t)wl + sizeof(kS3cWlPro);
    u8 jmp[sizeof(kS3cWlPro)] = {0xE9, 0, 0, 0, 0, 0x90, 0x90};
    const DWORD rel = (DWORD)(uintptr_t)S3cWlThunk - (DWORD)(uintptr_t)(wl + 5);
    memcpy(jmp + 1, &rel, 4);
    if (!Write(wl, jmp, sizeof(jmp))) {
        Log("s3ss crash log stand aside (VirtualProtect failed, err %lu)", GetLastError());
        return false;
    }
    Log("s3ss crash log on (S3SS 1.6.3 sha %.8s): EA writeLine 0x%08lX detoured; the 3 ExpandedCrashLogs calls "
        "(S3SS+0x4E37A/+0x4E3C5/+0x4E401) get the missing newline argument, so EA's crash handler survives to its minidump; "
        "other callers unchanged", sha, (DWORD)(uintptr_t)wl);
    return true;
}

// DllMain, after ApplyS3ssCompat. S3SS loads before us (UAL file-name order); EA's writeLine is ours to detour at any time.
static bool ApplyS3ssCrashLog(const wchar_t* ini) {
    if (GetPrivateProfileIntW(L"S3SSCrashLog", L"Enabled", 0, ini) <= 0) return false;
    HMODULE m = GetModuleHandleW(g_s3cModule);
    if (!m) { Log("s3ss crash log: Sims3SettingsSetter.asi not loaded at start, nothing to do"); return false; }
    wchar_t path[MAX_PATH];
    char sha[65];
    if (!GetModuleFileNameW(m, path, MAX_PATH) || !CrFileSha(path, sha)) {
        Log("s3ss crash log: stands aside (S3SS file sha256 unreadable)");
        return false;
    }
    return S3cWlInstall((u8*)m, sha, (u8*)(uintptr_t)TS3A(0x004D7550));
}
