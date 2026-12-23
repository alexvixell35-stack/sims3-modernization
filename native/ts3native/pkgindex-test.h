// Selftest of [PackageIndex] (pkgindex.cpp): on a made-up list the walk finds the same package as asking every one, also while packages wait
// for their key set, after the list changed, after a file changed and after a package died; and it asks only those that can hold the key.
struct PkiTestNode { DWORD key[4]; PkiTestNode* next; };
struct PkiTestDb { DWORD vtable; u8 pad[0x10]; DWORD open; u8 pad1[0x58]; u8* index; u8 pad2[0x3C]; u8* set; bool busy; PkiTestNode* keys[48]; int count; u8 setBody[0x24]; PkiTestNode* buckets[7]; u8 indexBody[0x60]; DWORD rows[17][4], sorted[48][4]; };
static int g_pkiTestReleased;
static LONG __fastcall PkiTestAcq(void* lock, void*, const DWORD* deadline) { assert(!*deadline); return ((PkiTestDb*)((u8*)lock - 0x40))->busy ? -2 : 1; }
static LONG __fastcall PkiTestRel(void*, void*) { return 0; }
static LONG __fastcall PkiTestSetRelease(void* set, void*) { g_pkiTestReleased++; return InterlockedDecrement((LONG*)((u8*)set + 0x20)); }
static void PkiTestSet(PkiTestDb& d) {  // as the game builds it when it closes the package
    memset(d.buckets, 0, sizeof d.buckets), memset(d.setBody, 0, sizeof d.setBody);
    for (int i = 0; i < d.count; i++) { PkiTestNode *const k = d.keys[i], *&b = d.buckets[(k->key[0] ^ k->key[3]) % 7]; k->next = b, b = k; }
    *(PkiTestNode***)(d.setBody + 4) = d.buckets, *(DWORD*)(d.setBody + 8) = 7, *(DWORD*)(d.setBody + 0xC) = (DWORD)d.count, *(LONG*)(d.setBody + 0x20) = 1;
    d.set = d.setBody;
}
static void PkiTestOpen(PkiTestDb& d) {  // as 0x4AD020 builds the index of an open package
    DWORD groups = 0, n = 0;
    for (int i = 0; i < d.count; i++) {
        DWORD g = 0;
        while (g < groups && (d.rows[g][0] != d.keys[i]->key[2] || d.rows[g][1] != d.keys[i]->key[3])) g++;
        if (g == groups) d.rows[g][0] = d.keys[i]->key[2], d.rows[g][1] = d.keys[i]->key[3], groups++;
    }
    for (DWORD g = 0; g < groups; g++) {
        d.rows[g][2] = n;
        for (int i = 0; i < d.count; i++) if (d.rows[g][0] == d.keys[i]->key[2] && d.rows[g][1] == d.keys[i]->key[3]) memcpy(d.sorted[n++], d.keys[i]->key, 8);
    }
    d.rows[groups][2] = n;
    *(DWORD*)d.indexBody = PKI_INDEX, *(DWORD*)(d.indexBody + 0x50) = groups, *(void**)(d.indexBody + 0x38) = d.rows, *(void**)(d.indexBody + 8) = d.sorted;
    d.set = NULL, d.open = 1, d.index = d.indexBody;
}
static bool PkiTestHas(const PkiTestDb& d, const DWORD* key) {
    for (int i = 0; i < d.count; i++) if (!memcmp(d.keys[i]->key, key, 16)) return true;
    return false;
}
static u8 g_pkiTestManager[0x80];
static int PkiTestWalk(const DWORD* key, int* asked) {  // 0x4AFFC0
    u8 *cur = *(u8**)(g_pkiTestManager + 0x30), *const begin = cur, *const end = *(u8**)(g_pkiTestManager + 0x34);
    for (; cur != end; cur += 8) {
        cur = PkiNext(g_pkiTestManager + 0x48, key, cur, end);
        ++*asked;
        if (PkiTestHas(**(PkiTestDb**)cur, key)) { PkiFound(g_pkiTestManager + 0x48, key, cur); return (int)(cur - begin) >> 3; }
    }
    return -1;
}
static void TestPackageIndex() {
    PkgIndexCounters& c = ts3native_pkgindex;
    const PkgIndexCounters keep = c;
    u8* manager = g_pkiTestManager;
    const LockAcquireFn acq = g_pkiAcq; const LockReleaseFn rel = g_pkiRel; const PkiSetReleaseFn setRelease = g_pkiSetRelease; const DWORD at = g_pkiManagerAt;
    g_pkiAcq = PkiTestAcq, g_pkiRel = PkiTestRel, g_pkiSetRelease = PkiTestSetRelease, g_pkiManagerAt = (DWORD)(uintptr_t)&manager;
    g_pkiTable = (DWORD*)VirtualAlloc(NULL, PKI_SLOTS * 4, MEM_RESERVE | MEM_COMMIT, PAGE_READWRITE);
    g_pkiWake = CreateEventW(NULL, FALSE, FALSE, NULL);
    InitializeCriticalSection(&g_pkiLock), InitializeCriticalSection(&g_pkiReading);
    static_assert(offsetof(PkiTestDb, set) == 0xB0 && offsetof(PkiTestDb, index) == 0x70 && offsetof(PkiTestDb, open) == 0x14, "D");
    const int N = 60, KEYS = 400;
    static PkiTestDb dbs[N + 1];
    static PkiTestNode nodes[(N + 1) * 40];
    static struct { PkiTestDb* db; int priority; } list[N];
    DWORD seed = 12345;
    auto rnd = [&](DWORD n) { return (seed = seed * 1103515245 + 12345) / 65536 % n; };
    auto keyOf = [](DWORD i, DWORD* k) { k[0] = i % 3, k[1] = i * 7, k[2] = i & 1 ? 0x08000000 : 0, k[3] = 0x00B2D882 + i % 5; };
    int used = 0;
    for (int d = 0; d <= N; d++) {
        dbs[d].vtable = d % 7 == 3 || d == N - 1 ? 0x00FB2600 : PKI_READ_ONLY;  // some can be written, the last one too, as in the game
        for (int j = 0; j < 40; j++) {
            PkiTestNode& n = nodes[used];
            keyOf(rnd(KEYS), n.key);
            if (!PkiTestHas(dbs[d], n.key)) dbs[d].keys[dbs[d].count++] = &n, used++;
        }
        if (d % 5 > 1) PkiTestSet(dbs[d]); else if (d % 5) PkiTestOpen(dbs[d]);  // the others: no key set and not open
        dbs[d].busy = d == 11;
        if (d < N) list[d] = {&dbs[d], N - d};
    }
    *(void**)(manager + 0x30) = list, *(void**)(manager + 0x34) = list + N;
    auto all = [&](int most) {
        int asked = 0, found = 0;
        const int n = (int)(*(u8**)(g_pkiTestManager + 0x34) - (u8*)list) >> 3;
        for (int i = 0; i < KEYS * 2; i++) {  // half of them nowhere
            DWORD key[4];
            keyOf(i, key);
            int want = 0;
            while (want < n && !PkiTestHas(*list[want].db, key)) want++;
            const int got = PkiTestWalk(key, &asked);
            assert(got == (want < n ? want : -1));
            found += got >= 0;
        }
        assert(found && asked <= most * KEYS * 2);
        return asked;
    };
    c = {}, c.mode = 1;
    const int before = all(N);                    // nothing in the table yet
    PkiIndexQueued();
    assert(c.keys && g_pkiTestReleased);
    const int after = all(24);
    assert(after < before && c.packages > c.indexed && c.indexed > 30);
    for (int d = 0; d < N; d++) { dbs[d].busy = false; if (!dbs[d].set) { if (d % 2) PkiTestOpen(dbs[d]); else PkiTestSet(dbs[d]); } }
    g_pkiList.at -= 3000;
    all(24), PkiIndexQueued();
    const int full = all(12);                     // 9 that can be written, the holder, and the last one
    assert(full < after && c.packages == c.indexed);
    c.mode = 3;
    all(N), assert(!c.wrong && c.found);
    { const auto t = list[2]; list[2] = list[40], list[40] = t; }
    all(N), assert(!c.wrong);  // another order at the same place
    c.mode = 1, all(12);
    list[5].db = &dbs[N], all(13);                // another package takes a place
    PkiForget((u8*)&dbs[8]);                      // its file changed: another key set
    dbs[8].count = 1, dbs[8].keys[0] = &nodes[used], keyOf(KEYS + 5, nodes[used].key), PkiTestSet(dbs[8]);
    all(14), PkiIndexQueued(), all(12);
    c.mode = 3, all(N), assert(!c.wrong);
    *(void**)(manager + 0x34) = list + N - 9, c.mode = 1, all(12);
    PkiTestNode extra = {{9, 9, 9, 9}, NULL};     // a holder the table does not know is seen in mode 3
    dbs[1].keys[dbs[1].count++] = &extra, c.mode = 3;
    int asked = 0;
    assert(PkiTestWalk(extra.key, &asked) >= 0 && c.wrong == 1);
    c.mode = 1, manager = NULL, all(N);           // another manager: the game's walk
    VirtualFree(g_pkiTable, 0, MEM_RELEASE), CloseHandle(g_pkiWake), DeleteCriticalSection(&g_pkiLock), DeleteCriticalSection(&g_pkiReading);
    g_pkiTable = NULL, g_pkiWake = NULL, g_pkiCount = 1, memset(g_pkiPkg, 0, sizeof g_pkiPkg), memset(&g_pkiList, 0, sizeof g_pkiList), g_pkiChange = 1;
    g_pkiAcq = acq, g_pkiRel = rel, g_pkiSetRelease = setRelease, g_pkiManagerAt = at, c = keep;
}
