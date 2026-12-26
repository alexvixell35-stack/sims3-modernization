// Selftest of [CacheFlush] (cacheflush.cpp): only the two compositor caches go without the flush, and only through the game's file stream.
static LONG g_clftFlush;
static bool __fastcall ClftFlush(u8*, void*) { return ++g_clftFlush, false; }
static void TestCacheFlush() {
    static u8 package[0x300], stream[0x228];
    CacheFlushCounters& c = ts3native_cacheflush;
    g_clfFlush = ClftFlush, g_clfLogAt = (LONG)GetTickCount(), c.mode = 1;
    const auto flush = [&](const wchar_t* path) { return wcscpy_s((wchar_t*)(stream + 8), 0x104, path), ClfFlush(package, NULL); };
    assert(!ClfFlush(package, NULL) && g_clftFlush == 1);  // no file
    *(u8**)(package + 0x260) = stream, *(DWORD*)stream = CLF_STREAMVT;
    assert(flush(L"C:\\u\\The Sims 3\\simCompositorCache.package") && flush(L"compositorcache.PACKAGE") && c.left == 2 && g_clftFlush == 1);
    assert(flush(L"C:\\u\\The Sims 3\\WorldCaches\\Moonlight Falls_sims.package") && flush(L"C:\\u\\worldcaches\\x_objects.package") && c.left == 4);
    c.left = 2;
    assert(!flush(L"C:\\u\\WorldCaches\\sub\\a.package") && !flush(L"WorldCaches\\a.package") && !flush(L"C:\\u\\MyWorldCaches\\a.package") && c.left == 2);
    g_clftFlush = 1, c.done = 1, memset(g_clfNames + 1, 0, sizeof(g_clfNames) - sizeof(g_clfNames[0]));
    assert(!flush(L"C:\\u\\Saves\\a.sims3\\World.nhd") && !flush(L"C:\\u\\compositorCache.package\\x.package") && !flush(L"C:\\u\\mycompositorCache.package") && g_clftFlush == 4);
    *(DWORD*)stream = CLF_STREAMVT + 4;
    assert(!flush(L"compositorCache.package") && g_clftFlush == 5);  // another stream class
    *(DWORD*)stream = CLF_STREAMVT, c.mode = 0;
    assert(!flush(L"compositorCache.package") && g_clftFlush == 6 && c.done == 6 && c.left == 2);
    assert(g_clfNames[0].n == 2 && !_wcsicmp(g_clfNames[0].name, L"(other stream)") && g_clfNames[1].n == 1 && !_wcsicmp(g_clfNames[1].name, L"World.nhd"));
    memset(&c, 0, sizeof(c)), memset(g_clfNames, 0, sizeof(g_clfNames)), g_clfFlush = NULL;
    printf("cache flush: two caches without the wait, saves and the rest with it\n");
}
