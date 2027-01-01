// [WorldDot] (2027-01-01): a save of a town whose .world file name has a dot in it loads again. docs/2304.
//
// A save keeps the town's file name without ".world". To find the file again, 0xAABA40 sets the extension with 0x4EDD20, which REPLACES what
// follows the last dot: "Foo v1.2" becomes "Foo v1.world". That file is not there, so the town counts as not installed and every save of it
// is refused. [disassembly] Here ".world" is added at the end instead, unless it is there already.
static const DWORD WDT_EXT = TS3A(0x00AABA6F);  // call 0x4EDD20(ext, end)
static const size_t WDT_ROOM = 0x208;           // the game's path buffer, in characters
static void __fastcall WdtExtension(wchar_t* path, int, const wchar_t*, const wchar_t*) {
    static const wchar_t ext[] = L".world";
    const size_t n = wcslen(path), e = ARRAYSIZE(ext) - 1;
    if (n >= e && !_wcsicmp(path + n - e, ext)) return;
    if (n + e < WDT_ROOM) memcpy(path + n, ext, sizeof ext);
}
static bool WdtApply(u8* site, const void* was) {
    if (site[0] != 0xE8 || site + 5 + *(const int*)(site + 1) != was) return Log("SKIP world dot: other code, nothing written"), false;
    const DWORD rel = (DWORD)((const u8*)WdtExtension - (site + 5));
    if (!Write(site + 1, (const u8*)&rel, 4)) return Log("FAIL world dot: VirtualProtect (err %lu)", GetLastError()), false;
    return Log("OK   world dot: a town file name may have dots (0x%08X)", WDT_EXT), true;
}
static void InstallWorldDot(const wchar_t* ini) {
    if (!WDT_EXT || !GetPrivateProfileIntW(L"WorldDot", L"Enabled", 1, ini)) return;
    WdtApply((u8*)(uintptr_t)WDT_EXT, (const void*)(uintptr_t)TS3A(0x004EDD20));
}
