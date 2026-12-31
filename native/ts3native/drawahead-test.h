// drawahead.cpp: stays inside the list, survives bad pointers, writes nothing, counts right.
struct DatObj { DWORD d[0xC0]; };
struct DatPart { DWORD d[0x34]; };
struct DatRes { DWORD d[0x14]; };
struct DatMat { DWORD d[0x1C]; };
struct DatWorld {
    DaEntry entry[64];
    DWORD rec[64][12];
    DatObj obj[64];
    DWORD models[64], model[0x80], parts[64][4], ctx[16];
    DatRes res[64];
    DatPart part[64];
    DatMat mat[8];
    DWORD params[8][32];
};
static DWORD DatA(const void* p) { return (DWORD)(uintptr_t)p; }
static void DatBuild(DatWorld& w) {
    memset(&w, 0, sizeof(w));
    for (int i = 0; i < 8; i++) w.mat[i].d[0x19] = DatA(w.params[i]), w.mat[i].d[0x1A] = DatA(w.params[i] + 8 * (i & 3));
    for (int i = 0; i < 64; i++) {
        w.entry[i].rec = (const u8*)w.rec[i];
        w.rec[i][0] = DatA(&w.obj[i]), w.rec[i][1] = i & 3;
        w.obj[i].d[0] = g_daVt[i & 1];
        w.models[i] = DatA(w.model);
        w.obj[i].d[0x7E] = DatA(&w.models[i]), w.obj[i].d[0x7F] = DatA(&w.models[i] + 1), w.obj[i].d[0x86] = DatA(&w.res[i]);
        w.res[i].d[0x10] = DatA(w.parts[i]), w.res[i].d[0x11] = 4;
        for (int k = 0; k < 4; k++) w.parts[i][k] = DatA(&w.part[i]);
        w.part[i].d[0xB] = DatA(&w.mat[i / 2 & 7]), w.part[i].d[0xC] = i & 1 ? DatA(&w.mat[7]) : 0;
    }
}
static void TestDrawAhead() {
    static DatWorld w, was;
    u8* const page = (u8*)VirtualAlloc(NULL, 0x3000, MEM_RESERVE, PAGE_NOACCESS);
    u8* const list = (u8*)VirtualAlloc(page, 0x1000, MEM_COMMIT, PAGE_READWRITE);  // the page behind it is not there
    assert(page && list);
    const u8* const ctx = (const u8*)w.ctx;
    const DWORD bad[] = {0, 0x20, 0xFFFF, 0x10001, 0xFFFFFFFF, 0xFFFFFFFC, DatA(page) + 0x1000, 0xBAADF00D};
    for (int n = 1; n <= 64; n++) {  // a list that ends where its page ends
        DatBuild(w);
        DaEntry* const e = (DaEntry*)(list + 0x1000) - n;
        memcpy(e, w.entry, n * sizeof(DaEntry));
        was = w;
        for (int i = 0; i < n; i++) DaSteps(e + i, n - i, ctx);  // no handler: a read past the end would stop the test
        assert(!memcmp(&w, &was, sizeof(w)));
    }
    for (int field = 0; field < 9; field++)
        for (DWORD b : bad)
            for (int at = 0; at < 12; at++) {
                DatBuild(w);
                DWORD* const f[9] = {(DWORD*)&w.entry[at].rec, &w.rec[at][0], &w.obj[at].d[0x7E], &w.models[at], &w.obj[at].d[0x86], &w.res[at].d[0x10],
                                     &w.parts[at][at & 3], &w.part[at].d[0xB], &w.mat[at / 2 & 7].d[0x19]};
                *f[field] = b;
                g_daFault = 1;  // the log line of the first one: not here
                was = w;
                for (int i = 0; i < 12; i++) DaFetch(w.entry + i, 12 - i, ctx), DaCounts(w.entry + i, 12 - i, ctx);
                assert(!memcmp(&w, &was, sizeof(w)));
                if (b < 0x10000 || (b & 3)) assert(g_daFault == 1);  // turned away before the read
            }
    g_daFault = 0;
    DatBuild(w);
    w.rec[7][0] = DatA(page) + 0x1000;
    for (int i = 0; i < 100; i++) DaFetch(w.entry + 1, 20, ctx);  // entry + 6: read
    assert(g_daFault == kDaFaults);  // then off
    g_daFault = 0;

    // which entries are followed
    DatBuild(w);
    assert(DaPart(&w.entry[5]) == (const u8*)&w.part[5]);
    w.obj[5].d[0x10] = 0x1000; assert(!DaObject(&w.entry[5])); w.obj[5].d[0x10] = 0xFFFFEFFF; assert(DaObject(&w.entry[5]));
    w.obj[5].d[0xAE] = 1; assert(!DaObject(&w.entry[5])); w.obj[5].d[0xAE] = 0;
    w.obj[5].d[0x7F] = w.obj[5].d[0x7E]; assert(!DaObject(&w.entry[5])); w.obj[5].d[0x7F] += 4;
    w.obj[5].d[0] = 0x1234; assert(!DaObject(&w.entry[5])); w.obj[5].d[0] = g_daVt[0];
    w.rec[5][1] = 4; assert(!DaPart(&w.entry[5])); w.rec[5][1] = 0;
    w.obj[5].d[0x86] |= 1; assert(!DaPart(&w.entry[5]));

    // mode 2: numbers
    DatBuild(w);
    memset(&g_daC, 0, sizeof(g_daC)), memset(g_daSoon, 0, sizeof(g_daSoon)), g_daLast = NULL, g_daTid = 0, g_daTick = GetTickCount();
    w.obj[9].d[0x10] = 0x1000, w.obj[10].d[0] = 0x4444;
    for (int i = 0; i < 64; i++) DaCounts(w.entry + i, 64 - i, ctx);
    DaCounts(w.entry, 2, ctx), DaCounts(w.entry + 1, 1, ctx);
    assert(g_daC.lists == 2 && g_daC.length[3] == 1 && g_daC.length[0] == 1 && g_daC.records == 66 && g_daC.skipped == 1 && g_daC.other == 1 && g_daC.followed == 64);
    assert(g_daC.sameMat == 30 + 1 && g_daC.sameObj == 0 && g_daC.compared == 60 && g_daC.changed == 0);  // pairs of 2, but 8/9 and 10/11
    w.ctx[1] = 8;
    DaCounts(w.entry, 1, ctx);
    assert(g_daC.flag8 == 1);
    w.ctx[1] = 0;

    // mode 3: every record but the last of a list is on one side
    memset(g_daT, 0, sizeof(g_daT)), g_daLast = NULL, g_daTick = GetTickCount();
    for (int k = 0; k < 400; k++)
        for (int i = 0; i < 20; i++) DaTurns(w.entry + i, 20 - i, ctx);
    assert(g_daT[0].lists + g_daT[1].lists == 400 && g_daT[0].lists > 100 && g_daT[1].lists > 100);
    for (int s = 0; s < 2; s++) assert(g_daT[s].records + g_daT[s].cut == g_daT[s].lists * 19);
    memset(g_daT, 0, sizeof(g_daT)), memset(&g_daC, 0, sizeof(g_daC)), g_daTid = 0, g_daLast = NULL;
    VirtualFree(page, 0, MEM_RELEASE);
    printf("draw ahead: ok\n");
}
