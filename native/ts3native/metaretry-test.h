// TestMetaRetry ([MetaRetry], docs/2307): a real file that another handle keeps from being read.
static int g_mrtTestReads = 0;
static bool __fastcall MrtTestRead(void*, int, const u8* record, void** out) {  // opens like the game
    g_mrtTestReads++;
    const HANDLE f = CreateFileW((const wchar_t*)(record + 0xC60), GENERIC_READ, FILE_SHARE_READ, nullptr, OPEN_EXISTING, 0, nullptr);
    if (f == INVALID_HANDLE_VALUE) return false;
    return CloseHandle(f), *out = (void*)1, true;
}
static DWORD WINAPI MrtTestRelease(void* h) { return Sleep(300), CloseHandle((HANDLE)h), 0; }
static void TestMetaRetry() {
    static u8 record[0x1480];
    wchar_t dir[MAX_PATH];
    wchar_t* const path = (wchar_t*)(record + 0xC60);
    GetTempPathW(MAX_PATH, dir), GetTempFileNameW(dir, L"mrt", 0, path);
    u8 code[2][8] = {{0xE8}, {0xE8}};
    u8* const sites[] = {code[0], code[1]};
    for (u8* s : sites) *(DWORD*)(s + 1) = (DWORD)((const u8*)MrtTestRead - (s + 5));
    assert(!MrtApply(sites, 2, (const void*)TestMetaRetry) && !g_mrtRead);  // other code: nothing written
    assert(MrtApply(sites, 2, (const void*)MrtTestRead) && code[1] + 5 + *(const int*)(code[1] + 1) == (const u8*)MrtReadAgain);
    void* out = nullptr;
    assert(MrtReadAgain(nullptr, 0, record, &out) && g_mrtTestReads == 1);  // free: one read
    const auto hold = [&] { return CreateFileW(path, GENERIC_READ, 0, nullptr, OPEN_EXISTING, 0, nullptr); };
    HANDLE h = hold();
    assert(h != INVALID_HANDLE_VALUE && !MrtTestRead(nullptr, 0, record, &out));
    const HANDLE t = CreateThread(nullptr, 0, MrtTestRelease, h, 0, nullptr);
    assert(t && MrtReadAgain(nullptr, 0, record, &out));  // held for 300 ms: read after that
    WaitForSingleObject(t, INFINITE), CloseHandle(t);
    DeleteFileW(path);
    g_mrtTestReads = 0;
    assert(!MrtReadAgain(nullptr, 0, record, &out) && g_mrtTestReads == 1);  // not there: no wait
    g_mrtRead = nullptr;
}
