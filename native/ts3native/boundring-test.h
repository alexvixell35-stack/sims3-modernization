// Selftest of [BoundRing] (boundring.cpp): a ring ends, a chain does not, and every question starts at zero.
static DWORD g_brgtKey[4];
static int g_brgtLength, g_brgtAsked;
static void* __fastcall BrgtProduct(void*, void*, const void*) { return ++g_brgtAsked, g_brgtAsked < g_brgtLength ? g_brgtKey : NULL; }
static bool __fastcall BrgtBound(void* self, void*, DWORD, DWORD, void*, void*) {  // the game's loop, for objects without a size
    for (int i = 0; i < 1000; i++)
        if (!BrgProduct(self, NULL, g_brgtKey)) return true;  // it came to an end
    return false;
}
static void TestBoundRing() {
    BoundRingCounters& c = ts3native_boundring;
    g_brgBound = BrgtBound, g_brgProduct = BrgtProduct, c.mode = 1;
    const auto ask = [&](int length) { return g_brgtLength = length, g_brgtAsked = 0, BrgBound(NULL, NULL, 1, 2, NULL, NULL); };
    assert(ask(3) && g_brgtAsked == 3 && c.cut == 0);
    assert(ask(16) && g_brgtAsked == 16 && c.cut == 0);
    assert(ask(100000) && g_brgtAsked == 16 && c.cut == 1);
    assert(ask(3) && g_brgtAsked == 3 && c.cut == 1 && c.asked == 4);
    c.mode = 0;
    assert(!ask(100000) && c.cut == 1);  // switch off: the game's endless loop
    memset(&c, 0, sizeof(c)), g_brgBound = NULL, g_brgProduct = NULL, g_brgStep = 0;
    printf("bound ring: a ring ends after 16 objects, a chain is followed to its end\n");
}
