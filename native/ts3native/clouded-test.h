// TestClouded ([Clouded] Born, clouded.cpp, docs/370 P2). Included by selftest.cpp. Host checks: list / manifest parse and
// round trip, the skip decision on synthetic lot memory (every refusal is a one-byte mutation of the skipped case), the slot
// swap, the manifest choice and the reload plan (world file changed = refill), the ledger match.
// [Clouded] SaveLoad (docs/370 §10.1): defer decision (household guard), list header, stem key, row-range bind bookkeeping
static DWORD g_tbObj[8];
static int g_tbBindCalls, g_tbStack[8], g_tbStackN;
static DWORD TbFind(DWORD lo, DWORD) { return lo < 8 && lo != 5 ? lo + 1 : 0; }  // id 5: object gone
static int TbComp(DWORD obj) { return obj == 3 ? 1 : obj == 4 ? 2 : obj == 7 ? -1 : 0; }  // id 2 component +0x20; id 3 +0x22; id 6 none
static ClU64 TbBind(DWORD lo, DWORD, DWORD) { g_tbBindCalls++; return lo == 1 ? 0 : 1; }  // id 1: bind fails
static void TbStack(DWORD, DWORD, int st) { g_tbStack[g_tbStackN++] = st; }
static void TbFlag(DWORD obj) { g_tbObj[obj] |= 0x400000; }
static void TestCloudedSaveLoad() {
    assert(ClDeferDecide(true, true, 1, false, true, false) == 0);    // listed community lot of a .nhd save load: deferred
    assert(ClDeferDecide(true, true, 0, false, true, false) == 10);   // residential not staged vacant (household homes): never
    assert(ClDeferDecide(true, true, 0, false, true, true) == 0);     // residential staged vacant (CloudedCore.VacantRow): deferred
    assert(ClDeferDecide(true, true, 2, false, true, true) == 10);    // tutorial / other lot types: never
    assert(ClDeferDecide(true, true, 1, true, true, false) == 3);     // active lot: never
    assert(ClDeferDecide(true, true, 0, true, true, true) == 3);      // active lot, even staged vacant
    assert(ClDeferDecide(true, true, 1, false, false, false) == 6);   // not on the defer list (unknown = not listed)
    assert(ClDeferDecide(true, false, 1, false, true, false) == 11);  // not a .nhd source
    assert(ClDeferDecide(false, true, 1, false, true, false) == 4);   // switch off
    assert(ClNhdFile(L"C:\\x\\Sunset Valley.nhd") && !ClNhdFile(L"C:\\x\\Sunset Valley.world"));
    char a[128], b[128];
    ClStemKey(L"C:\\u\\CurrentGame.sims3\\Sunset Valley.nhd", a, sizeof a), ClStemKey(L"D:\\g\\Sunset Valley.world", b, sizeof b);
    assert(!strcmp(a, "Sunset_Valley") && !strcmp(a, b));
    ClStemKey(L"C:\\u\\CurrentGame.sims3\\Sunset Valley_0x0859db43ad4b8f2e.nhd", a, sizeof a), assert(!strcmp(a, b));
    ClStemKey(L"C:\\u\\CurrentGame.sims3\\Sunset Valley_0x0859db3c.nhd", a, sizeof a), assert(!strcmp(a, b));  // 1208o sv-saveload: 8 hex
    ClStemKey(L"C:\\u\\CurrentGame.sims3\\Sunset Valley_0x7.nhd", a, sizeof a), assert(!strcmp(a, b));
    ClStemKey(L"C:\\u\\x\\Sunset Valley_0x0859db43ad4b8f2e1.nhd", a, sizeof a), assert(strcmp(a, b) != 0);  // 17 hex: not a copy suffix
    ClStemKey(L"C:\\u\\x\\Sunset Valley_0x.nhd", a, sizeof a), assert(strcmp(a, b) != 0);                   // no digits
    ClStemKey(L"C:\\u\\x\\Sunset Valley_0x08g9.nhd", a, sizeof a), assert(strcmp(a, b) != 0);               // not hex
    ClStemKey(L"C:\\u\\x\\Sunset Valley0x0859db3c.nhd", a, sizeof a), assert(strcmp(a, b) != 0);            // no underscore
    static char buf[2048];
    ClLot l[3] = {{0x4F3A21, 12, 0xABCD, 7, 0}, {0x99, 3, 1, 0, CL_VACANT | CL_PAGED}};  // only the vacant bit is written
    const int k = ClDeferFormat(buf, sizeof buf, 0x1122334455667788ull, 0x42, 0x99AABBCCDDEEFF01ull, l, 2);
    ClU64 g = 0, t = 0, mk = 0;
    ClLot back[3];
    assert(k > 0 && ClDeferHead(buf, k, &g, &t, &mk) && g == 0x1122334455667788ull && t == 0x42 && mk == 0x99AABBCCDDEEFF01ull);
    assert(!ClDeferMarkBad(5, 5) && ClDeferMarkBad(5, 6) && ClDeferMarkBad(0, 5) && ClDeferMarkBad(5, 0) && ClDeferMarkBad(0, 0));  // sec. 233: only the proven file
    assert(ClParseList(buf, k, back, 3) == 2 && back[0].id == 0x4F3A21 && back[0].count == 12 && back[0].census == 0xABCD && back[1].id == 0x99);
    assert(back[0].flags == 0 && back[1].flags == CL_VACANT);
    {   // docs/370 §218.1: the keep bit survives the defer file (it was dropped: the reload skipped the keep lot whole)
        ClLot kl[2] = {{0x77, 4, 1, 0, CL_KEEPS | CL_FOREIGN | CL_PAGED}, {0x78, 5, 1, 0, CL_VACANT}};
        ClLot kb[2];
        const int kk = ClDeferFormat(buf, sizeof buf, 1, 2, 3, kl, 2);
        assert(kk > 0 && ClParseList(buf, kk, kb, 2) == 2 && kb[0].flags == CL_KEEPS && kb[1].flags == CL_VACANT);
        assert(ClDeferKeepWhy(kb[0].flags) == 14 && ClDeferKeepWhy(kb[1].flags) == 0);  // a keep row is never deferred
        const char* old = "# clouded defer 1 guid=0000000000000001 ticks=0000000000000002\n0000000000000077 4 00000001 0 0\n";  // an older file: no keep bit
        assert(ClParseList(old, strlen(old), kb, 2) == 1 && ClDeferKeepWhy(kb[0].flags) == 0);  // its rows read; sec. 233: ClReadDefer drops it, it names no file
        assert(ClDeferHead(old, strlen(old), &g, &t, &mk) && g == 1 && t == 2 && mk == 0);
    }
    assert(!ClDeferHead("# clouded born-skip 1 size=1 time=2\n", 34, &g, &t, &mk));
    assert(ClDeferMatchPure(7, 9, 7, 9) == 1 && !ClDeferMatchPure(7, 9, 7, 8) && !ClDeferMatchPure(7, 9, 6, 9) && !ClDeferMatchPure(0, 0, 0, 0));  // no list: never
    // rows: id 0 ok + stack 4, 1 bind fails, 2 component +0x20 (skipped), 3 component +0x22 (bound, flagged), 5 gone, 6 no component
    const ClRow rows[] = {{0, 0, 10, 4}, {1, 0, 11, -1}, {2, 0, 12, 0}, {3, 0, 13, -1}, {5, 0, 15, 0}, {6, 0, 16, 0}};
    const ClBindOps ops = {TbFind, TbComp, TbBind, TbStack, TbFlag};
    DWORD out[8];
    int nb = 0;
    assert(ClBindRows(rows, 6, true, &ops, out, 8, &nb) == 2 && nb == 2 && out[0] == 10 && out[1] == 13);
    assert(g_tbBindCalls == 3 && g_tbStackN == 1 && g_tbStack[0] == 4);
    assert(g_tbObj[2] == 0x400000 && g_tbObj[4] == 0x400000 && g_tbObj[1] == 0 && g_tbObj[3] == 0);  // failed bind and +0x22 flagged
    g_tbStackN = 0, ClBindRows(rows, 1, false, &ops, out, 8, &nb), assert(g_tbStack[0] == -1);  // 0x11E90F5 off: stack -1
    // 1209f: rows are counted from begin, never from an end pointer read before the slot (an empty vector is null; a push reallocates)
    assert(ClRowsIn(0, 0) == 0 && ClRowsIn(0x1000, 0x1000) == 0 && ClRowsIn(0x0B000000, 0x0B000020) == 2);
    assert(ClRowsIn(0x1000, 0x1008) == 0 && ClRowsIn(0x1010, 0x1000) == 0 && ClRowsIn(0, 0x0B000020) == 0);  // torn, reversed, null begin
    // deferred rows: not born (manifest skips them), Done drops them from the deferred count
    g_clSetN = 1, g_clDefN = 1, g_clSet[0] = l[0], g_clSet[0].defer = CL_SLDEF;
    assert(!(CL_SLDEF & (CL_DEF_STAIRS | CL_DEF_POOL | CL_DEF_PLAT | CL_DEF_LATE | CL_SAME)));  // own bit in the session-only word
    ClDoneImpl(0x4F3A21, 0, 1);
    assert(g_clSetN == 0 && g_clDefN == 0);
    printf("clouded saveload: PASS\n");
}

// docs/389 N1 (c) + S2 (docs/51 I-718-1) and N1 (d): random equivalence of the lot memo (ClFindLotIn) against the full walk
// (ClFindIn) and of the pair index (ClPairFind) against the linear first-row search, 300 rounds each, over random add / erase /
// move / reorder / vector realloc / vt kill / id reuse / lot-remove sequences on a fake world tree (top vector, three layers,
// one nested on odd rounds). Every mode must answer exactly as the walk: strict worlds (unique lot ids, layers stay attached),
// duplicate lot ids added anywhere in walk order (docs/51 I-722-1) and a nested layer erased from its parent with its lots
// (the lots' own vector unchanged, I-722-2); the memo replays the walk records up to its node, so neither changes the answer.
static unsigned ClTrRand(unsigned& s) { s = s * 1103515245u + 12345u; return (s >> 8) & 0xFFFFFF; }
struct ClTrRow { ClU64 lot, obj; };
static void TestClCacheRandom(int* gapDup, int* gapLayer) {
    const bool live0 = g_clLive;
    g_clLive = true;
    enum { NLOT = 24, NLAY = 3, TOP = NLAY, NC = NLAY + 1, CAP = 48 };
    static __declspec(align(16)) u8 lotm[NLOT][0x420], laym[NLAY][0xB8], wmm[0xB4];
    static DWORD vec[2][NC][CAP];  // two buffers per container: a realloc moves the vector to the other one
    static DWORD junk = 0x01079D68;
    const DWORD wm = (DWORD)(uintptr_t)wmm;
    int n[NC], buf[NC], parent[NLAY];
    auto lotp = [&](int i) { return (DWORD)(uintptr_t)lotm[i]; };
    auto layp = [&](int y) { return (DWORD)(uintptr_t)laym[y]; };
    auto hold = [&](int c) { return c == TOP ? wm + 0x9C : layp(c) + 0xA0; };
    auto pub = [&](int c) { const DWORD b = (DWORD)(uintptr_t)vec[buf[c]][c]; CL_RD(hold(c)) = b, CL_RD(hold(c) + 4) = b + (DWORD)n[c] * 4; };
    auto push = [&](int c, DWORD node) { if (n[c] < CAP) vec[buf[c]][c][n[c]++] = node, pub(c); };
    auto erase = [&](int c, int k) { memmove(&vec[buf[c]][c][k], &vec[buf[c]][c][k + 1], (n[c] - k - 1) * 4), n[c]--, pub(c); };
    auto findIn = [&](int c, DWORD node) { for (int k = 0; k < n[c]; k++) if (vec[buf[c]][c][k] == node) return k; return -1; };
    int strict = 0, dup = 0, lay = 0;
    long checks = 0;
    for (int mode = 0; mode < 3; mode++)  // 0 strict, 1 + duplicate ids, 2 + nested layer erase
        for (unsigned round = 1; round <= 300u; round++) {
            unsigned s = round * 2654435761u + (unsigned)mode * 7919u;
            ClLmDrop();
            ClU64 nextId = 0x2000;
            for (int c = 0; c < NC; c++) n[c] = 0, buf[c] = 0;
            for (int y = 0; y < NLAY; y++) memset(laym[y], 0, 0xB8), CL_RD(layp(y)) = CL_LAYER_VT;
            parent[0] = TOP, parent[1] = TOP, parent[2] = (round & 1) ? 1 : TOP;
            for (int c = 0; c < NC; c++) pub(c);
            push(TOP, layp(0)), push(TOP, 0), push(TOP, (DWORD)(uintptr_t)&junk), push(TOP, layp(1)), push(parent[2], layp(2));
            for (int i = 0; i < NLOT; i++) {
                memset(lotm[i], 0, 0x420), CL_RD(lotp(i)) = CL_LOT_VT, CL_RD(lotp(i) + 0x48) = 0x100 + i, CL_RD(lotp(i) + 0x4C) = 0x6C11001C;
                if (ClTrRand(s) % 4) push(ClTrRand(s) % NC, lotp(i));
            }
            for (int step = 0; step < 40; step++) {
                const int op = (int)(ClTrRand(s) % 8), c = (int)(ClTrRand(s) % NC), i = (int)(ClTrRand(s) % NLOT);
                int at = -1;
                for (int d = 0; d < NC && at < 0; d++) if (findIn(d, lotp(i)) >= 0) at = d;
                bool dupNow = false;
                if (op == 0 && at < 0) push(c, lotp(i));                                       // a lot joins the world
                else if (op == 1 && at >= 0) erase(at, findIn(at, lotp(i)));                   // mid-session lot removal (vector erase)
                else if (op == 2 && n[c] > 1) {                                                // reorder
                    const int a = (int)(ClTrRand(s) % n[c]), b = (int)(ClTrRand(s) % n[c]);
                    const DWORD t = vec[buf[c]][c][a];
                    vec[buf[c]][c][a] = vec[buf[c]][c][b], vec[buf[c]][c][b] = t;
                } else if (op == 3 && at >= 0) erase(at, findIn(at, lotp(i))), push(c, lotp(i));  // move to another vector
                else if (op == 4) {                                                            // the vector grows into a new buffer
                    memcpy(vec[buf[c] ^ 1][c], vec[buf[c]][c], (size_t)n[c] * 4), buf[c] ^= 1, pub(c);
                } else if (op == 5) CL_RD(lotp(i)) = CL_RD(lotp(i)) == CL_LOT_VT ? 0 : CL_LOT_VT;  // freed / reused node memory
                else if (op == 6) {
                    if (mode == 1 && ClTrRand(s) % 2) {                                        // duplicate id (outside the contract)
                        const int j = (int)(ClTrRand(s) % NLOT);
                        CL_RD(lotp(i) + 0x48) = CL_RD(lotp(j) + 0x48), CL_RD(lotp(i) + 0x4C) = CL_RD(lotp(j) + 0x4C), dupNow = j != i;
                    } else if (at < 0) CL_RD(lotp(i) + 0x48) = (DWORD)nextId++;               // a free lot comes back with a new id
                } else if (op == 7) {
                    if (mode == 2 && parent[2] == 1 && findIn(1, layp(2)) >= 0) erase(1, findIn(1, layp(2)));  // nested layer erased
                    else if (findIn(c, 0) >= 0) erase(c, findIn(c, 0));
                    else push(c, 0);                                                           // a null slot comes or goes
                }
                (void)dupNow;
                // the walk once per step, then searched as ClFindIn does (first match): a walk is ~60 VirtualQuery, and a build this machine
                // never ran before answers those 5x slower or worse on its first run (Defender, inferred): 14 s became minutes, read as a hang
                static DWORD walk[NLOT * NC * 2];
                const int nw = ClCollect(CL_RD(wm + 0x9C), CL_RD(wm + 0xA0), walk, NLOT * NC * 2, 0);
                assert(nw <= NLOT * NC * 2);
                for (int p = 0; p < 6; p++) {
                    const int j = (int)(ClTrRand(s) % (NLOT + 2));
                    const ClU64 id = j < NLOT ? (CL_RD(lotp(j) + 0x48) | (ClU64)CL_RD(lotp(j) + 0x4C) << 32) : j == NLOT ? 0x77 : 0;
                    const DWORD got = ClFindLotIn(wm, id), want = [&]() -> DWORD { for (int w = 0; w < nw; w++) if (CL_RD(walk[w] + 0x48) == (DWORD)id && CL_RD(walk[w] + 0x4C) == (DWORD)(id >> 32)) return walk[w]; return 0; }();
                    checks++;
                    if (got != want) (mode == 0 ? strict : mode == 1 ? dup : lay)++;
                    if (got != want) printf("lot memo != walk: mode %d round %u step %d op %d id %I64X\n", mode, round, step, op, id);
                }
            }
        }
    ClLmDrop();
    // pair index = linear first-row search: rows change only with a generation bump (the caller's contract) or a count change
    static ClTrRow pr[320];
    int pairBad = 0;
    for (unsigned round = 1; round <= 300; round++) {
        unsigned s = round * 40503u + 17u;
        int np = (int)(ClTrRand(s) % 300);
        DWORD gen = round * 1000;
        for (int i = 0; i < np; i++) pr[i].lot = (ClU64)(ClTrRand(s) % 6) << 32 | 0x1C, pr[i].obj = ClTrRand(s) % 40;
        ClPairIx px = {};
        for (int step = 0; step < 30; step++) {
            const int op = (int)(ClTrRand(s) % 5);
            if (op == 0 && np) pr[ClTrRand(s) % np].obj = ClTrRand(s) % 40, gen++;                // a row changes: new generation
            else if (op == 1 && np < 320) pr[np].lot = (ClU64)(ClTrRand(s) % 6) << 32 | 0x1C, pr[np].obj = ClTrRand(s) % 40, np++;  // add: count moves
            else if (op == 2 && np) np--;                                                       // last row dropped: count moves
            else if (op == 3 && np) { const int k = (int)(ClTrRand(s) % np); pr[k] = pr[np - 1], np--, gen++; }  // swap-remove
            for (int p = 0; p < 10; p++) {
                const ClU64 lot = (ClU64)(ClTrRand(s) % 7) << 32 | 0x1C, obj = ClTrRand(s) % 42;
                int want = -1;
                for (int i = 0; i < np && want < 0; i++) if (pr[i].obj == obj && pr[i].lot == lot) want = i;
                if (ClPairFind(px, pr, np, gen, lot, obj) != want) pairBad++;
            }
        }
        ClPairFree(px);
    }
    printf("clouded cache random: lot memo %ld checks, mismatches: strict %d, duplicate id %d, nested layer erased %d; pair index mismatches %d\n",
           checks, strict, dup, lay, pairBad);
    assert(strict == 0 && dup == 0 && lay == 0 && pairBad == 0);
    if (gapDup) *gapDup = dup;
    if (gapLayer) *gapLayer = lay;
    g_clLive = live0;
}

#include "clouded-offload-test.h"  // TestClOffload (docs/395)
static int g_clTestWrites;
static DWORD __fastcall ClTestWrite(DWORD, DWORD, DWORD, DWORD, DWORD) { return g_clTestWrites++, 1; }
#include "clouded-carry-test.h"  // TestClCarry (docs/1001)
// docs/67 §49 QtDiag (tap, windows, own stubs) and §50 quit-esp line: log only, the stubs pass the call through unchanged
#ifndef TS3A_TABLE
static DWORD g_qttGot[4];
static DWORD __cdecl QttTarget(DWORD a, DWORD b, DWORD c) { g_qttGot[0]++, g_qttGot[1] = a, g_qttGot[2] = b, g_qttGot[3] = c; return 0x51; }
static DWORD WINAPI QttOtherThread(void*) { DWORD slot[4] = {0, 0xAAAA, 0, 0}; ClQtTap(0, slot); return 0; }
static void TestClQtDiag() {
    wchar_t dir[MAX_PATH], path[MAX_PATH];
    GetTempPathW(MAX_PATH, dir), GetTempFileNameW(dir, L"qtt", 0, path);
    const HANDLE saved = g_log;
    g_log = CreateFileW(path, GENERIC_READ | GENERIC_WRITE, FILE_SHARE_READ, NULL, CREATE_ALWAYS, FILE_FLAG_DELETE_ON_CLOSE, NULL);
    assert(g_log != INVALID_HANDLE_VALUE);
    typedef DWORD(__cdecl * Fn)(DWORD, DWORD, DWORD);
    g_clQtTramp[0] = g_clQtTramp[1] = (void*)QttTarget;
    const Fn ins = (Fn)ClQtStub0, leaf = (Fn)ClQtStub1;
    ClQtBegin(7);  // off: no window opens
    assert(ins(1, 2, 3) == 0x51 && g_qttGot[0] == 1 && g_qttGot[1] == 1 && g_qttGot[2] == 2 && g_qttGot[3] == 3);
    assert(!g_clQt.lot && !g_clQt.ins);
    g_clQtOn = true;
    ClQtBegin(7);
    ins(0x100, 0, 0), ins(0x100, 0, 0), ins(0x100, 0, 0), ins(0x200, 0, 0), ins(0x100, 0, 0);
    assert(leaf(4, 5, 6) == 0x51 && g_qttGot[3] == 6);
    assert(g_clQt.ins == 5 && g_clQt.leaf == 1 && g_clQt.maxSameFp == 3 && g_clQt.sameFp == 1 && g_clQt.la == 4 && g_clQt.lb == 5 && g_clQt.lc == 6);
    assert(g_clQt.slotLo <= g_clQt.slotHi);
    const HANDLE th = CreateThread(NULL, 0, QttOtherThread, NULL, 0, NULL);
    WaitForSingleObject(th, INFINITE), CloseHandle(th);
    assert(g_clQt.ins == 5);  // the page-in's thread only
    ClQtDone(8);  // another lot: nothing
    assert(g_clQt.lot == 7 && !strcmp(g_clQt.phase, "load"));
    ClQtDone(7);
    assert(g_clQt.lot == 7 && !strcmp(g_clQt.phase, "post") && !g_clQt.ins && !g_clQt.leaf && !g_clQt.maxSameFp);
    assert(ClQtIn(0x1000, 0x1000, 0x10) && ClQtIn(0x100F, 0x1000, 0x10) && !ClQtIn(0x1010, 0x1000, 0x10) && !ClQtIn(0xFFF, 0x1000, 0x10) && !ClQtIn(5, 0, 0x10));
    ClQuitEsp("selftest");
    char b[2048] = {};
    DWORD n = 0;
    SetFilePointer(g_log, 0, NULL, FILE_BEGIN), ReadFile(g_log, b, sizeof b - 1, &n, NULL);
    CloseHandle(g_log), g_log = saved;
    const char* e = strstr(b, "qt-diag end lot=0x0000000000000007 phase=load ");
    assert(e && strstr(e, " ins=5 leaf=1 ") && strstr(e, " same-fp-max=3") && !strstr(e + 1, "qt-diag end"));
    const char* q = strstr(b, "clouded: quit-esp at=selftest ");
    assert(q && strstr(q, " on-stack=1 ") && strstr(q, IsThreadAFiber() ? " is-fiber=1 " : " is-fiber=0 "));
    g_clQtOn = false, g_clQtTramp[0] = g_clQtTramp[1] = NULL, memset((void*)&g_clQt, 0, sizeof g_clQt);
    printf("clouded QtDiag tap / windows / stubs and quit-esp line ok\n");
}
#endif
static void TestClouded() {
    TestClSliced();  // docs/384 §13, docs/370 §113
    TestClOffload();  // docs/395 [Clouded] Offload
    TestClCarry();  // docs/1001 [Clouded] CarrySave pure part
    if (!GetEnvironmentVariableA("TS3_CL_NO_RANDOM", NULL, 0)) TestClCacheRandom(NULL, NULL);  // docs/389 N1 (c) / (d), S2 I-718-1 (env: the mutation runner's old-suite run)
#ifndef TS3A_TABLE
    TestClQtDiag();  // docs/67 §49, §50
    ClLot l[4];
    {  // docs/394 §14 [Clouded] HouseboatVisual: 'h' line round trip, old list readers skip it, damaged lines refused, show rule
        ClHbv h = {}, back[2] = {};
        h.lot = 0x0123456789ABCDEFull, h.hull = 0x00000000DEADBEEFull, h.key[0] = 0x11, h.key[1] = 0x22, h.key[2] = 0x01661233, h.key[3] = 0;
        for (int i = 0; i < 16; i++) h.hm[i] = 0x3F800000u + i, h.cm[i] = 0xBF800000u - i;
        char hb[600];
        const int hk = ClHbvFormat(hb, sizeof hb, h);
        assert(hk > 0 && hb[hk - 1] == '\n');
        assert(ClParseHbv(hb, hk, back, 2) == 1 && back[0].lot == h.lot && back[0].hull == h.hull && !memcmp(back[0].key, h.key, sizeof h.key));
        assert(!memcmp(back[0].hm, h.hm, sizeof h.hm) && !memcmp(back[0].cm, h.cm, sizeof h.cm) && back[0].state == 0 && back[0].obj == 0);
        ClLot hl[2];
        assert(ClParseList(hb, hk, hl, 2) == 0);  // an 'h' line is no lot row
        char cut[600];
        memcpy(cut, hb, hk), cut[hk - 10] = '\n';  // drops the last word (35 of 36)
        assert(ClParseHbv(cut, hk - 9, back, 2) == 0);                                // short line: refused
        assert(ClParseHbv("h 0 1 1 2 3 4\n", 14, back, 2) == 0);                      // lot 0: refused
        assert(ClHbvWhy(true, true, false, true, false) == 0);   // listed, clouded, hull gone, same hull: show
        assert(ClHbvWhy(false, true, false, true, false) == 1);
        assert(ClHbvWhy(true, true, false, true, true) == 5);    // household / active lot / unknown world: never
        assert(ClHbvWhy(true, false, false, true, true) == 5);   // household before every other rule
        assert(ClHbvWhy(true, false, false, true, false) == 2);  // paged in
        assert(ClHbvWhy(true, true, true, true, false) == 3);    // EA finds the hull again
        assert(ClHbvWhy(true, true, false, false, false) == 4);  // the lot names another hull than the list
    }
    const char* txt = "# x\n00000000004f3a21 214 0a0b0c0d 5120\r\nzz\n0000000000000007 3 0 0 2\n\n";
    assert(ClParseList(txt, strlen(txt), l, 4) == 2 && l[0].id == 0x4F3A21 && l[0].count == 214 && l[0].census == 0x0A0B0C0D && l[0].worth == 5120);
    assert(l[1].id == 7 && l[1].count == 3 && l[1].flags == CL_VACANT && l[0].ext == 0 && l[1].ext == 0);  // §55: 5 columns read ext = 0
    {  // docs/370 §55 row layout: the masks of each word are pairwise disjoint and cover the word; a 6th column is the ext word
        const DWORD fm[] = {CL_FOREIGN, CL_VACANT, CL_REFILL, CL_WBDATA, CL_KEEPS, CL_PROXY, CL_PROXY_KINDS, CL_PROXY_WSTART, CL_PROXY_WEND, CL_PAGED, CL_VTYPE};
        const DWORD xm[] = {CL_EXT_UNIT, CL_EXT_CWT, CL_EXT_PICK, CL_EXT_NOTEMPTY, CL_EXT_CESPAWNER, CL_EXT_COST, CL_EXT_ADVKEYS};
        DWORD fa = 0, xa = 0;
        for (DWORD m : fm) assert(m && !(fa & m)), fa |= m;
        for (DWORD m : xm) assert(m && !(xa & m)), xa |= m;
        assert(fa == 0xFFFFFFFFu && xa == 0xFFFFFFFFu);
        {  // §70.5 adventure-key lines: parsed only from 't' lines, key to the line end, non-ASCII / empty refused; row parsers skip them
            static ClAdvKey ak[4];
            const char* kt = "t 00000000000000aa 00000000000000bb Tomb Room A\r\nt 1 2 \nk 1 2\nt 3 4 Key\x7f\n00000000000000aa 3 0 0 0\nt 5 6 k2\n";
            assert(ClParseKeys(kt, strlen(kt), ak, 4) == 2 && ak[0].lot == 0xAA && ak[0].obj == 0xBB && !strcmp(ak[0].key, "Tomb Room A") && !strcmp(ak[1].key, "k2"));
            ClLot lr[4];
            ClCloud cr[4];
            assert(ClParseList(kt, strlen(kt), lr, 4) == 1 && lr[0].id == 0xAA && ClParseCloud(kt, strlen(kt), cr, 4) == 1);
            assert(ClKeyOk("a b") && !ClKeyOk("") && !ClKeyOk("a\tb"));
        }
        ClLot x[1];
        const char* six = "0000000000000009 4 0 0 3221225474 4294967103\n";  // venue 0xC0 + vacant; tomb keys, cost max, pick, cwt, unit 15
        assert(ClParseList(six, strlen(six), x, 1) == 1 && x[0].flags == (0xC0000000u | CL_VACANT) && x[0].ext == 0xFFFFFF3Fu);
        static char b6[256];
        static ClLot r6[1];
        ClU64 g6, t6, s6, m6;
        wchar_t w6[MAX_PATH];
        const int n6 = ClFormat(b6, sizeof b6, 1, 2, 3, 4, L"-", x, 1);
        assert(n6 > 0 && ClParse(b6, (size_t)n6, &g6, &t6, &s6, &m6, w6, r6, 1) == 1 && r6[0].ext == 0xFFFFFF3Fu && r6[0].flags == x[0].flags);
    }
    // §41.7 born gate: a born id not being paged in skips; the paged-in id, an unknown id and id 0 run the creator
    assert(ClDeferPure(7, l, 2, 0) == 1 && ClDeferPure(7, l, 2, 7) == 0 && ClDeferPure(8, l, 2, 0) == 0 && ClDeferPure(0, l, 2, 0) == 0);
    // §236: only the lot being paged in is our own load call; no page-in in flight, another lot and id 0 are EA's loads
    assert(ClOwnLoad(7, 7) && !ClOwnLoad(0, 7) && !ClOwnLoad(7, 8) && !ClOwnLoad(0, 0));
    assert(ClParseList(txt, strlen(txt), l, 1) == 1);  // capped
    // §56 keep: 'k' cloud rows are skipped by the lot parser, read by ClParseCloud; the gate acts only on its own mode
    {
        const char* kt = "# x\n0000000000000007 3 0 0 16\nk 0000000000000007 00000000000000a1\r\nk 7 0\nk zz\nk 0000000000000007 00000000000000a2\n";
        ClLot kl[4];
        assert(ClParseList(kt, strlen(kt), kl, 4) == 1 && kl[0].id == 7 && kl[0].flags == CL_KEEPS);
        assert(ClParseCloud(kt, strlen(kt), g_clCloud, CL_CLOUD_MAX) == 2 && g_clCloud[0].obj == 0xA1 && g_clCloud[1].obj == 0xA2);
        g_clCloudN = 2;
        assert(ClClouds(7, 0xA1) && !ClClouds(7, 0xA3) && !ClClouds(8, 0xA1) && ClCloudCount(7) == 2 && ClCloudCount(8) == 0);
        assert(ClGateAct(1, true, false, false) == 1 && ClGateAct(1, false, false, false) == 0 && ClGateAct(1, false, true, true) == 0);   // born: cloud ids flagged, kept load
        // page-in, merged rule: live twins (§219, cloud-list too §219.3); a kept id destroyed since twins (§56.5); neither list, dead: loads
        assert(ClGateAct(2, false, true, false) == 2 && ClGateAct(2, true, true, false) == 2 && ClGateAct(2, false, false, true) == 2);
        assert(ClGateAct(2, true, false, true) == 0 && ClGateAct(2, true, false, false) == 0 && ClGateAct(2, false, false, false) == 0);
        assert(ClGateAct(0, true, true, true) == 0 && ClGateAct(0, false, false, false) == 0);   // off: EA as is
        // §56.5 keep identity: the kept count is the kept ids live on the lot, never row count minus cloud list. China diner 1210:
        // census count 5 (a spawn set and effects left out), cloud list 13 -> old formula 5 - 13 = -8 kept, the lot never paged in.
        // Three kept kinds: rabbit hole 0xB1 (+ its slotted child 0xB2), role giver 0xB3, a generic object the lot query missed 0xB4.
        {
            ClKeptReset();
            const ClU64 lot = 9;
            ClKeptAdd(lot, 0xB1), ClKeptAdd(lot, 0xB2), ClKeptAdd(lot, 0xB3), ClKeptAdd(lot, 0xB4), ClKeptAdd(lot, 0xB1), ClKeptAdd(lot, 0);
            assert(g_clKeptN == 4 && ClKeptCount(lot) == 4 && ClKeptCount(8) == 0);  // no duplicate, no id 0
            assert(ClKept(lot, 0xB3) && !ClKept(8, 0xB3) && !ClKept(lot, 0xC1) && !ClKept(lot, 0));
            // page-in: lot holds kept 0xB1 0xB3 0xB4 (0xB2 destroyed by the game), a script spawn 0xC1 and a pond 0xC2
            const ClU64 live[] = {0xB1, 0xC1, 0xB3, 0xC2, 0xB4};
            const int kept = ClKeptLive(lot, live, 5);
            assert(kept == 3 && kept >= 0 && kept <= 5);
            assert(ClBeforeOk(5 - kept, ClHintBeside(5, kept)));  // the hint (every object left, kept included) matches the rest
            const ClU64 none[] = {0xC1};
            assert(ClKeptLive(lot, none, 1) == 0 && ClKeptLive(lot, live, 0) == 0);
            // identity full: further ids are refused, the assert counts once, the page-in falls back to twin every non-cloud record
            const LONG asserts = g_clKeepAssert;
            g_clKeptN = CL_CLOUD_MAX;
            ClKeptAdd(lot, 0xD1), ClKeptAdd(lot, 0xD2);
            assert(g_clKeptFull && g_clKeepAssert == asserts + 1 && g_clKeptN == CL_CLOUD_MAX);
            ClKeptReset();
            assert(g_clKeptN == 0 && !g_clKeptFull && !ClKept(lot, 0xB1));
        }
        // docs/1003 RabbitHoleCloud: the arm adds the kept id for the lot being paged out only; a keep row is a page row + CL_KEEPS
        {
            ClKeptReset(), g_clOutKeep = 0;
            assert(ClRhKeepArm(false, 7, 7, 0xB1) == -1 && g_clOutKeep == 0 && !ClKept(7, 0xB1));   // switch off: nothing armed
            assert(ClRhKeepArm(true, 0, 7, 0xB1) == -1 && ClRhKeepArm(true, 8, 7, 0xB1) == -1);   // no cycle open / another lot
            assert(ClRhKeepArm(true, 7, 7, 0) == -1 && ClRhKeepArm(true, 7, 0, 0xB1) == -1 && g_clOutKeep == 0);
            assert(ClRhKeepArm(true, 7, 7, 0xB1) == 1 && ClRhKeepArm(true, 7, 7, 0xB2) == 2 && ClRhKeepArm(true, 7, 7, 0xB1) == 2);
            assert(g_clOutKeep == 7 && ClKept(7, 0xB2) && ClGateAct(2, false, false, ClKept(7, 0xB1)) == 2);   // its page-in twins the kept record
            const ClU64 onLot[] = {0xB1, 0xB2};
            assert(ClKeptLive(7, onLot, 2) == 2 && ClBeforeOk(2 - ClKeptLive(7, onLot, 2), ClHintBeside(0, 2)));   // only kept left: the page-in runs
            // the jig 0xB2 died while the lot was out: counted as gone, the page-in still runs, its page record is never restored
            assert(ClKeptLive(7, onLot, 1) == 1 && ClBeforeOk(1 - ClKeptLive(7, onLot, 1), ClHintBeside(0, 1)));
            assert(ClKeptLive(7, onLot, 0) == 0 && ClBeforeOk(0, ClHintBeside(0, 0)) && ClGateAct(2, false, false, ClKept(7, 0xB2)) == 2);
            // the next page-out keeps 0xB1 only: 0xB2 (dead, or an object that pages now) is out of the identity; another lot's stays
            ClKeptAdd(9, 0xB2), g_clOutKeep = 0;
            assert(ClRhKeepArm(true, 7, 7, 0xB1) == 1 && ClKept(7, 0xB1) && !ClKept(7, 0xB2) && ClKept(9, 0xB2));
            // a world load: the old ids match nothing, and 0xB1 as another object of the new world is no kept one
            ClKeptReset(), g_clOutKeep = 0;
            assert(!ClKept(7, 0xB1) && !ClKept(9, 0xB2) && ClKeptLive(7, onLot, 2) == 0 && ClGateAct(2, false, false, ClKept(7, 0xB1)) == 0);
            assert(ClRhKeepArm(true, 7, 7, 0xB1) == 1);
            // kept now, on the mark's cloud list: kept wins on the page-in only
            g_clCloud[0].lot = 7, g_clCloud[0].obj = 0xB1, g_clCloud[1].lot = 7, g_clCloud[1].obj = 0xB3, g_clCloudN = 2, g_clCloudGen++;
            assert(!ClCloudsHere(2, 7, 0xB1) && ClCloudsHere(1, 7, 0xB1) && ClCloudsHere(2, 7, 0xB3) && !ClCloudsHere(0, 7, 0xB3));
            g_clCloudN = 0, g_clCloudGen++;
            for (int i = 0; i < CL_CLOUD_MAX; i++) g_clKept[i].lot = 9, g_clKept[i].obj = i + 1;
            g_clKeptN = CL_CLOUD_MAX, g_clKeptFull = false, g_clKeptGen++, g_clOutKeep = 0;
            assert(ClRhKeepArm(true, 7, 7, 0xD1) == -2 && g_clOutKeep == 0 && !g_clKeptFull);   // table full: refused, the lot stays; the twin-all rule stays off
            g_clKeptN = 1, g_clKeptFull = true, g_clKeptGen++;
            assert(ClRhKeepArm(true, 7, 7, 0xD1) == -2 && g_clOutKeep == 0);
            assert(ClPageRowFlags(false) == CL_PAGED && ClPageRowFlags(true) == (CL_PAGED | CL_KEEPS));
            // an arm is for one cycle and one lot: OutBegin drops a stale arm (an aborted cycle), OutWrite takes it only for its own lot
            ClKeptReset(), g_clOutKeep = 0;
            assert(ClRhKeepArm(true, 7, 7, 0xB1) == 1 && g_clOutKeep == 7);
            ClRhArmBegin();
            assert(g_clOutKeep == 0 && !ClRhArmTake(7));   // the aborted cycle's arm does not reach the next page-out of the lot
            assert(ClRhKeepArm(true, 7, 7, 0xB1) == 1 && !ClRhArmTake(8) && g_clOutKeep == 0);   // another lot's write takes nothing, and clears it
            assert(ClRhKeepArm(true, 7, 7, 0xB1) == 1 && ClRhArmTake(7) && g_clOutKeep == 0 && !ClRhArmTake(7));   // consumed once
            ClKeptReset(), g_clOutKeep = 0;
        }
        {   // §220.5c: a twin's parent row goes before EA's resolver sees it; every other row and context stays
            DWORD x[16] = {CL_XCTX_VT}, sc[16] = {CL_CTX_VT}, ctxs[2] = {(DWORD)(uintptr_t)sc, (DWORD)(uintptr_t)x};
            ClU64 rows[6] = {0xA1, 8, 0, 0xF1, 0x777, 3}, srows[3] = {0xF1, 9, 9};
            const DWORD rb = (DWORD)(uintptr_t)rows, re = rb + 0x30, se = (DWORD)(uintptr_t)(srows + 3);
            x[10] = rb, x[11] = re, sc[10] = (DWORD)(uintptr_t)srows, sc[11] = se;
            u8 saveSet[sizeof g_clIo.set];
            memcpy(saveSet, g_clIo.set, sizeof saveSet);
            ((DWORD*)g_clIo.set)[1] = 2, ((DWORD*)g_clIo.set)[2] = (DWORD)(uintptr_t)ctxs;
            const bool saveOn = g_clTwinLinkOn;
            const int saveN = g_clTwinLinks;
            g_clTwinLinks = 0;
            g_clTwinLinkOn = false, ClTwinLinkDrop(0xF1), assert(x[11] == re);                                  // switch off: EA as is
            g_clTwinLinkOn = true, ClTwinLinkDrop(0xF2), assert(x[11] == re);                                   // no row of its own (no parent)
            ClTwinLinkDrop(0xA1), assert(x[11] == re);                                                           // an older row is not the last one
            ClTwinLinkDrop(0xF1), assert(x[11] == re - 0x18 && x[10] == rb && rows[0] == 0xA1 && rows[1] == 8);  // the twin's row only
            assert(sc[11] == se && g_clTwinLinks == 1);                                                          // the script context keeps its row
            x[11] = rb, ClTwinLinkDrop(0xF1), assert(x[11] == rb && g_clTwinLinks == 1);                         // no rows
            g_clTwinLinkOn = saveOn, g_clTwinLinks = saveN, memcpy(g_clIo.set, saveSet, sizeof saveSet);
        }
        {   // §219.8 twin table: tail marks by fresh id only, take returns and drops only that lot's rows
            g_clTwinN = 0;
            ClTwinAdd(1, 0xA1, 0xF1, 0x100), ClTwinAdd(2, 0xA2, 0xF2, 0x200), ClTwinAdd(1, 0xA3, 0xF3, 0x300);
            ClTwinTail(0xF3), ClTwinTail(0xA1);
            ClTwin t[4];
            assert(ClTwinTake(1, t, 4) == 2 && t[0].id == 0xA1 && t[0].tail == 0 && t[1].fresh == 0xF3 && t[1].tail == 1 && t[1].vt == 0x300);
            assert(g_clTwinN == 1 && g_clTwin[0].lot == 2 && ClTwinTake(1, t, 4) == 0 && ClTwinTake(2, t, 4) == 1);
            assert(g_clTwinN == 0);
        }
        {   // §219 live table: per-lot rows, clear compacts only that lot, read-back by index, cap holds
            g_clKeepLiveN = 0;
            ClKeepLiveAdd(1, 0x10), ClKeepLiveAdd(2, 0x20), ClKeepLiveAdd(1, 0x11);
            assert(ClKeepLiveGet(1, -1) == 2 && ClKeepLiveGet(1, 0) == 0x10 && ClKeepLiveGet(1, 1) == 0x11 && ClKeepLiveGet(1, 2) == 0);
            ClKeepLiveClear(1);
            assert(ClKeepLiveGet(1, -1) == 0 && ClKeepLiveGet(2, -1) == 1 && ClKeepLiveGet(2, 0) == 0x20);
            for (int i = 0; i < CL_KEEP_LIVE_MAX + 5; i++) ClKeepLiveAdd(3, i + 1);
            assert(g_clKeepLiveN == CL_KEEP_LIVE_MAX);
            assert(ClIcExpect(0, 0, 6) == 0);   // no lot rows: 0
            g_clKeepLiveN = 0, ClKeepLiveAdd(0x500000001ULL, 0x0000000A0000000BULL);
            assert(ClIcExpect(1, 5, 6) == 1 && ClIcExpect(1, 5, 0x100) == 0xB && ClIcExpect(1, 5, 0x101) == 0xA && ClIcExpect(1, 5, 0x102) == 0);
            g_clKeepLiveN = 0;
        }
        {   // docs/370 §217.6 K3: a keep re-cloud's own ids replace the list file's for its lot, cleared with the row
            const ClU64 L = 0x1111, M = 0x2222;
            g_clRckN = 0, g_clRckKeptN = 0;
            g_clRck[g_clRckN].lot = L, g_clRck[g_clRckN].obj = 7, g_clRckN++;
            g_clRck[g_clRckN].lot = L, g_clRck[g_clRckN].obj = 8, g_clRckN++;
            g_clRck[g_clRckN].lot = M, g_clRck[g_clRckN].obj = 9, g_clRckN++;
            g_clRckKept[0].lot = L, g_clRckKept[0].kept = 3, g_clRckKeptN = 1;
            assert(ClClouds(L, 7) && ClClouds(L, 8) && !ClClouds(L, 9) && ClCloudCount(L) == 2 && ClRckKept(L) == 3);
            assert(ClGateAct(2, ClClouds(L, 5), true, false) == 2);   // a live kept object's record twins at the page-in
            assert(ClRckClear(L) == 2 && !ClRckHas(L) && ClRckKept(L) == -1 && ClRckHas(M) && ClRckCount(M) == 1);
            assert(ClRckOutOk(true, 2, 1) && !ClRckOutOk(false, 2, 1) && !ClRckOutOk(true, 0, 1) && !ClRckOutOk(true, 2, 0));
            g_clRckN = 0, g_clRckKeptN = 0;
            // docs/394 §15: kept hull / gangway records never reach the page; the ids go with the row
            g_clOmitN = 0;
            g_clOmit[g_clOmitN].lot = L, g_clOmit[g_clOmitN].obj = 7, g_clOmitN++;
            g_clOmit[g_clOmitN].lot = M, g_clOmit[g_clOmitN].obj = 8, g_clOmitN++;
            assert(ClOmits(L, 7) && !ClOmits(L, 8) && !ClOmits(M, 7) && !ClOmits(0, 7) && ClOmitCount(L) == 1);
            {   // the record hook: only the listed id, only while that lot's page is written; anything else reaches EA's writer
                DWORD rec[4] = {0, 0, 7, 0};
                const DWORD r = (DWORD)(uintptr_t)rec, fn = g_clWrecFn;
                g_clWrecFn = (DWORD)(uintptr_t)&ClTestWrite, g_clTestWrites = g_clOmitted = 0, g_clOmitLot = L;
                assert(ClWriteRecord(1, 0, r, 2, 3) == 0 && g_clOmitted == 1 && g_clTestWrites == 0);
                rec[3] = 1;  // same low half, another id
                assert(ClWriteRecord(1, 0, r, 2, 3) == 1 && g_clOmitted == 1 && g_clTestWrites == 1);
                rec[3] = 0, rec[2] = 8;
                assert(ClWriteRecord(1, 0, r, 2, 3) == 1 && g_clOmitted == 1 && g_clTestWrites == 2);
                rec[2] = 7, g_clOmitLot = 0;  // another lot's save, or EA's own
                assert(ClWriteRecord(1, 0, r, 2, 3) == 1 && g_clOmitted == 1 && g_clTestWrites == 3);
                g_clWrecFn = fn, g_clOmitted = 0;
            }
            assert(ClOmitOk(0, false, 0, 0) && ClOmitOk(2, true, 2, 2) && ClOmitOk(2, true, 1, 1));
            assert(!ClOmitOk(2, false, 2, 2) && !ClOmitOk(2, true, 2, 1) && !ClOmitOk(1, true, 0, 1));
            assert(ClRckRecount(4, CL_PAGED | CL_KEEPS, 1) && !ClRckRecount(5, CL_PAGED | CL_KEEPS, 1) && !ClRckRecount(4, CL_PAGED, 1));
            assert(!ClRckRecount(4, CL_KEEPS, 1) && !ClRckRecount(4, CL_PAGED | CL_KEEPS, -1));
            ClRckClear(L);
            assert(ClOmitCount(L) == 0 && ClOmitCount(M) == 1);
            g_clOmitN = 0;
        }
        assert(ClParseCloud(kt, strlen(kt), g_clCloud, 1) == 1);       // capped
        g_clCloudN = 0;
    }
    // §57 record skip: gate choice, index round trip (every header byte refused when changed), pick list, hash
    {
        assert(RkAct(1, true, false, false, true) == 1 && RkAct(1, true, false, false, false) == 0 && RkAct(1, false, false, false, true) == 0);
        assert(RkAct(2, true, true, false, true) == 0 && RkAct(2, true, true, true, true) == 1 && RkAct(2, false, false, false, true) == 1);
        assert(RkAct(2, false, false, false, false) == 2 && RkAct(2, true, true, true, false) == 2 && RkAct(0, true, true, false, true) == 0);
        static RkRow rr[3] = {{7, 0xA1, 0x11, 100, 40}, {7, 0xA2, 0x22, 140, 12}, {9, 0xB1, 0x33, 600, 8}};
        static u8 ib[512];
        static RkRow rb[4];
        const DWORD n = RkFormatIndex(ib, sizeof ib, 0x1234, 0x5678, rr, 3);
        assert(n == 28 + 3 * sizeof(RkRow) && RkFormatIndex(ib, n - 1, 0x1234, 0x5678, rr, 3) == 0);
        assert(RkParseIndex(ib, n, 0x1234, 0x5678, rb, 4) == 3 && rb[1].obj == 0xA2 && rb[1].start == 140 && rb[1].len == 12 && rb[2].hash == 0x33);
        assert(RkParseIndex(ib, n, 0x1235, 0x5678, rb, 4) == -2 && RkParseIndex(ib, n, 0x1234, 0x5679, rb, 4) == -2);  // world file changed
        assert(RkParseIndex(ib, n, 0x1234, 0x5678, rb, 2) == -3 && RkParseIndex(ib, n - 1, 0x1234, 0x5678, rb, 4) == -3);
        for (int b = 0; b < 8; b++) {  // magic / version mutated
            ib[b] ^= 0x40;
            assert(RkParseIndex(ib, n, 0x1234, 0x5678, rb, 4) == -1);
            ib[b] ^= 0x40;
        }
        assert(RkIndexHash(rr, 3) != RkIndexHash(rr, 2) && RkFnv(RK_FNV0, (const u8*)"a", 1) == 0xAF63DC4C8601EC8Cull);
        const char* pk = "# 1234 5678\ns 0000000000000007 00000000000000a1\r\ns 7 0\nzz\ns 9 b1\n";
        static RkKey pkl[4];
        assert(RkParsePick(pk, strlen(pk), 0x1234, 0x5678, pkl, 4) == 2 && pkl[0].obj == 0xA1 && pkl[1].lot == 9 && pkl[1].obj == 0xB1);
        assert(RkParsePick(pk, strlen(pk), 0x1234, 0x5679, pkl, 4) == -1 && RkParsePick(pk, strlen(pk), 0x1234, 0x5678, pkl, 1) == 1);
        assert(RkHas(pkl, 2, 9, 0xB1) && !RkHas(pkl, 2, 9, 0xA1) && RkDrop(pkl, 2, 7, 0xA1) == 1 && pkl[0].obj == 0xB1 && RkDrop(pkl, 1, 7, 0xA1) == 1);
        memcpy(g_rkRow, rr, sizeof rr), g_rkRowN = 3;
        assert(RkFind(7, 0xA2) == &g_rkRow[1] && !RkFind(9, 0xA2) && RkLotRows(7) == 2 && RkLotRows(8) == 0);
        g_rkRowN = 0;
    }
    // docs/370 sec. 69: 'r' rabbit-hole records: 9 fields or skipped; lot and cloud parsers ignore them; the IC reads by index
        const char* rt = "0000000000000007 3 0 0 16\nr 0000000000000007 a1 0 3c 0 42c80000 0 43480000 0\r\nr 7 1 2\nr 0 1 2 3 4 5 6 7 8\nk 0000000000000007 a2\n";
        ClLot rl[4];
        assert(ClParseList(rt, strlen(rt), rl, 4) == 1 && ClParseCloud(rt, strlen(rt), g_clCloud, CL_CLOUD_MAX) == 1);
        g_clRhN = ClParseRh(rt, strlen(rt), g_clRh, CL_RH_MAX);
        assert(g_clRhN == 1 && g_clRh[0].lot == 7 && g_clRh[0].v[0] == 0xA1 && g_clRh[0].v[2] == 0x3C && g_clRh[0].v[6] == 0x43480000);
        assert(ClRhRecImpl(-1, 0) == 1 && ClRhRecImpl(0, 0) == 7 && ClRhRecImpl(0, 1) == 0 && ClRhRecImpl(0, 2) == 0xA1 && ClRhRecImpl(0, 8) == 0x43480000);
        assert(ClRhRecImpl(1, 2) == 0 && ClRhRecImpl(0, 10) == 0 && ClParseRh(rt, strlen(rt), g_clRh, 0) == 0);
        // sec. 62.7: 13-field line = draw point v8..v10 with v11 == 1; any other v11, or 10..12 fields, skipped
        const char* rt2 = "r 9 1 2 3 4 5 6 7 8 41200000 42000000 41a00000 1\nr 9 1 2 3 4 5 6 7 8 1 2 3 2\nr 9 1 2 3 4 5 6 7 8 1\n";
        g_clRhN = ClParseRh(rt2, strlen(rt2), g_clRh, CL_RH_MAX);
        assert(g_clRhN == 1 && ClRhRecImpl(0, 10) == 0x41200000 && ClRhRecImpl(0, 12) == 0x41A00000 && ClRhRecImpl(0, 13) == 1 && ClRhRecImpl(0, 14) == 0);
        g_clRhN = 0;
    static char buf[4096];
    static ClLot back[4];
    ClU64 gid, t, s, tm;
    wchar_t src[MAX_PATH];
    int k = ClFormat(buf, sizeof buf, 0x1122334455667788ull, 0x99, 123456789ull, 0xABCDEFull, L"C:\\G\\Sunset Valley.world", l, 2);
    assert(k > 0 && ClParse(buf, (size_t)k, &gid, &t, &s, &tm, src, back, 4) == 2 && gid == 0x1122334455667788ull && t == 0x99 && s == 123456789ull && tm == 0xABCDEF);
    assert(!wcscmp(src, L"C:\\G\\Sunset Valley.world") && back[0].worth == 5120 && back[1].flags == CL_VACANT);
    assert(ClParse("clouded-born 2 guid=1\n", 22, &gid, &t, &s, &tm, src, back, 4) < 0 && ClParse("x", 1, &gid, &t, &s, &tm, src, back, 4) < 0);
    k = ClFormat(buf, sizeof buf, 0x77, 0xA0, 0, 0, L"-", l, 0);  // 0-lot manifest
    assert(k > 0 && ClParse(buf, (size_t)k, &gid, &t, &s, &tm, src, back, 4) == 0 && t == 0xA0 && !wcscmp(src, L"-"));
    ClU64 ls = 0, lt = 0;
    const char* hd = "# clouded born-skip 1 size=80331776 time=01db3f00aabbccdd\n0000000000000007 3\n";
    assert(ClListHead(hd, strlen(hd), &ls, &lt) && ls == 80331776ull && lt == 0x01DB3F00AABBCCDDull);
    assert(!ClListHead("# atlas born-skip 2 size=1 time=2\n", 34, &ls, &lt));  // Atlas's own lists are not ours
    const char* hd2 = "# clouded born-skip 2 size=5 time=6\n";  // §55 version 2 (ext column); an unknown version is refused
    assert(ClListHead(hd2, strlen(hd2), &ls, &lt) && ls == 5 && lt == 6 && !ClListHead("# clouded born-skip 3 size=5 time=6\n", 36, &ls, &lt));
    char key[128];
    ClKey("C:\\Game\\Worlds\\Sunset Valley.world", key, sizeof key);
    assert(!strcmp(key, "Sunset_Valley.world"));
    ClKey(".x", key, sizeof key);
    assert(!strcmp(key, "_x"));
    {  // docs/370 §49 seen line: control chars and line breaks become '_', capped, empty stays empty
        char sl[8];
        assert(ClSeenLine("A b\nc", sl, sizeof sl) == 5 && !strcmp(sl, "A b_c"));
        assert(ClSeenLine("123456789", sl, sizeof sl) == 7 && !strcmp(sl, "1234567"));
        assert(ClSeenLine("", sl, sizeof sl) == 0 && ClSeenLine(NULL, sl, sizeof sl) == 0 && !sl[0]);
    }
    ClU64 nt = 0;
    assert(ClNameTicks(L"born.00000a1b2c3d4e5f.txt", &nt) && nt == 0xA1B2C3D4E5Full && !ClNameTicks(L"born.00000a1b2c3d4e5f.tmp", &nt) && !ClNameTicks(L"born.1.txt", &nt));
    assert(ClUse(0xA0, true, 0x90, 0xB0) == 0xA0 && ClUse(0xA0, false, 0x90, 0x90) == 0x90 && ClUse(0xA0, false, 0x90, 0xB0) == 0 && ClUse(0xA0, false, 0, 0xB0) == 0);
    // reload plan: same file = born (0); changed size, changed time, unreadable or unknown size = refill (1), never empty
    assert(ClReloadPlan(10, 20, true, 10, 20) == 0 && ClReloadPlan(10, 20, true, 11, 20) == 1 && ClReloadPlan(10, 20, true, 10, 21) == 1);
    assert(ClReloadPlan(10, 20, false, 10, 20) == 1 && ClReloadPlan(0, 0, true, 0, 0) == 1);
    {  // the plan of an unchanged file on disk is born (0): the stat fills size and time before the compare (rerun8: always refill)
        wchar_t me[MAX_PATH];
        ClU64 ms = 0, mt = 0, cs = 1, ct = 1;
        assert(GetModuleFileNameW(NULL, me, MAX_PATH) && ClStat(me, &ms, &mt));
        assert(ClPlanFor(me, ms, mt, &cs, &ct) == 0 && cs == ms && ct == mt);
        assert(ClPlanFor(me, ms + 1, mt, &cs, &ct) == 1 && ClPlanFor(L"C:\\no\\such.world", ms, mt, &cs, &ct) == 1 && cs == 0);
    }
    // objects already on a born lot: none, or exactly the announced terrain ponds (Mark 5); anything else stays -7
    assert(ClBeforeOk(0, 0) && ClBeforeOk(0, 2) && ClBeforeOk(2, 2) && !ClBeforeOk(1, 0) && !ClBeforeOk(1, 2) && !ClBeforeOk(3, 2) && !ClBeforeOk(-1, 0));
    // a kept lot (2 kept) with 1 script spawn: the hint is 3 (all left beside the layer), the check compares 1 beside the kept 2
    assert(ClHintBeside(2, 0) == 2 && ClHintBeside(3, 2) == 1 && ClHintBeside(2, 2) == 0 && ClHintBeside(1, 2) == 0 && ClHintBeside(0, 2) == 0);
    assert(ClBeforeOk(3 - 2, ClHintBeside(3, 2)) && !ClBeforeOk(4 - 2, ClHintBeside(3, 2)) && ClBeforeOk(2 - 2, ClHintBeside(0, 2)));
    assert(ClMarkImpl(5, 0x77, 2, 0, 0, 0) == 0 && g_clPreId == 0x77 && g_clPreN == 2);
    {  // -7 diag: once per lot, bounded
        const int n0 = g_clB7N;
        g_clB7N = 0;
        assert(ClB7First(0x71) && !ClB7First(0x71) && ClB7First(0x72) && !ClB7First(0x71));
        for (int i = g_clB7N; i < CL_B7_MAX; i++) ClB7First(0x1000 + i);
        assert(g_clB7N == CL_B7_MAX && !ClB7First(0x99));
        g_clB7N = n0;
    }
    {  // docs/370 §27: the mark keeps the vacant and world-builder bits, never refill or foreign
        const int n0 = g_clMarkN; wchar_t f0[MAX_PATH]; wcscpy_s(f0, g_clMarkFor), wcscpy_s(g_clMarkFor, L"C:\\G\\x.world");
        assert(ClMarkImpl(1, 0x78, 3, 0, 0, CL_FOREIGN | CL_VACANT | CL_REFILL | CL_WBDATA) == n0 + 1 && g_clMark[n0].flags == (CL_VACANT | CL_WBDATA));
        assert(ClMarkImpl(1, 0x79, 3, 0, 0, 0xABCD0070u | CL_FOREIGN | CL_REFILL) == n0 + 2 && g_clMark[n0 + 1].flags == 0xABCD0070u);  // ts3fixes row bits kept as given
        assert(ClMarkExtImpl(0x79, 0xFFFFFF3Fu) == n0 + 2 && g_clMark[n0 + 1].ext == 0xFFFFFF3Fu && g_clMark[n0].ext == 0);  // §55 ext as given
        assert(ClMarkExtImpl(0x7A, 1) == -2);  // no row: refused
        assert(ClMarkImpl(1, 0x7B, 3, 0, 0, CL_FOREIGN | CL_REFILL | CL_PROXY | CL_PROXY_KINDS | CL_PROXY_WSTART | CL_PROXY_WEND) == n0 + 3
               && g_clMark[n0 + 2].flags == (CL_PROXY | CL_PROXY_KINDS | CL_PROXY_WSTART | CL_PROXY_WEND));  // §52 / §55: the proxy bit and record are kept
        g_clMarkN = n0, wcscpy_s(g_clMarkFor, f0);
    }
    {  // docs/370 §19 manifest rows: every lot still born is written (rerun11 dropped two pond lots, count 1, not yet foreign);
        // objects on it are of another source (flagged foreign), a lot not found is dropped; the reload takes empty or foreign rows
        DWORD f = CL_VACANT;
        assert(ClManifestRow(0, &f) && f == CL_VACANT);                              // empty: written, not foreign
        assert(ClManifestRow(1, &f) && f == (CL_VACANT | CL_FOREIGN));               // pond only, before any -7: written foreign
        f = CL_FOREIGN, assert(ClManifestRow(3, &f) && f == CL_FOREIGN);              // already foreign (a -7 ran)
        f = 0, assert(!ClManifestRow(-1, &f) && f == 0);                              // lot not found: dropped
        f = CL_FOREIGN, assert(ClReloadTakes(0, &f, false) && f == 0);                // empty in the save: taken, foreign cleared
        f = CL_FOREIGN, assert(ClReloadTakes(1, &f, false) && f == CL_FOREIGN);       // the saved pond: taken, layer loads beside it
        f = 0, assert(!ClReloadTakes(5, &f, false) && !ClReloadTakes(-1, &f, false)); // filled after an earlier manifest / gone: kept as saved
        f = CL_VACANT, ClManifestRow(1, &f), assert(ClReloadTakes(1, &f, false));     // write then read: the rerun11 lot comes back born
        // §59 gape3 bp: written empty (0 at the save), 6 Stairs at the reload, this save's own manifest: taken foreign
        f = CL_VACANT, ClManifestRow(0, &f), assert(ClReloadTakes(6, &f, true) && f == (CL_VACANT | CL_FOREIGN));
        f = 0, assert(!ClReloadTakes(-1, &f, true) && f == 0);                       // gone: still dropped with an exact manifest
        f = CL_PAGED, assert(ClReloadTakes(6, &f, false) && f == (CL_PAGED | CL_FOREIGN));  // written as its page, earlier manifest (a trip): taken
        {
            ClLot w = {};
            w.flags = CL_PAGED, w.count = 6;
            assert(ClReloadWhole(6, w, false) && ClReloadWhole(9, w, false) && !ClReloadWhole(5, w, false) && !ClReloadWhole(0, w, false));  // whole in the save: no page beside it
            assert(!ClReloadWhole(6, w, true) && !ClReloadWhole(-1, w, false));  // its own manifest: always taken
            w.count = 0, assert(!ClReloadWhole(0, w, false));
            w.count = 6, w.flags = 0, assert(!ClReloadWhole(6, w, false));  // a born row goes by ClReloadTakes
        }
        f = CL_PAGED, assert(!ClReloadTakes(-1, &f, false));                         // a paged row whose lot is gone: dropped
        f = CL_FOREIGN, assert(!ClReloadTakes(-1, &f, false));                       // written foreign, its lot is gone: dropped
    }
    g_clPreId = 0, g_clPreN = 0;
    // an unsaved new game has no guid: Open reports no born lots (0, the mark runs) instead of -1 (no mark, clouded-p2-1204 marks 0)
    assert(ClNoGameYet(0) && !ClNoGameYet(0x1234));
    const char* lg = "Sunset_Valley.world 0000000000000001\r\nRiverview.world 0000000000000002\n";
    assert(ClLedgerHas(lg, strlen(lg), "Riverview.world 0000000000000002") && ClLedgerHas(lg, strlen(lg), "Sunset_Valley.world 0000000000000001"));
    assert(!ClLedgerHas(lg, strlen(lg), "Riverview.world 000000000000000") && !ClLedgerHas(lg, strlen(lg), "Valley.world 0000000000000001"));
    DWORD slot = CL_EA_LOAD;
    assert(!ClSwap((DWORD)(uintptr_t)&slot, CL_EA_LOAD, 0x12345678) && slot == 0x12345678);
    assert(ClSwap((DWORD)(uintptr_t)&slot, CL_EA_LOAD, 1) != NULL && slot == 0x12345678);  // refused on another owner's value
    // the decision on synthetic memory: world manager, lot, package with a path, I/O set with a script context
    static u8 wm[0xB4], lot[0x430], pkg[0x40], set[0x40], ctx[0x60];
    static DWORD arr[1];
    static wchar_t path[] = L"C:\\W\\Test World.world";
    *(DWORD*)lot = CL_LOT_VT, *(DWORD*)(lot + 0x48) = 0x4F3A21, *(DWORD*)(lot + 0x3A8) = (DWORD)(uintptr_t)pkg, *(DWORD*)(lot + 0x408) = 1;
    *(DWORD*)pkg = CL_PKG_VT, *(DWORD*)(pkg + 0x24) = (DWORD)(uintptr_t)path, *(DWORD*)(pkg + 0x28) = (DWORD)(uintptr_t)(path + wcslen(path));
    *(DWORD*)ctx = CL_CTX_VT, arr[0] = (DWORD)(uintptr_t)ctx, *(DWORD*)(set + 4) = 1, *(DWORD*)(set + 8) = (DWORD)(uintptr_t)arr;
    wcscpy_s(g_clSkipFor, path), g_clSkipN = 2, g_clSkip[0] = l[0], g_clSkip[1] = l[0], g_clSkip[1].id = 0x51, g_clSkip[1].flags = CL_VACANT, g_clSetN = 0;
    ClU64 id = 0;
    wchar_t s2[MAX_PATH];
    const DWORD W = (DWORD)(uintptr_t)wm, L = (DWORD)(uintptr_t)lot, S = (DWORD)(uintptr_t)set;
    bool dfr = false;
    assert(ClWhy(W, L, S, &id, s2, &dfr) == 0 && id == 0x4F3A21 && !wcscmp(s2, path));  // listed community lot of a .world load: skipped
    // docs/370 §201: a rabbit-hole proxy row and a keep row without the keep load are never skipped (why 13)
    assert(!ClStaysIn(0, false, 0) && !ClStaysIn(CL_VACANT | CL_PROXY | 0x80, false, 0) && ClStaysIn(CL_PROXY | CL_PX_RH, true, 5) && !ClStaysIn(CL_PX_RH, true, 5));
    assert(ClStaysIn(CL_KEEPS, false, 5) && ClStaysIn(CL_KEEPS, true, 0) && !ClStaysIn(CL_KEEPS, true, 5) && ClStaysIn(CL_KEEPS | CL_PROXY | CL_PX_RH, true, 5));
    g_clSkip[0].flags = CL_PROXY | CL_PX_RH, assert(ClWhy(W, L, S, &id, s2, &dfr) == 13);
    g_clSkip[0].flags = CL_KEEPS, assert(!g_clKeepOn && ClWhy(W, L, S, &id, s2, &dfr) == 13), g_clSkip[0].flags = l[0].flags;
    wm[0x41] = 1, assert(ClWhy(W, L, S, &id, s2, &dfr) == 1), wm[0x41] = 0;  // never once the world is loaded (our own page-ins)
    lot[0xC1] = 1, assert(ClWhy(W, L, S, &id, s2, &dfr) == 3), lot[0xC1] = 0;  // active lot
    ctx[0x42] = 1, assert(ClWhy(W, L, S, &id, s2, &dfr) == 4), ctx[0x42] = 0;  // save load
    // docs/2016: a save load's .nhd is noted, also when nothing is deferred; a .world never is
    static wchar_t npath[] = L"C:\\W\\Test World_0x1.nhd";
    assert(!g_clLoadNhd[0]);
    *(DWORD*)(pkg + 0x24) = (DWORD)(uintptr_t)npath, *(DWORD*)(pkg + 0x28) = (DWORD)(uintptr_t)(npath + wcslen(npath));
    assert(ClWhy(W, L, S, &id, s2, &dfr) != 0 && !g_clLoadNhd[0]);  // no save load
    ctx[0x42] = 1, assert(ClWhy(W, L, S, &id, s2, &dfr) == 4 && !wcscmp(g_clLoadNhd, npath)), ctx[0x42] = 0;
    assert(!ClLoadedMark() && !g_clLoadNhd[0]);  // used up, no such file
    *(DWORD*)(pkg + 0x24) = (DWORD)(uintptr_t)path, *(DWORD*)(pkg + 0x28) = (DWORD)(uintptr_t)(path + wcslen(path));
    g_clSaveLoad = 1, ctx[0x42] = 1, assert(ClWhy(W, L, S, &id, s2, &dfr) == 4);  // SaveLoad on but ts3fixes never armed its hold: a vanilla save load
    g_clArmed = true, assert(ClWhy(W, L, S, &id, s2, &dfr) == 11), g_clArmed = false, g_clSaveLoad = 0, ctx[0x42] = 0;  // armed: decided (a .world source is no .nhd)
    ctx[0x40] = 1, assert(ClWhy(W, L, S, &id, s2, &dfr) == 4), ctx[0x40] = 0;
    *(DWORD*)ctx = 0, assert(ClWhy(W, L, S, &id, s2, &dfr) == 4), *(DWORD*)ctx = CL_CTX_VT;
    *(DWORD*)pkg = 0x1234, assert(ClWhy(W, L, S, &id, s2, &dfr) == 5), *(DWORD*)pkg = CL_PKG_VT;
    *(DWORD*)pkg = CL_PSTREAM_VT, assert(ClWhy(W, L, S, &id, s2, &dfr) == 5);  // PackedStream with no path at +0x1C: refused
    *(DWORD*)(pkg + 0x1C) = (DWORD)(uintptr_t)path, *(DWORD*)(pkg + 0x20) = (DWORD)(uintptr_t)(path + wcslen(path));
    assert(ClWhy(W, L, S, &id, s2, &dfr) == 0 && !wcscmp(s2, path));  // PackedStream: the new-game source (clouded-p2-rerun2 marks 0, V-660-8)
    *(DWORD*)(pkg + 0x1C) = *(DWORD*)(pkg + 0x20) = 0, *(DWORD*)pkg = CL_PKG_VT;
    *(DWORD*)pkg = CL_PKG_VT2, assert(ClWhy(W, L, S, &id, s2, &dfr) == 0 && !wcscmp(s2, path)), *(DWORD*)pkg = CL_PKG_VT;  // world database DBPF subclass (clouded-p2-rerun1 marks 0)
    *(DWORD*)(pkg + 0x28) += 2, assert(ClWhy(W, L, S, &id, s2, &dfr) == 0 && !wcscmp(s2, path)), *(DWORD*)(pkg + 0x28) -= 2;  // counted string with its terminator
    {  // a save load: the lot comes from the save's .nhd (script objects pair by save index, V-660-5): never skipped, even when listed
        static wchar_t nhd[] = L"C:\\U\\CurrentGame.sims3\\Sunset Valley_0x0859db43ad4b8f2e.nhd";
        *(DWORD*)(pkg + 0x24) = (DWORD)(uintptr_t)nhd, *(DWORD*)(pkg + 0x28) = (DWORD)(uintptr_t)(nhd + wcslen(nhd));
        assert(ClWhy(W, L, S, &id, s2, &dfr) == 11);
        *(DWORD*)(pkg + 0x24) = (DWORD)(uintptr_t)path, *(DWORD*)(pkg + 0x28) = (DWORD)(uintptr_t)(path + wcslen(path));
        assert(ClWorldFile(L"x.WORLD") && !ClWorldFile(L".world") && !ClWorldFile(L"a.world.nhd"));
    }
    {  // docs/370 §10.3: a save load's lot package is World/MemoryDB (no path); the source is the .nhd the load holds open
        static u8 open[0x40];
        static wchar_t nhd[] = L"C:\\U\\Saves\\Game.sims3\\Sunset Valley_0x0859db43ad4b8f2e.nhd";
        wchar_t root0[MAX_PATH], tmp[MAX_PATH], nsrc[MAX_PATH];  // lists and snapshots in a temp root, never the player's folder
        wcscpy_s(root0, g_clRoot), GetTempPathW(MAX_PATH, tmp), wcscat_s(tmp, L"ts3n-clsl-test\\"), CreateDirectoryW(tmp, NULL), wcscpy_s(g_clRoot, tmp);
        *(DWORD*)open = CL_PKG_VT, *(DWORD*)(open + 0x24) = (DWORD)(uintptr_t)nhd, *(DWORD*)(open + 0x28) = (DWORD)(uintptr_t)(nhd + wcslen(nhd));
        assert(ClNhdTake(1, false) && !ClNhdTake(2, false) && !ClNhdTake(1, true) && !ClNhdTake(3, false));  // read-only, no world up
        g_clSaveLoad = 1, g_clArmed = true, ctx[0x42] = 1, *(DWORD*)pkg = CL_MEMDB_VT;
        g_clNhd[0] = 0, g_clNhdWorld[0] = 0, g_clNhdPkg = 0, g_clSrcVt = 0;
        assert(ClWhy(W, L, S, &id, s2, &dfr) == 5 && ClPkgVt(L) == CL_MEMDB_VT);  // nothing recorded: no source (EA laptop 12-09)
        wcscpy_s(g_clNhd, nhd), g_clNhdPkg = (DWORD)(uintptr_t)open;
        assert(!ClSource(L, s2) && !g_clNhdWorld[0]);  // outside the load (a stage) only the latch counts: none yet
        g_clDefFor[0] = 0;
        assert(ClWhy(W, L, S, &id, s2, &dfr) == 6 && !wcscmp(s2, nhd) && !wcscmp(g_clNhdWorld, nhd));  // the open .nhd: decided (not listed), latched
        assert(ClSource(L, s2) && !wcscmp(s2, nhd));  // the stage at a save: the latch (the .nhd is closed by then)
        *(DWORD*)open = 0x1234, g_clNhdWorld[0] = 0;
        assert(ClWhy(W, L, S, &id, s2, &dfr) == 5);  // the recorded package is no longer the open .nhd: no source
        *(DWORD*)open = CL_PKG_VT, *(DWORD*)(open + 0x24) = (DWORD)(uintptr_t)path, *(DWORD*)(open + 0x28) = (DWORD)(uintptr_t)(path + wcslen(path));
        assert(ClWhy(W, L, S, &id, s2, &dfr) == 5);  // the package now holds another path: not the recorded file
        *(DWORD*)pkg = CL_PKG_VT, g_clSaveLoad = 0, g_clArmed = false, ctx[0x42] = 0, g_clNhd[0] = 0, g_clNhdPkg = 0, g_clDefFor[0] = 0;
        assert(ClWhy(W, L, S, &id, s2, &dfr) == 0 && !wcscmp(s2, path));  // a .world lot: unchanged
        // the snapshot at the defer match: a copy of the file the load read, only while its size + time equal the load's pin
        _snwprintf_s(nsrc, MAX_PATH, _TRUNCATE, L"%sW_0x0123456789abcdef.nhd", tmp);
        static const char body[] = "DBPF test body";
        assert(ClWriteAll(nsrc, body, sizeof body));
        wcscpy_s(g_clDefSrc, nsrc), wcscpy_s(g_clDefFrom, nsrc), assert(ClStat(nsrc, &g_clDefSize, &g_clDefTime));
        g_clDefSize++, ClSnapTake(), assert(!g_clSnap[0] && !wcscmp(g_clDefFrom, nsrc)), g_clDefSize--;  // the .nhd changed: no copy, original pinned
        g_clDefN = 1, g_clDefGuid = 7, g_clDefTicks = 9;
        assert(ClIcDeferMatch(7, 0, 9, 0) == 1 && g_clSnap[0] && !wcscmp(g_clDefFrom, g_clSnap));  // match: page-ins read the copy
        assert(ClPageFrom(true) == g_clDefFrom && ClPageFrom(false) == g_clSrc);  // a deferred page-in opens the copy, a born one the world file
        ClU64 cs = 0, ct = 0;
        assert(ClStat(g_clSnap, &cs, &ct) && cs == sizeof body && g_clDefSize == cs && g_clDefTime == ct);
        wchar_t snap[MAX_PATH];
        wcscpy_s(snap, g_clSnap), ClSnapDrop(), assert(!g_clSnap[0] && GetFileAttributesW(snap) == INVALID_FILE_ATTRIBUTES);
        wcscpy_s(g_clDefFrom, nsrc), assert(ClIcDeferMatch(7, 0, 8, 0) == 0 && !g_clSnap[0]);  // no match: no copy (load-now reads the live reader)
        g_clDefN = 0, assert(ClIcDeferMatch(7, 0, 9, 0) == 1 && !g_clSnap[0]);              // nothing deferred: no copy
        {   // sec. 233: the list names its save's .nhd by its bytes and is proven before the first lot (sv-int1212e-matrix: another game
            // of the same world deferred 10 lots that could only be repaired afterwards)
            static char lb[1024], big[(1 << 20) + 13];
            static const char gameB[] = "DBPF test bodY";  // another game of the same world: same file name and size
            const ClU64 lotId = 0x4F3A21, ids[2] = {0x5100000000000004ull, 0x5100000000000008ull};
            const bool live0 = g_clReserveLive, on0 = g_clLive;
            const int set0 = g_clSetN;
            wchar_t lf[MAX_PATH], cp[MAX_PATH], src0[MAX_PATH];
            wcscpy_s(src0, g_clStageSrc);
            ClLot row = {lotId, 2, 1, 0, 0};
            auto load = [&]() { g_clDefFor[0] = 0, dfr = false; const int w = ClWhy(W, L, S, &id, s2, &dfr); if (dfr) ClDeferUnreserve(lotId); return w; };
            auto list = [&](ClU64 mark) {
                int n = ClDeferFormat(lb, sizeof lb, 7, 9, mark, &row, 1);
                n += ClDeferIdsFormat(lb + n, sizeof lb - n, lotId, ids, 2);
                assert(ClDeferPath(nsrc, lf) && ClWriteAll(lf, lb, (DWORD)n));
            };
            g_clReserveLive = true, g_clSetN = 0, g_clDefN = 0, g_clSaveLoad = 1, g_clArmed = true, ctx[0x42] = 1, *(DWORD*)pkg = CL_MEMDB_VT;
            wcscpy_s(g_clNhd, nsrc), g_clNhdPkg = (DWORD)(uintptr_t)open;
            *(DWORD*)(open + 0x24) = (DWORD)(uintptr_t)nsrc, *(DWORD*)(open + 0x28) = (DWORD)(uintptr_t)(nsrc + wcslen(nsrc));
            _snwprintf_s(cp, MAX_PATH, _TRUNCATE, L"%scopy.nhd", tmp);
            const ClU64 mark = ClFileMark(nsrc);
            assert(mark && CopyFileW(nsrc, cp, FALSE) && ClFileMark(cp) == mark && !ClFileMark(L"C:\\no\\such.nhd"));  // EA's copy of the save is the same file
            HANDLE rd = CreateFileW(nsrc, GENERIC_READ, FILE_SHARE_READ, NULL, OPEN_EXISTING, 0, NULL);
            assert(rd != INVALID_HANDLE_VALUE && ClFileMark(nsrc) == mark), CloseHandle(rd);  // the load holds it open
            list(mark);
            assert(load() == 0 && dfr && g_clDefListN == 1 && g_clDefGuid == 7 && g_clDefIdN == 2);  // the same game
            g_clInLoad = true, assert(load() == 1 && !dfr), g_clInLoad = false;  // load-now: EA's load runs, the lot is not deferred again
            g_clSet[0] = row, g_clSetN = 1, assert(load() == 8 && !dfr), g_clSetN = 0;  // one row per lot
            assert(ClWriteAll(nsrc, gameB, sizeof gameB) && ClFileMark(nsrc) != mark);
            assert(load() == 6 && !dfr && !g_clDefListN && !g_clDefIdN && !g_clDefGuid && ClIcDeferRow((DWORD)lotId, 0, 0) == ~0u);  // another game: nothing deferred
            assert(ClWriteAll(nsrc, body, sizeof body) && load() == 0);
            list(0), assert(load() == 6 && !dfr);  // names no file
            const char* old = "# clouded defer 1 guid=0000000000000007 ticks=0000000000000009\n00000000004f3a21 2 00000001 0 0\ni 00000000004f3a21 2 5100000000000004 5100000000000008\n";
            assert(ClWriteAll(lf, old, (DWORD)strlen(old)) && load() == 6 && !dfr);  // an older build's list
            list(mark), DeleteFileW(nsrc), assert(load() == 6 && !dfr);  // the save file is not readable
            for (DWORD i = 0; i < sizeof big; i++) big[i] = (char)(i * 7);
            assert(ClWriteAll(cp, big, sizeof big));
            const ClU64 bm = ClFileMark(cp);
            big[sizeof big - 1] ^= 1, assert(ClWriteAll(cp, big, sizeof big) && ClFileMark(cp) != bm), big[sizeof big - 1] ^= 1;  // the last odd bytes count
            big[5] ^= 1, assert(ClWriteAll(cp, big, sizeof big) && ClFileMark(cp) != bm), big[5] ^= 1;
            assert(ClWriteAll(cp, big, sizeof big - 1) && ClFileMark(cp) != bm);
            big[sizeof big - 1] = 0, assert(ClWriteAll(cp, big, sizeof big));  // a zero byte more: only the size tells
            const ClU64 bz = ClFileMark(cp);
            assert(ClWriteAll(cp, big, sizeof big - 1) && ClFileMark(cp) != bz);
            // load-now refuses a lot that is in the world (here: a save is being written): its row stays, so it still counts as out and the save is refused
            static DWORD wpp, wl[1];
            const DWORD pp0 = CL_WM_PP, v0 = CL_RD(W + 0x9C), v1 = CL_RD(W + 0xA0);
            const u8 sv0 = wm[0x45];
            wpp = W, CL_WM_PP = (DWORD)(uintptr_t)&wpp, wl[0] = L, CL_RD(W + 0x9C) = (DWORD)(uintptr_t)wl, CL_RD(W + 0xA0) = (DWORD)(uintptr_t)(wl + 1), wm[0x45] = 1;
            g_clSet[0] = g_clSet[1] = row, g_clSet[0].defer = CL_SLDEF, g_clSet[1].id = lotId + 1, g_clSet[1].defer = 0, g_clSetN = 2, g_clDefN = 1, g_clLive = true;
            assert(ClLoadNowImpl() == 1 && !g_clInLoad && g_clSetN == 2 && g_clDefN == 1 && g_clSet[0].id == lotId);
            // a lot that is not in the world (ClRowEnds): nothing of it can be written, its row ends, the other lot's row stays
            CL_RD(W + 0xA0) = CL_RD(W + 0x9C);
            assert(ClLoadNowImpl() == 1 && !g_clInLoad && g_clSetN == 1 && g_clDefN == 0 && g_clSet[0].id == lotId + 1), g_clSetN = g_clDefN = 0;
            CL_RD(W + 0xA0) = (DWORD)(uintptr_t)(wl + 1);
            // load-now: a lot is in only when every script row of it was bound
            assert(ClLoadNowRc(0, 40, 5, 5) == 0 && ClLoadNowRc(-21, 40, 5, 5) == -21 && ClLoadNowRc(0, 0, 0, 0) == 0);
            assert(ClLoadNowRc(0, 40, 0, 0) == -24 && ClLoadNowRc(-21, 40, 4, 5) == -24 && ClLoadNowRc(0, 40, 0, 5) == -24 && ClLoadNowRc(-4, 40, 0, 0) == -4);
            static int bb, bn;
            const auto one0 = g_clLoadNowOne;
            g_clLoadNowOne = [](ClU64) { g_clBoundB = bb, g_clBoundN = bn; return 0; };
            for (int i = 0; i < 2; i++) {  // 0 of 0, then 3 of 4
                bb = i * 3, bn = i * 4, g_clSet[0] = row, g_clSet[0].defer = CL_SLDEF, g_clSetN = 1, g_clDefN = 1;
                assert(ClLoadNowImpl() == 1 && g_clSetN == 1 && g_clDefN == 1);
            }
            // a lot is judged by its own binds, not by those of the lot before (sv-mbx-guid 12-14: the first lot read 0 of 0)
            for (int i = 0; i < 2; i++) {  // before 0 of 0, own 2 of 2: in; before 2 of 2, own 0 of 0: refused
                bb = bn = i ? 0 : 2, g_clBoundB = g_clBoundN = 2 - bb, g_clSet[0] = row, g_clSet[0].defer = CL_SLDEF, g_clSetN = 1, g_clDefN = 1;
                assert(ClLoadNowImpl() == i);
            }
            g_clLoadNowOne = one0, g_clSetN = g_clDefN = 0, g_clBoundB = g_clBoundN = 0;
            ClLmDrop(), CL_WM_PP = pp0, CL_RD(W + 0x9C) = v0, CL_RD(W + 0xA0) = v1, wm[0x45] = sv0;
            // the list's own count of a lot's objects
            assert(ClWriteAll(nsrc, body, sizeof body)), list(mark);
            assert(load() == 0 && ClIcDeferRow((DWORD)lotId, 0, 5) == 2 && ClIcDeferRow((DWORD)lotId + 1, 0, 5) == ~0u);
            g_clDefCnt[0] = -1, assert(ClIcDeferRow((DWORD)lotId, 0, 5) == ~0u), g_clDefCnt[0] = 2;
            {   // a deferred lot is whole by its saved ids, whatever the managed count of its row says (sv-workday-resave 12-14: row 2, lot 3)
                static DWORD ob[4][4], ov[4];
                const DWORD o14 = CL_RD(L + 0x14), o18 = CL_RD(L + 0x18);
                CL_WM_PP = (DWORD)(uintptr_t)&wpp, CL_RD(W + 0x9C) = (DWORD)(uintptr_t)wl, CL_RD(W + 0xA0) = (DWORD)(uintptr_t)(wl + 1);
                auto onLot = [&](std::initializer_list<ClU64> ids) {
                    int n = 0;
                    for (ClU64 v : ids) ob[n][2] = (DWORD)v, ob[n][3] = (DWORD)(v >> 32), ov[n] = (DWORD)(uintptr_t)ob[n], n++;
                    CL_RD(L + 0x14) = (DWORD)(uintptr_t)ov, CL_RD(L + 0x18) = (DWORD)(uintptr_t)(ov + n), ClLmDrop();
                };
                ClPrep dp = {};
                dp.lot = L, dp.def = true, g_clSet[0] = row, g_clSet[0].defer = CL_SLDEF, g_clSetN = 1;
                const ClU64 a = g_clDefIdV[g_clDefOff[0]], b = g_clDefIdV[g_clDefOff[0] + 1];
                for (DWORD c = 1; c < 4; c++) {
                    g_clSet[0].count = c;
                    onLot({a, b}), assert(ClPageInEnd(lotId, dp, 1, 1, 0) == 0);
                    onLot({b, a}), assert(ClPageInEnd(lotId, dp, 1, 1, 0) == 0);
                    onLot({a}), assert(ClPageInEnd(lotId, dp, 1, 1, 0) == -21);           // lost
                    onLot({a, b + 1}), assert(ClPageInEnd(lotId, dp, 1, 1, 0) == -21);    // lost, and another one in its place
                    onLot({a, b, 99}), assert(ClPageInEnd(lotId, dp, 1, 1, 0) == -21);    // one too many
                    onLot({a, b}), assert(ClPageInEnd(lotId, dp, 0, 1, 0) == -20 && ClPageInEnd(lotId, dp, 1, 0, 0) == -20 && ClPageInEnd(lotId, dp, 1, 1, -9) == -9);
                }
                g_clDefCnt[0] = -1, g_clSet[0].count = 2, assert(ClPageInEnd(lotId, dp, 1, 1, 0) == 0);  // no id line: the row's count, as before
                g_clSet[0].count = 3, assert(ClPageInEnd(lotId, dp, 1, 1, 0) == -21), g_clDefCnt[0] = 2;
                dp.def = false, assert(ClPageInEnd(lotId, dp, 1, 1, 0) == -21), g_clSet[0].count = 2, assert(ClPageInEnd(lotId, dp, 1, 1, 0) == 0);  // a born row: its count
                CL_RD(L + 0x14) = o14, CL_RD(L + 0x18) = o18, ClLmDrop(), g_clSetN = 0;
                CL_WM_PP = pp0, CL_RD(W + 0x9C) = v0, CL_RD(W + 0xA0) = v1;
                const ClU64 w3[] = {1, 2, 3}, o3[] = {3, 1, 2}, o2[] = {3, 1};
                assert(ClIdsIn(w3, 3, o3, 3) == 3 && ClIdsIn(w3, 3, o2, 2) == 2 && ClIdsIn(o2, 2, w3, 3) == 2);
                const ClU64 w21[] = {2, 1};
                assert(ClIdsIn(w21, 2, w3, 3) == 2);  // the second one stands before the last hit
            }
            // the row's ext word, not its object count
            g_clSet[0] = row, g_clSet[0].ext = 0x21, g_clSetN = 1, assert(ClIcExpect((DWORD)lotId, 0, 5) == 0x21 && ClIcExpect((DWORD)lotId + 1, 0, 5) == 0), g_clSetN = 0;
            // a travel save leaves the old save file: its list never matches that file
            assert(SwMarkFile(0, nsrc) == nsrc && !SwMarkFile(1, nsrc) && !SwMarkFile(3, nsrc) && !SwMarkFile(0, NULL) && !SwMarkFile(0, L""));
            // an ordinary save with the traveling word set (HasTravelData stays set after any trip) still marks its file
            assert(SwMarkFile(2, nsrc) == nsrc);
            wcscpy_s(g_clStageSrc, nsrc), g_clStage[0] = row, g_clStageN = 1, g_clLive = true;
            ClSavePost(0, SwMarkFile(1, nsrc));
            assert(GetFileAttributesW(lf) != INVALID_FILE_ATTRIBUTES && load() == 6 && !dfr);
            // a save that works writes the list with the mark of the file it left; the next load of that file takes it
            assert(ClWriteAll(nsrc, body, sizeof body)), DeleteFileW(lf);
            wcscpy_s(g_clStageSrc, nsrc), g_clStage[0] = row, g_clStageN = 1, g_clLive = true;
            ClSavePost(0, nsrc);
            DWORD ln = 0;
            u8* lp = ClReadAll(lf, &ln);
            ClU64 hg = 0, ht = 0, hm = 0;
            assert(lp && ClDeferHead((const char*)lp, ln, &hg, &ht, &hm) && hm == mark && g_clStageN == -1), free(lp);
            // a save that failed: the staged rows go, the next good save must not write them
            DeleteFileW(lf), g_clStage[0] = row, g_clStageN = 1;
            ClSavePost(1, nsrc), assert(g_clStageN == -1 && GetFileAttributesW(lf) == INVALID_FILE_ATTRIBUTES);
            ClSavePost(0, nsrc), assert(GetFileAttributesW(lf) == INVALID_FILE_ATTRIBUTES);
            {   // docs/51 savemark-path-1214: the save through both hooks. The game fills the path in a local of SaveGame that is gone at its
                // return; the caller's struct is another one (here with a file at the same offset that must never be marked)
                static u8* const pg = (u8*)VirtualAlloc(NULL, 0x2000, MEM_COMMIT | MEM_RESERVE, PAGE_READWRITE);
                static u8* const desc = pg + 0x1000;
                static const wchar_t* to;        // the path the info step fills (NULL = none)
                static DWORD infoR, gameR;       // results of the info step and of the save
                static const char* put;          // bytes the copy step leaves in that file (NULL = no copy)
                static bool skipInfo;
                const auto sg = g_saveGameOrig;
                const auto si = g_saveInfoOrig;
                const LONG mode0 = ts3native_counters.saveMode;
                const int tr0 = g_swTravel;
                QueryPerformanceFrequency(&g_qpf);
                ts3native_counters.saveMode = 0;
                g_saveInfoOrig = [](void*, void*, u8* info, int, int) -> DWORD { if (to) wcscpy_s((wchar_t*)(info + kInfoNhdPath), 520, to); return infoR; };
                g_saveGameOrig = [](void*, void*, void* d, int travelSave, int) -> DWORD {
                    assert(d == desc);
                    memset(pg, 0, 0x1000);
                    if (!skipInfo) SaveInfoHook(NULL, NULL, pg, 0, travelSave);
                    if (put && to) assert(ClWriteAll(to, put, (DWORD)strlen(put)));
                    memset(pg, 0, 0x1000);
                    return gameR;
                };
                wchar_t as[MAX_PATH], fresh[MAX_PATH];
                _snwprintf_s(as, MAX_PATH, _TRUNCATE, L"%sas_0x1.nhd", tmp), _snwprintf_s(fresh, MAX_PATH, _TRUNCATE, L"%sfresh_0x1.nhd", tmp);
                DeleteFileW(fresh);
                assert(ClWriteAll(cp, body, sizeof body)), wcscpy_s((wchar_t*)(desc + kInfoNhdPath), 520, cp);
                // the mark in the list a save leaves; ~0 = no list written
                auto save = [&](int travel, int traveling) -> ClU64 {
                    DeleteFileW(lf), wcscpy_s(g_clStageSrc, nsrc), g_clStage[0] = row, g_clStageN = 1, g_clLive = true, g_clSaveLoad = 1;
                    assert(SaveGameHook(NULL, NULL, desc, travel, traveling) == gameR && g_clStageN == -1 && !g_swNhd[0]);
                    DWORD n2 = 0;
                    u8* q = ClReadAll(lf, &n2);
                    ClU64 a = 0, b2 = 0, m = ~0ull;
                    if (q) assert(ClDeferHead((const char*)q, n2, &a, &b2, &m)), free(q);
                    return m;
                };
                assert(ClWriteAll(nsrc, body, sizeof body));
                to = nsrc, put = "saved again";  // Save (autosave mods take the same call): the new file, not the one before the copy step
                const ClU64 m1 = save(0, 0);
                assert(m1 == ClFileMark(nsrc) && m1 != mark && !wcscmp(g_swDone, nsrc)), load(), assert(g_clDefListN == 1);  // and the next load of it takes the list
                to = as, put = "saved as";  // Save As: the other file
                const ClU64 m2 = save(0, 0);
                assert(m2 && m2 == ClFileMark(as) && m2 != m1);
                to = fresh, put = "first save";  // first save: the file exists only after the copy step
                const ClU64 m3 = save(0, 0);
                assert(m3 && m3 == ClFileMark(fresh));
                to = nsrc, put = NULL;  // travel: no file
                assert(save(1, 0) == 0 && !g_swDone[0] && save(1, 1) == 0 && !g_swDone[0]);
                // an ordinary save with the traveling word set (HasTravelData, set after any trip) marks its file all the same
                assert(save(0, 1) == ClFileMark(nsrc) && !wcscmp(g_swDone, nsrc));
                gameR = 0x11, assert(save(0, 0) == ~0ull && !g_swDone[0]);  // failed at the last step: no list
                infoR = gameR = 4, assert(save(0, 0) == ~0ull);
                gameR = 0, assert(save(0, 0) == 0);  // the info step's path counts only when it worked
                infoR = 0;
                // no path this time: never the one of an earlier save
                assert(save(0, 0) == ClFileMark(nsrc));
                wcscpy_s(g_swNhd, nsrc), to = NULL, assert(save(0, 0) == 0);
                wcscpy_s(g_swNhd, nsrc), skipInfo = true, to = nsrc, assert(save(0, 0) == 0), skipInfo = false;
                wchar_t other[MAX_PATH];
                _snwprintf_s(other, MAX_PATH, _TRUNCATE, L"%sas_0x1.dat", tmp);
                to = other, put = "not a world", assert(save(0, 0) == 0 && ClFileMark(other)), put = NULL;
                // a file that cannot be opened or read: no mark, and the log says which
                to = nsrc;
                char w1[96];
                DWORD e = 0;
                HANDLE lock = CreateFileW(nsrc, GENERIC_READ, 0, NULL, OPEN_EXISTING, 0, NULL);
                assert(lock != INVALID_HANDLE_VALUE && save(0, 0) == 0 && !ClFileMark(nsrc, &e) && e == ERROR_SHARING_VIOLATION), CloseHandle(lock);
                assert(strstr(ClNoMarkText(nsrc, 0, e, w1, sizeof w1), "not opened or read, error 32") && strstr(ClNoMarkText(NULL, 0, 0, w1, sizeof w1), "no path of a saved file") && !*ClNoMarkText(nsrc, 5, 0, w1, sizeof w1));
                DeleteFileW(nsrc), assert(save(0, 0) == 0 && !ClFileMark(nsrc, &e) && e == ERROR_FILE_NOT_FOUND);
                assert(ClWriteAll(nsrc, "", 0) && save(0, 0) == 0 && !ClFileMark(nsrc, &e) && e == ERROR_HANDLE_EOF);
                assert(ClWriteAll(nsrc, body, sizeof body) && ClFileMark(nsrc, &e) == mark && !e);
                {   // review F1: the armed save copies its old save whole at the info step, before the write; that save only, a travel save too
                    wchar_t sv[MAX_PATH], kn[MAX_PATH], pat[MAX_PATH];
                    _snwprintf_s(sv, MAX_PATH, _TRUNCATE, L"%skeep_0x1.sims3", tmp), _snwprintf_s(kn, MAX_PATH, _TRUNCATE, L"%s\\w.nhd", sv);
                    _snwprintf_s(pat, MAX_PATH, _TRUNCATE, L"%s.keep-*", sv);
                    auto copies = [&]() -> int {  // copies of sv that hold its old world file; removed after the count
                        WIN32_FIND_DATAW fd;
                        int n = 0;
                        HANDLE h = FindFirstFileW(pat, &fd);
                        for (bool more = h != INVALID_HANDLE_VALUE; more; more = FindNextFileW(h, &fd) != 0) {
                            wchar_t d[MAX_PATH], w[MAX_PATH];
                            _snwprintf_s(d, MAX_PATH, _TRUNCATE, L"%s%s", tmp, fd.cFileName), _snwprintf_s(w, MAX_PATH, _TRUNCATE, L"%s\\w.nhd", d);
                            DWORD ln = 0;
                            u8* q = ClReadAll(w, &ln);
                            if (q && ln == 8 && !memcmp(q, "old save", 8)) n++;
                            free(q), RemoveTree(d);
                        }
                        if (h != INVALID_HANDLE_VALUE) FindClose(h);
                        return n;
                    };
                    RemoveTree(sv), assert(CreateDirectoryW(sv, NULL) && ClWriteAll(kn, "old save", 8));
                    const LONG ready0 = ts3native_counters.saveReady;
                    ts3native_counters.saveReady = 0, assert(SwKeep(true) == 0 && !g_swKeepArm);  // no save hooks: nothing can be armed
                    ts3native_counters.saveReady = 1, to = kn, put = "new save";
                    save(0, 0), assert(copies() == 0 && SwKeep(false) == 0);  // not armed: no copy
                    assert(ClWriteAll(kn, "old save", 8) && SwKeep(true) == 1 && g_swKeepArm);
                    save(0, 0), assert(SwKeep(false) == 1 && !g_swKeepArm && copies() == 1);  // the old save, taken before the write
                    assert(ClWriteAll(kn, "old save", 8)), save(0, 0), assert(copies() == 0);  // armed for one save only
                    assert(ClWriteAll(kn, "old save", 8)), SwKeep(true), save(1, 0), assert(SwKeep(false) == 1 && !g_swKeepArm && copies() == 1);  // a travel save too (F4): the next save after the trip writes its working copy
                    SwKeep(true), infoR = 4, save(0, 0), infoR = 0, assert(SwKeep(false) == 0 && copies() == 0);  // the info step failed: nothing is written
                    SwKeep(true), skipInfo = true, save(0, 0), skipInfo = false, assert(!g_swKeepArm && copies() == 0);  // no info step: the arm ends with its save
                    RemoveTree(sv), put = NULL, SwKeep(true), save(0, 0), assert(SwKeep(false) == 2 && copies() == 0);  // Save As: no old save of that name
                    SYSTEMTIME t0 = {2026, 12, 1, 14, 20, 15, 7, 0};
                    assert(CreateDirectoryW(sv, NULL) && ClWriteAll(kn, "old save", 8) && SwKeepCopy(kn, t0) == 1 && ClWriteAll(kn, "new save", 8));
                    assert(SwKeepCopy(kn, t0) == 1 && copies() == 1);  // a copy of the same second is kept as it is, never written over or removed
                    assert(SwKeepCopy(NULL, t0) == -1 && SwKeepCopy(nsrc, t0) == -1);  // not <name>.sims3\<world>.nhd
                    wchar_t half[MAX_PATH];
                    _snwprintf_s(half, MAX_PATH, _TRUNCATE, L"%s.keep-20261214-201508", sv), t0.wSecond = 8;
                    HANDLE lk = CreateFileW(kn, GENERIC_READ, 0, NULL, OPEN_EXISTING, 0, NULL);  // the old save cannot be read: the copy fails
                    assert(lk != INVALID_HANDLE_VALUE && SwKeepCopy(kn, t0) == -1 && GetFileAttributesW(half) == INVALID_FILE_ATTRIBUTES), CloseHandle(lk);  // no half copy left
                    RemoveTree(sv);
                    ts3native_counters.saveReady = ready0, to = nsrc;
                }
                DeleteFileW(as), DeleteFileW(fresh), DeleteFileW(other);
                g_saveGameOrig = sg, g_saveInfoOrig = si, ts3native_counters.saveMode = mode0, g_swTravel = tr0;
            }
            const ClU64 onLot[3] = {ids[1], 0x77, ids[1]};
            assert(ClIdsIn(ids, 2, onLot, 3) == 1 && ClIdsIn(ids, 2, onLot + 1, 1) == 0 && ClIdsIn(ids, 2, ids, 2) == 2);  // saved objects on the lot
            DeleteFileW(cp), wcscpy_s(g_clStageSrc, src0), g_clLive = on0, g_clReserveLive = live0, g_clSetN = set0, g_clDefListN = g_clDefIdN = 0, g_clNhdWorld[0] = 0;
            *(DWORD*)pkg = CL_PKG_VT, g_clSaveLoad = 0, g_clArmed = false, ctx[0x42] = 0, g_clNhd[0] = 0, g_clNhdPkg = 0, g_clDefFor[0] = 0, dfr = false;
        }
        DeleteFileW(nsrc), g_clDefSrc[0] = 0, g_clDefFrom[0] = 0, g_clDefGuid = g_clDefTicks = 0, g_clDefSize = g_clDefTime = 0;
        wcscpy_s(g_clRoot, root0);
    }
    *(DWORD*)(lot + 0x48) = 8, assert(ClWhy(W, L, S, &id, s2, &dfr) == 6), *(DWORD*)(lot + 0x48) = 0x4F3A21;
    *(DWORD*)lot = CL_LOT_VT + 4, assert(ClWhy(W, L, S, &id, s2, &dfr) == 2), *(DWORD*)lot = CL_LOT_VT;
    *(DWORD*)(lot + 0x408) = 0, assert(ClWhy(W, L, S, &id, s2, &dfr) == 10);  // residential, row not flagged vacant
    *(DWORD*)(lot + 0x48) = 0x51, assert(ClWhy(W, L, S, &id, s2, &dfr) == 0 && id == 0x51);  // residential, row flagged vacant: skipped
    *(DWORD*)(lot + 0x408) = 2, assert(ClWhy(W, L, S, &id, s2, &dfr) == 10), *(DWORD*)(lot + 0x408) = 1, *(DWORD*)(lot + 0x48) = 0x4F3A21;
    wcscpy_s(g_clSrc, L"C:\\W\\Other.world"), g_clSetN = 1, g_clSet[0].id = 1;
    assert(ClWhy(W, L, S, &id, s2, &dfr) == 8);  // one world file per set
    g_clSetN = CL_MAX, assert(ClWhy(W, L, S, &id, s2, &dfr) == 7);
    g_clSetN = 0, g_clSrc[0] = 0, g_clSkipFor[0] = 0, g_clSkipN = 0;
    // the lot walk: a layer holding a lot, a nested layer holding a lot, a top lot, an unknown node, a null slot
    static __declspec(align(16)) u8 mem[5][0x420];
    const DWORD la = (DWORD)(uintptr_t)mem[0], lb = (DWORD)(uintptr_t)mem[1], lc = (DWORD)(uintptr_t)mem[2], y1 = (DWORD)(uintptr_t)mem[3], y2 = (DWORD)(uintptr_t)mem[4];
    CL_RD(la) = CL_RD(lb) = CL_RD(lc) = CL_LOT_VT, CL_RD(y1) = CL_RD(y2) = CL_LAYER_VT;
    CL_RD(la + 0x48) = 0xC, CL_RD(la + 0x4C) = 0x6C11001C, CL_RD(lb + 0x48) = 0xD, CL_RD(lc + 0x48) = 0xE;
    static DWORD top[4], k1[2], k2[1];
    static DWORD junk = 0x01079D68;
    top[0] = y1, top[1] = 0, top[2] = lc, top[3] = (DWORD)(uintptr_t)&junk, k1[0] = la, k1[1] = y2, k2[0] = lb;
    CL_RD(y1 + 0xA0) = (DWORD)(uintptr_t)k1, CL_RD(y1 + 0xA4) = (DWORD)(uintptr_t)(k1 + 2), CL_RD(y2 + 0xA0) = (DWORD)(uintptr_t)k2, CL_RD(y2 + 0xA4) = (DWORD)(uintptr_t)(k2 + 1);
    const DWORD b = (DWORD)(uintptr_t)top, e = b + sizeof top;
    DWORD got[4];
    assert(ClCollect(b, e, got, 4, 0) == 3 && ClFindIn(b, e, 0x6C11001C0000000Cull) == la && ClFindIn(b, e, 0xD) == lb && ClFindIn(b, e, 0xC) == 0);
    {  // docs/389 N1 (c): the lot memo answers as the walk; a node that stops reading as that lot fails the check (walked again)
        static __declspec(align(16)) u8 lmwmem[0xB4];
        const DWORD lmw = (DWORD)(uintptr_t)lmwmem;
        CL_RD(lmw + 0x9C) = b, CL_RD(lmw + 0xA0) = e;
        assert(ClLmFill(lmw, b, e) && g_clLmWm == lmw && g_clLrN == 10);  // walk records: 3 vectors + 4 + 2 + 1 slots
        const ClU64 ids[] = {0x6C11001C0000000Cull, 0xD, 0xE, 0xC, 0x99};
        for (ClU64 i : ids) assert((ClLmGet(i) ? ClLmGet(i)->node : 0) == ClFindIn(b, e, i) && (!ClLmGet(i) || ClLmOk(ClLmGet(i), i)));
        assert(g_clLr[ClLmGet(0xE)->rec].a == lc && g_clLr[ClLmGet(0x6C11001C0000000Cull)->rec].a == la);
        assert(!ClLmOk(ClLmGet(0xD), 0xC) && !ClLmOk(NULL, 0xD));
        CL_RD(lb) = 0, assert(!ClLmOk(ClLmGet(0xD), 0xD)), CL_RD(lb) = CL_LOT_VT;
        CL_RD(lb + 0x48) = 0xF, assert(!ClLmOk(ClLmGet(0xD), 0xD)), CL_RD(lb + 0x48) = 0xD;
        // I-718-1 gap a: a lot under a layer erased (its vector shrinks, the top vector stays): the hit fails, the walk answers;
        // lb sits after the changed vector in walk order, so its hit walks again too (a cost, not an answer)
        k1[0] = y2, CL_RD(y1 + 0xA4) = (DWORD)(uintptr_t)(k1 + 1);
        assert(!ClLmOk(ClLmGet(0x6C11001C0000000Cull), 0x6C11001C0000000Cull) && ClFindIn(b, e, 0x6C11001C0000000Cull) == 0 && !ClLmOk(ClLmGet(0xD), 0xD));
        // gap b: erased and another lot added (same end): the slot holds another node: miss
        k1[1] = lc, CL_RD(y1 + 0xA4) = (DWORD)(uintptr_t)(k1 + 2);
        assert(!ClLmOk(ClLmGet(0x6C11001C0000000Cull), 0x6C11001C0000000Cull));
        // a top lot erased (the top vector shrinks): miss
        CL_RD(lmw + 0xA0) = e - 4, top[2] = top[3], assert(!ClLmOk(ClLmGet(0xE), 0xE)) ;
        top[2] = lc, k1[0] = la, k1[1] = y2, CL_RD(lmw + 0xA0) = e;
        assert(ClLmOk(ClLmGet(0xE), 0xE) && ClLmOk(ClLmGet(0x6C11001C0000000Cull), 0x6C11001C0000000Cull));
        // docs/51 I-722-1: an earlier node takes the id of a later one: the walk answers the earlier one, the memo hit fails
        CL_RD(la + 0x48) = 0xE, CL_RD(la + 0x4C) = 0;
        assert(ClFindIn(b, e, 0xE) == la && !ClLmOk(ClLmGet(0xE), 0xE));
        CL_RD(la + 0x48) = 0xC, CL_RD(la + 0x4C) = 0x6C11001C;
        {  // another lot node with the same id and vtable in the memo node's slot: the walk answers the new node, the hit fails
            static __declspec(align(16)) u8 lzm[0x420];
            const DWORD lz = (DWORD)(uintptr_t)lzm;
            memset(lzm, 0, sizeof lzm);  // every page written (Readable, see the ImposterVeto case)
            CL_RD(lz) = CL_LOT_VT, CL_RD(lz + 0x48) = 0xE, top[2] = lz;
            assert(ClFindIn(b, e, 0xE) == lz && !ClLmOk(ClLmGet(0xE), 0xE));
            top[2] = lc;
        }
        // I-722-2: the nested layer y2 erased from y1 (lb's own vector unchanged): lb is unreachable, the hit fails
        CL_RD(y1 + 0xA4) = (DWORD)(uintptr_t)(k1 + 1);
        assert(ClFindIn(b, e, 0xD) == 0 && !ClLmOk(ClLmGet(0xD), 0xD));
        CL_RD(y1 + 0xA4) = (DWORD)(uintptr_t)(k1 + 2);
        assert(ClLmOk(ClLmGet(0xD), 0xD) && ClLmOk(ClLmGet(0xE), 0xE));
        ClLmDrop(), assert(!g_clLm && !g_clLmWm);
    }
    assert(ClRowEnds(0, 5) && ClRowEnds(0, 0) && ClRowEnds(-21, 5) && ClRowEnds(-20, -1));   // in, or the lot is gone
    assert(!ClRowEnds(-21, 0) && !ClRowEnds(-20, 5) && !ClRowEnds(-20, 0) && !ClRowEnds(-99, 5) && !ClRowEnds(-4, 1));  // partial or refused: the row stays
    // done: -7 keeps the lot born and foreign; 0 takes it out
    g_clSetN = 2, g_clSet[0] = l[0], g_clSet[1] = l[0], g_clSet[1].id = 0x99;
    ClDoneImpl(0x4F3A21, -7, 0);
    assert(g_clSetN == 2 && (g_clSet[0].flags & CL_FOREIGN));
    {  // lot race (G1, G3, G5): one load at a time, and only its own end frees the slot
        const ClU64 mark = g_clInPageIn;
        // both lots are in the world: a row whose lot is gone ends with any result (ClRowEnds)
        static __declspec(align(16)) u8 rw[0xC0], raceLot[2][0x420];
        static DWORD rwp, rv[2];
        const DWORD rpp = CL_WM_PP;
        for (int i = 0; i < 2; i++) rv[i] = (DWORD)(uintptr_t)raceLot[i], CL_RD(rv[i]) = CL_LOT_VT, CL_RD(rv[i] + 0x48) = i ? 0x99 : 0x4F3A21;
        rwp = (DWORD)(uintptr_t)rw, CL_RD(rwp + 0x9C) = (DWORD)(uintptr_t)rv, CL_RD(rwp + 0xA0) = (DWORD)(uintptr_t)(rv + 2);
        CL_WM_PP = (DWORD)(uintptr_t)&rwp, ClLmDrop();
        g_clInPageIn = 0x4F3A21, g_clReq = 0x4F3A21;
        assert(ClPageInImpl(0x99) == -2 && g_clInPageIn == 0x4F3A21);  // a script of lot A asks for lot B: refused, A keeps its mark
        ClDoneImpl(0x99, -2, 1);
        assert(g_clReq == 0x4F3A21 && g_clSetN == 2);  // B's refusal leaves A's slot and B's row
        g_clReq = 0, g_clSlL.on = true, g_clSlL.id = 0x4F3A21;  // the slot lost while A still slices
        assert(ClPageInBusy() && ClPageInImpl(0x99) == -2 && ClSlBeginImpl(0x99, 1) == -2 && ClSliceImpl(0x99, 1) == -50);
        g_clReq = 0x4F3A21;
        assert(ClDoneImpl(0x4F3A21, 0, 1) == -1 && g_clReq == 0x4F3A21 && g_clSetN == 2);  // A's end before its last slice: the row stays
        g_clSlL.on = false, g_clSlL.id = 0;
        ClDoneImpl(0x4F3A21, -2, 1);
        assert(!g_clReq && !ClPageInBusy() && g_clSetN == 2);
        const auto pkg0 = g_clOut.pkg;
        g_clOut.pkg = 1;  // between OutBegin and OutWrite
        assert(ClPageInImpl(0x99) == -2 && g_clSetN == 2);
        g_clOut.pkg = pkg0, g_clInPageIn = mark;
        ClLmDrop(), CL_WM_PP = rpp;
    }
    {  // §78.2 PagedExt: only a page row of the live set takes an ext word (houseboat unit through re-cloud)
        const ClLot keep0 = g_clSet[0], keep1 = g_clSet[1];
        g_clSet[1].flags |= CL_PAGED, g_clSet[1].ext = 0;
        assert(ClPagedExtImpl(g_clSet[1].id, 0x3) == 2 && g_clSet[1].ext == 0x3);
        assert(ClPagedExtImpl(g_clSet[0].id, 0x3) == -2 && g_clSet[0].ext == keep0.ext);  // born row: refused
        assert(ClPagedExtImpl(0x7777, 1) == -1);
        g_clSet[0] = keep0, g_clSet[1] = keep1;
    }
    {  // re-cloud page rows (docs/370 §75): generation survives the manifest round trip, old 5-column rows read gen 0
        ClLot pr[2] = {};
        pr[0].id = 0x0908001D21C2C960ull, pr[0].count = 54, pr[0].flags = CL_PAGED | CL_FOREIGN, pr[0].gen = 3;
        pr[1].id = 0x0908001D2809F2B0ull, pr[1].count = 46, pr[1].gen = 9;  // not paged: gen is not kept
        static ClLot rb[4];
        const int pk = ClFormat(buf, sizeof buf, 0x77, 0xB0, 1, 2, L"C:\\G\\Sunset Valley.world", pr, 2);
        assert(pk > 0 && ClParse(buf, (size_t)pk, &gid, &t, &s, &tm, src, rb, 4) == 2);
        assert(rb[0].gen == 3 && rb[0].flags == (CL_PAGED | CL_FOREIGN) && rb[1].gen == 0);
        const char* old = "0000000000000007 3 0 0 8388608\n";  // CL_PAGED = bit 23 (§55 spare; 16/32 are KEEPS/PROXY)
        assert(ClParseList(old, strlen(old), rb, 4) == 1 && rb[0].flags == CL_PAGED && rb[0].gen == 0);
        const char* keeps = "0000000000000007 3 0 0 16 0 00000005\n";  // §55 KEEPS (bit 4) is not a page row: the 7th column is dropped
        assert(ClParseList(keeps, strlen(keeps), rb, 4) == 1 && rb[0].flags == CL_KEEPS && rb[0].gen == 0);
        pr[0].ext = 0x123;  // a paged row keeps both its ext word (6th column) and its generation (7th)
        const int pk2 = ClFormat(buf, sizeof buf, 0x77, 0xB0, 1, 2, L"C:\\G\\Sunset Valley.world", pr, 2);
        assert(pk2 > 0 && ClParse(buf, (size_t)pk2, &gid, &t, &s, &tm, src, rb, 4) == 2 && rb[0].ext == 0x123 && rb[0].gen == 3);
        pr[0].ext = 0;
        ClU64 pid = 0;
        DWORD pg = 0;
        assert(ClPageNameParse(L"page.0908001d21c2c960.00000003.pkg", &pid, &pg) && pid == 0x0908001D21C2C960ull && pg == 3);
        assert(!ClPageNameParse(L"page.0908001d21c2c960.00000000.pkg", &pid, &pg) && !ClPageNameParse(L"born.0908001d21c2c960.txt", &pid, &pg));
        assert(!ClPageNameParse(L"page.0908001d21c2c960.00000003.pkg.temp", &pid, &pg));
        assert(ClPageKept(0x0908001D21C2C960ull, 3, pr, 2));                  // named by a paged row
        assert(!ClPageKept(0x0908001D21C2C960ull, 2, pr, 2));                                  // an older generation goes
        assert(!ClPageKept(0x0908001D2809F2B0ull, 9, pr, 2));                                  // a born row never keeps a page
        assert(ClPlanFlags(CL_PAGED, 1) == CL_PAGED && ClPlanFlags(0, 1) == CL_REFILL && ClPlanFlags(0, 0) == 0);  // world file changed: born refills, pages do not
        DWORD rf = CL_PAGED | CL_FOREIGN;
        assert(ClManifestRow(2, &rf) && ClReloadTakes(2, &rf, false) && (rf & CL_PAGED));     // a re-clouded lot with its pond: saved, taken back
        // RC1b: page name build / parse round trip
        wchar_t nm[40];
        ClPageName(nm, 40, 0x0908001D21C2C960ull, 0x1A);
        assert(!wcscmp(nm, L"page.0908001d21c2c960.0000001a.pkg") && ClPageNameParse(nm, &pid, &pg) && pid == 0x0908001D21C2C960ull && pg == 0x1A);
        // next generation: highest of this lot's pages + 1 (gaps never reused); other lots, headers and temps do not count
        const wchar_t* pn[] = {L"page.0908001d21c2c960.00000001.pkg", L"page.0908001d21c2c960.00000003.pkg", L"page.0908001d2809f2b0.00000007.pkg",
                               L"page.0908001d21c2c960.00000009.pkg.hdr", L"page.0908001d21c2c960.00000008.pkg.temp"};
        assert(ClNextGen(0x0908001D21C2C960ull, pn, 5) == 4 && ClNextGen(0x0908001D2809F2B0ull, pn, 5) == 8 && ClNextGen(0x55, pn, 5) == 1 && ClNextGen(1, pn, 0) == 1);
        // CL_SAME (in defer, memory only): a paged row saved as a plain born row (6 columns, no CL_PAGED, gen 0); never written
        ClLot sr[2] = {};
        sr[0].id = 0x31, sr[0].count = 12, sr[0].flags = CL_PAGED, sr[0].defer = CL_SAME, sr[0].gen = 4;
        sr[1].id = 0x32, sr[1].count = 13, sr[1].flags = CL_PAGED | CL_FOREIGN, sr[1].gen = 5;
        ClSaveRow(&sr[0]), ClSaveRow(&sr[1]);
        assert(sr[0].flags == 0 && sr[0].defer == 0 && sr[0].gen == 0 && sr[1].flags == (CL_PAGED | CL_FOREIGN) && sr[1].gen == 5);
        ClLot so = {};
        so.defer = CL_SAME, ClSaveRow(&so), assert(so.flags == 0 && so.defer == 0);
        const int sk = ClFormat(buf, sizeof buf, 0x77, 0xB1, 1, 2, L"C:\\G\\Sunset Valley.world", sr, 2);
        assert(sk > 0 && strstr(buf, "\n0000000000000031 12 00000000 0 0 0\n") && strstr(buf, " 00000005\n"));
        assert(ClParse(buf, (size_t)sk, &gid, &t, &s, &tm, src, rb, 4) == 2 && rb[0].flags == 0 && rb[0].gen == 0 && rb[1].gen == 5);
        const char* paged7 = "0000000000000031 12 0 0 8388608 0 00000004\n";  // a paged row read back: gen from the 7th column, defer 0
        assert(ClParseList(paged7, strlen(paged7), rb, 4) == 1 && rb[0].flags == CL_PAGED && rb[0].gen == 4 && rb[0].defer == 0);
        // page header: CRC-32 vector, sealed header accepted; each changed field or page byte refused
        assert(ClCrc32((const u8*)"123456789", 9) == 0xCBF43926 && ClFnv("a") == 0xE40C292C);
        static u8 pkgb[100];
        for (int i = 0; i < 100; i++) pkgb[i] = (u8)(i * 7);
        ClPageHdr ph;
        memset(&ph, 0, sizeof ph);
        ph.lotId = 0x31, ph.generation = 4, ph.worldHash = 0xAB, ph.gameGuid = 0x77, ph.linkStamp = 0x52DEC247, ph.pkgLength = 100, ph.pkgCrc = ClCrc32(pkgb, 100), ph.objectCount = 12;
        ClHdrSeal(&ph);
        const u8* hp = (const u8*)&ph;
        assert(!ClPageCheck(hp, 64, pkgb, 100, 0x31, 4, 0x77, 0xAB, 0x52DEC247));
        assert(ClPageCheck(hp, 63, pkgb, 100, 0x31, 4, 0x77, 0xAB, 0x52DEC247) && ClPageCheck(NULL, 0, pkgb, 100, 0x31, 4, 0x77, 0xAB, 0x52DEC247));
        assert(ClPageCheck(hp, 64, pkgb, 99, 0x31, 4, 0x77, 0xAB, 0x52DEC247) && ClPageCheck(hp, 64, NULL, 0, 0x31, 4, 0x77, 0xAB, 0x52DEC247));
        assert(ClPageCheck(hp, 64, pkgb, 100, 0x31, 5, 0x77, 0xAB, 0x52DEC247) && ClPageCheck(hp, 64, pkgb, 100, 0x32, 4, 0x77, 0xAB, 0x52DEC247));
        assert(ClPageCheck(hp, 64, pkgb, 100, 0x31, 4, 0x78, 0xAB, 0x52DEC247) && ClPageCheck(hp, 64, pkgb, 100, 0x31, 4, 0x77, 0xAC, 0x52DEC247));
        assert(ClPageCheck(hp, 64, pkgb, 100, 0x31, 4, 0x77, 0xAB, 0x11111111));
        pkgb[50] ^= 1, assert(ClPageCheck(hp, 64, pkgb, 100, 0x31, 4, 0x77, 0xAB, 0x52DEC247)), pkgb[50] ^= 1;
        ph.objectCount ^= 1, assert(ClPageCheck(hp, 64, pkgb, 100, 0x31, 4, 0x77, 0xAB, 0x52DEC247)), ph.objectCount ^= 1;  // header crc
        assert(!ClPageCheck(hp, 64, pkgb, 100, 0x31, 4, 0x77, 0xAB, 0x52DEC247));
        // DBPF index walk: object list of the lot and the script stream found; truncated / wrong version refused
        static u8 pkd[256];
        memset(pkd, 0, sizeof pkd), memcpy(pkd, "DBPF", 4);
        DWORD* dw = (DWORD*)pkd;
        dw[1] = 2, dw[9] = 2, dw[16] = 110;
        DWORD *q = (DWORD*)(pkd + 110), *q0 = q;
        *q++ = 0;
        *q++ = CL_T_OBJECTS, *q++ = 0, *q++ = 0, *q++ = 0x31, *q++ = 96, *q++ = 5 | 0x80000000, *q++ = 5, *q++ = 0x10000;
        *q++ = CL_T_SCRIPT, *q++ = 0, *q++ = 0, *q++ = 1, *q++ = 101, *q++ = 9 | 0x80000000, *q++ = 9, *q++ = 0x10000;
        dw[11] = (DWORD)((u8*)q - (u8*)q0);
        const size_t pl = (size_t)((u8*)q - pkd);
        DWORD sz = 0;
        assert(ClDbpf(pkd, pl, CL_T_OBJECTS, 0x31, &sz) == 2 && sz == 5 && ClDbpf(pkd, pl, CL_T_SCRIPT, 1, &sz) == 2 && sz == 9);
        assert(ClDbpf(pkd, pl, CL_T_OBJECTS, 0x32, &sz) == 2 && sz == 0 && ClDbpf(pkd, pl - 8, CL_T_OBJECTS, 0x31, &sz) == -1);
        dw[1] = 1, assert(ClDbpf(pkd, pl, CL_T_OBJECTS, 0x31, &sz) == -1);
    }
    g_clSetN = 0;
    assert(ClQuitImpl() == 0 && g_clSetN == 0);
    {  // docs/370 §65.8 id reserve set, redraw loop and page-in remap (fake generator / ReserveId)
        assert(ClReserveImpl(0, 0, 0) == 0 && ClReserveImpl(3, 0, 0) == 0);
        assert(ClReserveImpl(1, 0x10, 0x5) == 1 && ClReserveImpl(1, 0x10, 0x5) == 0 && ClReserveImpl(1, 1, 0) == -1);
        assert(ClReserveImpl(4, 0x10, 0x5) == 1 && ClReserveImpl(4, 0x11, 0x5) == 0 && ClReserveImpl(3, 0, 0) == 1);
        for (DWORD i = 0; i < 200; i++) assert(ClReserveImpl(1, 0x1000 + i * CL_RES_CAP, 7) == 1);  // many ids: probing works
        assert(ClReserveImpl(2, 0x1000 + 50 * CL_RES_CAP, 7) == 1 && ClReserveImpl(4, 0x1000 + 50 * CL_RES_CAP, 7) == 0);
        assert(ClReserveImpl(4, 0x1000 + 199 * CL_RES_CAP, 7) == 1);  // a deleted slot does not cut the chain
        {  // every start slot is in use: 4096 ids in a row reach all four quarters of the table about evenly
            int q[4] = {};
            for (DWORD i = 0; i < 4096; i++) q[ClResSlot(0x700000000ULL + i) / (CL_RES_CAP / 4)]++;
            for (int i = 0; i < 4; i++) assert(q[i] > 900 && q[i] < 1150);
        }
        struct G { static ClU64 __cdecl Seq(int) { static ClU64 n = 0x700000000ULL; return ++n; } };
        ClDrawFn saveDraw = g_clDraw;
        g_clDraw = G::Seq;
        ClReserveImpl(1, 1, 7), ClReserveImpl(1, 2, 7);  // the next two draws (0x700000001, 0x700000002) are clouded ids
        const LONG r0 = g_clRedraws;
        assert(ClDrawHook(0) == 0x700000003ULL && g_clRedraws - r0 == 2);  // redrawn past both
        assert(ClDrawHook(0) == 0x700000004ULL && g_clRedraws - r0 == 2);  // a free id is kept
        struct R { static ClU64 __fastcall Res(void*, void*, DWORD lo, DWORD hi) { return (lo | hi) ? 0 : 0x900000001ULL; } };
        ClReserveFn saveRes = g_clReserve;
        g_clReserve = R::Res;
        assert(ClReserveRetry(NULL, 0, 0x55, 0x66) == 0 && ClReserveImpl(5, 0, 0) == 0);  // outside a page-in: EA's failure stands
        g_clInPageIn = 0x1234;
        assert(ClReserveRetry(NULL, 0x77, 0x55, 0x66) == 0x77 && ClReserveImpl(5, 0, 0) == 0);  // EA's success is kept
        assert(ClReserveRetry(NULL, 0, 0x55, 0x66) == 0x900000001ULL && ClReserveImpl(5, 0, 0) == 1);
        assert(ClReserveImpl(6, 0, 0) == 0x55 && ClReserveImpl(7, 0, 0) == 0x66 && ClReserveImpl(8, 0, 0) == 1 && ClReserveImpl(9, 0, 0) == 9);
        assert(ClReserveImpl(6, 1, 0) == -1 && ClReserveImpl(10, 0, 0) == 0 && ClReserveImpl(5, 0, 0) == 0);
        {  // save guard review R1 / R2: the saved sid is live on this lot with the same key = skipped, no pair; anything else = remapped
            struct B {
                static DWORD* Obj(int i) { static DWORD o[4][16]; return o[i]; }  // 0 live on the lot, 1 the fresh object, 2 another on the lot
                static DWORD& Par() { static DWORD p; return p; }
                static ClU64& Dead() { static ClU64 d; return d; }
                static DWORD* Lot() { static DWORD l[16]; return l; }
                static DWORD Find(DWORD, ClU64 sid) { return sid == 0x6600000055ULL ? (DWORD)(uintptr_t)Obj(0) : 0; }
                static DWORD Parent(DWORD) { return Par(); }
                static void Destroy(DWORD, ClU64 sid) { Dead() = sid; }
                static DWORD LotOf(ClU64 sid) { return sid == 0x1234 ? (DWORD)(uintptr_t)Lot() : 0; }
                static DWORD& In() { static DWORD i; return i; }  // the object in slot 3 of 0x777
                static DWORD InSlot(DWORD svc, ClU64 p, DWORD slot) { return svc == 0x50 && p == 0x777 && slot == 3 ? In() : 0; }
                static DWORD* End() { static DWORD e[3]; return e; }  // EA's end: the context's vtable then, calls
                static DWORD __fastcall XEnd(void* c, void*, DWORD a, DWORD b) { return End()[0] = CL_RD((DWORD)(uintptr_t)c), End()[1]++, a * 16 + b; }
            };
            const ClU64 sid = 0x6600000055ULL, nu = 0x900000001ULL;
            const ClBesideOps saveOps = g_clBesideOps;
            DWORD xvt[9] = {1, 2, 3, (DWORD)(uintptr_t)B::XEnd, 5, 6, 7, 8, 9};
            g_clBesideOps = {B::Find, B::Parent, B::Destroy, B::LotOf, B::InSlot, (DWORD)(uintptr_t)xvt, xvt[3]};
            const int saveRows = g_clBesideRows, saveDropped = g_clBesideDropped;
            g_clBesideRows = 0;
            DWORD vec[2] = {(DWORD)(uintptr_t)B::Obj(2), (DWORD)(uintptr_t)B::Obj(0)};
            B::Lot()[5] = (DWORD)(uintptr_t)vec, B::Lot()[6] = (DWORD)(uintptr_t)(vec + 2);
            DWORD* live = B::Obj(0), *obj = B::Obj(1);
            live[2] = 0x55, live[3] = 0x66, obj[2] = 1, obj[3] = 9;
            for (int i = 6; i < 10; i++) live[i] = obj[i] = 0x100 + i;
            // the transform context of this load: the skipped record's parent row is the last one
            DWORD xctx[16] = {CL_XCTX_VT}, ctxs[1] = {(DWORD)(uintptr_t)xctx};
            ClU64 rows[6] = {7, 8, 0, nu, 0x777, 3};
            xctx[10] = (DWORD)(uintptr_t)rows, xctx[11] = (DWORD)(uintptr_t)(rows + 6);
            u8 saveSet[sizeof g_clIo.set];
            memcpy(saveSet, g_clIo.set, sizeof saveSet);
            ((DWORD*)g_clIo.set)[1] = 1, ((DWORD*)g_clIo.set)[2] = (DWORD)(uintptr_t)ctxs;
            const bool saveOn = g_clBesideOn;
            g_clBesideOn = true, g_clBesideN = 0;
            const LONG c0 = g_clCollisions;
            const int p0 = g_clRemapN;
            B::Par() = 0x999;
            assert(ClReserveRetry(NULL, 0, 0x55, 0x66) == nu && ClRemapCount() == p0 + 1);
            assert(ClBesideSkip(0, sid, (DWORD)(uintptr_t)obj, p0) && B::Dead() == nu && ClRemapCount() == p0 && g_clCollisions == c0 && ClReserveImpl(16, 0, 0) == 1);
            assert(rows[3] == nu);  // the one on the lot has its parent: the row goes with the fresh object
            B::Par() = 0, ClReserveRetry(NULL, 0, 0x55, 0x66);
            assert(ClBesideSkip(0x50, sid, (DWORD)(uintptr_t)obj, p0) && rows[3] == sid && rows[4] == 0x777 && rows[0] == 7);  // loaded without its parent: linked now
            // I-1213-34: the context has the private vtable now, and its end tests the handed row before EA resolves it
            auto end = [&] { return ((DWORD(__fastcall*)(void*, void*, DWORD, DWORD))(uintptr_t)CL_RD(xctx[0] + 12))(xctx, 0, 5, 6); };
            auto hand = [&](ClU64 slot) {
                ClXctxRestore(), g_clBesideRows = g_clBesideDropped = 0, B::Par() = B::In() = 0;
                rows[3] = nu, rows[4] = 0x777, rows[5] = slot;
                return ClBesideLink(g_clIo.set, nu, sid) == 1 && rows[3] == sid && g_clBesideRows == 1 && CL_RD(xctx[0] + 8) == 3 && CL_RD(xctx[0] + 32) == 9;
            };
            const ClU64 held = 3 | 1ULL << 32, bone = 3 | 0x101ULL << 32;  // +0x14 holds the slot, +0x15 a bone
            assert(xctx[0] != CL_XCTX_VT && g_clXctx == ctxs[0] && end() == 86 && B::End()[0] == CL_XCTX_VT && B::End()[1] == 1 && !g_clXctx && xctx[0] == CL_XCTX_VT);
            assert(rows[3] == sid && g_clBesideDropped == 0);
            assert(hand(held) && end() == 86 && rows[3] == sid && !g_clBesideDropped);                                                // the slot is free
            assert(hand(held)), B::In() = (DWORD)(uintptr_t)B::Obj(2), assert(end() == 86 && rows[3] == 0 && g_clBesideDropped == 1);  // another object took it
            assert(rows[0] == 7 && rows[4] == 0x777 && B::End()[1] == 3);
            assert(hand(held)), B::In() = (DWORD)(uintptr_t)live, end(), assert(rows[3] == sid && !g_clBesideDropped);                 // it holds the slot itself
            assert(hand(3)), B::In() = (DWORD)(uintptr_t)B::Obj(2), end(), assert(rows[3] == sid && !g_clBesideDropped);               // attached without holding a slot
            assert(hand(bone)), B::In() = (DWORD)(uintptr_t)B::Obj(2), end(), assert(rows[3] == sid && !g_clBesideDropped);
            assert(hand(held)), B::Par() = 0x999, end(), assert(rows[3] == 0 && g_clBesideDropped == 1);                               // picked up meanwhile
            assert(hand(held)), g_clBesideRow[0] = 0x31, B::In() = (DWORD)(uintptr_t)B::Obj(2), end(), assert(rows[3] == sid && !g_clBesideDropped);  // not a handed row
            assert(hand(held)), g_clBesideRows = CL_BESIDE_ROWS, rows[3] = nu, assert(ClBesideLink(g_clIo.set, nu, sid) == 0 && rows[3] == nu);        // list full
            assert(hand(held) && g_clXctx), ClXctxRestore(), assert(xctx[0] == CL_XCTX_VT && !g_clXctx), g_clBesideRows = 0;                             // the load stopped early
            xvt[3]++, rows[3] = nu, assert(ClBesideLink(g_clIo.set, nu, sid) == 0 && rows[3] == nu && xctx[0] == CL_XCTX_VT && !g_clBesideRows), xvt[3]--;  // not EA's end: no test, no link
            B::Par() = 0, rows[5] = 3;
            rows[3] = nu, rows[4] = 0, assert(ClBesideLink(g_clIo.set, nu, sid) == 0 && rows[3] == nu);  // no parent in the record
            rows[3] = 5, rows[4] = 6, assert(ClBesideLink(g_clIo.set, nu, sid) == 0 && rows[3] == 5);    // another object's row
            // I-1213-bs5: the script context's row (id, class name) has the same shape and stays, also under the private vtable of a sliced or timed load
            ClU64 srow[3] = {nu, 0x888, 0};
            DWORD sctx[17] = {}, two[2] = {(DWORD)(uintptr_t)sctx, (DWORD)(uintptr_t)xctx};
            const DWORD svt[2] = {CL_CTX_VT, (DWORD)(uintptr_t)g_clCtxVt};
            sctx[10] = (DWORD)(uintptr_t)srow, sctx[11] = (DWORD)(uintptr_t)(srow + 3);
            ((DWORD*)g_clIo.set)[1] = 2, ((DWORD*)g_clIo.set)[2] = (DWORD)(uintptr_t)two;
            for (int i = 0; i < 2; i++) {
                ClXctxRestore(), sctx[0] = svt[i], rows[3] = nu, rows[4] = 0x777;
                assert(ClScriptCtx(g_clIo.set) == two[0] && ClBesideLink(g_clIo.set, nu, sid) == 1 && rows[3] == sid && srow[0] == nu);
            }
            ((DWORD*)g_clIo.set)[1] = 1, ((DWORD*)g_clIo.set)[2] = (DWORD)(uintptr_t)ctxs;
            B::Dead() = 0;
            auto kept = [&] {  // remapped as before: the pair stays, the object stays, the collision counts
                const LONG c = g_clCollisions;
                const int p = g_clRemapN, n = g_clBesideN;
                ClReserveRetry(NULL, 0, 0x55, 0x66);
                const bool ok = !ClBesideSkip(0, sid, (DWORD)(uintptr_t)obj, p) && g_clRemapN == p + 1 && g_clCollisions == c + 1 && g_clBesideN == n && !B::Dead();
                g_clRemapN = p;
                return ok;
            };
            obj[9] ^= 1, assert(kept()), obj[9] ^= 1;                       // another class under the sid
            live[10] = 0x400000, assert(kept()), live[10] = 0;              // the live one is going
            vec[1] = vec[0], assert(kept()), vec[1] = (DWORD)(uintptr_t)live;  // live on another lot
            ClReserveRetry(NULL, 0, 0x55, 0x66), g_clRemapOld[p0] = 0x99;  // the pair at that place is another record's
            assert(!ClBesideSkip(0, sid, (DWORD)(uintptr_t)obj, p0) && !B::Dead() && ClRemapCount() == p0 + 1), g_clRemapN = p0;
            const bool saveLive = g_clReserveLive, saveKeep = g_clKeepOn;
            g_clReserveLive = g_clKeepOn = true;
            assert(ClBesideArm(true, true) && !ClBesideArm(false, true) && ClReserveImpl(15, 0, 0) == 1);
            g_clBesideOn = ClBesideArm(true, false);  // EA 1.69 default, with the create site patched by KeepObjects: the old remap, no second load
            assert(!g_clBesideOn && kept() && ClReserveImpl(15, 0, 0) == 0);
            g_clBesideOn = true, g_clReserveLive = saveLive, g_clKeepOn = saveKeep;
            // old layers: the fix-up runs on the new objects only
            assert(ClFixupNewOnly(1, 2, vec[1], vec, 2) && !ClFixupNewOnly(0, 2, vec[1], vec, 2) && !ClFixupNewOnly(1, 0, 0, vec, 2) && !ClFixupNewOnly(1, 2, vec[1], vec, 1) && !ClFixupNewOnly(1, 2, 0x5, vec, 2));
            ClXctxRestore(), g_clBesideRows = saveRows, g_clBesideDropped = saveDropped;
            g_clBesideOps = saveOps, g_clBesideOn = saveOn, g_clBesideN = 0, g_clCollisions = c0, g_clRemapN = p0;
            memcpy(g_clIo.set, saveSet, sizeof saveSet);
        }
        g_clInPageIn = 0, g_clReserve = saveRes, g_clDraw = saveDraw;
        ClReserveImpl(0, 0, 0);
        assert(ClReserveImpl(3, 0, 0) == 0 && ClReserveImpl(13, 0, 0) == 0);
    }
    {  // docs/418 §9.1: deferred save-load lots' ids reserved from the defer list; bind rrows follow the remap; over capacity loads whole
        static char rb[1024];
        const ClU64 ida[3] = {0x5000000000000004ULL, 0x5000000000000008ULL, 0x500000000000000CULL}, idb[1] = {0x6000000000000004ULL};
        ClLot rrows[3] = {{0xA1, 3, 1, 0, 0}, {0xB2, 1, 1, 0, 0}, {0xC3, 3, 1, 0, 0}};
        int rk = ClDeferFormat(rb, sizeof rb, 1, 2, 3, rrows, 3);
        rk += ClDeferIdsFormat(rb + rk, sizeof rb - rk, 0xA1, ida, 3);
        rk += ClDeferIdsFormat(rb + rk, sizeof rb - rk, 0xB2, idb, 1);
        rk += ClDeferIdsFormat(rb + rk, sizeof rb - rk, 0xD4, idb, 1);  // not a listed lot: ignored
        rk += ClDeferIdsFormat(rb + rk, sizeof rb - rk, 0xA1, idb, 1);  // a second line for a lot: ignored
        rk += _snprintf_s(rb + rk, sizeof rb - rk, _TRUNCATE, "i 00000000000000c3 3 5 9\n");  // cut: 2 of 3 ids
        assert(ClDeferIdsFormat(rb, 8, 0xA1, ida, 3) < 0);  // does not fit: -1, never a partial line
        ClLot rback[3];
        int roff[3], rcnt[3];
        ClU64 rv[16];
        assert(ClParseList(rb, rk, rback, 3) == 3);  // the id lines never read as rrows (older builds ignore them too)
        assert(ClParseDeferIds(rb, rk, rback, 3, roff, rcnt, rv, 16) == 4 && rcnt[0] == 3 && rcnt[1] == 1 && rcnt[2] == -1);
        assert(rv[roff[0]] == ida[0] && rv[roff[0] + 2] == ida[2] && rv[roff[1]] == idb[0]);
        assert(ClParseDeferIds(rb, rk, rback, 3, roff, rcnt, rv, 3) == 3 && rcnt[1] == -1);  // no room for b: b has no ids
        assert(ClParseDeferIds("i 00000000000000a1 1 0\n", 23, rback, 3, roff, rcnt, rv, 16) == 0 && rcnt[0] == -1);  // a zero id
        // the session: lot a deferred (ids in), forced collision: a script draw of a's id is redrawn
        const int saveListN = g_clDefListN, saveSetN = g_clSetN;
        ClU64* saveV = g_clDefIdV;
        const bool saveLive = g_clReserveLive;
        memcpy(g_clDefList, rback, sizeof rback), g_clDefListN = 3;
        ClParseDeferIds(rb, rk, rback, 3, g_clDefOff, g_clDefCnt, rv, 16), g_clDefIdV = rv;
        g_clReserveLive = false;
        assert(ClDeferReserveLot(0) == 16 && ClReserveImpl(3, 0, 0) == 0);  // hooks not in: loads whole
        g_clReserveLive = true;
        assert(ClDeferReserveLot(2) == 15 && ClDeferReserveLot(-1) == 15 && ClReserveImpl(3, 0, 0) == 0);  // no complete id line
        assert(ClDeferReserveLot(0) == 0 && ClReserveImpl(3, 0, 0) == 3 && ClReserveImpl(4, 8, 0x50000000) == 1);
        struct G2 { static ClU64 __cdecl Hit(int) { static int n = 0; return n++ == 0 ? 0x5000000000000004ULL : 0x7000000000000010ULL; } };
        ClDrawFn saveDraw = g_clDraw;
        g_clDraw = G2::Hit;
        assert(ClDrawHook(0) == 0x7000000000000010ULL);  // the held id is skipped
        g_clDraw = saveDraw;
        g_clSet[0] = rback[0], g_clSet[0].defer = CL_SLDEF, g_clSetN = 1;
        assert(ClReserveImpl(0, 0, 0) == 0 && ClReserveImpl(3, 0, 0) == 3);  // ts3fixes' clear at world start keeps a deferred lot's ids
        ClDeferUnreserve(0xA1);
        assert(ClReserveImpl(3, 0, 0) == 0);  // its page-in is over
        // over capacity: nothing added, the lot loads whole (never deferred with ids missing from the set)
        g_clResUsed = CL_RES_CAP * 3 / 4 - 2;
        assert(!ClResFits(3) && ClResFits(2) && ClDeferReserveLot(0) == 16 && ClReserveImpl(3, 0, 0) == 0);
        ClReserveImpl(0, 0, 0);  // re-adds lot a (still deferred in g_clSet)
        assert(ClReserveImpl(3, 0, 0) == 3);
        g_clSetN = 0, ClReserveImpl(0, 0, 0);
        // bind consistency: a's first id collided (fresh id 0x9..1), its third failed; rrows bind the fresh id, nothing for the failed
        ClRow br[4] = {{0x4, 0x50000000, 20, -1}, {0x8, 0x50000000, 21, -1}, {0xC, 0x50000000, 22, -1}, {0x4, 0x60000000, 23, -1}};
        const ClU64 po[1] = {ida[0]}, pn[1] = {0x9000000000000001ULL}, pf[1] = {ida[2]};
        assert(ClRemapRowsIn(br, 4, po, pn, 1, pf, 1) == 2);
        assert(br[0].lo == 1 && br[0].hi == 0x90000000 && br[1].lo == 8 && br[2].lo == 0 && br[2].hi == 0 && br[3].hi == 0x60000000);
        assert(ClRemapRowsIn(br, 4, po, pn, 1, pf, CL_REMAP_MAX + 1) == -1);  // a failed id not recorded: no bind
        struct F {  // the colliding live object holds a's old first id (obj 1); the paged-in copy holds the fresh id (obj 2)
            static DWORD Find(DWORD lo, DWORD hi) { return hi == 0x50000000 && lo == 4 ? 1 : hi == 0x90000000 && lo == 1 ? 2 : hi == 0x50000000 && lo == 8 ? 3 : 0; }
            static int Comp(DWORD) { return 0; }
            static ClU64 Bind(DWORD lo, DWORD hi, DWORD) { return F::Find(lo, hi); }
            static void Stack(DWORD, DWORD, int) {}
            static void Flag(DWORD) {}
        };
        const ClBindOps fo = {F::Find, F::Comp, F::Bind, F::Stack, F::Flag};
        DWORD bo[4];
        int bn = 0;
        assert(ClBindRows(br, 3, false, &fo, bo, 4, &bn) == 2 && bo[0] == 20 && bo[1] == 21);  // index 20 binds obj 2, never obj 1
        g_clRemapOld[0] = po[0], g_clRemapNew[0] = pn[0], g_clRemapN = 1, g_clRemapFailN = 0;
        ClRow br2[1] = {{0x4, 0x50000000, 20, -1}};
        assert(ClRemapBindRows(br2, 1) == 1 && br2[0].hi == 0x90000000);
        g_clRemapN = 0, g_clRemapFailN = 0;
        {  // no managed identity: 300 page-ins x 1 collision each (the pairs never read) leave nothing unbound; with it the pairs stay for ts3fixes
            const bool mg = g_clRemapMgr;
            g_clRemapMgr = false;
            int lost = 0;
            for (int q = 0; q < 300; q++) {
                ClRemapDrainNative();  // page-in start
                if (g_clRemapN < CL_REMAP_MAX) g_clRemapOld[g_clRemapN] = 1000 + q, g_clRemapNew[g_clRemapN++] = 5000 + q;
                else lost++;
            }
            assert(lost == 0 && g_clRemapN == 1);
            g_clRemapMgr = true, g_clRemapN = 2;
            ClRemapDrainNative();
            assert(g_clRemapN == 2);
            g_clRemapMgr = mg, g_clRemapN = 0;
        }
        g_clDefListN = saveListN, g_clSetN = saveSetN, g_clDefIdV = saveV, g_clReserveLive = saveLive;
        for (int i = 0; i < CL_MAX; i++) g_clDefCnt[i] = -1;
        printf("clouded saveload reserve: PASS\n");
    }
    TestCloudedSaveLoad();
    {  // docs/382 §8 [Clouded] ImposterVeto: the bit-1 veto decision on synthetic renderer / lot / world-manager memory
        static __declspec(align(16)) u8 rr[0x400], lm[0x410], wmm[0x1B8];
        memset(rr, 0, sizeof rr), memset(lm, 0, sizeof lm), memset(wmm, 0, sizeof wmm);  // every page written: an unwritten copy-on-write page splits the VirtualQuery region (Readable)
        const DWORD iR = (DWORD)(uintptr_t)rr, iL = (DWORD)(uintptr_t)lm, iW = (DWORD)(uintptr_t)wmm, iT = 100000;
        const ClU64 iid = 0x0000000A0000002BULL;
        *(DWORD*)(rr + 0x18) = iL, *(DWORD*)lm = CL_LOT_VT, *(DWORD*)(lm + 0x364) = iR, *(DWORD*)(lm + 0x48) = 0x2B, *(DWORD*)(lm + 0x4C) = 0xA;
        const int setN = g_clSetN;
        const ClLot set0 = g_clSet[0];
        g_clSetN = 1, g_clSet[0].id = iid, g_clReq = 0;
        g_clImpOn = false;
        assert(ClImpWhy(iW, iR, 1, 1, iT) == 1 && ClImpGateImpl(0, 1, 0) == -1);  // switch off: nothing vetoed, ts3fixes told to stop
        g_clImpOn = true;
        assert(ClImpWhy(iW, iR, 1, 1, iT) == 2);  // no push yet: unknown scope = household
        assert(ClImpGateImpl(1, 0, 0) == -2 && ClImpGateImpl(2, 0, 0) == -2);  // add / end outside a push refused
        assert(ClImpGateImpl(0, 1, 0) == 0 && ClImpWhy(iW, iR, 1, 1, iT) == 2);  // a push being written: unknown
        assert(ClImpGateImpl(2, 0, 0) == 0);
        const DWORD now = g_clImpAt;
        assert(ClImpWhy(iW, iR, 1, 1, now) == 0 && ClImpWhy(iW, iR, 3, 1, now) == 0);  // clouded, live, no exemption: veto (bit 1 only)
        assert(ClImpWhy(iW, iR, 2, 1, now) == 1 && ClImpWhy(iW, iR, 1, 0, now) == 1);  // other bits and clears always pass
        assert(ClImpWhy(iW, iR, 1, 1, now + CL_IMP_STALE_MS + 1) == 2);  // stale push (ts3fixes stopped): unknown
        *(DWORD*)(wmm + 0x1B4) = 1, assert(ClImpWhy(iW, iR, 1, 1, now) == 4), *(DWORD*)(wmm + 0x1B4) = 0;  // Edit Town / build
        *(DWORD*)(wmm + 0xB0) = iL, assert(ClImpWhy(iW, iR, 1, 1, now) == 7), *(DWORD*)(wmm + 0xB0) = 0;    // the household's lot
        *(DWORD*)(wmm + 0x170) = iL, assert(ClImpWhy(iW, iR, 1, 1, now) == 7), *(DWORD*)(wmm + 0x170) = 0;  // the active lot
        *(DWORD*)(lm + 0x364) = iR + 4, assert(ClImpWhy(iW, iR, 1, 1, now) == 3), *(DWORD*)(lm + 0x364) = iR;  // renderer not the lot's
        *(DWORD*)lm = 0, assert(ClImpWhy(iW, iR, 1, 1, now) == 3), *(DWORD*)lm = CL_LOT_VT;  // not a lot
        assert(ClImpWhy(0, iR, 1, 1, now) == 3 && ClImpWhy(iW, 0, 1, 1, now) == 3);
        g_clSet[0].id = iid + 1, assert(ClImpWhy(iW, iR, 1, 1, now) == 5), g_clSet[0].id = iid;  // not clouded (or paged in)
        g_clReq = iid, assert(ClImpWhy(iW, iR, 1, 1, now) == 6), g_clReq = 0;  // page-in running
        ClImpPageIn(iL, iid), assert(ClImpWhy(iW, iR, 1, 1, now) == 6 && g_clImpKicked == 0);  // lifted before the load (inactive: no kick)
        ClImpDone(iid, false), assert(ClImpWhy(iW, iR, 1, 1, now) == 6);  // paged in: the row goes, the pass stays harmless
        ClImpDone(iid, true), assert(ClImpWhy(iW, iR, 1, 1, now) == 0);  // failed and still clouded: vetoed again
        // a household Sim heads there: exempt; a full list or a not-live push (CAS, Build/Buy, Edit Town) = unknown
        assert(ClImpGateImpl(0, 1, 0) == 0 && ClImpGateImpl(1, 0x2B, 0xA) == 1 && ClImpGateImpl(2, 0, 0) == 0 && ClImpWhy(iW, iR, 1, 1, g_clImpAt) == 8);
        assert(ClImpGateImpl(0, 0, 0) == 0 && ClImpGateImpl(2, 0, 0) == 0 && ClImpWhy(iW, iR, 1, 1, g_clImpAt) == 2);
        ClImpGateImpl(0, 1, 0);
        for (int i = 0; i < CL_IMP_EX; i++) ClImpGateImpl(1, 1000 + i, 0);
        assert(ClImpGateImpl(1, 0x2C, 0xA) == -3 && ClImpGateImpl(2, 0, 0) == 0 && ClImpWhy(iW, iR, 1, 1, g_clImpAt) == 2);
        ClImpQuit();  // world quit drops every push, pass and count
        assert(ClImpWhy(iW, iR, 1, 1, now) == 2 && g_clImpExN == 0 && g_clImpVetoes == 0 && g_clImpPass == 0 && !(g_clImpSeq & 1));
        g_clImpOn = false, g_clSetN = setN, g_clSet[0] = set0;
    }
    {  // docs/384 §4.1 r2k destroy ring: off answers -1, the hook records only a real enqueue, tags ours inside the window on
       // the opening thread, nested windows, overwritten records read as gone
        assert(ClDrOpImpl(0, 0) == -1 && ClIcDestroyRecId(0) == 0);
        g_clDrOn = true;
        const bool live0 = g_clLive;
        g_clLive = true, g_clDrWorld = false;
        const LONG h0 = g_clDrHead;
        unsigned __int64 drId;
        struct Fake { static u8 __fastcall Enq(void*, void*, DWORD lo, DWORD) { return lo != 0; } };
        g_clDrOrig = Fake::Enq;
        assert(ClDrHook(NULL, NULL, 7, 1) == 1 && ClDrOpImpl(0, 0) == (int)h0);  // no clouded world open: the game's call, no record
        g_clDrWorld = true;
        assert(ClDrHook(NULL, NULL, 0, 5) == 0 && ClDrOpImpl(0, 0) == (int)h0);  // nothing enqueued: no record
        assert(ClDrHook(NULL, NULL, 7, 1) == 1 && ClDrOpImpl(1, h0) == 0 && ClDrGet(h0, &drId) == 0 && drId == 0x100000007ull);
        assert(ClDrOpImpl(2, 1) == 1 && ClDrOpImpl(2, 1) == 2 && ClDrOpImpl(2, 0) == 1);  // nested: still open
        ClDrHook(NULL, NULL, 8, 0);
        assert(ClDrOpImpl(1, h0 + 1) == 1 && ClIcDestroyRecId(h0 + 1) == 8);
        assert(ClDrOpImpl(2, 0) == 0 && ClDrOpImpl(2, 0) == 0);  // closed; an extra close stays at 0
        ClDrHook(NULL, NULL, 9, 0);
        assert(ClDrOpImpl(1, h0 + 2) == 0 && ClDrOpImpl(1, h0 + 3) == -1 && ClDrOpImpl(1, -1) == -1);  // not written yet
        for (int i = 0; i < CL_DR_CAP; i++) ClDrHook(NULL, NULL, 10 + i, 0);
        assert(ClDrOpImpl(1, h0) == -1 && ClDrGet(h0 + 2, &drId) == -1 && drId == 0);  // overwritten: gone
        assert(ClDrOpImpl(1, h0 + 3) == 0 && ClIcDestroyRecId(h0 + 3) == 10 && ClDrOpImpl(3, 0) == CL_DR_CAP);
        ClDrQuit();
        assert(!g_clDrWorld && g_clDrOurs == 0 && g_clDrOursN == 0);
        g_clDrOn = false, g_clDrOrig = NULL, g_clLive = live0;
    }
    {  // docs/389 N2 lot journal: off answers -1 / 0, the node writes only in an open clouded world, arm registers once and
       // finds itself in the list, overwritten records read as gone (the reader's full-query fallback)
        assert(ClJnOpImpl(0, 0) == -1 && ClIcLotJournalId(0) == 0);
        const bool live0 = g_clLive, world0 = g_clDrWorld;
        g_clJnOn = true, g_clLive = true, g_clDrWorld = false;
        const LONG h0 = g_clJnHead;
        DWORD obj[4] = {0, 0, 0x11, 0x22};
        assert(ClJnCreate(obj, NULL) == 1 && ClJnOpImpl(0, 0) == (int)h0);  // no clouded world open: no record
        g_clDrWorld = true;
        assert(ClJnCreate(NULL, NULL) == 1 && ClJnOpImpl(0, 0) == (int)h0);
        assert(ClJnCreate(obj, NULL) == 1 && ClJnOpImpl(0, 0) == (int)h0 + 1 && ClIcLotJournalId(h0) == 0x2200000011ull);
        assert(ClIcLotJournalId(h0 + 1) == 0 && ClIcLotJournalId(-1) == 0);  // not written yet
        // arm: a fake list (node {priority, fn, next}) and register call
        static DWORD heads[42], node[3];
        struct Reg { static char __cdecl Fn(DWORD id, void* fn, LONG pri) { node[0] = (DWORD)pri, node[1] = (DWORD)(uintptr_t)fn, node[2] = heads[id]; heads[id] = (DWORD)(uintptr_t)node; return 1; } };
        struct No { static char __cdecl Fn(DWORD, void*, LONG) { return 0; } };
        const LONG a0 = g_clJnArms, f0 = g_clJnArmFails;
        assert(ClJnArm(heads, No::Fn) == 0 && g_clJnArmFails == f0 + 1);
        assert(ClJnArm(heads, Reg::Fn) == 1 && g_clJnArms == a0 + 1 && heads[CL_JN_EV] == (DWORD)(uintptr_t)node);
        assert(ClJnArm(heads, Reg::Fn) == 1 && g_clJnArms == a0 + 1);  // listed: no second node
        for (int i = 0; i < CL_JN_CAP; i++) ClJnCreate(obj, NULL);
        assert(ClIcLotJournalId(h0) == 0 && ClIcLotJournalId(h0 + CL_JN_CAP) == 0x2200000011ull && ClJnOpImpl(2, 0) == CL_JN_CAP);
        ClJnQuit();
        g_clJnOn = false;
        assert(ClJnOpImpl(0, 0) == -1 && ClIcLotJournalId(h0 + CL_JN_CAP) == 0);
        g_clLive = live0, g_clDrWorld = world0;
    }
    {  // docs/389 N1 (a): IndexOf = ts3fixes' old Count + Id loop after every set change (add, page-in, failed page-in, re-cloud
       // row, quit); Gen moves on each change that adds, removes or reorders a row, and not otherwise
        const bool live = g_clLive;
        g_clLive = true;
        const ClU64 probe[] = {0, 0x51, 0x99, 0x4F3A21, 0x0908001D2809F2B0ull, 7};
        auto loop = [](ClU64 id) { const int n = ClIcCount(); for (int i = 0; i < n; i++) if (ClIcId(i) == id) return i; return -1; };
        auto same = [&]() { for (ClU64 id : probe) assert(ClIcIndexOf((DWORD)id, (DWORD)(id >> 32)) == loop(id)); };
        g_clSetN = 0, same();
        DWORD g = ClIcGen();
        ClLot r = {};
        r.id = 0x4F3A21, g_clSet[g_clSetN++] = r, g_clGen++;  // ClThunk / reload take: the row, then the bump
        r.id = 0x51, g_clSet[g_clSetN++] = r, g_clGen++;
        r.id = 0x99, g_clSet[g_clSetN++] = r, g_clGen++;
        r.id = 0x51, g_clSet[g_clSetN++] = r, g_clGen++;  // a twin row: the first wins in both
        assert(ClIcGen() != g), g = ClIcGen(), same();
        ClDoneImpl(0x4F3A21, 0, 1);  // page-in: the last row moves into its place
        assert(g_clSetN == 3 && ClIcGen() != g && ClIcIndexOf(0x51, 0) == 0), g = ClIcGen(), same();
        ClDoneImpl(0x99, -7, 0);  // failed page-in: the row stays, nothing moves
        assert(g_clSetN == 3 && ClIcGen() == g), same();
        g_clSet[g_clSetN++].id = 0x0908001D2809F2B0ull, g_clGen++;  // re-cloud row (ClOutWriteImpl)
        assert(ClIcGen() != g), g = ClIcGen(), same();
        g_clLive = false;
        assert(ClIcIndexOf(0x51, 0) == -1 && ClIcGen() == 0);  // clouding off: none
        static ClU64 lbuf[8 + 2];  // MonoArray: max_length +8, elements +16
        assert(ClIcLotObjects(7, 0, lbuf) == -1);
        g = g_clGen, ClQuitImpl();
        assert(g_clSetN == 0 && g_clGen != g && !g_clLm);
        g_clLive = true, same();
        g_clLive = live;
    }
    {  // docs/389 N1 (b): LotObjects = LotCount + LotObject(i) per index; ids past the buffer are not written
        static __declspec(align(16)) u8 lm[0x420], ob[3][0x20];
        static DWORD vec[4];
        const DWORD lotp = (DWORD)(uintptr_t)lm;
        vec[0] = (DWORD)(uintptr_t)ob[0], vec[1] = 0, vec[2] = 0x10, vec[3] = (DWORD)(uintptr_t)ob[2];  // 0x10: never readable
        *(ClU64*)(ob[0] + 8) = 0x0908001D2809F2B0ull, *(ClU64*)(ob[2] + 8) = 0xA2;
        ClU64 o[4] = {9, 9, 9, 9};
        assert(ClLotObjectsInto(0, o, 4) == -1 && ClLotObjectsInto(lotp, o, 4) == 0 && o[0] == 9);  // no lot; empty vector
        CL_RD(lotp + 0x14) = (DWORD)(uintptr_t)vec, CL_RD(lotp + 0x18) = (DWORD)(uintptr_t)(vec + 4);
        assert(ClLotObjectsInto(lotp, o, 4) == 4 && o[0] == 0x0908001D2809F2B0ull && o[1] == 0 && o[2] == 0 && o[3] == 0xA2);
        o[2] = 9, assert(ClLotObjectsInto(lotp, o, 2) == 4 && o[2] == 9);
        CL_RD(lotp + 0x18) = CL_RD(lotp + 0x14) - 4, assert(ClLotObjectsInto(lotp, o, 4) == -1);  // unreadable vector: LotCount's -1
        MEMORY_BASIC_INFORMATION m = {};
        assert(ClReadableIn(&m, (DWORD)(uintptr_t)ob[0], 0x10) && m.RegionSize && ClReadableIn(&m, (DWORD)(uintptr_t)ob[2], 0x10) && !ClReadableIn(&m, 0x10, 0x10));
    }
    {  // docs/389 N1 (d): pair index = the linear first-row search, twins included; a generation or count change rebuilds
        static RkRow pr[600];
        for (int i = 0; i < 600; i++) pr[i].lot = (ClU64)(i % 7) << 32, pr[i].obj = (ClU64)((i * 2654435761u) % 97);
        ClPairIx px = {};
        for (ClU64 pl = 0; pl < 9; pl++)
            for (ClU64 obj = 0; obj < 100; obj++) {
                int want = -1;
                for (int i = 0; i < 600 && want < 0; i++) if (pr[i].lot == pl << 32 && pr[i].obj == obj) want = i;
                assert(ClPairFind(px, pr, 600, 1, pl << 32, obj) == want);
            }
        const ClU64 l5 = pr[5].lot, o5 = pr[5].obj;
        pr[5].obj = 1000, assert(ClPairFind(px, pr, 600, 2, l5, 1000) == 5 && ClPairFind(px, pr, 600, 2, l5, o5) != 5), pr[5].obj = o5;
        assert(ClPairFind(px, pr, 3, 2, pr[4].lot, pr[4].obj) == -1 && ClPairFind(px, pr, 0, 3, 0, 0) == -1);
        ClPairFree(px), assert(!px.slot);
        g_clCloudN = 0, g_clCloudGen++, assert(!ClClouds(7, 0xA1));
    }
    {  // docs/370 §159.3 CallerFrames: synthetic ThreadContext -> MonoInvocation chain -> RuntimeMethod -> MonoMethod -> class -> image
        static DWORD img[2][8], kl[3][16], mm[3][8], rm[3][4], fr[4][2], tc[3];
        static const char* const kAsm[2] = {"Ts3Fixes", "NRaasOverwatch"};
        static const char* const kCls[3] = {"CloudedIc", "Corrections", "Ca|reer"};
        static const char* const kMeth[3] = {"CallerFrames", "FixCareer", "LeaveJobNow"};
        for (int i = 0; i < 2; i++) img[i][6] = (DWORD)(uintptr_t)kAsm[i];  // +0x18 assembly name
        for (int i = 0; i < 3; i++) {
            kl[i][0] = (DWORD)(uintptr_t)img[i == 2 ? 1 : i], kl[i][13] = (DWORD)(uintptr_t)kCls[i];  // +0 image, +0x34 name
            mm[i][2] = (DWORD)(uintptr_t)kl[i], mm[i][6] = (DWORD)(uintptr_t)kMeth[i];               // +8 class, +0x18 name
            rm[i][2] = (DWORD)(uintptr_t)mm[i];                                                     // RuntimeMethod +8
        }
        for (int i = 0; i < 3; i++) fr[i][0] = (DWORD)(uintptr_t)fr[i + 1], fr[i][1] = (DWORD)(uintptr_t)rm[i];
        fr[3][0] = 0, fr[3][1] = 0;  // outermost: no RuntimeMethod -> "?|?|?"
        tc[2] = (DWORD)(uintptr_t)fr[0];
        wchar_t o[256];
        const wchar_t* want = L"Ts3Fixes|CloudedIc|CallerFrames\nNRaasOverwatch|Corrections|FixCareer\nNRaasOverwatch|Ca_reer|LeaveJobNow\n?|?|?\n";
        const int wn = (int)wcslen(want);
        assert(ClCallerFramesOf((const u8*)tc, o, 256) == wn && !memcmp(o, want, wn * sizeof(wchar_t)));
        assert(ClCallerFramesOf((const u8*)tc, o, 32) == 32 && !memcmp(o, want, 32 * sizeof(wchar_t)));  // row 2 does not fit: rows 0 only (32 chars)
        assert(ClCallerFramesOf((const u8*)tc, o, 31) == 0 && ClCallerFramesOf(NULL, o, 256) == 0);
        fr[3][0] = (DWORD)(uintptr_t)fr[0];  // a cycle stops at CL_CALLER_MAX rows
        static wchar_t big[CL_CALLER_MAX * 160];
        int nl = 0, bn = ClCallerFramesOf((const u8*)tc, big, CL_CALLER_MAX * 160);
        for (int i = 0; i < bn; i++) nl += big[i] == L'\n';
        assert(bn > 0 && nl == CL_CALLER_MAX);
        fr[3][0] = 0, fr[1][1] = 0x10;  // unreadable RuntimeMethod: -1, never a fault out of the icall
        assert(ClCallerFramesOf((const u8*)tc, o, 256) == -1);
        assert(ClIcCallerFrames(NULL) == -1);  // the TLS read needs the game image: only the NULL-buffer refusal runs here
        // EA 1.69 mapping gate (docs/51 V-737-4): the invoke entry's `mov eax,[TLS index]` at +6, Steam and EA bytes
        static const u8 kSteam[11] = {0x55, 0x8B, 0xEC, 0x83, 0xEC, 0x60, 0xA1, 0x60, 0x41, 0x1F, 0x01};
        static const u8 kEa[11] = {0x55, 0x8B, 0xEC, 0x83, 0xEC, 0x60, 0xA1, 0xF0, 0xE1, 0x24, 0x01};
        static const u8 kHooked[11] = {0xE9, 0x11, 0x22, 0x33, 0x44, 0x90, 0xA1, 0xF0, 0xE1, 0x24, 0x01};  // 6-byte entry hook
        static const u8 kOther[11] = {0x55, 0x8B, 0xEC, 0x83, 0xEC, 0x60, 0x8B, 0x0D, 0xF0, 0xE1, 0x24};
        assert(ClCallerGateOk(kSteam, 0x011F4160) && ClCallerGateOk(kEa, 0x0124E1F0) && ClCallerGateOk(kHooked, 0x0124E1F0));
        assert(!ClCallerGateOk(kEa, 0x011F4160) && !ClCallerGateOk(kSteam, 0x0124E1F0) && !ClCallerGateOk(kOther, 0x0124E1F0));
        assert(!ClCallerGateOk(NULL, 0x0124E1F0));
    }
    {  // docs/1007: live Lot LOD distance (WorldManager +0xDC), whole metres rounded up, 0 when absent or implausible
        float lwm[64] = {};
        const DWORD at = (DWORD)(uintptr_t)lwm;
        float* d = (float*)((u8*)lwm + 0xDC);
        assert(ClLodDistAt(0) == 0);
        *d = 70.f;     assert(ClLodDistAt(at) == 70);
        *d = 299.2f;   assert(ClLodDistAt(at) == 300);
        *d = 0.f;      assert(ClLodDistAt(at) == 0);
        *d = -5.f;     assert(ClLodDistAt(at) == 0);
        *d = 10001.f;  assert(ClLodDistAt(at) == 0);
        *d = 10000.f;  assert(ClLodDistAt(at) == 10000);
        *(DWORD*)d = 0x7FC00000;  assert(ClLodDistAt(at) == 0);  // NaN
    }
    {  // docs/1008 lot query: snapshot answers, unknown before a publish and while one is in flight, request queue, export gates
        const bool live0 = g_clLive;
        const int on0 = g_clLqReqOn;
        g_clLqN = -1, ClLqClear();  // earlier checks published (quit, manifest read)
        assert(ClLqFind(5) == -1);  // never published
        static ClLot ql[3];
        ql[0].id = 5, ql[1].id = 0x1234567800000009ull, ql[2].id = 7;
        ClLqPub(ql, 2);
        assert(ClLqFind(5) == 1 && ClLqFind(0x1234567800000009ull) == 1 && ClLqFind(9) == 0 && ClLqFind(7) == 0 && ClLqFind(0) == -1);
        assert(ClLqFind(0x1234567900000009ull) == 0);  // high word compared too
        InterlockedIncrement(&g_clLqSeq);  // a publish in flight
        assert(ClLqFind(5) == -1);
        InterlockedIncrement(&g_clLqSeq);
        g_clLive = false;
        assert(ts3native_lot_clouded(5) == -1 && ts3native_lot_pagein_request(5) == -1);
        g_clLive = true, g_clLqReqOn = 0;
        assert(ts3native_lot_clouded(5) == 1 && ts3native_lot_clouded(7) == 0 && ts3native_lot_pagein_request(5) == -1 && ClIcTakeRequest() == 0);
        g_clLqReqOn = 1;
        assert(ts3native_lot_pagein_request(7) == 0 && ts3native_lot_pagein_request(0) == -1);  // not clouded / unknown: nothing queued
        assert(ts3native_lot_pagein_request(5) == 1 && ts3native_lot_pagein_request(5) == 2);
        assert(ClIcTakeRequest() == 5 && ClIcTakeRequest() == 0);
        ClLqPush(6), g_clLqReqOn = 0;
        assert(ClIcTakeRequest() == 0);  // requests off: the queue is not handed out
        g_clLqReqOn = 1;
        assert(ClIcTakeRequest() == 6);
        for (int i = 0; i < CL_LQ_REQ; i++) assert(ClLqPush(100 + i) == 1);
        assert(ClLqPush(999) == -2);
        int taken = 0;
        while (ClLqTake()) taken++;
        assert(taken == CL_LQ_REQ);
        ClLqPush(1), ClLqClear();
        assert(ClLqTake() == 0);
        ClLqPub(ql, 0);
        assert(ClLqFind(5) == 0 && ts3native_lot_query_version() == CL_LQ_VERSION);
        g_clLive = live0, g_clLqReqOn = on0, g_clLqN = -1;
    }
    printf("clouded: PASS\n");
#endif
}
