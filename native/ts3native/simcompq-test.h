// Selftest of [SimCompQueue] (simcompq.cpp): the services get at most the cap, the table keeps the game's numbers, the lock flags.
static LONG g_scqtGot[4];
static DWORD g_scqtFlags;
static void __fastcall ScqtApply(u8* app) { for (int i = 0; i < 4; i++) g_scqtGot[i] = ((LONG*)(app + 4))[i * 4 + 3]; }
static void* __fastcall ScqtLock(u8*, void*, void* out, DWORD, DWORD flags) { g_scqtFlags = flags; return out; }
static void TestSimCompQueue() {
    const LONG mode0 = ts3native_counters.scqMode;
    LONG app[17] = {0, 200, 400, 500, 600, 10, 10, 25, 50, 4, 4, 4, 4, 10, 10, 25, 50}, keep[17];
    memcpy(keep, app, sizeof(keep));
    g_scqApply = ScqtApply, g_scqLock = ScqtLock;
    ts3native_counters.scqMode = 1;
    ScqGive((u8*)app);
    assert(g_scqtGot[0] == g_scqCap[0] && g_scqtGot[1] == g_scqCap[1] && g_scqtGot[2] == 4 && g_scqtGot[3] == g_scqCap[3]);  // 4: never raised
    assert(!memcmp(app, keep, sizeof(keep)) && g_scqApplied == 1);
    assert(ScqLockHook(NULL, NULL, app, 0, 0) == app && g_scqtFlags == 2);
    ts3native_counters.scqMode = 0;
    ScqGive((u8*)app);
    assert(g_scqtGot[0] == 600 && g_scqtGot[1] == 50 && g_scqtGot[2] == 4 && g_scqtGot[3] == 50 && g_scqApplied == 0);
    ScqLockHook(NULL, NULL, app, 0, 0);
    assert(g_scqtFlags == 0 && g_scqT[10].n == 2);
    const DWORD k1[2] = {7, 9}, k2[2] = {7, 10};
    ScqSeen(k1), ScqSeen(k2), ScqSeen(k1), assert(g_scqKeys == 3 && g_scqAgain == 1);
    memset(g_scqKey, 0, sizeof(g_scqKey)), g_scqKeys = g_scqAgain = 0;
    ts3native_counters.scqMode = mode0, g_scqApply = NULL, g_scqLock = NULL, g_scqApplied = -1;
    memset(g_scqT, 0, sizeof(g_scqT));
    printf("sim comp queue: budgets capped and given back; read-only lock\n");
}
