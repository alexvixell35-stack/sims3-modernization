// Selftest of [AnimPreload] (animpreload.cpp, docs/2283): a call as at 0x767351, before and after the patch.
static int g_apltAsked;  // requests for the clips of the entry states
static void* g_apltDriver;
static void __fastcall ApltEntry(void* driver, void*) { g_apltAsked++, g_apltDriver = driver; }
static void TestAnimPreload() {
    u8* const code = (u8*)VirtualAlloc(nullptr, 4096, MEM_COMMIT | MEM_RESERVE, PAGE_EXECUTE_READWRITE);
    assert(code);
    const DWORD site = (DWORD)(uintptr_t)code, entry = (DWORD)(uintptr_t)&ApltEntry;
    code[0] = 0xE8, code[5] = 0xC3;  // call ApltEntry; ret
    *(DWORD*)(code + 1) = entry - (site + 5);
    int driver = 0;
    const AplEntryFn acquire = (AplEntryFn)(void*)code;
    acquire(&driver, nullptr);
    assert(g_apltAsked == 1);  // EA asks for them each time
    assert(!AplPatch(site, entry + 16) && AplPatch(site, entry));  // a call of something else stays as it is
    ts3native_animpreload = 1;
    acquire(&driver, nullptr);
    assert(g_apltAsked == 1);
    ts3native_animpreload = 0;  // switched off: EA's way, with the driver
    g_apltDriver = nullptr;
    acquire(&driver, nullptr);
    assert(g_apltAsked == 2 && g_apltDriver == &driver);
    VirtualFree(code, 0, MEM_RELEASE);
    puts("anim preload ok");
}
