// TestWorldDot ([WorldDot], docs/2304): file names as they stand in a save.
static void TestWorldDot() {
    const auto is = [](const wchar_t* name, const wchar_t* want) {
        wchar_t path[WDT_ROOM];
        wcscpy_s(path, name), WdtExtension(path, 0, L"world", nullptr);
        return !wcscmp(path, want);
    };
    assert(is(L"Sunset Valley", L"Sunset Valley.world") && is(L"Foo v1.2", L"Foo v1.2.world") && is(L"Foo.", L"Foo..world"));
    assert(is(L"Foo v1.2.World", L"Foo v1.2.World") && is(L"", L".world"));
    wchar_t full[WDT_ROOM];
    for (wchar_t& c : full) c = L'a';
    full[WDT_ROOM - 1] = 0, WdtExtension(full, 0, L"world", nullptr);
    assert(wcslen(full) == WDT_ROOM - 1);  // no room: left alone
    u8 code[8] = {0xE8};
    *(DWORD*)(code + 1) = (DWORD)((const u8*)TestWorldDot - (code + 5));
    assert(!WdtApply(code, (const void*)WdtExtension));  // other code: nothing written
    assert(WdtApply(code, (const void*)TestWorldDot) && code + 5 + *(const int*)(code + 1) == (const u8*)WdtExtension);
}
