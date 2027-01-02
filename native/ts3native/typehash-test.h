// selftest: [TypeHash] (typehash.cpp). Classes with different addresses spread over the buckets, the same class always gets the same
// number, and every kind the game does not compare by address goes to the game's own hash.
static DWORD g_thtAsked;
static DWORD __cdecl ThtOrig(const u8*) { g_thtAsked++; return 77; }
static void TestTypeHash() {
    const ThHashFn keep = g_thOrig;
    g_thOrig = ThtOrig;
    static int bucket[4363];  // a prime near the number of classes, as the table grows
    int worst = 0;
    for (DWORD i = 0; i < 4543; i++) {
        u8 a[8] = {0}, b[8] = {0};
        const DWORD klass = 0x2A000000 + i * 0xF0;  // blocks of one size next to each other
        memcpy(a, &klass, 4);
        memcpy(b, &klass, 4);
        a[6] = b[6] = 0x12;
        b[4] = 0x33;  // attribute bits: the compare does not look at them
        assert(ThHash(a) == ThHash(b));
        const int n = ++bucket[ThHash(a) % 4363];
        if (n > worst) worst = n;
    }
    assert(worst <= 12 && g_thtAsked == 0);
    for (int k = 0; k < 0x40; k++) {
        u8 t[8] = {0};
        t[6] = (u8)k;
        const DWORD before = g_thtAsked, h = ThHash(t);
        const bool ours = k == 0x11 || k == 0x12 || k == 0x1D;
        assert(ours ? g_thtAsked == before : (g_thtAsked == before + 1 && h == 77));
    }
    g_thOrig = keep;
    printf("type hash: 4543 classes over 4363 buckets, longest %d; other kinds go to EA's hash ok\n", worst);
}
