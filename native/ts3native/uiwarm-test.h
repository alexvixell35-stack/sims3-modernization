// uiwarm.cpp: the walk stays inside the ring, counts the batches right and leaves every node as it was.
static void TestUiWarm() {
    static UwNode n[5001];  // n[0] = the ring's head
    static UwBatch b[41];
    DWORD seed = 7;
    for (int round = 0; round < 200; round++) {
        const DWORD batches = round % 41;
        u8 r2d[0x40] = {0};
        DWORD used = 0;
        for (DWORD i = 0; i < batches; i++) {
            seed = seed * 1103515245u + 12345u;
            b[i].count = round == 40 ? 120 : (seed >> 16) % (round % 3 ? 9 : 120);  // round 40: more than one call's limit
            b[i].before = &n[used];
            used += b[i].count;
        }
        assert(used <= 5000);
        for (DWORD i = 0; i <= used; i++) n[i].next = &n[i == used ? 0 : i + 1], n[i].prev = &n[i ? i - 1 : used], n[i].v[6] = i;
        *(UwNode**)(r2d + 4) = n[0].next, *(UwNode**)(r2d + 8) = n[0].prev;
        *(UwBatch**)(r2d + 0x1C) = b, *(UwBatch**)(r2d + 0x20) = b + batches;
        assert(UwWalk(r2d) == used);
        for (DWORD i = 0; i <= used; i++) assert(n[i].v[6] == i && n[i].next == &n[i == used ? 0 : i + 1]);
    }
}
