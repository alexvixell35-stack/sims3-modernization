// selftest: [GcWho] (gcwho.cpp): the table of stacks
static void TestGcWho() {
    static GcwRow rows[64];
    const DWORD used = g_gcwUsed;
    assert(GcwCharge(rows, 64, "A < B", 2, false) && GcwCharge(rows, 64, "A < B", 3, true) && GcwCharge(rows, 64, "C", 1, false));
    assert(g_gcwUsed == used + 2);
    int a = 0, c = 0;
    for (int i = 0; i < 64; i++) {
        if (rows[i].hash && !strcmp(rows[i].text, "A < B")) { a++; assert(rows[i].samples == 5 && rows[i].large == 3); }
        if (rows[i].hash && !strcmp(rows[i].text, "C")) { c++; assert(rows[i].samples == 1 && rows[i].large == 0); }
    }
    assert(a == 1 && c == 1);
    int kept = 0;
    for (int i = 0; i < 200; i++) {
        char t[16];
        _snprintf_s(t, sizeof(t), _TRUNCATE, "s%d", i);
        if (GcwCharge(rows, 64, t, 1, false)) kept++;
    }
    assert(kept <= 62);  // a full table refuses, nothing is overwritten
    assert(GcwCharge(rows, 64, "A < B", 1, false) && GcwCharge(rows, 64, "C", 1, false));
    g_gcwUsed = used;
    printf("gcwho: table of stacks ok\n");
}
