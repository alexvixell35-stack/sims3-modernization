// bigbin.cpp: both walks against the game's one-ended walks, written out plainly, on random bins with many equal sizes.
static BbChunk* BbtSort(BbChunk* c, DWORD n) {
    do c = c->fd; while (n < BbSize(c));
    return c;
}
static BbChunk* BbtFind(BbChunk* c, const BbChunk* bin, DWORD n) {
    for (; c != bin; c = c->bk)
        if (BbSize(c) >= n) return c;
    return NULL;
}
static void TestBigBin() {
    static BbChunk c[40];
    BbChunk bin;
    const int mode = g_bbMode;
    DWORD seed = 1;
    for (int round = 0; round < 4000; round++) {
        const int count = 1 + round % 40;
        DWORD size = 512 + 16 * 60;
        bin.fd = bin.bk = &bin;
        for (int i = 0; i < count; i++) {  // largest first, each new one at the small end
            seed = seed * 1103515245 + 12345;
            if ((seed >> 16) % 3 == 0) size -= 16;
            c[i].size = size | 1 | ((seed >> 20) % 5 == 0 ? 0x80000000 : 0);
            c[i].fd = &bin, c[i].bk = bin.bk, bin.bk->fd = &c[i], bin.bk = &c[i];
        }
        for (g_bbMode = 1; g_bbMode <= 2; g_bbMode++)
            for (DWORD n = 512; n <= 512 + 16 * 62; n += 16) {
                assert(BbFind(bin.bk, &bin, n) == BbtFind(bin.bk, &bin, n));
                if (BbSize(bin.fd) > n && BbSize(bin.bk) <= n) assert(BbSort(bin.fd, &bin, n) == BbtSort(bin.fd, n));
            }
    }
    assert(g_bbSort.calls && g_bbFind.calls && !g_bbSort.wrong && !g_bbFind.wrong);
    memset(&g_bbSort, 0, sizeof(g_bbSort)), memset(&g_bbFind, 0, sizeof(g_bbFind));
    g_bbMode = mode;
}
