// [AnimPreload] SkipEntry (default 1), docs/2283. Every action of a Sim asks for a driver of its animation graph. EA then asks the resource loader for
// each clip on each path from the entry states to their next states (0x767351 -> 0x803220): for a bartender who only stands behind the bar that is
// every move of every drink. Each clip takes the lock of the loader, whose own threads take it for each clip that arrives, so all Sims wait.
// The request for a state, which follows in the same step, asks for the clips on its own path anyway (0x803212 -> 0x802640) and waits for them
// without stopping the others [verified: disassembly].
// Fix: no request for the entry states when a script makes the driver. Create a Sim (0x5E0EF1) waits for these clips and keeps EA's way.
static const DWORD APL_SITE = TS3A(0x00767351), APL_ENTRY = TS3A(0x00803220);
extern "C" __declspec(dllexport) volatile LONG ts3native_animpreload = 0;  // 1 = left out
typedef void(__fastcall* AplEntryFn)(void* driver, void*);
static AplEntryFn g_aplEntry;  // EA's 0x803220
static void __fastcall AplEntry(void* driver, void*) {
    if (!ts3native_animpreload) g_aplEntry(driver, nullptr);
}
static bool AplPatch(DWORD site, DWORD entry) {
    if (!FpCallOk(site, entry)) return false;
    g_aplEntry = (AplEntryFn)(uintptr_t)entry;
    return FpRedirect(site, (const void*)&AplEntry);
}
static void InstallAnimPreload(const wchar_t* ini) {
    const int skip = GetPrivateProfileIntW(L"AnimPreload", L"SkipEntry", 1, ini);
    if (!APL_SITE || !APL_ENTRY || skip < 0) return;
    ts3native_animpreload = skip != 0;
    Log("anim preload: %s", AplPatch(APL_SITE, APL_ENTRY) ? skip ? "clips of the entry states left out" : "installed, EA's way" : "SKIP, other game code");
}
