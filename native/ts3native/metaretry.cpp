// [MetaRetry] (2027-01-01): a save whose Meta.data is held by another program for a moment is not taken for a missing one. docs/2307.
//
// 0xAAB820(record, out) reads Meta.data of a save with one CreateFileW and no second try. IsValidSavegame (0xEC0F70) then says no, and
// GameStates.GetLoadFileName takes that for "this world was never visited": the trip starts a new vacation world, which later replaces the
// old one. [disassembly + GameStates.cs:2036] Here the read is tried again while the file is there and cannot be opened the way the game opens it.
static const DWORD MRT_SITES[] = {TS3A(0x00AABEF8), TS3A(0x00AAF13C)};  // both calls of 0xAAB820
static const DWORD MRT_WAIT = 5000, MRT_STEP = 50;                     // ms
typedef bool(__thiscall* MrtRead)(void* mgr, const u8* record, void** out);
static MrtRead g_mrtRead = nullptr;
static DWORD g_mrtGaveUp = 0;  // tick of the last full wait, 0 = none: a list of held saves waits once, not once per save

static bool MrtHeld(const wchar_t* path) {
    const HANDLE f = CreateFileW(path, GENERIC_READ, FILE_SHARE_READ, nullptr, OPEN_EXISTING, 0, nullptr);
    if (f != INVALID_HANDLE_VALUE) return CloseHandle(f), false;
    const DWORD e = GetLastError();
    return e == ERROR_SHARING_VIOLATION || e == ERROR_LOCK_VIOLATION;
}
// The record holds two places for the file, 0x410 bytes each: the working folder's (+0x1070) and the save folder's (+0xC60).
static bool __fastcall MrtReadAgain(void* mgr, int, const u8* record, void** out) {
    if (g_mrtRead(mgr, record, out)) return true;
    if (g_mrtGaveUp && GetTickCount() - g_mrtGaveUp < 60000) return false;
    const wchar_t* const a = (const wchar_t*)(record + 0x1070), * const b = (const wchar_t*)(record + 0xC60);
    const wchar_t* const held = MrtHeld(a) ? a : MrtHeld(b) ? b : nullptr;
    if (!held) return false;  // no such save, or a damaged one: the game's answer
    const DWORD t0 = GetTickCount();
    while (GetTickCount() - t0 < MRT_WAIT) {
        Sleep(MRT_STEP);
        if (MrtHeld(held)) continue;
        const bool ok = g_mrtRead(mgr, record, out);
        if (!ok && MrtHeld(held)) continue;
        return Log("meta retry: Meta.data was held for %lu ms, read %s", GetTickCount() - t0, ok ? "ok" : "failed"), ok;
    }
    g_mrtGaveUp = GetTickCount() | 1;
    return Log("meta retry: Meta.data still held after %lu ms", MRT_WAIT), false;
}
static bool MrtApply(u8* const* sites, size_t n, const void* was) {
    for (size_t i = 0; i < n; i++)
        if (sites[i][0] != 0xE8 || sites[i] + 5 + *(const int*)(sites[i] + 1) != was) return Log("SKIP meta retry: other code, nothing written"), false;
    g_mrtRead = (MrtRead)was;
    for (size_t i = 0; i < n; i++) {
        const DWORD rel = (DWORD)((const u8*)MrtReadAgain - (sites[i] + 5));
        if (!Write(sites[i] + 1, (const u8*)&rel, 4)) return Log("FAIL meta retry: VirtualProtect (err %lu)", GetLastError()), false;
    }
    return Log("OK   meta retry: a held Meta.data is read again for up to %lu ms", MRT_WAIT), true;
}
static void InstallMetaRetry(const wchar_t* ini) {
    if (!MRT_SITES[0] || !MRT_SITES[1] || !GetPrivateProfileIntW(L"MetaRetry", L"Enabled", 1, ini)) return;
    u8* const sites[] = {(u8*)(uintptr_t)MRT_SITES[0], (u8*)(uintptr_t)MRT_SITES[1]};
    MrtApply(sites, 2, (const void*)(uintptr_t)TS3A(0x00AAB820));
}
