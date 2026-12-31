// TestClouded ([Clouded] Born, clouded.cpp, docs/370 P2). Included by selftest.cpp. Host checks: list / manifest parse and
// round trip, the skip decision on synthetic lot memory (every refusal is a one-byte mutation of the skipped case), the slot
// swap, the manifest choice and the reload plan (world file changed = refill), the ledger match.
// [Clouded] SaveLoad (docs/370 §10.1): defer decision (household guard), list header, stem key, row-range bind bookkeeping
static DWORD g_tbObj[8];
static int g_tbBindCalls, g_tbStack[8], g_tbStackN;
static DWORD TbFind(DWORD lo, DWORD) { return lo < 8 && lo != 5 ? lo + 1 : 0; }  // id 5: object gone
static int TbComp(DWORD obj) { return obj == 3 ? 1 : obj == 4 ? 2 : obj == 7 ? -1 : 0; }  // id 2 component +0x20; id 3 +0x22; id 6 none
static ClU64 TbBind(DWORD lo, DWORD, DWORD) { g_tbBindCalls++; return lo == 1 ? 0 : 1; }  // id 1: bind fails
static bool g_tbHeld;  // id 1 still has a handle
static bool TbHeld(DWORD lo, DWORD) { return g_tbHeld && lo == 1; }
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
    const ClBindOps ops = {TbFind, TbComp, TbHeld, TbBind, TbStack, TbFlag};
    DWORD out[8];
    int nb = 0, want = 0;
    g_tbHeld = true;
    assert(ClBindRows(rows, 6, true, &ops, out, 8, &nb, &want) == 2 && nb == 2 && want == 3 && out[0] == 10 && out[1] == 13);
    assert(g_tbBindCalls == 3 && g_tbStackN == 1 && g_tbStack[0] == 4);
    assert(g_tbObj[2] == 0x400000 && g_tbObj[4] == 0x400000 && g_tbObj[1] == 0 && g_tbObj[3] == 0);  // failed bind and +0x22 flagged
    g_tbStackN = 0, ClBindRows(rows, 1, false, &ops, out, 8, &nb, &want), assert(g_tbStack[0] == -1);  // 0x11E90F5 off: stack -1
    assert(want == 1 && ClLoadNowRc(0, 1, 1, want) == 0);  // all fine
    assert(ClLoadNowRc(0, 6, 2, 3) == -24);                // one refused bind: the lot is not in
    g_tbHeld = false;                                      // the same row with no handle: its saved script is null, EA leaves it too
    assert(ClBindRows(rows, 6, true, &ops, out, 8, &nb, &want) == 2 && want == 2 && ClLoadNowRc(0, 6, 2, want) == 0);
    assert(ClBindRows(rows, 0, true, &ops, out, 8, &nb, &want) == 0 && nb == 0 && want == 0 && ClLoadNowRc(0, 6, 0, want) == -24);
    {   // more rows than the index list holds: counted whole, list capped
        const int big = 8200;
        ClRow* br = (ClRow*)calloc(big, sizeof(ClRow));
        DWORD* bo = (DWORD*)calloc(8193, sizeof(DWORD));
        for (int i = 0; i < big; i++) br[i].index = i, br[i].stack = -1;
        bo[8192] = 0xABCD;
        assert(ClBindRows(br, big, true, &ops, bo, 8192, &nb, &want) == big && nb == 8192 && want == big && bo[8192] == 0xABCD);
        assert(ClLoadNowRc(0, big, big, want) == 0);
        free(br), free(bo);
    }
    {   // the handle map walk: two ids in one bucket
        DWORD n2[5] = {9, 1, 0, 0, 0}, n1[5] = {5, 1, 0, 0, (DWORD)(uintptr_t)n2}, bk[4] = {0, (DWORD)(uintptr_t)n1, 0, 0}, mp[3] = {0, (DWORD)(uintptr_t)bk, 4};
        const DWORD m = (DWORD)(uintptr_t)mp;
        assert(ClBHeldIn(m, 5, 1) && ClBHeldIn(m, 9, 1) && !ClBHeldIn(m, 9, 2) && !ClBHeldIn(m, 6, 1));
        mp[2] = 0, assert(!ClBHeldIn(m, 5, 1));
    }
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
    struct World {
        u8 lotm[NLOT][0x420];
        u8 laym[NLAY][0xB8];
        u8 wmm[0xB4];
        DWORD vec[2][NC][CAP];  // two buffers per container: a realloc moves the vector to the other one
        DWORD junk;
    };
    // VirtualAlloc, not static arrays: in the first run of a new exe VirtualQuery on image memory is many times slower
    // (383 s against 12 s for this test, docs/handoff/cache-selftest-speed-1229.md)
    World* w = (World*)VirtualAlloc(NULL, sizeof(World), MEM_COMMIT | MEM_RESERVE, PAGE_READWRITE);
    assert(w);
    auto& lotm = w->lotm;
    auto& laym = w->laym;
    auto& wmm = w->wmm;
    auto& vec = w->vec;
    DWORD& junk = w->junk;
    junk = 0x01079D68;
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
    VirtualFree(w, 0, MEM_RELEASE);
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
// The born manifest is written before the save as born.<ticks>.pending and renamed to .txt after it (docs/handoff/fold-manifest-1222.md,
// item 1). Runs through the save hooks with a fake game. The world of the caller holds two empty lots, 0x4F3A21 and 0x99.
// drops the born.<clock>.<list>.owed marks beside `txt`
static void TestDropOwed(const wchar_t* txt) {
    wchar_t d[MAX_PATH], f[MAX_PATH];
    wcscpy_s(d, txt), *wcsrchr(d, L'\\') = 0;
    _snwprintf_s(f, MAX_PATH, _TRUNCATE, L"%s\\*.owed", d);
    WIN32_FIND_DATAW fd;
    const HANDLE h = FindFirstFileW(f, &fd);
    if (h == INVALID_HANDLE_VALUE) return;
    do _snwprintf_s(f, MAX_PATH, _TRUNCATE, L"%s\\%s", d, fd.cFileName), DeleteFileW(f);
    while (FindNextFileW(h, &fd));
    FindClose(h);
}
static void TestDropPrev(const wchar_t* txt) {  // the kept lists (ClKeepPrev) of earlier cases: a load and the prune read them
    wchar_t d[MAX_PATH], f[MAX_PATH];
    wcscpy_s(d, txt), *wcsrchr(d, L'\\') = 0;
    _snwprintf_s(f, MAX_PATH, _TRUNCATE, L"%s\\born.*.prev", d);
    WIN32_FIND_DATAW fd;
    const HANDLE h = FindFirstFileW(f, &fd);
    if (h == INVALID_HANDLE_VALUE) return;
    do _snwprintf_s(f, MAX_PATH, _TRUNCATE, L"%s\\%s", d, fd.cFileName), wcslen(fd.cFileName) == 43 && DeleteFileW(f);
    while (FindNextFileW(h, &fd));
    FindClose(h);
}
static void TestClPend() {
    static ClLot set0[CL_MAX];
    static u8* const pg = (u8*)VirtualAlloc(NULL, 0x2000, MEM_COMMIT | MEM_RESERVE, PAGE_READWRITE);
    static wchar_t to[MAX_PATH], pend[MAX_PATH], txt[MAX_PATH], block[MAX_PATH];
    static DWORD infoR, gameR, gap;  // gap: ms around the .nhd write, so that file times show the order
    static const char* put;   // bytes the copy step leaves in `to` (NULL = the save stops before it)
    static bool heal, sawPend, sawTxt;  // heal: the disk error is gone when the game writes; saw*: files there before the game's first write
    wchar_t root0[MAX_PATH], src0[MAX_PATH], tmp[MAX_PATH], dir[MAX_PATH], lf[MAX_PATH], sv[MAX_PATH], nhd[MAX_PATH], gone[MAX_PATH], plain[MAX_PATH];
    char world0[sizeof g_clWorld];
    const ClU64 guid0 = g_clGuid, ticks0 = g_clTicks, size0 = g_clSrcSize, time0 = g_clSrcTime, L1 = 0x4F3A21, L2 = 0x99;
    const bool live0 = g_clLive, dr0 = g_clDrWorld;
    const int n0 = g_clSetN, def0 = g_clDefN, carry0 = g_clCarryOn, sl0 = g_clSaveLoad, tr0 = g_swTravel;
    const LONG mode0 = ts3native_counters.saveMode;
    const auto sg = g_saveGameOrig;
    const auto si = g_saveInfoOrig;
    memcpy(set0, g_clSet, sizeof set0), wcscpy_s(root0, g_clRoot), strcpy_s(world0, g_clWorld), wcscpy_s(src0, g_clSrc);
    GetTempPathW(MAX_PATH, tmp), wcscat_s(tmp, L"ts3n-clpend-test\\"), RemoveTree(tmp), CreateDirectoryW(tmp, NULL), wcscpy_s(g_clRoot, tmp);
    strcpy_s(g_clWorld, "Pend Test.world"), g_clGuid = 0x1234, g_clTicks = 0x77, g_clLive = true, g_clSaveLoad = 0, g_clCarryOn = 0;
    wcscpy_s(g_clSrc, L"C:\\none\\Pend Test.world"), g_clSrcSize = g_clSrcTime = 1;
    QueryPerformanceFrequency(&g_qpf), ts3native_counters.saveMode = 0;
    assert(ClDir(dir)), ClPendPath(dir, pend, txt);
    assert(!wcscmp(pend + wcslen(dir), L"\\born.0000000000000077.pending") && !wcscmp(txt + wcslen(dir), L"\\born.0000000000000077.txt"));
    _snwprintf_s(block, MAX_PATH, _TRUNCATE, L"%s.tmp", pend), _snwprintf_s(lf, MAX_PATH, _TRUNCATE, L"%sledger.txt", tmp);
    _snwprintf_s(sv, MAX_PATH, _TRUNCATE, L"%spend.sims3", tmp), _snwprintf_s(nhd, MAX_PATH, _TRUNCATE, L"%s\\w.nhd", sv);
    _snwprintf_s(gone, MAX_PATH, _TRUNCATE, L"%sgone.sims3\\w.nhd", tmp), _snwprintf_s(plain, MAX_PATH, _TRUNCATE, L"%splain\\w.nhd", tmp);
    CreateDirectoryW(sv, NULL);
    auto there = [](const wchar_t* f) { return GetFileAttributesW(f) != INVALID_FILE_ATTRIBUTES; };
    auto is = [](const wchar_t* f, const char* want, size_t len = 0) { DWORD n = 0; u8* q = ClReadAll(f, &n); const bool ok = q && n == (len ? len : strlen(want)) && !memcmp(q, want, n); free(q); return ok; };
    // rows of a manifest file (-1 = none or not readable); the first row's id and flags
    ClU64 id = 0;
    DWORD fl = 0;
    auto rows = [&](const wchar_t* f) -> int {
        static ClLot r[CL_MAX];
        DWORD n = 0;
        u8* q = ClReadAll(f, &n);
        ClU64 g = 0, t = 0, s = 0, m = 0;
        wchar_t src[MAX_PATH];
        const int k = q ? ClParse((const char*)q, n, &g, &t, &s, &m, src, r, CL_MAX) : -1;
        free(q), id = k > 0 ? r[0].id : 0, fl = k > 0 ? r[0].flags : 0;
        return k;
    };
    auto manifest = [&](const wchar_t* f, ClU64 lot, ClU64 ticks) {  // a one-lot manifest of this game
        ClLot r = {};
        char b[600];
        r.id = lot, r.count = 7;
        const int len = ClFormat(b, sizeof b, g_clGuid, ticks, 1, 1, L"C:\\none\\Pend Test.world", &r, 1);
        assert(len > 0 && ClWriteAll(f, b, (DWORD)len));
    };
    auto age = [](const wchar_t* f, int sec) {  // the write time of f: a fixed clock plus sec
        const ClU64 t = 134000000000000000ull + (ClU64)sec * 10000000ull;
        const FILETIME ft = {(DWORD)t, (DWORD)(t >> 32)};
        HANDLE h = CreateFileW(f, FILE_WRITE_ATTRIBUTES, FILE_SHARE_READ | FILE_SHARE_WRITE, NULL, OPEN_EXISTING, 0, NULL);
        assert(h != INVALID_HANDLE_VALUE && SetFileTime(h, NULL, NULL, &ft)), CloseHandle(h);
    };
    auto hold = [](const wchar_t* f) {  // nothing can be renamed over it
        HANDLE h = CreateFileW(f, GENERIC_READ, FILE_SHARE_READ, NULL, OPEN_EXISTING, 0, NULL);
        assert(h != INVALID_HANDLE_VALUE);
        return h;
    };
    auto lots = [&](int n) { memset(g_clSet, 0, sizeof g_clSet), g_clSetN = n, g_clDefN = 0, g_clSet[0].id = L1, g_clSet[1].id = L2; };
#ifndef CLT_OLD
#define CLT_NOLATE g_clLatePath[0] = 0
#else
#define CLT_NOLATE (void)0
#endif
    auto wipe = [&] { CLT_NOLATE; RemoveDirectoryW(block), DeleteFileW(pend), DeleteFileW(txt), DeleteFileW(lf), TestDropOwed(txt), TestDropPrev(txt); };
    g_saveInfoOrig = [](void*, void*, u8* info, int, int) -> DWORD { if (to[0]) wcscpy_s((wchar_t*)(info + kInfoNhdPath), 520, to); return infoR; };
    g_saveGameOrig = [](void*, void*, void*, int travelSave, int) -> DWORD {
        memset(pg, 0, 0x1000);
        const DWORD ir = SaveInfoHook(NULL, NULL, pg, 0, travelSave);
        if (ir) return ir;  // the game writes nothing after a failed info step
        sawPend = GetFileAttributesW(pend) != INVALID_FILE_ATTRIBUTES, sawTxt = GetFileAttributesW(txt) != INVALID_FILE_ATTRIBUTES;
        if (heal) RemoveDirectoryW(block);
        if (gap) Sleep(gap);
        if (put) {
            wchar_t d[MAX_PATH];
            wcscpy_s(d, to), CutLast(d), CreateDirectoryW(d, NULL);
            assert(ClWriteAll(to, put, (DWORD)strlen(put)));
        }
        if (gap) Sleep(gap);
        return gameR;
    };
    auto save = [&](int travel) { sawPend = sawTxt = false; const DWORD r = SaveGameHook(NULL, NULL, pg + 0x1000, travel, 0); assert(!g_clPend && !g_clPendStrict); return r; };

    // a good save: the manifest is on disk before the game's first write, .txt only after the save
    lots(1), wcscpy_s(to, nhd), put = "new save";
    assert(save(0) == 0 && sawPend && !sawTxt && rows(txt) == 1 && id == L1 && !there(pend) && ClCarryImpl(16, 0) == 1);
    {  // a fault in the record-skip count: the manifest is still renamed and no rows stay staged
        void (*const was)() = g_clRkSavePost;
        g_clRkSavePost = [] { g_clStageN = 1, *(volatile int*)0 = 0; };
        wipe(), lots(1), wcscpy_s(to, nhd), put = "new save";
        assert(save(0) == 0 && rows(txt) == 1 && id == L1 && !there(pend) && g_clPendRes == 1 && g_clStageN == -1);
        g_clRkSavePost = was;
    }
    // the first write fails, the one after the save works
    wipe(), assert(CreateDirectoryW(block, NULL)), heal = true;
    assert(save(0) == 0 && !sawPend && rows(txt) == 1 && id == L1 && !there(pend) && ClCarryImpl(16, 0) == 1), heal = false;
    // both fail: written without its manifest; an older .pending of this clock goes, it is not this save's
    wipe(), manifest(pend, L2, 0x77), assert(CreateDirectoryW(block, NULL));
    assert(save(0) == 0 && is(nhd, "new save") && !there(txt) && !there(pend) && ClCarryImpl(16, 0) == -2);
    CLT_NOLATE;  // that list would be written at the next save, into the checks below

    // op 15 / 16, with CarrySave off (g_clCarryOn is 0 here): strict = the save is refused, the old file stays byte for byte
    assert(ClWriteAll(nhd, "old save", 8) && ClCarryImpl(14, 0) >= 0 && ClCarryImpl(0, L1) == -1);
    assert(ClCarryImpl(15, 1) == 1 && save(0) == 11 && is(nhd, "old save") && !there(txt) && !there(pend) && ClCarryImpl(16, 0) == -1);
    assert(ClIcCarry(16, 0, 0) == -1 && ClIcCarry(15, 0, 0) == 1 && ClIcCarry(16, 0, 0) == 0);  // op 15 clears the older -1
    assert(ClCarryImpl(15, 1) == 1 && ClCarryImpl(15, 0) == 1 && save(0) == 0 && ClCarryImpl(16, 0) == -2 && is(nhd, "new save"));  // id 0: not strict
    ClCarryImpl(15, 1), assert(save(0) == 11 && save(0) == 0 && ClCarryImpl(16, 0) == -2);  // strict for one save only
    // strict, but nothing to save or refusing helps nobody: a trip, a new save, a folder that is no save, no path
    ClCarryImpl(15, 1), assert(save(1) == 0 && ClCarryImpl(16, 0) == -2);
    ClCarryImpl(15, 1), wcscpy_s(to, gone), assert(save(0) == 0 && ClCarryImpl(16, 0) == -2 && is(gone, "new save"));
    ClCarryImpl(15, 1), wcscpy_s(to, plain), assert(save(0) == 0 && save(0) == 0 && ClCarryImpl(16, 0) == -2);
    ClCarryImpl(15, 1), assert(save(0) == 0 && ClCarryImpl(16, 0) == -2);  // its folder is there now
    ClCarryImpl(15, 1), to[0] = 0, put = NULL, assert(save(0) == 0 && ClCarryImpl(16, 0) == -2);
    wcscpy_s(to, nhd), put = "new save", wipe();
    ClCarryImpl(15, 1), assert(save(0) == 0 && rows(txt) == 1 && ClCarryImpl(16, 0) == 1);  // strict and the write works
    // nothing to write: no problem, no file; with the game in the ledger a 0-lot manifest
    wipe(), lots(0), ClCarryImpl(15, 1), assert(save(0) == 0 && !there(txt) && !there(pend) && ClCarryImpl(16, 0) == 1);
    ClLedger(true), assert(save(0) == 0 && sawPend && rows(txt) == 0);

    // the save fails: its .pending goes, the .txt of an earlier save at this clock stays
    lots(1), wipe(), manifest(txt, L2, 0x77);
    gameR = 4, put = NULL, assert(ClWriteAll(nhd, "old save", 8)), age(nhd, 0);
    assert(save(0) == 4 && sawPend && !there(pend) && rows(txt) == 1 && id == L2 && ClCarryImpl(16, 0) == 0);
    infoR = 4, assert(save(0) == 4 && !there(pend) && rows(txt) == 1 && id == L2 && ClCarryImpl(16, 0) == 0), infoR = 0;
    // the late error 0x11: the new file is in place, it needs its manifest; not with the old file, not for a trip
    gameR = 0x11, assert(save(0) == 0x11 && !there(pend) && rows(txt) == 1 && id == L2);
    put = "new save", assert(save(1) == 0x11 && !there(pend) && rows(txt) == 1 && id == L2);
    assert(save(0) == 0x11 && !there(pend) && rows(txt) == 1 && id == L1 && ClCarryImpl(16, 0) == 1);
    gameR = 0;

    // the rename fails: said (-2), the .pending stays for the load
    manifest(txt, L2, 0x77);
    HANDLE h = hold(txt);
    assert(save(0) == 0 && ClCarryImpl(16, 0) == -2 && rows(pend) == 1 && id == L1 && rows(txt) == 1 && id == L2);
    // load, .pending not renamed either: it is read itself
    lots(0), wcscpy_s(g_clOpenNhd, nhd), assert(ClOpenImpl() == 1 && g_clSet[0].id == L1 && there(pend) && !g_clOpenNhd[0]);
    CloseHandle(h);
    // load, .nhd newer or the same age: taken, renamed, in the ledger
    for (int sec = 10; sec <= 11; sec++) {
        wipe(), manifest(pend, L1, 0x77), manifest(txt, L2, 0x77), age(pend, 10), age(nhd, sec);
        lots(0), wcscpy_s(g_clOpenNhd, nhd), assert(ClOpenImpl() == 1 && g_clSet[0].id == L1 && !there(pend) && rows(txt) == 1 && id == L1 && ClLedger(false));
    }
    // .nhd older (the game stopped before the save was in place), or not known: the .txt counts
    manifest(pend, L1, 0x77), manifest(txt, L2, 0x77), age(pend, 10), age(nhd, 9);
    lots(0), wcscpy_s(g_clOpenNhd, nhd), assert(ClOpenImpl() == 1 && g_clSet[0].id == L2 && there(pend) && !g_clOpenNhd[0]);
    lots(0), assert(ClOpenImpl() == 1 && g_clSet[0].id == L2 && there(pend));
    // the list is held at the load: -3, no list written by a save at this or a later clock, and both loads bring its lots back
    for (ClU64 later = 0; later <= 1; later++) {
        wipe(), manifest(txt, L2, 0x77);
        const HANDLE x = CreateFileW(txt, GENERIC_READ, 0, NULL, OPEN_EXISTING, 0, NULL);
        assert(x != INVALID_HANDLE_VALUE);
        lots(0), assert(ClOpenImpl() == -3 && !g_clSetN);
        CloseHandle(x);
        g_clTicks = 0x77 + later;
        assert(save(0) == 0 && !there(pend) && rows(txt) == 1 && id == L2);
        lots(0), assert(ClOpenImpl() == 1 && g_clSet[0].id == L2 && !g_clOwed);
        g_clTicks = 0x77;
    }
    // lost-lots cases a to f (docs/handoff/save-lock-retry-1229.md): each failed check is printed, all are asserted at the end
    {
        int fails = 0;
        auto ck = [&](bool ok, const char* what) { if (!ok) printf("clouded-test lost-lots FAIL %s\n", what), fails++; };
#define CK(c, x) ck(x, c ": " #x)
        auto clear = [&] {
            wchar_t p[MAX_PATH], q[MAX_PATH];
            _snwprintf_s(p, MAX_PATH, _TRUNCATE, L"%s\\*", dir);
            WIN32_FIND_DATAW fd;
            const HANDLE fh = FindFirstFileW(p, &fd);
            if (fh != INVALID_HANDLE_VALUE) {
                do _snwprintf_s(q, MAX_PATH, _TRUNCATE, L"%s\\%s", dir, fd.cFileName), DeleteFileW(q);
                while (FindNextFileW(fh, &fd));
                FindClose(fh);
            }
            wipe();
        };
        auto quit = [&] {  // the process ends; the next one loads the same world
            ClQuitImpl(), g_clKeepAll = g_clStaleAll = g_clBadLost = g_clOwed = false, g_clLive = true, lots(0);  // the process ends: its sticky flags go too
            strcpy_s(g_clWorld, "Pend Test.world"), g_clGuid = 0x1234, wcscpy_s(g_clSrc, L"C:\\none\\Pend Test.world");
        };
        auto start = [&] { quit(), clear(), g_clTicks = 0x77, wcscpy_s(to, nhd), put = "new save", gameR = infoR = 0, ClLedger(true); };
        auto holdAll = [](const wchar_t* f) { HANDLE x = CreateFileW(f, GENERIC_READ, 0, NULL, OPEN_EXISTING, 0, NULL); assert(x != INVALID_HANDLE_VALUE); return x; };
        auto load = [&] { lots(0); return ClOpenImpl(); };
        auto has = [&](ClU64 lot) { return ClFind(g_clSet, g_clSetN, lot) >= 0; };
        wchar_t t78[MAX_PATH], p3[MAX_PATH], p9[MAX_PATH], h3[MAX_PATH], pn[64];
        _snwprintf_s(t78, MAX_PATH, _TRUNCATE, L"%s\\born.%016I64x.txt", dir, (ClU64)0x78);
        ClPageName(pn, 64, L2, 3), _snwprintf_s(p3, MAX_PATH, _TRUNCATE, L"%s\\%s", dir, pn), _snwprintf_s(h3, MAX_PATH, _TRUNCATE, L"%s.hdr", p3);
        ClPageName(pn, 64, L1, 2), _snwprintf_s(p9, MAX_PATH, _TRUNCATE, L"%s\\%s", dir, pn);
        DWORD hash = 0;

        // a) held at the load, a save at a later clock
        start(), manifest(txt, L2, 0x77);
        HANDLE x = holdAll(txt);
        CK("a", load() == -3 && !g_clSetN);
        CloseHandle(x), g_clTicks = 0x78;
        CK("a", save(0) == 0 && !there(t78) && rows(txt) == 1 && id == L2);
        CK("a", load() == 1 && has(L2));

        // b) held, save at the same clock, quit, prune, a later session: list and page stay
        start();
        {
            ClLot r = {};
            char b[600];
            r.id = L2, r.count = 7, r.flags = CL_PAGED, r.gen = 3;
            const int len = ClFormat(b, sizeof b, g_clGuid, g_clTicks, 1, 1, L"C:\\none\\Pend Test.world", &r, 1);
            assert(len > 0 && ClWriteAll(txt, b, (DWORD)len) && ClWriteAll(p3, "p", 1) && ClWriteAll(p9, "p", 1));
        }
        x = holdAll(txt);
        CK("b", load() == -3);
        CloseHandle(x);
        CK("b", save(0) == 0 && rows(txt) == 1 && id == L2);
        ClPruneRun(dir, g_clSet, g_clSetN, true, &hash);
        CK("b", there(p3));
        quit();
        CK("b", load() == 1 && has(L2) && g_clSet[0].gen == 3);
        ClPruneRun(dir, g_clSet, g_clSetN, true, &hash);
        CK("b", there(p3) && rows(txt) == 1 && id == L2);
        // the list alone protects p3: no live rows, no .keep mark, another list present that does not name it. The load's scan
        // marked p9 (.keep), so a fresh unnamed page shows that this prune does delete
        {
            wchar_t k3[MAX_PATH], p4[MAX_PATH];
            _snwprintf_s(k3, MAX_PATH, _TRUNCATE, L"%s.keep", p3);
            ClPageName(pn, 64, L1, 7), _snwprintf_s(p4, MAX_PATH, _TRUNCATE, L"%s\\%s", dir, pn);
            manifest(t78, L1, 0x78), DeleteFileW(k3), assert(ClWriteAll(p4, "p", 1));
            ClPruneRun(dir, NULL, 0, true, &hash);
            CK("b", !there(p4) && there(p3) && !there(k3));
            DeleteFileW(txt), ClPruneRun(dir, NULL, 0, true, &hash);
            CK("b", !there(p3));
        }

        // c) an older save loaded while a newer list is there: its own list held, then not there at all
        start(), manifest(txt, L2, 0x77), manifest(t78, L1, 0x78);
        x = holdAll(txt);
        CK("c", load() == -3 && !g_clSetN);
        CloseHandle(x);
        CK("c", save(0) == 0 && rows(txt) == 1 && id == L2 && rows(t78) == 1 && id == L1);
        quit();
        CK("c", load() == 1 && has(L2) && !has(L1));
        quit(), g_clTicks = 0x78;
        CK("c", load() == 1 && has(L1) && !has(L2));
        start(), manifest(t78, L1, 0x78);
        CK("c2", load() <= 0 && !has(L1));
        CK("c2", save(0) == 0 && rows(t78) == 1 && id == L1);

        // d) damaged list (junk, cut short, a junk .pending): -3, not replaced
        for (int cut = 0; cut < 2; cut++) {
            start(), manifest(txt, L2, 0x77);
            DWORD n = 0;
            u8* q = ClReadAll(txt, &n);
            static char was[600];
            assert(q && n < sizeof was);
            n = cut ? n - 12 : 4;
            memcpy(was, cut ? (const char*)q : "junk", n), was[n] = 0, free(q);
            assert(ClWriteAll(txt, was, n));
            CK("d", load() == -3 && !g_clSetN);
            CK("d", save(0) == 0 && is(txt, was, n) && !there(pend));
            quit();
            CK("d", load() == -3 && is(txt, was, n));
        }
        start(), assert(ClWriteAll(pend, "junk", 4)), age(pend, 10), age(nhd, 11), wcscpy_s(g_clOpenNhd, nhd);
        CK("d", load() == -3);

        // e) held, then released: the read again brings the rows back
#ifndef CLT_OLD
        start(), manifest(txt, L2, 0x77);
        x = holdAll(txt);
        CK("e", load() == -3 && ClReread() == -3 && ClCarryImpl(37, 0) == 0);
        CloseHandle(x);
        CK("e", ClReread() == 1 && has(L2) && ClReread() == 0);
        // a damaged or empty list is told apart from a held one (op 37), at the load and at a read again
        start(), manifest(txt, L2, 0x77), assert(ClWriteAll(txt, "junk", 4, true));
        CK("e", load() == -3 && ClCarryImpl(37, 0) == 1);
        start(), manifest(txt, L2, 0x77), assert(ClWriteAll(txt, "", 0, true));
        CK("e", load() == -3 && ClCarryImpl(37, 0) == 1);
        start(), manifest(txt, L2, 0x77), x = holdAll(txt);
        CK("e", load() == -3 && ClCarryImpl(37, 0) == 0);
        CloseHandle(x), assert(ClWriteAll(txt, "junk", 4, true));
        CK("e", ClReread() == -3 && ClCarryImpl(37, 0) == 1);
        // the same after a save at a later clock: the list written next names the lot
        start(), manifest(txt, L2, 0x77);
        x = holdAll(txt);
        CK("e", load() == -3);
        CloseHandle(x), g_clTicks = 0x78;
        CK("e", save(0) == 0 && ClReread() == 1 && has(L2) && g_clTicks == 0x78);
        CK("e", save(0) == 0 && rows(t78) == 1 && id == L2);
        {  // the player built on the lot meanwhile: the row is taken beside it (CL_FOREIGN)
            static u8 wm[0x100], node[0x410];
            static DWORD wpp, vec[1], obj[2];
            const DWORD pp = CL_WM_PP;
            vec[0] = (DWORD)(uintptr_t)node;
            CL_RD((DWORD)(uintptr_t)wm + 0x9C) = (DWORD)(uintptr_t)vec, CL_RD((DWORD)(uintptr_t)wm + 0xA0) = (DWORD)(uintptr_t)(vec + 1);
            CL_RD((DWORD)(uintptr_t)node) = CL_LOT_VT, CL_RD((DWORD)(uintptr_t)node + 0x48) = (DWORD)L2, CL_RD((DWORD)(uintptr_t)node + 0x4C) = (DWORD)(L2 >> 32);
            CL_RD((DWORD)(uintptr_t)node + 0x14) = (DWORD)(uintptr_t)obj, CL_RD((DWORD)(uintptr_t)node + 0x18) = (DWORD)(uintptr_t)(obj + 2);
            start(), manifest(txt, L2, 0x77);
            x = holdAll(txt);
            CK("e-built", load() == -3);
            CloseHandle(x);
            wpp = (DWORD)(uintptr_t)wm, CL_WM_PP = (DWORD)(uintptr_t)&wpp, ClLmDrop();
            CK("e-built", ClLotObjects(ClFindLot(L2)) == 2);
            CK("e-built", ClReread() == 1 && has(L2) && (g_clSet[0].flags & CL_FOREIGN));
            CL_WM_PP = pp, ClLmDrop();
        }
#endif

        // f1) the first list write fails: its record is what the next load reads; the write is made again in the session
        {
            wchar_t rec[MAX_PATH];
            _snwprintf_s(rec, MAX_PATH, _TRUNCATE, L"%s\\born.%016I64x.unwritten", dir, (ClU64)0x77);
            auto fail = [&] {
                start(), DeleteFileW(lf), assert(CreateDirectoryW(block, NULL));
                lots(1), g_clSet[0].id = L2, g_clSet[0].flags = CL_PAGED, g_clSet[0].gen = 3, g_clSet[0].count = 5;
                CK("f1", save(0) == 0 && !there(txt) && ClCarryImpl(16, 0) == -2);
            };
            fail();
            CK("f1 session", ClCarryImpl(36, 0) == 1 && rows(txt) == 1 && id == L2 && !there(rec) && ClCarryImpl(36, 0) == 0);
            RemoveDirectoryW(block);
            fail();
            RemoveDirectoryW(block);
            // the process dies before any retry: only the record is left
            g_clOwed = false, g_clKeepAll = g_clStaleAll = false, lots(0), DeleteFileW(txt);
            age(nhd, 0), SetFileAttributesW(nhd, FILE_ATTRIBUTE_NORMAL);
            {
                HANDLE y = CreateFileW(nhd, FILE_WRITE_ATTRIBUTES, FILE_SHARE_READ, NULL, OPEN_EXISTING, 0, NULL);
                FILETIME ft;
                GetSystemTimeAsFileTime(&ft), SetFileTime(y, NULL, NULL, &ft), CloseHandle(y);
            }
            wcscpy_s(g_clOpenNhd, nhd);
            CK("f1 next load", load() == 1 && has(L2) && g_clSet[0].gen == 3);
        }

        // k, l, m) which source speaks for a clock, with the real write order and real file times (no aged file)
        {
            wchar_t t76[MAX_PATH];
            _snwprintf_s(t76, MAX_PATH, _TRUNCATE, L"%s\\born.%016I64x.txt", dir, (ClU64)0x76);
            auto one = [&](ClU64 lot) { lots(1), g_clSet[0].id = lot, g_clSet[0].flags = CL_PAGED, g_clSet[0].gen = 3, g_clSet[0].count = 5; };
            auto kill = [&] { CLT_NOLATE; quit(); };  // no retry is made: only the files are left
            auto loadSave = [&] { kill(), wcscpy_s(g_clOpenNhd, nhd); return load(); };
            auto failList = [&](ClU64 lot) {  // this save reaches the disk, its list does not
                assert(CreateDirectoryW(block, NULL)), one(lot);
                CK("k", save(0) == 0 && ClCarryImpl(16, 0) == -2);
                RemoveDirectoryW(block);
            };
            gap = 40;
            start(), DeleteFileW(lf), failList(L2);
            CK("k record only", loadSave() == 1 && has(L2));
            start(), one(L1), CK("k", save(0) == 0 && rows(txt) == 1), failList(L2);
            CK("k older own list", loadSave() == 1 && has(L2) && !has(L1));
            // l) save A's list fails; save B at the same clock: .pending written, rename fails, killed
            start(), DeleteFileW(lf), failList(L2), kill();
            assert(CreateDirectoryW(txt, NULL)), one(L1);
            CK("l", save(0) == 0 && there(pend));
            RemoveDirectoryW(txt);
            CK("l rows", loadSave() == 1 && has(L1) && !has(L2));
            // ... and B has no born lot left, the ledger does not list the game
            start(), DeleteFileW(lf), failList(L2), kill(), DeleteFileW(lf);
            CK("l", save(0) == 0);
            CK("l no rows", loadSave() == 0 && !has(L2));
            // m) an older owed mark, then a save whose list fails
            start(), manifest(t76, L1, 0x76), g_clOwed = true, g_clOwedList = 0x76, g_clOweClock = 0x77, g_clOweAt = 0, g_clOweExact = false;
            CK("m", save(0) == 0);
            kill(), failList(L2);
            CK("m newer record", loadSave() == 1 && has(L2) && !has(L1));
            // n) the next save of the clock fails after its info step: the earlier save keeps its list
            auto failSave = [&](ClU64 lot, bool listToo) {
                gameR = 4, put = NULL;
                if (listToo) assert(CreateDirectoryW(block, NULL));
                one(lot);
                CK("n", save(0) == 4);
                RemoveDirectoryW(block);
                gameR = 0, put = "new save", kill();
            };
            start(), DeleteFileW(lf), failList(L2), kill(), failSave(L1, true);
            CK("n record", loadSave() == 1 && has(L2) && !has(L1));
            start(), DeleteFileW(lf), failList(L2), kill(), failSave(L1, true), failSave(L1, true);
            CK("n twice", loadSave() == 1 && has(L2) && !has(L1));
            // ... its earlier list is a .pending that was not renamed
            start(), DeleteFileW(lf), assert(CreateDirectoryW(txt, NULL)), one(L2);
            CK("n", save(0) == 0 && there(pend));
            RemoveDirectoryW(txt), kill(), failSave(L1, false);
            CK("n pending", loadSave() == 1 && has(L2) && !has(L1));
            // ... the game dies inside that save: nothing puts the record back
            start(), DeleteFileW(lf), failList(L2), kill();
            assert(CreateDirectoryW(block, NULL)), one(L1), memset(pg, 0, 0x1000);
            SaveInfoHook(NULL, NULL, pg, 0, 0);
            RemoveDirectoryW(block), g_clPend = 0;
            CK("n killed", loadSave() == 1 && has(L2) && !has(L1));
            // o) a failed save does not redate the owed mark of the save before it
            auto owe = [&] { g_clOwed = true, g_clOwedList = 0x76, g_clOweClock = 0x77, g_clOweAt = 0, g_clOweExact = false; };
            start(), manifest(t76, L2, 0x76), manifest(txt, L1, 0x77), owe();
            CK("o", save(0) == 0);
            gameR = 4, put = NULL, owe();
            CK("o", save(0) == 4);
            gameR = 0, put = "new save";
            CK("o mark", loadSave() == 1 && has(L2) && !has(L1));
            gap = 0;
        }

        // g to j) page headers as a page-out writes them
        {
            int (*const was)(ClU64) = g_clStaleObjs;
            static int objs;
            g_clStaleObjs = [](ClU64) { return objs; };
            auto page = [&](DWORD gen, ClU64 clock, int sec) {
                wchar_t p[MAX_PATH], h[MAX_PATH];
                ClPageName(pn, 64, L2, gen), _snwprintf_s(p, MAX_PATH, _TRUNCATE, L"%s\\%s", dir, pn), _snwprintf_s(h, MAX_PATH, _TRUNCATE, L"%s.hdr", p);
                ClPageHdr ph = {};
                ph.lotId = L2, ph.generation = gen, ph.worldHash = ClWorldHash(), ph.gameGuid = g_clGuid, ph.simTicks = clock, ph.linkStamp = ClStamp();
                ph.pkgLength = 1, ph.pkgCrc = ClCrc32((const u8*)"p", 1), ph.objectCount = 5, ph.censusHash = 9;
                ClHdrSeal(&ph);
                assert(ClWriteAll(p, "p", 1) && ClWriteAll(h, &ph, sizeof ph));
                age(p, sec);
            };
            auto paged = [&](const wchar_t* f, ClU64 clock, DWORD gen) {
                ClLot r = {};
                char t[600];
                r.id = L2, r.count = 5, r.flags = CL_PAGED, r.gen = gen;
                const int len = ClFormat(t, sizeof t, g_clGuid, clock, 1, 1, L"C:\\none\\Pend Test.world", &r, 1);
                assert(len > 0 && ClWriteAll(f, t, (DWORD)len));
            };

            // g) a lot paged in again before the first save lost one object: nothing failed, nothing is owed
            start(), DeleteFileW(lf), objs = 4, page(3, 0x77, 11), age(nhd, 12), wcscpy_s(g_clOpenNhd, nhd);
            CK("g", load() != -3);

            // h) owed, then saved: a page of a session quit without saving, later than the loaded save, is not this save's
            start(), objs = 0, paged(txt, 0x77, 3), age(txt, 5), age(nhd, 10), page(3, 0x77, 8), page(4, 0x77, 11);
            x = holdAll(txt), wcscpy_s(g_clOpenNhd, nhd);
            CK("h", load() == -3);
            CloseHandle(x), g_clTicks = 0x78;
            CK("h", save(0) == 0);
            quit(), age(nhd, 20), wcscpy_s(g_clOpenNhd, nhd);
            CK("h", load() == 1 && has(L2) && g_clSet[0].gen == 3);

            // j) the mark cannot be written: the save says so. k) it is on disk before the game writes the save
            start(), manifest(txt, L2, 0x77), age(nhd, 10);
            wchar_t m1[MAX_PATH], m2[MAX_PATH];
            _snwprintf_s(m1, MAX_PATH, _TRUNCATE, L"%s\\born.%016I64x.%016I64x.owed.tmp", dir, (ClU64)0x78, (ClU64)0x77);
            _snwprintf_s(m2, MAX_PATH, _TRUNCATE, L"%s\\born.%016I64x.%016I64x.%016I64x.%016I64x.1.owed.tmp", dir, (ClU64)0x78, (ClU64)0x77, (ClU64)0x77, ClPageTime(nhd));
            x = holdAll(txt), wcscpy_s(g_clOpenNhd, nhd);
            CK("j", load() == -3);
            g_clTicks = 0x78, assert(CreateDirectoryW(m1, NULL) && CreateDirectoryW(m2, NULL));
            CK("j", save(0) == 0 && ClCarryImpl(16, 0) == -2);
            RemoveDirectoryW(m1), RemoveDirectoryW(m2);
            CK("k", ClManifestPrepare() == 0);
            {
                wchar_t p[MAX_PATH];
                _snwprintf_s(p, MAX_PATH, _TRUNCATE, L"%s\\born.%016I64x.*.owed", dir, (ClU64)0x78);
                WIN32_FIND_DATAW fd;
                const HANDLE fh = FindFirstFileW(p, &fd);
                CK("k", fh != INVALID_HANDLE_VALUE);
                if (fh != INVALID_HANDLE_VALUE) FindClose(fh);
            }
            CloseHandle(x);
            g_clStaleObjs = was;
        }
#if 1
        // i) a list of an earlier clock that could not be read stays a fallback: a lot saved whole does not load twice
        {
            static u8 wm[0x100], node[0x410];
            static DWORD wpp, vec[1], obj[2];
            const DWORD pp = CL_WM_PP;
            vec[0] = (DWORD)(uintptr_t)node;
            CL_RD((DWORD)(uintptr_t)wm + 0x9C) = (DWORD)(uintptr_t)vec, CL_RD((DWORD)(uintptr_t)wm + 0xA0) = (DWORD)(uintptr_t)(vec + 1);
            CL_RD((DWORD)(uintptr_t)node) = CL_LOT_VT, CL_RD((DWORD)(uintptr_t)node + 0x48) = (DWORD)L2, CL_RD((DWORD)(uintptr_t)node + 0x4C) = (DWORD)(L2 >> 32);
            CL_RD((DWORD)(uintptr_t)node + 0x14) = (DWORD)(uintptr_t)obj, CL_RD((DWORD)(uintptr_t)node + 0x18) = (DWORD)(uintptr_t)(obj + 2);
            wchar_t t76[MAX_PATH];
            _snwprintf_s(t76, MAX_PATH, _TRUNCATE, L"%s\\born.%016I64x.txt", dir, (ClU64)0x76);
            start(), manifest(t76, L2, 0x76);
            HANDLE y = holdAll(t76);
            CK("i", load() == -3);
            CloseHandle(y), g_clTicks = 0x78;
            CK("i", save(0) == 0);
            quit(), g_clTicks = 0x78, lots(0);
            wpp = (DWORD)(uintptr_t)wm, CL_WM_PP = (DWORD)(uintptr_t)&wpp, ClLmDrop();
            ClOpenImpl();
            CK("i", !has(L2));
            CL_WM_PP = pp, ClLmDrop();
        }
#endif

        // f2) a .pending that can be neither read nor renamed: -3, kept, taken by the next load
        start(), manifest(pend, L2, 0x77), age(pend, 10), age(nhd, 11);
        x = holdAll(pend);
        wcscpy_s(g_clOpenNhd, nhd);
        CK("f2", load() == -3 && !g_clSetN);
        CK("f2", save(0) == 0);
        CloseHandle(x);
        CK("f2", rows(pend) == 1 && id == L2 && !there(txt));
        quit(), wcscpy_s(g_clOpenNhd, nhd);
        CK("f2", load() == 1 && has(L2));

        // the longest the sim thread is held with every file of the folder open elsewhere
        {
            start(), manifest(txt, L2, 0x77), manifest(pend, L1, 0x77), age(pend, 10), age(nhd, 11);
            assert(there(lf));
            HANDLE a[3] = {holdAll(txt), holdAll(pend), holdAll(lf)};
            ULONGLONG worst = 0, total = 0, t0;
            auto timed = [&] { const ULONGLONG d = GetTickCount64() - t0; worst = d > worst ? d : worst, total += d; };
#ifndef CLT_OLD
            g_heldSpent = 0, g_heldFrom = GetTickCount64();
#endif
            for (int i = 0; i < 4; i++) {
                wcscpy_s(g_clOpenNhd, nhd), t0 = GetTickCount64(), load(), timed();
                t0 = GetTickCount64(), save(0), timed();
                quit(), lots(1), t0 = GetTickCount64(), save(0), timed();
            }
            printf("clouded-test lost-lots hold: longest call %llu ms, 12 calls %llu ms\n", worst, total);
            CK("hold", worst < 600 && total < 1500);
            for (HANDLE y : a) CloseHandle(y);
#ifndef CLT_OLD
            g_heldSpent = 0;
#endif
        }
        auto dropPrev = [&] {  // the hand-written list kept at the first save equals its list: it must not answer for it
            wchar_t q[MAX_PATH], f[MAX_PATH];
            WIN32_FIND_DATAW fd;
            _snwprintf_s(q, MAX_PATH, _TRUNCATE, L"%s\\born.*.prev", dir);
            const HANDLE hh = FindFirstFileW(q, &fd);
            if (hh == INVALID_HANDLE_VALUE) return;
            do _snwprintf_s(f, MAX_PATH, _TRUNCATE, L"%s\\%s", dir, fd.cFileName), DeleteFileW(f);
            while (FindNextFileW(hh, &fd));
            FindClose(hh);
        };
        // g) two saves at one game clock (paused: save, view the lot, Save As): each save loads its own list
        {
            wchar_t as[MAX_PATH];
            _snwprintf_s(as, MAX_PATH, _TRUNCATE, L"%s.saveas", nhd);
            start();
            {
                ClLot r = {};
                r.id = L2, r.count = 7, r.flags = CL_PAGED, r.gen = 3;
                char b[600];
                const int len = ClFormat(b, sizeof b, g_clGuid, g_clTicks, 1, 1, L"C:\\none\\Pend Test.world", &r, 1);
                assert(len > 0 && ClWriteAll(txt, b, (DWORD)len) && ClWriteAll(p3, "p", 1));
            }
            CK("g", load() == 1 && save(0) == 0 && rows(txt) == 1);  // the first save lists the lot
            dropPrev();
            Sleep(50), g_clSetN = 0, wcscpy_s(to, as);
            CK("g", save(0) == 0 && rows(txt) == 0);  // viewed: the Save As list has no clouded lot
            ClPruneRun(dir, g_clSet, g_clSetN, true, &hash);
            CK("g", there(p3));
            quit(), wcscpy_s(g_clOpenNhd, nhd);
            CK("g first save", load() == 1 && has(L2));
            quit(), wcscpy_s(g_clOpenNhd, as);
            CK("g save as", load() == 0 && !has(L2));
            quit(), g_clOpenNhd[0] = 0;
            CK("g unknown save time", load() == 0 && !has(L2));
            DeleteFileW(as);
        }
        // h) the Save As list cannot be written during the save and is written by the retry, over the first save's file
        {
            wchar_t as[MAX_PATH], shut[MAX_PATH];
            _snwprintf_s(as, MAX_PATH, _TRUNCATE, L"%s.saveas", nhd), _snwprintf_s(shut, MAX_PATH, _TRUNCATE, L"%s.tmp", pend);
            start();
            {
                ClLot r = {};
                r.id = L2, r.count = 7, r.flags = CL_PAGED, r.gen = 3;
                char b[600];
                const int len = ClFormat(b, sizeof b, g_clGuid, g_clTicks, 1, 1, L"C:\\none\\Pend Test.world", &r, 1);
                assert(len > 0 && ClWriteAll(txt, b, (DWORD)len) && ClWriteAll(p3, "p", 1));
            }
            CK("h", load() == 1 && save(0) == 0 && rows(txt) == 1);
            dropPrev();
            Sleep(50), g_clSetN = 0, wcscpy_s(to, as);
            assert(CreateDirectoryW(shut, NULL));  // one held file: the new list cannot be written
            CK("h", save(0) == 0 && rows(txt) == 1);
            assert(RemoveDirectoryW(shut));
            CK("h retry", ClLate() == 1 && rows(txt) == 0);
            ClPruneRun(dir, g_clSet, g_clSetN, true, &hash);
            CK("h", there(p3));
            quit(), wcscpy_s(g_clOpenNhd, nhd);
            CK("h first save", load() == 1 && has(L2));
            quit(), wcscpy_s(g_clOpenNhd, as);
            CK("h save as", load() == 0 && !has(L2));
            g_clOpenNhd[0] = 0, DeleteFileW(as);
        }
        printf("clouded-test lost-lots: %d failed checks\n", fails), fflush(stdout);
#ifndef CLT_OLD
        assert(!fails);
#endif
        quit(), clear(), g_clTicks = 0x77, wcscpy_s(to, nhd), put = "new save", ClLedger(true);
#undef CK
    }
    // a .pending of another clock: not taken
    wipe(), manifest(pend, L1, 0x77), age(pend, 10), age(nhd, 11), g_clTicks = 0x78;
    lots(0), wcscpy_s(g_clOpenNhd, nhd), assert(ClOpenImpl() == 0 && there(pend)), g_clTicks = 0x77;
    // a quit forgets the file of the load
    lots(0), wcscpy_s(g_clOpenNhd, nhd), ClQuitImpl(), assert(!g_clOpenNhd[0]);
    strcpy_s(g_clWorld, "Pend Test.world"), g_clGuid = 0x1234, g_clTicks = 0x77, g_clLive = true, wcscpy_s(g_clSrc, L"C:\\none\\Pend Test.world");

    // pages: one that only a .pending names stays, one nobody names goes
    wchar_t p1[MAX_PATH], p2[MAX_PATH], nm[64];
    ClPageName(nm, 64, L1, 3), _snwprintf_s(p1, MAX_PATH, _TRUNCATE, L"%s\\%s", dir, nm);
    ClPageName(nm, 64, L1, 2), _snwprintf_s(p2, MAX_PATH, _TRUNCATE, L"%s\\%s", dir, nm);
    wipe(), lots(1), g_clSet[0].flags = CL_PAGED, g_clSet[0].gen = 3;
    assert(ClWriteAll(p1, "p", 1) && ClWriteAll(p2, "p", 1) && ClManifestPrepare() == 1 && rows(pend) == 1 && (fl & CL_PAGED)), g_clPend = 0;
    DWORD hash = 0;
    // a marked lot keeps every page, the older one too; an unreadable mark file keeps every lot's; only a clear lets them go
    wchar_t bad[MAX_PATH];
    _snwprintf_s(bad, MAX_PATH, _TRUNCATE, L"%s\\bad.txt", dir);
    g_clBadLost = false, DeleteFileW(bad);  // earlier blocks fail page-ins without a world folder
    ClBadSet(L1, true), ClBadSet(L1, true), assert(ClBad(dir, L1) && !ClBad(dir, L2));
    ClQuitImpl(), g_clLive = true, wcscpy_s(g_clSrc, L"C:\\none\\Pend Test.world");  // a quit keeps it
    {  // the kept page is said in the log
        wchar_t lp[MAX_PATH], ld[MAX_PATH];
        GetTempPathW(MAX_PATH, ld), GetTempFileNameW(ld, L"prn", 0, lp);
        const HANDLE saved = g_log;
        g_log = CreateFileW(lp, GENERIC_READ | GENERIC_WRITE, FILE_SHARE_READ, NULL, CREATE_ALWAYS, FILE_FLAG_DELETE_ON_CLOSE, NULL);
        assert(g_log != INVALID_HANDLE_VALUE);
        lots(0), assert(ClPruneRun(dir, g_clSet, 0, true, &hash) == 0 && there(p1) && there(p2));
        char t[2048] = {};
        DWORD got = 0;
        SetFilePointer(g_log, 0, NULL, FILE_BEGIN), ReadFile(g_log, t, sizeof t - 1, &got, NULL);
        CloseHandle(g_log), g_log = saved;
        assert(strstr(t, "recloud prune kept marked lot=0x"));
    }
    assert(ClWriteAll(bad, "junk\n", 5) && ClBad(dir, L2) && ClPruneRun(dir, g_clSet, 0, true, &hash) == 0 && there(p2));
    ClBadSet(L1, false), assert(ClBad(dir, L1));  // unreadable: left as it is
    DeleteFileW(bad), ClBadSet(L1, true), ClBadSet(L2, true), ClBadSet(L1, false), assert(!ClBad(dir, L1) && ClBad(dir, L2));
    ClBadSet(L2, false), assert(!ClBad(dir, L2));
    // save, reload: the lot reads whole against the lossy save, the mark and the older page stay
    ClBadSet(L1, true), ClQuitImpl(), g_clLive = true, wcscpy_s(g_clSrc, L"C:\\none\\Pend Test.world");
    ClBadSet(L1, false), lots(0), assert(ClBadAsk(L1) == 1 && ClPruneRun(dir, g_clSet, 0, true, &hash) == 0 && there(p2));
    // a whole load of an older page proves nothing about the newer, damaged one; one of the row's own page does
    lots(1), g_clOlderIn = L1, ClDoneImpl(L1, 0, 1), assert(!ClBadProven(L1));
    lots(1), g_clOlderIn = 0, ClDoneImpl(L1, 0, 1), assert(ClBadProven(L1));
    ClBadProve(L1), ClBadSet(L1, false), assert(!ClBadAsk(L1));  // a load from the older page clears it
    // a result from before the source was read says nothing about it
    for (int rc : {-1, -2, -3, -5, -8, -13}) lots(1), ClDoneImpl(L1, rc, 0), assert(!ClBad(dir, L1));
    {  // lot gone mid-load (an id no world has): no mark, the row stays; the next ask finds no lot and ends it
        const ClU64 G = 0x5E5E5E;
        lots(1), g_clSet[0].id = G;
        assert(!ClFindLot(G) && CL_PI_LOTGONE == -30), ClDoneImpl(G, CL_PI_LOTGONE, 1), assert(!ClBad(dir, G) && g_clSetN == 1);
        ClDoneImpl(G, -5, 0), assert(!ClBad(dir, G) && g_clSetN == 0);
    }
    lots(1), ClDoneImpl(L1, -4, 0), assert(ClBad(dir, L1));
    ClBadProve(L1), ClBadSet(L1, false), assert(!ClBad(dir, L1));
    const ClU64 guid = g_clGuid;  // no folder to write the mark to: everything is kept until quit
    g_clGuid = 0, ClBadSet(L1, true), g_clGuid = guid, assert(g_clBadLost && ClBad(dir, L2));
    g_clBadLost = g_clKeepAll = false;  // a scan above may have bailed
    lots(0), assert(ClPruneRun(dir, g_clSet, 0, true, &hash) == 1 && there(p1) && !there(p2));
    // a save that went without its list: the load reads an older one; a page written after it and before the save is that save's
    {
        static int objs;
        objs = 0, g_clStaleObjs = [](ClU64) { return objs; };
        wchar_t k[MAX_PATH], h1[MAX_PATH];
        _snwprintf_s(k, MAX_PATH, _TRUNCATE, L"%s.keep", p1), _snwprintf_s(h1, MAX_PATH, _TRUNCATE, L"%s.hdr", p1);
        auto page = [&](int sec) {
            ClPageHdr h = {};
            h.lotId = L1, h.generation = 3, h.worldHash = ClWorldHash(), h.gameGuid = g_clGuid, h.simTicks = g_clTicks, h.linkStamp = ClStamp();
            h.pkgLength = 1, h.pkgCrc = ClCrc32((const u8*)"p", 1), h.objectCount = 5, h.censusHash = 9;
            ClHdrSeal(&h);
            assert(ClWriteAll(p1, "p", 1) && ClWriteAll(h1, &h, sizeof h));
            age(p1, sec), DeleteFileW(k);
        };
        wchar_t e70[MAX_PATH];  // the list of an earlier clock, by name too
        _snwprintf_s(e70, MAX_PATH, _TRUNCATE, L"%s\\born.%016I64x.txt", dir, (ClU64)0x70);
        const wchar_t* lst = txt;
        auto open = [&](int saveSec) {
            age(lst, 10), age(nhd, saveSec);
            lots(0), wcscpy_s(g_clOpenNhd, nhd);
            return ClOpenImpl();
        };
        // exact list, written before the page, the save after it (two saves at one clock): restored
        wipe(), manifest(txt, L2, 0x77), page(11);
        assert(open(12) == 2 && g_clSet[1].id == L1 && g_clSet[1].gen == 3 && g_clSet[1].count == 5 && ClIcCarry(30, (DWORD)L1, (DWORD)(L1 >> 32)) == 1);
        {  // the restored row's stamp is the page header's, so the load can tell that write from another save's
            u8* hb = ClPageHdrRead(p1);
            assert(hb && g_clSet[1].seal == ((const ClPageHdr*)hb)->headerCrc), free(hb);
        }
        // StaleRestore=0: nothing is restored, the newer page is still marked to be kept
        wipe(), manifest(txt, L2, 0x77), page(11), g_clStaleOn = 0;
        assert(open(12) == 1 && ClStaleOf(L1) == 2 && there(k) && there(p1));
        assert(ClPruneRun(dir, g_clSet, g_clSetN, true, &hash) == 0 && there(p1)), g_clStaleOn = 1;
        {  // the second copy: a damaged or missing newest page is restored from it; with both bad the older good page is
            wchar_t c1[MAX_PATH], ch1[MAX_PATH], h2[MAX_PATH];
            ClCopyName(p1, c1), _snwprintf_s(ch1, MAX_PATH, _TRUNCATE, L"%s.hdr", c1), _snwprintf_s(h2, MAX_PATH, _TRUNCATE, L"%s.hdr", p2);
            const int copyOn = g_clCopyOn;
            auto idle = [] { for (int i = 0; i < 500 && g_clCopyPending; i++) Sleep(10); assert(!g_clCopyPending); };
            DWORD crc = 0;
            auto twin = [&] {  // page 3 with a good copy, both written at 11
                wipe(), manifest(txt, L2, 0x77), page(11), g_clCopyOn = 1, memset(g_clCopyDone, 0, sizeof g_clCopyDone);
                assert(CopyFileW(p1, c1, FALSE) && CopyFileW(h1, ch1, FALSE));
                u8* hb = ClPageHdrRead(p1);
                assert(hb), crc = ((const ClPageHdr*)hb)->headerCrc, free(hb);
            };
            twin(), assert(ClWriteAll(p1, "q", 1)), age(p1, 11);
            assert(open(12) == 2 && g_clSet[1].id == L1 && g_clSet[1].gen == 3 && g_clSet[1].seal == crc), idle();
            twin(), assert(DeleteFileW(p1) && DeleteFileW(h1));
            assert(open(12) == 2 && g_clSet[1].id == L1 && g_clSet[1].gen == 3 && g_clSet[1].seal == crc && ClStaleOf(L1) == 1), idle();
            // both bad: the older good page, and nothing is deleted
            twin(), assert(CopyFileW(h1, h2, FALSE));
            {
                u8* hb = ClPageHdrRead(p1);
                assert(hb);
                ClPageHdr o = *(const ClPageHdr*)hb;
                free(hb), o.generation = 2, ClHdrSeal(&o);
                assert(ClWriteAll(p2, "p", 1) && ClWriteAll(h2, &o, sizeof o)), age(p2, 11);
            }
            assert(ClWriteAll(p1, "q", 1) && ClWriteAll(c1, "q", 1)), age(p1, 11), age(c1, 11);
            assert(open(12) == 2 && g_clSet[1].id == L1 && g_clSet[1].gen == 2), idle();
            assert(ClPruneRun(dir, g_clSet, g_clSetN, true, &hash) == 0 && there(p1) && there(c1) && there(p2));
            // the older page is said to be older, and its row carries the mark for the page-in's duplicate filter
            assert(ClStaleOf(L1) == 3 && ClOlderRow(g_clSet[1]));
            // another lot's copy job does not make this damaged page "busy"
            g_clCopyPending = 1, lots(0), wcscpy_s(g_clOpenNhd, nhd);
            assert(ClOpenImpl() == 2 && g_clSet[1].gen == 2 && ClStaleOf(L1) == 3);
            g_clCopyPending = 0;
            {
                // a re-cloud past the damaged generation releases nothing: its page stays for a repair by hand
                ClLot later = g_clSet[1];
                later.gen = 4;
                assert(there(k)), ClStaleRelease(dir, &later, 1), assert(there(k));  // k: the damaged page, generation 3
                {   // behind with no readable page (the scan holds the damaged one): a newer row releases nothing
                    const ClStaleLot was = g_clStale[0];
                    const int wasN = g_clStaleN;
                    g_clStale[0] = ClStaleLot{L1}, g_clStale[0].gen = 3, g_clStale[0].damaged = true, g_clStale[0].found = 3, g_clStaleN = 1;
                    ClStaleRelease(dir, &later, 1), assert(there(k));
                    g_clStale[0] = was, g_clStaleN = wasN;
                }
                // the older mark is this save's and every later save's of this session, not a sibling's
                g_clStaleTicks = 0x55, assert(!ClOlderRow(g_clSet[1])), g_clStaleTicks = 0x77;
                g_clTicks = 0x99, ClOlderCarry(dir, &g_clSet[1], 1), g_clTicks = 0x77;
                g_clStaleTicks = 0x99, assert(ClOlderRow(g_clSet[1])), g_clStaleTicks = 0x77;
                // a new town, then a save: no scan has run, and no row is marked older
                {
                    ClLot fresh = g_clSet[1];
                    fresh.gen = 9;
                    wchar_t m[MAX_PATH];
                    ClOlderName(dir, fresh.id, fresh.gen, m);
                    g_clStaleTicks = 0, ClOlderCarry(dir, &fresh, 1), assert(!there(m));
                    g_clGuid = 0, g_clStaleTicks = 0x55, g_clSetN = 0, g_clDefN = 0;
                    assert(ClOpenImpl() == 0 && g_clStaleTicks == g_clTicks), ClOlderCarry(dir, &fresh, 1), assert(!there(m));
                    // world A then world B by the first-visit path: A's clock is not carried over
                    g_clGuid = 0x1234, lots(2), g_clStaleTicks = 0x55;
                    assert(ClOpenImpl() == 2 && g_clStaleTicks == g_clTicks);
                    lots(0), wcscpy_s(g_clOpenNhd, nhd), assert(ClOpenImpl() == 2);
                }
                // past 16 saves the loaded save's clock stays, and the newest is still marked
                for (int i = 0; i < 20; i++) g_clTicks = 0x100 + i, ClOlderCarry(dir, &g_clSet[1], 1);
                g_clTicks = 0x77, assert(ClOlderRow(g_clSet[1]));
                g_clStaleTicks = 0x113, assert(ClOlderRow(g_clSet[1])), g_clStaleTicks = 0x77;
                {   // a damaged .older file, every slot one clock: the drop stays inside the array
                    wchar_t m[MAX_PATH];
                    ClOlderName(dir, g_clSet[1].id, g_clSet[1].gen, m);
                    ClU64 dmg[CL_OLDER_N] = {g_clSet[1].seal};
                    for (int i = 1; i < CL_OLDER_N; i++) dmg[i] = 0x77;
                    assert(ClWriteAll(m, dmg, sizeof dmg));
                    g_clTicks = 0x200, ClOlderCarry(dir, &g_clSet[1], 1), g_clTicks = 0x77;
                    g_clStaleTicks = 0x200, assert(ClOlderRow(g_clSet[1])), g_clStaleTicks = 0x77;
                }
                // the duplicate filter's absence is said (4), and op 31 names the lot whose page-in reads the older page
                const bool ok = g_clOlderOk;
                g_clOlderOk = false, assert(ClIcCarry(30, (DWORD)L1, (DWORD)(L1 >> 32)) == 4);
                g_clOlderOk = true, assert(ClIcCarry(30, (DWORD)L1, (DWORD)(L1 >> 32)) == 3), g_clOlderOk = ok;
                g_clOlderIn = L1, assert(ClIcCarry(31, (DWORD)L1, (DWORD)(L1 >> 32)) == 1), g_clOlderIn = 0;
                assert(!ClIcCarry(31, (DWORD)L1, (DWORD)(L1 >> 32)));
                // a prune takes the marks with their page
                wchar_t p9[MAX_PATH], m9[MAX_PATH], t9[MAX_PATH];
                _snwprintf_s(p9, MAX_PATH, _TRUNCATE, L"%s\\page.%016I64x.00000009.pkg", dir, L2);
                _snwprintf_s(m9, MAX_PATH, _TRUNCATE, L"%s.older", p9), _snwprintf_s(t9, MAX_PATH, _TRUNCATE, L"%s.retry", p9);
                assert(ClWriteAll(p9, "p", 1) && ClWriteAll(m9, "m", 1) && ClWriteAll(t9, "t", 1));
                DWORD h9 = 0;
                ClPruneRun(dir, g_clSet, g_clSetN, true, &h9), assert(!there(p9) && !there(m9) && !there(t9));
            }
            wchar_t o2[MAX_PATH], r1[MAX_PATH];
            _snwprintf_s(o2, MAX_PATH, _TRUNCATE, L"%s.older", p2), _snwprintf_s(r1, MAX_PATH, _TRUNCATE, L"%s.retry", p1);
            DeleteFileW(o2), DeleteFileW(p2), DeleteFileW(h2);
            static HANDLE held[2];
            auto lock = [&] {
                const wchar_t* w[2] = {p1, c1};
                for (int i = 0; i < 2; i++)
                    held[i] = CreateFileW(w[i], GENERIC_READ, 0, NULL, OPEN_EXISTING, 0, NULL), assert(held[i] != INVALID_HANDLE_VALUE);
            };
            auto unlock = [] { CloseHandle(held[0]), CloseHandle(held[1]); };
            // a lock that frees up during the scan: restored
            twin(), age(p1, 11), age(c1, 11), lock();
            const HANDLE th = CreateThread(NULL, 0, [](void*) -> DWORD { Sleep(80), CloseHandle(held[0]), CloseHandle(held[1]); return 0; }, NULL, 0, NULL);
            assert(open(12) == 2 && g_clSet[1].gen == 3 && ClStaleOf(L1) == 1), idle();
            WaitForSingleObject(th, INFINITE), CloseHandle(th);
            // a page that stays locked: kept, told, and a later load (whose list is newer than the page) takes it
            twin(), age(p1, 11), age(c1, 11), lock();
            assert(open(12) == 1 && ClStaleOf(L1) == 2 && there(k) && there(r1));
            unlock();
            // a sibling save, written after the page and with an exact list: the mark is not its own
            age(txt, 20), age(nhd, 22), lots(0), wcscpy_s(g_clOpenNhd, nhd);
            assert(ClOpenImpl() == 1 && !ClStaleOf(L1) && there(r1));
            age(txt, 20), age(nhd, 12), lots(0), wcscpy_s(g_clOpenNhd, nhd);
            assert(ClOpenImpl() == 2 && g_clSet[1].gen == 3 && ClStaleOf(L1) == 1 && there(r1)), idle();
            ClStaleRelease(dir, g_clSet, g_clSetN), assert(!there(r1) && !there(k));  // the mark goes when a written list names the page
            {   // a page that cannot be read (here: past the read cap) is not a damaged one: it keeps its place and the mark
                twin(), age(p1, 11), age(c1, 11);
                const wchar_t* big[2] = {p1, c1};
                for (int i = 0; i < 2; i++) {
                    const HANDLE b = CreateFileW(big[i], GENERIC_WRITE, 0, NULL, OPEN_EXISTING, 0, NULL);
                    assert(b != INVALID_HANDLE_VALUE && SetFilePointer(b, 0x1000000, NULL, FILE_BEGIN) == 0x1000000 && SetEndOfFile(b));
                    CloseHandle(b), age(big[i], 11);
                }
                assert(open(12) == 1 && ClStaleOf(L1) == 2 && !g_clStale[0].damaged && g_clStale[0].wait && there(r1)), idle();
                DeleteFileW(r1);
            }
            {   // a failed allocation is temporary: the page-in asks again, nothing is judged
                twin();
                g_clReadAlloc = [](size_t) -> void* { return NULL; };
                DWORD n = 0, err = 0;
                assert(!ClReadAll(p1, &n, &err) && err == ERROR_NOT_ENOUGH_MEMORY && ClBusy(err, p1));
                g_clReadAlloc = malloc;
            }
            // a denied file is a locked one, not a damaged one
            assert(ClLocked(ERROR_ACCESS_DENIED));
            {   // a denial has a ceiling, a lock does not; only that file's clock, restarted by a read that is not denied
                const DWORD denied = ERROR_ACCESS_DENIED, shared = ERROR_SHARING_VIOLATION;
                auto wait = [] { for (ClDeniedFile& e : g_clDenied) if (e.hash) e.since -= CL_DENIED_MS; };
                assert(ClBusy(denied, L"a") && ClBusy(shared, L"b"));
                wait();
                assert(!ClBusy(denied, L"a") && !ClBusy(denied, L"a") && ClBusy(denied, L"c") && ClBusy(shared, L"b"));
                assert(!ClBusy(0, L"a") && ClBusy(denied, L"a") && !ClBusy(0, L"c"));
                ClBusy(0, L"a");
            }
            {   // the lot's page-in waits while its newest page stays locked, then takes it
                twin(), age(p1, 11), age(c1, 11), lock();
                assert(open(12) == 1 && ClStaleOf(L1) == 2 && !ClStaleHold(L1));  // no row behind it: nothing to hold
                const ClLot old = {L1, 5, 9, 0, ClPageRowFlags(false), 0, 0, 2};
                g_clSet[g_clSetN++] = old;
                assert(ClStaleHold(L1) && ClStaleHold(L1) && !ClStaleHold(L2));
                // a save written meanwhile carries the mark: a load of it takes the page too
                const ClU64 t0 = g_clTicks;
                g_clTicks = t0 + 5, ClStaleCarry(dir, g_clSet, g_clSetN);
                unlock();
                assert(!ClStaleHold(L1) && g_clSet[g_clSetN - 1].gen == 3 && ClStaleOf(L1) == 1), idle();
                age(txt, 30), age(nhd, 32), lots(0), wcscpy_s(g_clOpenNhd, nhd);  // that save: list and save newer than the page
                assert(ClOpenImpl() == 2 && g_clSet[1].id == L1 && g_clSet[1].gen == 3 && ClStaleOf(L1) == 1), idle();  // L2 listed, L1 restored
                g_clTicks = t0;
            }
            {   // past the ceiling the older page loads, marked older, and the newest stays
                twin(), age(p1, 11), age(c1, 11), lock();
                assert(open(12) == 1);
                const ClLot old = {L1, 5, 9, 0, ClPageRowFlags(false), 0, 0, 2};
                g_clSet[g_clSetN++] = old;
                assert(ClStaleHold(L1));
                g_clStale[0].until = 1;
                assert(!ClStaleHold(L1) && ClStaleOf(L1) == 3 && ClOlderRow(g_clSet[g_clSetN - 1]) && !ClStaleHold(L1) && there(k) && there(r1));
                unlock(), idle();
            }
            {   // the hold in detail: who asks it, how long it lasts, what ends it
                static u8 hwm[0x100];
                static DWORD hwpp;
                const DWORD hpp0 = CL_WM_PP;
                hwpp = (DWORD)(uintptr_t)hwm, hwm[0x41] = 1;
                auto prep = [&] { static ClPrep hp; CL_WM_PP = (DWORD)(uintptr_t)&hwpp; const int r = ClPageInPrep(L1, hp); CL_WM_PP = hpp0; return r; };  // a live world for the page-in only
                const ClLot hrow = {L1, 5, 9, 0, ClPageRowFlags(false), 0, 0, 2};
                auto locked = [&] { twin(), age(p1, 11), age(c1, 11), lock(), assert(open(12) == 1), g_clSet[g_clSetN++] = hrow; };
                locked();
                assert(prep() == -8 && g_clStale[0].wait);  // the page-in asks the hold (without it: page 2 is not there, -4)
                const ULONGLONG hend = g_clStale[0].until, hleft = hend - GetTickCount64();
                assert(hleft > 20000 && hleft <= 30000);
                Sleep(30), assert(ClStaleHold(L1) && g_clStale[0].until == hend);  // a later ask does not move the end
                g_clSwap = ClSrcSwap{L1, 2, 5}, assert(prep() != -8);  // a load switched to the older page never waits
                ULONGLONG hbest = ~0ull;
                for (int i = 0; i < 3; i++) {
                    const ULONGLONG ht = GetTickCount64();
                    ClStaleHold(L1);
                    if (GetTickCount64() - ht < hbest) hbest = GetTickCount64() - ht;
                }
                assert(hbest < 200);  // one try: the scan's 250 ms wait is not used here
                g_clSet[g_clSetN - 1].gen = 3, assert(!ClStaleHold(L1)), g_clSet[g_clSetN - 1].gen = 2;  // the row names the newest page: not held
                g_clStale[0].badGen = 7, assert(ClStaleHold(L1) && g_clStale[0].badGen == 7), g_clStale[0].badGen = 0;
                unlock(), DeleteFileW(p1), DeleteFileW(h1), DeleteFileW(c1), DeleteFileW(ch1);
                assert(ClStaleHold(L1) && g_clStale[0].gen == 3 && g_clStale[0].until == hend);  // nothing to read: what was known stays
                // past the ceiling the lot is done: a page that is free later is not taken over a lot that is in
                locked(), assert(ClStaleHold(L1)), g_clStale[0].until = 1, assert(!ClStaleHold(L1)), unlock();
                assert(!ClStaleHold(L1) && g_clSet[g_clSetN - 1].gen == 2 && ClStaleOf(L1) == 3), idle();
                g_clLive = false, assert(ClOpenImpl() == -1 && !g_clStaleN), g_clLive = true;  // another world: none of it
                // the retry mark: two times, then one clock per save, the last 16
                ULONGLONG rm[CL_RETRY_N + 2];
                DeleteFileW(r1), locked(), assert(ClRetryRead(r1, rm) == 2);
                const ULONGLONG rm0 = rm[0], rm1 = rm[1];
                const ClU64 rt = g_clTicks;
                ClStaleCarry(dir, &hrow, 1), ClStaleCarry(dir, &hrow, 1), assert(ClRetryRead(r1, rm) == 3 && rm[2] == rt);  // one save, one clock
                g_clTicks = 0, ClStaleCarry(dir, &hrow, 1), assert(ClRetryRead(r1, rm) == 3);
                ClLot hnew = hrow;
                hnew.gen = 3, g_clTicks = rt + 1, ClStaleCarry(dir, &hnew, 1), assert(ClRetryRead(r1, rm) == 3);  // that save has the page itself
                for (int i = 1; i <= 20; i++) g_clTicks = rt + i, ClStaleCarry(dir, &hrow, 1);
                g_clTicks = rt;
                assert(ClRetryRead(r1, rm) == CL_RETRY_N && rm[0] == rm0 && rm[1] == rm1 && rm[2] == rt + 5 && rm[CL_RETRY_N - 1] == rt + 20);
                assert(open(12) == 1 && ClRetryRead(r1, rm) == CL_RETRY_N);  // the same save, still locked: the clocks stay
                unlock(), DeleteFileW(r1), age(p1, 11), age(c1, 11), assert(open(12) == 2 && !there(r1)), idle();  // a page read whole needs no mark
                locked(), assert(ClManifestWrite() >= 1 && ClRetryRead(r1, rm) == 3 && rm[2] == g_clTicks), CoDrain("test");  // a written save carries it
                unlock(), idle();
                rm[0] = rm[1] = 1, rm[CL_RETRY_N] = 2;  // a damaged mark is none
                for (DWORD len : {(DWORD)8, (DWORD)12, (DWORD)20, (DWORD)(CL_RETRY_N * 8 + 8)}) assert(ClWriteAll(r1, rm, len) && !ClRetryRead(r1, rm));
                DeleteFileW(r1), DeleteFileW(k);
                assert(!ClLocked(ERROR_FILE_NOT_FOUND) && !ClLocked(ERROR_PATH_NOT_FOUND) && !ClLocked(0));  // not there is not locked
            }
            {   // a born row waits for the locked newest page too, and a save keeps the mark for it
                twin(), age(p1, 11), age(c1, 11), lock();
                assert(open(12) == 1);
                g_clSet[g_clSetN++] = ClLot{L1, 5, 9, 0, 0, 0, 0, 0};
                assert(ClStaleHold(L1));
                {   // the page-in of a born row asks the hold too, not only a paged one's
                    static u8 wm[0x100];
                    static DWORD wpp;
                    const DWORD pp0 = CL_WM_PP;
                    const bool lv = g_clLive;
                    wpp = (DWORD)(uintptr_t)wm, CL_WM_PP = (DWORD)(uintptr_t)&wpp, wm[0x41] = 1, g_clLive = true;
                    ClPrep p = {};
                    assert(ClPageInPrep(L1, p) == -8);
                    CL_WM_PP = pp0, g_clLive = lv;
                }
                const ClU64 t0 = g_clTicks;
                ULONGLONG m[CL_RETRY_N];
                g_clTicks = t0 + 5, ClStaleCarry(dir, g_clSet, g_clSetN);
                assert(ClRetryRead(r1, m) == 3 && m[2] == t0 + 5);
                g_clTicks = t0 + 6, ClStaleCarry(dir, g_clSet, 0);  // no row at all: carried too
                assert(ClRetryRead(r1, m) == 4 && m[3] == t0 + 6);
                g_clTicks = t0, unlock(), idle();
                DeleteFileW(r1);
            }
            {   // locked newest page, lot without a row: the readable older page gets the row, the hold then retries the newest
                twin(), age(p1, 11), age(c1, 11);
                u8* hb = ClPageHdrRead(p1);
                assert(hb);
                ClPageHdr o = *(const ClPageHdr*)hb;
                free(hb), o.generation = 2, ClHdrSeal(&o);
                assert(CopyFileW(p1, p2, FALSE) && ClWriteAll(h2, &o, sizeof o)), age(p2, 11);
                lock();
                assert(open(12) == 2 && g_clSet[1].id == L1 && g_clSet[1].gen == 2 && ClStaleHold(L1));
                unlock();
                assert(!ClStaleHold(L1) && g_clSet[1].gen == 3 && ClStaleOf(L1) == 1), idle();
                DeleteFileW(p2), DeleteFileW(h2), DeleteFileW(r1);
            }
            {   // a busy retry mark is not "no mark": the page it may name waits, and the mark is not rewritten
                twin(), age(p1, 11), age(c1, 11), lock();
                assert(open(12) == 1);  // writes the mark
                unlock();
                ULONGLONG m0[CL_RETRY_N], m1[CL_RETRY_N];
                const int marks = ClRetryRead(r1, m0);
                // a failed allocation reads as busy while the file stays writable, so a rewrite would really land
                g_clReadAlloc = [](size_t n) -> void* { return n == 16 ? NULL : malloc(n); };  // 16 = the mark
                age(txt, 8), age(nhd, 6), lots(0), wcscpy_s(g_clOpenNhd, nhd);  // list and save newer than the page
                assert(ClOpenImpl() == 1 && g_clStaleN == 1 && g_clStale[0].wait && g_clStale[0].unknown);
                g_clSet[g_clSetN++] = ClLot{L1, 5, 9, 0, ClPageRowFlags(false), 0, 0, 2};
                assert(ClStaleHold(L1));
                g_clReadAlloc = malloc;
                assert(marks > 0 && ClRetryRead(r1, m1) == marks && !memcmp(m0, m1, marks * sizeof *m0));
                assert(!ClStaleHold(L1) && g_clSet[g_clSetN - 1].gen == 2 && !g_clStale[0].wait), idle();  // readable: it names another load, no wait
                DeleteFileW(r1);
            }
            {   // a busy older mark: not "no mark", and not overwritten
                const ClLot r = {L1, 5, 9, 0, ClPageRowFlags(false), 0, 0, 2};
                wchar_t m[MAX_PATH];
                ClOlderName(dir, r.id, r.gen, m);
                ClOlderAt(dir, r, 0, 0x99);
                const HANDLE x = CreateFileW(m, GENERIC_READ, 0, NULL, OPEN_EXISTING, 0, NULL);
                assert(x != INVALID_HANDLE_VALUE && ClOlderRow(r) == -1 && ClOlderAt(dir, r, 0, 0x55) == -1);
                CloseHandle(x);
                assert(ClOlderAt(dir, r, 0x99, 0) == 1), DeleteFileW(m);
            }
            {   // a mark busy for a moment at save time still gets the save's clock
                const ClLot r = {L1, 5, 9, 0, ClPageRowFlags(false), 0, 0, 2};
                const ClStaleLot st = g_clStale[0];
                const int sn = g_clStaleN;
                const ClU64 lt0 = g_clStaleTicks, t0 = g_clTicks;
                wchar_t m[MAX_PATH], rm[MAX_PATH], pn[40];
                ClOlderName(dir, r.id, r.gen, m), DeleteFileW(m), ClOlderAt(dir, r, 0, 0x99);
                ClPageName(pn, 40, L1, 3), _snwprintf_s(rm, MAX_PATH, _TRUNCATE, L"%s\\%s.retry", dir, pn);
                const ULONGLONG two[2] = {1, 2};
                assert(ClWriteAll(rm, two, sizeof two));
                g_clStale[0] = ClStaleLot{L1, 0, 3}, g_clStale[0].wait = true, g_clStaleN = 1;
                g_clStaleTicks = 0x99, g_clTicks = 0x55;
                static HANDLE x;
                for (int i = 0; i < 2; i++) {
                    x = CreateFileW(i ? rm : m, GENERIC_READ, 0, NULL, OPEN_EXISTING, 0, NULL);
                    assert(x != INVALID_HANDLE_VALUE);
                    const HANDLE closer = CreateThread(NULL, 0, [](void*) -> DWORD { Sleep(200), CloseHandle(x); return 0; }, NULL, 0, NULL);
                    i ? ClStaleCarry(dir, &r, 0) : ClOlderCarry(dir, &r, 1);
                    WaitForSingleObject(closer, INFINITE), CloseHandle(closer);
                }
                ULONGLONG v[CL_RETRY_N];
                assert(ClOlderAt(dir, r, 0x55, 0) == 1 && ClRetryRead(rm, v) == 3 && v[2] == 0x55);
                DeleteFileW(m), DeleteFileW(rm), g_clStale[0] = st, g_clStaleN = sn, g_clStaleTicks = lt0, g_clTicks = t0;
            }
            {   // denied = a folder at the mark's path
                const ClLot r = {L1, 5, 9, 0, ClPageRowFlags(false), 0, 0, 2};
                auto wait = [] { for (ClDeniedFile& e : g_clDenied) if (e.hash) e.since -= CL_DENIED_MS; };
                wchar_t m[MAX_PATH];
                ULONGLONG v[CL_RETRY_N];
                ClOlderName(dir, r.id, r.gen, m), DeleteFileW(r1);
                for (const wchar_t* f : {(const wchar_t*)m, (const wchar_t*)r1}) {  // a good read restarts the clock
                    auto read = [&] { return f == m ? ClOlderRow(r) : ClRetryRead(r1, v); };
                    assert(CreateDirectoryW(f, NULL) && read() == -1);
                    assert(RemoveDirectoryW(f) && read() == 0);
                    wait();
                    assert(CreateDirectoryW(f, NULL) && read() == -1);
                    wait();
                    assert(read() == (f == m ? 1 : -2));  // denied for good: taken as there
                    for (ClDeniedFile& e : g_clDenied) if (e.hash) e.last -= CL_DENIED_GONE_MS + 1;
                    assert(read() == -1);  // nothing seen for 10 min: a new denial, not a lasting one
                    assert(RemoveDirectoryW(f) && read() == 0);
                    auto slow = [] { for (ClDeniedFile& e : g_clDenied) if (e.hash) e.since -= CL_DENIED_MS + 1, e.last -= CL_DENIED_MS + 1; };
                    assert(CreateDirectoryW(f, NULL) && read() == -1);
                    slow();
                    assert(read() == -1);  // two denials far apart
                    slow();
                    assert(read() == (f == m ? 1 : -2));  // a third: lasting, however slowly it is polled
                    assert(RemoveDirectoryW(f) && read() == 0);
                }
            }
            {   // a retry mark denied for good: the page is kept and told, and the row's older page loads filtered
                twin(), age(p1, 11), age(c1, 11);
                ULONGLONG v[CL_RETRY_N];
                assert(CreateDirectoryW(r1, NULL) && ClRetryRead(r1, v) == -1);
                for (ClDeniedFile& e : g_clDenied) if (e.hash) e.since -= CL_DENIED_MS;
                age(txt, 8), age(nhd, 6), lots(0), wcscpy_s(g_clOpenNhd, nhd);
                assert(ClOpenImpl() == 1 && g_clStaleN == 1 && !g_clStale[0].wait && ClStaleOf(L1) == 2 && there(k));
                g_clSet[g_clSetN++] = ClLot{L1, 5, 9, 0, ClPageRowFlags(false), 0, 0, 2};
                ClStaleApply(dir, g_clStale[0]);
                assert(ClOlderRow(g_clSet[g_clSetN - 1]) == 1 && g_clSet[g_clSetN - 1].gen == 2), idle();
                wchar_t m[MAX_PATH];
                ClOlderName(dir, L1, 2, m), DeleteFileW(m);
                assert(RemoveDirectoryW(r1) && ClRetryRead(r1, v) == 0);
            }
            {   // a manifest locked for a moment is read, not reported as -2 (no born-mark, no id reserve)
                twin();
                age(txt, 20), age(nhd, 12), lots(0), wcscpy_s(g_clOpenNhd, nhd);
                static HANDLE x;
                x = CreateFileW(txt, GENERIC_READ, 0, NULL, OPEN_EXISTING, 0, NULL);
                assert(x != INVALID_HANDLE_VALUE);
                g_heldSpent = 0;  // the load waits through HeldWait (8 x 25 ms, window budget)
                const HANDLE t6 = CreateThread(NULL, 0, [](void*) -> DWORD { Sleep(100), CloseHandle(x); return 0; }, NULL, 0, NULL);
                assert(ClOpenImpl() > 0), idle();
                WaitForSingleObject(t6, INFINITE), CloseHandle(t6);
            }
            {   // a newer page of another game is not damaged: it keeps its place, the older one is not restored
                wipe(), manifest(txt, L2, 0x77), page(11);
                u8* hb = ClPageHdrRead(p1);
                assert(hb);
                ClPageHdr o = *(const ClPageHdr*)hb;
                free(hb);
                ClPageHdr other = o;
                other.gameGuid ^= 1, ClHdrSeal(&other), o.generation = 2, ClHdrSeal(&o);
                assert(ClWriteAll(h1, &other, sizeof other) && ClWriteAll(p2, "p", 1) && ClWriteAll(h2, &o, sizeof o)), age(p1, 11), age(p2, 11);
                assert(open(12) == 1 && ClStaleOf(L1) == 2);
                DeleteFileW(p2), DeleteFileW(h2);
            }
            g_clCopyOn = copyOn, DeleteFileW(c1), DeleteFileW(ch1), DeleteFileW(p2), DeleteFileW(h2);
        }
        // exact list, a page of an unsaved session (newer than the save): not taken, not marked, pruned as before
        page(13), assert(open(12) == 1 && !there(k) && !ClStaleOf(L1) && ClPruneRun(dir, g_clSet, g_clSetN, true, &hash) == 1 && !there(p1));
        // an earlier list (the save's own is missing): restored, and the page is never pruned
        wipe(), lst = e70, manifest(e70, L2, 0x70), page(11);
        assert(open(12) == 2 && ClStaleOf(L1) == 1 && there(k));
        lots(0), assert(ClPruneRun(dir, g_clSet, 0, true, &hash) == 0 && there(p1));
        // a stale load also keeps a page it cannot date to this save (written after it)
        wipe(), manifest(e70, L2, 0x70), page(13);
        assert(open(12) == 1 && !ClStaleOf(L1) && there(k));
        DeleteFileW(e70), lst = txt;
        // not proven (the loaded save file is not known): kept, told, not loaded
        wipe(), manifest(txt, L2, 0x70), page(11), age(txt, 10), lots(0);
        assert(ClOpenImpl() == 1 && ClStaleOf(L1) == 2 && there(k));
        // a lot that holds objects is never loaded over
        objs = 7, page(11), assert(open(12) == 1 && !ClStaleOf(L1) && there(k));
        objs = 2, page(11), assert(open(12) == 1 && ClStaleOf(L1) == 2);
        // no list at all (the first cloud's list failed): page kept
        objs = 0, wipe(), page(11), age(nhd, 12), lots(0), wcscpy_s(g_clOpenNhd, nhd);
        ClOpenImpl();
        assert(ClStaleOf(L1) == 2 && there(k) && ClPruneRun(dir, g_clSet, 0, true, &hash) == 0 && there(p1));
        // the list's generation is older than the page's: raised to the newer one, or told; never the older one silently
        auto older = [&](int saveSec) {
            wipe(), ClPageName(nm, 64, L1, 2);
            char m[512];
            const int len = ClFormat(m, sizeof m, g_clGuid, 0x70, 0, 0, L"w", NULL, 0);
            assert(len > 0);
            ClLot row = {L1, 4, 7, 0, ClPageRowFlags(false), 0, 0, 2};
            const int len2 = ClFormat(m, sizeof m, g_clGuid, 0x70, 0, 0, L"w", &row, 1);
            assert(len2 > 0 && ClWriteAll(txt, m, len2));
            page(11), objs = 0;
            return open(saveSec);
        };
        assert(older(12) >= 1 && g_clSet[0].id == L1 && g_clSet[0].gen == 3 && ClStaleOf(L1) == 1);
        // a higher generation written before this save's own page (another session's) is not the one restored
        wipe(), manifest(txt, L2, 0x70), page(11);
        wchar_t p4[MAX_PATH], h4[MAX_PATH], k4[MAX_PATH];
        ClPageName(nm, 64, L1, 4), _snwprintf_s(p4, MAX_PATH, _TRUNCATE, L"%s\\%s", dir, nm);
        _snwprintf_s(h4, MAX_PATH, _TRUNCATE, L"%s.hdr", p4), _snwprintf_s(k4, MAX_PATH, _TRUNCATE, L"%s.keep", p4);
        {
            ClPageHdr hp = {};
            hp.lotId = L1, hp.generation = 4, hp.worldHash = ClWorldHash(), hp.gameGuid = g_clGuid, hp.simTicks = g_clTicks, hp.linkStamp = ClStamp();
            hp.pkgLength = 1, hp.pkgCrc = ClCrc32((const u8*)"p", 1), hp.objectCount = 5, hp.censusHash = 9;
            ClHdrSeal(&hp);
            assert(ClWriteAll(p4, "p", 1) && ClWriteAll(h4, &hp, sizeof hp));
            age(p4, 11), age(p1, 12);
        }
        assert(open(12) == 2 && g_clSet[1].gen == 3);
        DeleteFileW(p4), DeleteFileW(h4), DeleteFileW(k4);
        // a page of another save game, world or game build is kept, never loaded
        for (int w = 0; w < 3; w++) {
            wipe(), manifest(txt, L2, 0x70), page(11);
            DWORD hn = 0;
            u8* hb = ClReadAll(h1, &hn);
            assert(hb && hn == sizeof(ClPageHdr));
            ClPageHdr hw = *(const ClPageHdr*)hb;
            free(hb);
            if (w == 0) hw.gameGuid++;
            else if (w == 1) hw.worldHash++;
            else hw.linkStamp++;
            ClHdrSeal(&hw), assert(ClWriteAll(h1, &hw, sizeof hw));
            assert(open(12) == 1 && ClStaleOf(L1) == 2 && there(k) && there(p1));
        }
        // the mark goes only when a written list names the lot at that page, or a newer one after the page was restored
        {
            wipe(), page(11), assert(ClWriteAll(k, "", 0));
            ClLot r = {L2, 5, 9, 0, ClPageRowFlags(false), 0, 0, 9};
            ClStaleRelease(dir, &r, 1), assert(there(k));   // another lot
            r.id = L1, r.gen = 2, ClStaleRelease(dir, &r, 1), assert(there(k));  // an older page
            r.gen = 4, r.count = 4, ClStaleRelease(dir, &r, 1), assert(there(k));  // newer, fewer objects
            r.gen = 4, r.count = 5, ClStaleRelease(dir, &r, 1), assert(there(k));  // newer, as many objects: no proof
            assert(ClWriteAll(k, "", 0)), r.gen = 3, r.count = 1, ClStaleRelease(dir, &r, 1), assert(!there(k) && there(p1));
            assert(ClWriteAll(k, "", 0)), r.flags = 0, r.gen = 9, ClStaleRelease(dir, &r, 1), assert(there(k));  // a born row names no page
        }
        // restored this session: a newer row releases that page, not another one of the lot, and not in a later session
        {
            const ClLot r = {L1, 9, 9, 0, ClPageRowFlags(false), 0, 0, 4};
            wchar_t k2[MAX_PATH];
            _snwprintf_s(k2, MAX_PATH, _TRUNCATE, L"%s\\page.%016I64x.00000002.pkg.keep", dir, L1);
            wipe(), lst = e70, manifest(e70, L2, 0x70), page(11), objs = 0;
            assert(open(12) == 2 && ClStaleOf(L1) == 1 && there(k) && ClWriteAll(k2, "", 0));
            ClStaleRelease(dir, &r, 1), assert(!there(k) && there(k2)), DeleteFileW(k2);
            assert(ClWriteAll(k, "", 0)), lst = txt, DeleteFileW(e70), manifest(txt, L1, 0x77), age(p1, 9), open(12);  // page older than this list
            assert(!ClStaleOf(L1)), ClStaleRelease(dir, &r, 1), assert(there(k));
            // not restored, then clouded again with no fewer objects: an older save (the lot holds content), a refurnished lot told "may be missing"
            for (int held : {7, 2}) {
                wipe(), lst = e70, manifest(e70, L2, 0x70), page(11), objs = held;
                assert(open(12) == 1 && ClStaleOf(L1) == (held < 5 ? 2 : 0) && there(k));
                ClStaleRelease(dir, &r, 1), assert(there(k) && ClPruneRun(dir, g_clSet, 0, true, &hash) == 0 && there(p1));
            }
            // a lot marked bad: its page is marked and told, never restored
            wipe(), manifest(e70, L2, 0x70), page(11), objs = 0, ClBadSet(L1, true);
            assert(open(12) == 1 && ClStaleOf(L1) == 2 && there(k));
            ClBadProve(L1), ClBadSet(L1, false), assert(!ClBad(dir, L1));
            // a scan that cannot read a list, or the bad list: nothing is pruned
            wipe(), manifest(e70, L2, 0x70), page(11);
            HANDLE x = CreateFileW(e70, GENERIC_READ, 0, NULL, OPEN_EXISTING, 0, NULL);
            assert(x != INVALID_HANDLE_VALUE);
            ClStaleScan(dir, 0, 0, false), CloseHandle(x);
            assert(g_clKeepAll && ClPruneRun(dir, g_clSet, 0, true, &hash) == 0 && there(p1)), g_clKeepAll = false;
            g_clBadLost = true, ClStaleScan(dir, 0, 0, false), assert(g_clKeepAll), g_clKeepAll = g_clBadLost = false;
            DeleteFileW(e70), lst = txt, g_clStaleN = 0;
        }
        // the manifest write releases the mark: the restored lot is named by the list now
        const ClLot paged = {L1, 5, 9, 0, ClPageRowFlags(false), 0, 0, 3};
        auto marked = [&] { wipe(), page(11), assert(ClWriteAll(k, "", 0)), lots(0), g_clSet[0] = paged, g_clSetN = 1, g_clPend = 0; };
        // a failed save releases nothing
        marked(), gameR = 4, put = NULL, wcscpy_s(to, nhd), age(nhd, 0), assert(save(0) == 4 && there(k)), gameR = 0;
        // the list cannot be renamed into place
        marked(), assert(ClManifestPrepare() == 1 && CreateDirectoryW(txt, NULL) && ClManifestWrite() == -1 && there(k)), RemoveDirectoryW(txt), DeleteFileW(pend);
        // rows the written list does not name: a deferred one, and one ClManifestRow drops (no such lot)
        marked(), g_clSet[0].defer = CL_SLDEF, g_clSet[1] = ClLot{L2, 7}, g_clSetN = 2;
        assert(ClManifestWrite() == 1 && there(k)), CoDrain("test");
        {
            wchar_t k9[MAX_PATH];
            _snwprintf_s(k9, MAX_PATH, _TRUNCATE, L"%s\\page.%016I64x.00000003.pkg.keep", dir, (ClU64)999);
            marked(), g_clSet[0].id = 999, g_clSet[1] = ClLot{L2, 7}, g_clSetN = 2, assert(ClWriteAll(k9, "", 0));
            assert(ClManifestWrite() == 1 && there(k9)), CoDrain("test"), DeleteFileW(k9);
        }
        marked(), assert(ClManifestWrite() == 1), CoDrain("test"), assert(!there(k) && there(p1));
        {   // a written save takes the older mark of its paged rows along
            wchar_t m[MAX_PATH];
            ClOlderName(dir, L1, paged.gen, m);
            const ClU64 st = g_clStaleTicks;
            g_clStaleTicks = 0x55, DeleteFileW(m);
            ClOlderAt(dir, paged, 0, 0x55);  // what the load's scan writes: the loaded save holds this older row
            marked(), assert(ClManifestWrite() == 1 && there(m) && ClOlderAt(dir, paged, g_clTicks, 0)), CoDrain("test"), DeleteFileW(m);
            g_clStaleTicks = st;
        }
        g_clPend = 0, wipe();
        DeleteFileW(k), DeleteFileW(h1), g_clStaleObjs = ClStaleObjsReal, g_clStaleN = 0;
        wipe(), manifest(pend, L1, 0x77);
    }
    DeleteFileW(pend), assert(ClPruneRun(dir, g_clSet, 0, true, &hash) == 1 && !there(p1));
    // a page that equals the world file: the file says born from the start, the live row only after a good save
    lots(1), g_clSet[0].flags = CL_PAGED, g_clSet[0].gen = 3, g_clSet[0].defer = CL_SAME, assert(ClWriteAll(p1, "p", 1));
    gameR = 4, put = NULL, age(nhd, 0), assert(save(0) == 4 && (g_clSet[0].flags & CL_PAGED) && g_clSet[0].gen == 3 && (g_clSet[0].defer & CL_SAME) && there(p1));
    gameR = 0, assert(save(0) == 0 && rows(txt) == 1 && !(fl & CL_PAGED) && !(g_clSet[0].flags & CL_PAGED) && !g_clSet[0].defer), CoDrain("pend test"), assert(!there(p1));

    CoDrain("pend test"), RemoveTree(tmp);
    memcpy(g_clSet, set0, sizeof set0), wcscpy_s(g_clRoot, root0), strcpy_s(g_clWorld, world0), wcscpy_s(g_clSrc, src0);
    g_clGuid = guid0, g_clTicks = ticks0, g_clSrcSize = size0, g_clSrcTime = time0, g_clLive = live0, g_clDrWorld = dr0, g_clSetN = n0, g_clDefN = def0;
    g_clCarryOn = carry0, g_clSaveLoad = sl0, g_swTravel = tr0, ts3native_counters.saveMode = mode0, g_saveGameOrig = sg, g_saveInfoOrig = si;
    g_clPendRes = 0, to[0] = 0;
    printf("clouded born manifest before the save ok\n");
}
// docs/1074: the source check and the one-load switch. Pages on disk, a fake world without the lot: a page-in that gets
// past its page check answers -5, one that does not answers -4
static void TestClSource() {
    static ClLot set0[CL_MAX];
    static u8 wm[0x100], lt[0x40];
    const int n0 = g_clSetN;
    const bool live0 = g_clLive;
    const ClU64 guid0 = g_clGuid;
    const DWORD pp0 = CL_WM_PP;
    char world0[sizeof g_clWorld];
    wchar_t root0[MAX_PATH], tmp[MAX_PATH], dir[MAX_PATH];
    memcpy(set0, g_clSet, sizeof set0), memcpy(world0, g_clWorld, sizeof world0), wcscpy_s(root0, g_clRoot);
    GetTempPathW(MAX_PATH, tmp), wcscat_s(tmp, L"ts3n-clsrc-test\\"), RemoveTree(tmp), CreateDirectoryW(tmp, NULL), wcscpy_s(g_clRoot, tmp);
    strcpy_s(g_clWorld, "n1"), g_clGuid = 7, g_clLive = true;
    static DWORD wpp;
    wpp = (DWORD)(uintptr_t)wm, CL_WM_PP = (DWORD)(uintptr_t)&wpp, wm[0x41] = 1;
    assert(ClDir(dir));
    auto put = [](const wchar_t* f, const void* d, DWORD n) {
        HANDLE h = CreateFileW(f, GENERIC_WRITE, 0, NULL, CREATE_ALWAYS, 0, NULL);
        DWORD w = 0;
        assert(h != INVALID_HANDLE_VALUE && WriteFile(h, d, n, &w, NULL) && w == n);
        CloseHandle(h);
    };
    auto page = [&](DWORD gen, DWORD count, bool damaged, DWORD stamp, bool listed = true) {
        static u8 pkg[64];
        memset(pkg, (int)gen, sizeof pkg);
        ClPageHdr h = {};
        h.lotId = 0x61, h.generation = gen, h.worldHash = ClWorldHash(), h.gameGuid = g_clGuid, h.linkStamp = stamp, h.pkgLength = sizeof pkg;
        h.pkgCrc = ClCrc32(pkg, sizeof pkg), h.objectCount = count, ClHdrSeal(&h);
        if (damaged) pkg[0] ^= 1;
        wchar_t name[40], f[MAX_PATH];
        ClPageName(name, 40, 0x61, gen), _snwprintf_s(f, MAX_PATH, _TRUNCATE, L"%s\\%s", dir, name);
        put(f, pkg, sizeof pkg), wcscat_s(f, L".hdr"), put(f, &h, sizeof h);
        if (listed) ClHistAdd(0x61, gen, h.pkgCrc);
    };
    memset(&g_clSet[0], 0, sizeof g_clSet[0]), g_clSet[0].id = 0x61, g_clSet[0].flags = CL_PAGED, g_clSet[0].gen = 3, g_clSet[0].count = 5, g_clSetN = 1;
    g_clSet[0].seal = 0x1234;  // the current page's stamp: no older page matches it
    const ClLot row = g_clSet[0];
    ClPrep p = {};
    // no page at all: the current one is unreadable (proves no damage), no older one
    g_clOlderOk = true;
    assert(ClSourceAsk(0x61, CL_ASK_CURRENT, false) == CL_SRC_UNREADABLE && ClSourceAsk(0x61, CL_ASK_OLDER, true) == CL_SRC_NONE && !g_clSwap.id);
    {  // a 0-byte page is damaged
        wchar_t d[MAX_PATH], n[40], e[MAX_PATH];
        assert(ClDir(d)), ClPageName(n, 40, 0x61, 3), _snwprintf_s(e, MAX_PATH, _TRUNCATE, L"%s\\%s", d, n);
        const HANDLE z = CreateFileW(e, GENERIC_WRITE, 0, NULL, CREATE_ALWAYS, 0, NULL);
        assert(z != INVALID_HANDLE_VALUE), CloseHandle(z);
        assert(ClSourceAsk(0x61, CL_ASK_CURRENT, false) == CL_SRC_BAD);
        DeleteFileW(e);
    }
    page(3, 5, true, ClStamp());
    page(1, 12, false, ClStamp());
    page(2, 9, true, ClStamp());
    assert(ClSourceAsk(0x61, CL_ASK_CURRENT, false) == CL_SRC_BAD && ClSourceAsk(0x62, CL_ASK_CURRENT, false) == CL_SRC_NOROW);
    assert(ClSourceAsk(0x61, CL_ASK_ORIGINAL, true) == CL_SRC_NONE && ClSourceAsk(0x61, CL_ASK_LIBRARY, true) == CL_SRC_NONE && !g_clSwap.id);
    assert(ClSourceAsk(0x61, CL_ASK_OLDER, false) == CL_SRC_OLDER && !g_clSwap.id);  // the check changes nothing
    g_clOlderOk = false, assert(ClSourceAsk(0x61, CL_ASK_OLDER, true) == CL_SRC_NONE && !g_clSwap.id), g_clOlderOk = true;  // no skip, no older page
    g_clOlderOn = false, assert(ClSourceAsk(0x61, CL_ASK_OLDER, true) == CL_SRC_NONE && !g_clSwap.id), g_clOlderOn = true;  // OlderPage=0
    { const ClU64 req = g_clReq; g_clReq = 0x99; g_clSwap = ClSrcSwap{0x61, 1, 12}; assert(ClPageInImpl(0x61) == -2 && !g_clSwap.id); g_clReq = req; }  // busy: no load, no switch
    assert(!memcmp(&row, &g_clSet[0], sizeof row));
    // one load: the switched one passes its page check, the next is back on the row's own page
    assert(ClPageInPrep(0x61, p) == -4);
    assert(ClSourceAsk(0x61, CL_ASK_OLDER, true) == CL_SRC_OLDER && g_clSwap.gen == 1 && g_clSwap.count == 12);
    assert(ClPageInPrep(0x61, p) == -5 && !g_clSwap.id);
    WAIT_WHILE(g_clCopyPending, 1);  // PageCopy: the switched load queued a copy; a bad page answers busy until then
    assert(ClPageInPrep(0x61, p) == -4 && !memcmp(&row, &g_clSet[0], sizeof row));
    // an early refusal, another lot's page-in and a world quit all drop it
    ClSourceAsk(0x61, CL_ASK_OLDER, true), g_clLive = false;
    assert(ClPageInPrep(0x61, p) == -1 && !g_clSwap.id), g_clLive = true;
    ClSourceAsk(0x61, CL_ASK_OLDER, true);
    assert(ClPageInPrep(0x62, p) == -1 && !g_clSwap.id);
    ClSourceAsk(0x61, CL_ASK_OLDER, true), ClQuitImpl();
    assert(!g_clSwap.id);
    // the loaded count is checked against the older page's header, not the row
    g_clSet[0] = row, g_clSetN = 1, g_clLive = true;
    p = ClPrep{}, p.lot = (DWORD)(uintptr_t)lt, p.paged = true;
    assert(ClPageInEnd(0x61, p, 1, 1, 0) == -21);
    p.swapGen = 1, p.swapCount = 0;
    assert(ClPageInEnd(0x61, p, 1, 1, 0) == 0);
    {   // a page-in asks again while the older mark is busy, before it opens the page
        static DWORD wl[1];
        // a whole fake lot (ClCollect wants 0x410 readable bytes) that ends on a no-access page: nothing past it is readable
        u8* pg = (u8*)VirtualAlloc(NULL, 0x2000, MEM_COMMIT | MEM_RESERVE, PAGE_READWRITE);
        DWORD old = 0;
        assert(pg && VirtualProtect(pg + 0x1000, 0x1000, PAGE_NOACCESS, &old));
        DWORD* const lot = (DWORD*)(pg + 0x1000 - 0x410);
        lot[0] = CL_LOT_VT, lot[0x48 / 4] = 0x61, lot[0x2D0 / 4] = 1, wl[0] = (DWORD)(uintptr_t)lot;
        const DWORD W = (DWORD)(uintptr_t)wm;
        CL_RD(W + 0x9C) = (DWORD)(uintptr_t)wl, CL_RD(W + 0xA0) = (DWORD)(uintptr_t)(wl + 1), ClLmDrop();
        g_clSet[0] = row, g_clSet[0].seal = 0, g_clSetN = 1;
        page(3, 5, false, ClStamp());
        wchar_t f[MAX_PATH], m[MAX_PATH];
        assert(!ClPageFile(0x61, 3, 0, f));
        ClOlderName(dir, 0x61, 3, m), ClOlderAt(dir, g_clSet[0], 0, 0x99);
        const HANDLE x = CreateFileW(m, GENERIC_READ, 0, NULL, OPEN_EXISTING, 0, NULL);
        assert(x != INVALID_HANDLE_VALUE);
        ClPrep q = {};
        assert(ClPageInPrep(0x61, q) == -8);
        CloseHandle(x), DeleteFileW(m), page(3, 5, true, ClStamp());
        CL_RD(W + 0x9C) = CL_RD(W + 0xA0) = 0, ClLmDrop(), g_clSet[0] = row;
        VirtualFree(pg, 0, MEM_RELEASE);
    }
    // docs/1074: a newer older page that will not open is waited for; census 2 (retries used up) takes the readable one
    page(1, 12, false, ClStamp()), page(2, 9, false, ClStamp());
    for (int hdr = 0; hdr < 2; hdr++) {
        wchar_t d[MAX_PATH], n[40], e[MAX_PATH];
        assert(ClDir(d)), ClPageName(n, 40, 0x61, 2), _snwprintf_s(e, MAX_PATH, _TRUNCATE, L"%s\\%s%s", d, n, hdr ? L".hdr" : L"");
        HANDLE z;
        z = CreateFileW(e, GENERIC_READ, 0, NULL, OPEN_EXISTING, 0, NULL);
        if (z == INVALID_HANDLE_VALUE) {
            const DWORD err = GetLastError();
            DiagHolders(e, err, g_clCopyPending);
            FdHolders("page lock", e, err);
            FdRetryOpen(e, GENERIC_READ, 0);
        }
        assert(z != INVALID_HANDLE_VALUE);
        assert(ClSourceAsk(0x61, CL_ASK_OLDER, true) == CL_SRC_UNREADABLE && !g_clSwap.id);
        assert(ClMarkImpl(26, 0x61, CL_ASK_OLDER, 2, 0, 0) == CL_SRC_OLDER && g_clSwap.gen == 1);
        CloseHandle(z);
    }
    page(2, 9, false, ClStamp() + 1);  // another build's page never opens a wait
    assert(ClSourceAsk(0x61, CL_ASK_OLDER, true) == CL_SRC_OLDER && g_clSwap.gen == 1);
    g_clSwap = ClSrcSwap{}, page(2, 9, true, ClStamp());
    // older pages that cannot be used: damaged = bad data, another game build = only unreadable
    page(1, 12, true, ClStamp());
    assert(ClSourceAsk(0x61, CL_ASK_OLDER, true) == CL_SRC_BAD && !g_clSwap.id);
    page(1, 12, false, ClStamp() + 1);
    assert(ClSourceAsk(0x61, CL_ASK_OLDER, true) == CL_SRC_UNREADABLE && !g_clSwap.id);
    // a keep row and a deferred row have no older page
    g_clSet[0].flags |= CL_KEEPS;
    assert(ClSourceAsk(0x61, CL_ASK_OLDER, true) == CL_SRC_NONE);
    g_clSet[0].flags = CL_PAGED, g_clSet[0].defer = CL_SLDEF;
    assert(ClSourceAsk(0x61, CL_ASK_OLDER, true) == CL_SRC_NONE);
    // a born row reads the world file: readable only with the size and time the set recorded
    wchar_t src0[MAX_PATH];
    wcscpy_s(src0, g_clSrc);
    const ClU64 sz0 = g_clSrcSize, tm0 = g_clSrcTime;
    _snwprintf_s(g_clSrc, MAX_PATH, _TRUNCATE, L"%sw.world", tmp), put(g_clSrc, "abc", 3), ClStat(g_clSrc, &g_clSrcSize, &g_clSrcTime);
    g_clSet[0].flags = 0, g_clSet[0].defer = 0;
    assert(ClSourceAsk(0x61, CL_ASK_CURRENT, false) == CL_SRC_WORLD);
    g_clSrcSize++, assert(ClSourceAsk(0x61, CL_ASK_CURRENT, false) == CL_SRC_UNREADABLE);
    g_clSrc[0] = 0, assert(ClSourceAsk(0x61, CL_ASK_CURRENT, false) == CL_SRC_NONE);
    wcscpy_s(g_clSrc, src0), g_clSrcSize = sz0, g_clSrcTime = tm0;
    // docs/1074 page history. S1 names gen 1, a later save S2 gen 2, gen 3 is written after loading a save, gen 5 never saved
    {
        const ClU64 ticks0 = g_clTicks;
        auto save = [&](ClU64 ticks, DWORD gen) {  // the two files a save leaves; returns the history's path in hist
            ClLot r = row;
            r.gen = gen;
            char mbuf[600];
            const int len = ClFormat(mbuf, sizeof mbuf, g_clGuid, ticks, 1, 1, L"C:\\none\\n1.world", &r, 1);
            assert(len > 0);
            ClHistWrite(dir, ticks, mbuf, (DWORD)len);
            wchar_t f[MAX_PATH];
            _snwprintf_s(f, MAX_PATH, _TRUNCATE, L"%s\\born.%016I64x.txt", dir, ticks), put(f, mbuf, (DWORD)len);
            static wchar_t hist[MAX_PATH];
            ClHistPath(hist, dir, ticks, mbuf, (DWORD)len);
            return hist;
        };
        // loads the save of that clock, then the lot's current page is `cur`; the generation a repair would read, 0 = none
        auto older = [&](ClU64 ticks, DWORD cur, DWORD written) {
            ClQuitImpl();
            g_clLive = true, g_clTicks = ticks, g_clOlderOk = true;
            ClOpenImpl();
            if (written) ClHistAdd(0x61, written, ClHistPageCrc(dir, 0x61, written));  // what a re-cloud of this session adds
            g_clSet[0] = row, g_clSet[0].gen = cur, g_clSetN = 1;
            return ClSourceAsk(0x61, CL_ASK_OLDER, true) == CL_SRC_OLDER ? g_clSwap.gen : 0u;
        };
        ClQuitImpl(), g_clLive = true;
        for (DWORD g = 1; g <= 5; g++) page(g, 5 + g, g == 3, ClStamp(), false);
        ClHistAdd(0x61, 1, ClHistPageCrc(dir, 0x61, 1));
        wchar_t h1[MAX_PATH], h2[MAX_PATH];
        wcscpy_s(h1, save(0x100, 1));
        // second save of the session: its own list, the first one stays
        ClHistAdd(0x61, 2, ClHistPageCrc(dir, 0x61, 2));
        wcscpy_s(h2, save(0x200, 2));
        assert(wcscmp(h1, h2) && GetFileAttributesW(h1) != INVALID_FILE_ATTRIBUTES);
        assert(older(0x100, 3, 3) == 1);  // the blocker: S2's gen 2 is not this save's (any name: saves are keyed by clock)
        assert(older(0x100, 4, 4) == 1);  // nor an abandoned session's gen 3 or an unsaved (crashed) write
        assert(older(0x200, 4, 4) == 2);
        assert(older(0x100, 1, 0) == 0);  // no older page in this history, though lower numbers would not exist anyway
        assert(older(0x200, 6, 0) == 2);  // never the unsaved gen 5 / 4
        assert(older(0x250, 4, 0) == 2 && older(0x250, 2, 0) == 0);  // trip, clock gap: the fallback's own page, not its history
        // history damaged, or missing (a save of an older build): only the pages the manifest itself loads
        static const u8 junk[20] = {1};
        put(h2, junk, sizeof junk);
        assert(older(0x200, 4, 0) == 2 && older(0x200, 2, 0) == 0);
        DeleteFileW(h2);
        assert(older(0x200, 2, 0) == 0 && older(0x200, 4, 4) == 2);
        // a number used again for another page is not the listed one
        ClQuitImpl(), g_clLive = true, g_clTicks = 0x100, ClOpenImpl();
        ClHistAdd(0x61, 2, 1);
        g_clSet[0] = row, g_clSet[0].gen = 3, g_clSetN = 1;
        assert(ClSourceAsk(0x61, CL_ASK_OLDER, true) == CL_SRC_OLDER && g_clSwap.gen == 1);
        // the save itself writes the list, under the manifest's own crc
        ClQuitImpl(), g_clLive = true, g_clTicks = 0x300;
        ClHistAdd(0x61, 1, 1), ClLedger(true), g_clSrc[0] = 0;
        assert(ClManifestPrepare() == 1);
        wchar_t pat[MAX_PATH];
        _snwprintf_s(pat, MAX_PATH, _TRUNCATE, L"%s\\born.0000000000000300.*.hist", dir);
        assert(GetFileAttributesW(pat) == INVALID_FILE_ATTRIBUTES);  // a wildcard is no path
        WIN32_FIND_DATAW fd;
        HANDLE fh = FindFirstFileW(pat, &fd);
        assert(fh != INVALID_HANDLE_VALUE);
        FindClose(fh);
        // trips: the travel save's history comes back on the return, and only then
        ClQuitImpl(), g_clLive = true;
        ClTripLoaded(false);
        DWORD gens = 0;
        auto load = [&](ClU64 ticks, int trip) {  // world open as the game does it, then ts3fixes' ask
            ClQuitImpl();
            g_clLive = true, g_clTicks = ticks, g_clOlderOk = true;
            ClOpenImpl();
            return ClMarkImpl(26, 0, CL_ASK_TRIP, trip, 0, 0);
        };
        auto reclouded = [&](DWORD gen) {  // a re-cloud of this session
            page(gen, 5 + gen, false, ClStamp(), false);
            ClHistAdd(0x61, gen, ClHistPageCrc(dir, 0x61, gen));
            g_clSet[0] = row, g_clSet[0].gen = gens = gen, g_clSetN = 1;
            // no lot is live here, so the saves below write empty manifests: an earlier save's manifest keeps the page from the prune
            char mbuf[600];
            wchar_t f[MAX_PATH];
            const int len = ClFormat(mbuf, sizeof mbuf, g_clGuid, gen, 1, 1, L"C:\\none\\n1.world", &g_clSet[0], 1);
            _snwprintf_s(f, MAX_PATH, _TRUNCATE, L"%s\\born.%016I64x.txt", dir, (ClU64)gen), put(f, mbuf, (DWORD)len);
        };
        auto saveAt = [&](ClU64 ticks, bool travel) {
            g_clTicks = ticks, g_clSet[0] = row, g_clSet[0].gen = gens, g_clSetN = 1;
            ClSaveInfo(L"", travel);
            assert(ClManifestWrite() >= 0);
        };
        auto repair = [&]() {
            g_clSet[0] = row, g_clSet[0].gen = gens, g_clSetN = 1;
            return ClSourceAsk(0x61, CL_ASK_OLDER, true) == CL_SRC_OLDER ? g_clSwap.gen : 0u;
        };
        // trip out of a never-saved session, then home: without the ask the fallback manifest knows only the current page
        reclouded(21), saveAt(0x1000, false), reclouded(22);  // 22 is in no save before the trip's
        saveAt(0x1080, true);
        assert(load(0x1100, 1) == 1 && repair() == 21);
        // two trips in a row
        reclouded(23);
        saveAt(0x1200, true);
        assert(load(0x1300, 1) == 1 && repair() == 22);
        // an older save loaded after a trip: nothing carried, and the note is gone for good
        saveAt(0x1400, true);
        assert(load(0x1200, 0) == 0);
        assert(load(0x1500, 1) == 0 && repair() == 0);
        // the clock before the trip save, and a manifest that is not the one the trip wrote
        load(0x1400, 0), reclouded(24), reclouded(25), saveAt(0x1600, true);
        assert(load(0x1500, 1) == 0);
        reclouded(26), saveAt(0x1700, true);
        {  // the same clock written again with other content, as another save of that moment would leave it
            wchar_t f[MAX_PATH];
            _snwprintf_s(f, MAX_PATH, _TRUNCATE, L"%s\\born.0000000000001700.txt", dir), put(f, "other", 5); ClHistWrite(dir, 0x1700, "other", 5);  // with its own history
        }
        assert(load(0x1800, 1) == 0);
        // per lot the newest eight
        ClQuitImpl(), g_clLive = true;
        for (DWORD g = 1; g <= 9; g++) ClHistAdd(0x61, g, g);
        assert(g_clHistN == CL_HIST_PER_LOT && !ClHistHas(0x61, 1, 1) && ClHistHas(0x61, 9, 9));
        ClQuitImpl();
        g_clTicks = ticks0, g_clLive = true;
    }
    memcpy(g_clSet, set0, sizeof set0), g_clSetN = n0, g_clLive = live0, g_clGuid = guid0, CL_WM_PP = pp0;
    memcpy(g_clWorld, world0, sizeof world0), wcscpy_s(g_clRoot, root0), RemoveTree(tmp);
    g_clKeepAll = false;  // its unreadable list made a load's page scan bail, as meant
}
// [Clouded] PageCopy: first copy damaged, both damaged, wrong lot, copy half written, over the cap, prune
static void TestClPageCopy() {
    g_clStaleAll = g_clKeepAll = false;  // left by the stale-list cases
    wchar_t tmp[MAX_PATH], dir[MAX_PATH], page[MAX_PATH], hdr[MAX_PATH], copy[MAX_PATH], out[MAX_PATH], keep[MAX_PATH];
    GetTempPathW(MAX_PATH, tmp), _snwprintf_s(dir, MAX_PATH, _TRUNCATE, L"%sts3n-pagecopy-test", tmp), RemoveTree(dir), CreateDirectoryW(dir, NULL);
    _snwprintf_s(page, MAX_PATH, _TRUNCATE, L"%s\\page.000000000000000a.00000001.pkg", dir);
    _snwprintf_s(hdr, MAX_PATH, _TRUNCATE, L"%s.hdr", page), _snwprintf_s(keep, MAX_PATH, _TRUNCATE, L"%s.damaged", page);
    ClCopyName(page, copy);
    u8 pkg[64];
    memset(pkg, 7, sizeof pkg);
    ClPageHdr h;
    memset(&h, 0, sizeof h);
    h.lotId = 0xA, h.generation = 1, h.worldHash = 0xAB, h.gameGuid = 0x77, h.linkStamp = 5, h.pkgLength = sizeof pkg, h.pkgCrc = ClCrc32(pkg, sizeof pkg);
    ClHdrSeal(&h);
    const ClCopyJob j = ClCopyOf(page, 0xA, 1, 0x77, 0xAB, 5), other = ClCopyOf(page, 0xB, 1, 0x77, 0xAB, 5);
    auto there = [](const wchar_t* f) { return GetFileAttributesW(f) != INVALID_FILE_ATTRIBUTES; };
    auto put = [&](const wchar_t* f, const void* d, DWORD n) { assert(ClWriteAll(f, d, n, true)); };
    auto use = [&](const char* why) { wcscpy_s(out, page); return ClPageOrCopy(why, j, out); };
    put(page, pkg, sizeof pkg), put(hdr, &h, sizeof h);
    auto forget = [] { memset(g_clCopyDone, 0, sizeof g_clCopyDone); };
    auto idle = [] { for (int i = 0; i < 500 && g_clCopyPending; i++) Sleep(10); assert(!g_clCopyPending); };
    wchar_t chdr[MAX_PATH], tmpf[MAX_PATH];
    _snwprintf_s(chdr, MAX_PATH, _TRUNCATE, L"%s.hdr", copy);
    {  // posted jobs run one at a time, and posting does not wait for the one running
        const HANDLE gate = CreateEventW(NULL, TRUE, FALSE, NULL);
        assert(gate && ClCopyEnv() && TrySubmitThreadpoolCallback([](PTP_CALLBACK_INSTANCE, void* e) { WaitForSingleObject((HANDLE)e, INFINITE); }, gate, ClCopyEnv()));
        ClCopyPost(j), Sleep(200);
        assert(g_clCopyPending == 1 && !there(copy));
        SetEvent(gate), idle(), CloseHandle(gate);
        assert(!ClPairCheck(copy, j));
        DeleteFileW(copy), DeleteFileW(chdr);
    }
    g_clCopyCap = 10, assert(ClCopyMake(j) == -2 && !there(copy)), g_clCopyCap = 1024ull << 20;
    const FILETIME made = {0, 0x01D00000};
    HANDLE ft = CreateFileW(page, FILE_WRITE_ATTRIBUTES, 0, NULL, OPEN_EXISTING, 0, NULL);
    assert(ft != INVALID_HANDLE_VALUE && SetFileTime(ft, NULL, NULL, &made));
    CloseHandle(ft);
    auto madeThen = [&](const wchar_t* f) {
        WIN32_FILE_ATTRIBUTE_DATA a = {};
        return GetFileAttributesExW(f, GetFileExInfoStandard, &a) && !CompareFileTime(&a.ftLastWriteTime, &made);
    };
    assert(ClCopyMake(j) == 1 && !ClPairCheck(copy, j) && ClCopyMake(j) == 0 && madeThen(copy));
    // a page that is only locked is not damaged: a renewal leaves it and keeps nothing aside
    HANDLE pl = CreateFileW(page, GENERIC_READ, FILE_SHARE_READ | FILE_SHARE_WRITE | FILE_SHARE_DELETE, NULL, OPEN_EXISTING, 0, NULL);
    OVERLAPPED pov = {};
    assert(pl != INVALID_HANDLE_VALUE && LockFileEx(pl, LOCKFILE_EXCLUSIVE_LOCK, 0, MAXDWORD, 0, &pov));
    ClCopyJob lr = j;
    lr.renew = true;
    assert(ClCopyMake(lr) == 0 && !there(keep));
    CloseHandle(pl);
    put(page, pkg, 10);  // first copy damaged: the second one is loaded, the damaged file is kept, the good copy stays
    g_clCopyOn = 0, assert(use("bad") && !wcscmp(out, page) && !there(keep)), g_clCopyOn = 1;
    // opened but not read (a byte-range lock): asked again too
    HANDLE ranged = CreateFileW(copy, GENERIC_READ, FILE_SHARE_READ | FILE_SHARE_WRITE, NULL, OPEN_EXISTING, 0, NULL);
    OVERLAPPED ov = {};
    assert(ranged != INVALID_HANDLE_VALUE && LockFileEx(ranged, LOCKFILE_EXCLUSIVE_LOCK, 0, MAXDWORD, 0, &ov));
    forget(), assert(use("bad") == CL_COPY_BUSY && !wcscmp(out, page));
    CloseHandle(ranged);
    // a copy that cannot be opened is asked for again, not written off
    HANDLE held = CreateFileW(copy, GENERIC_READ, 0, NULL, OPEN_EXISTING, 0, NULL);
    assert(held != INVALID_HANDLE_VALUE);
    forget(), assert(use("bad") == CL_COPY_BUSY && !wcscmp(out, page));
    CloseHandle(held);
    assert(use("bad") == CL_COPY_BUSY);  // no new read inside the retry window
    for (ClCopyDone& d : g_clCopyDone) d.retryAt = 0;
    assert(!use("bad") && !wcscmp(out, copy));
    idle(), put(page, pkg, sizeof pkg), put(hdr, &h, sizeof h);
    forget(), assert(!use("bad") && !wcscmp(out, copy));
    idle();  // the posted renewal
    assert(!ClPairCheck(page, j) && !ClPairCheck(copy, j) && there(keep));
    ClCopyJob r = j;
    r.renew = true;
    put(page, pkg, 20);  // damaged again: the first damaged file stays, the second gets its own name
    assert(ClCopyMake(j) == 0 && ClPairCheck(page, j));  // without renew nothing touches the page
    assert(ClCopyMake(r) == 1 && !ClPairCheck(page, j) && ClCopyMake(r) == 0 && madeThen(page));
    WIN32_FILE_ATTRIBUTE_DATA a1 = {}, a2 = {};
    wchar_t keep2[MAX_PATH];
    _snwprintf_s(keep2, MAX_PATH, _TRUNCATE, L"%s2", keep);
    assert(GetFileAttributesExW(keep, GetFileExInfoStandard, &a1) && GetFileAttributesExW(keep2, GetFileExInfoStandard, &a2));
    assert(a1.nFileSizeLow == 10 && a2.nFileSizeLow == 20);
    put(page, pkg, 10);
    forget(), wcscpy_s(out, page), assert(ClPageOrCopy("bad", other, out) && !wcscmp(out, page));  // wrong lot
    put(copy, pkg, 10);  // both damaged
    forget(), assert(use("bad") && !wcscmp(out, page) && ClCopyMake(j) == -1);
    put(page, pkg, sizeof pkg);  // copy half written, page good: rewritten from the page
    assert(ClCopyMake(j) == 1 && !ClPairCheck(copy, j));
    // a stale copy of the same generation (another write of it): never loaded, rewritten from a good page
    ClPageHdr old = h;
    old.simTicks = 9;
    ClHdrSeal(&old);
    put(chdr, &old, sizeof old), assert(!ClPairCheck(copy, j));
    put(page, pkg, 10), forget(), assert(use("bad") && !wcscmp(out, page) && ClCopyMake(r) == -1 && ClPairCheck(page, j));
    put(page, pkg, sizeof pkg), assert(ClCopyMake(j) == 1 && ClCopyMake(j) == 0);
    // page header unreadable: nothing proves the copy, not loaded
    put(hdr, &h, 10), forget(), assert(use("bad") && !wcscmp(out, page) && ClCopyMake(r) == -1);
    DeleteFileW(hdr), forget(), assert(use("bad") && !wcscmp(out, page));
    // header unreadable or gone, the row's stamp known: the copy loads and writes header and page again
    const ClCopyJob sj = ClCopyOf(page, 0xA, 1, 0x77, 0xAB, 5, h.headerCrc), wj = ClCopyOf(page, 0xA, 1, 0x77, 0xAB, 5, h.headerCrc + 1);
    auto take = [&](const ClCopyJob& k) { forget(), wcscpy_s(out, page); return !ClPageOrCopy("bad", k, out) && !wcscmp(out, copy); };
    put(hdr, &h, 10), assert(!take(wj) && !take(j));  // wrong stamp, no stamp
    ClCopyJob wr = wj;
    wr.renew = true, assert(ClCopyMake(wr) == -1 && ClPairCheck(page, j));
    assert(take(sj)), idle(), assert(!ClPairCheck(page, j));  // header unreadable, right stamp
    DeleteFileW(hdr), assert(take(sj)), idle(), assert(!ClPairCheck(page, j));
    DeleteFileW(page), DeleteFileW(hdr), assert(take(sj)), idle(), assert(!ClPairCheck(page, j));  // page file missing
    put(page, pkg, 0), put(hdr, &h, 0), assert(take(sj)), idle(), assert(!ClPairCheck(page, j));  // both empty
    put(chdr, &old, sizeof old), put(hdr, &h, 10), assert(!take(sj));  // an older copy after a downgrade
    put(chdr, &h, sizeof h), put(hdr, &h, sizeof h);
    // the row keeps the stamp through the manifest; a manifest without the column reads 0
    ClLot sr = {}, rb[2] = {};
    sr.id = 0xA, sr.gen = 1, sr.flags = CL_PAGED, sr.seal = h.headerCrc;
    char mb[512];
    wchar_t ms[MAX_PATH];
    ClU64 mg, mt, mz, mm;
    const int mn = ClFormat(mb, sizeof mb, 1, 2, 3, 4, L"-", &sr, 1);
    assert(mn > 0 && ClParse(mb, (size_t)mn, &mg, &mt, &mz, &mm, ms, rb, 2) == 1 && rb[0].seal == h.headerCrc && rb[0].gen == 1 && !rb[0].t0);
    const char* ol = "000000000000000a 1 0 0 8388608 0 00000001\n";
    assert(ClParseList(ol, strlen(ol), rb, 2) == 1 && rb[0].gen == 1 && !rb[0].seal);
    // an 8-column row (t0, no stamp) loads as a paged row without a stamp
    const char* ol8 = "000000000000000a 1 0 0 8388608 0 00000001 0\n";
    assert(ClParseList(ol8, strlen(ol8), rb, 2) == 1 && rb[0].flags == CL_PAGED && rb[0].gen == 1 && !rb[0].seal);
    // the re-cloud write: the row carries the CRC of the header just written; a failed write stamps nothing
    wchar_t sp[MAX_PATH], sph[MAX_PATH];
    _snwprintf_s(sp, MAX_PATH, _TRUNCATE, L"%s\\s.pkg", dir), _snwprintf_s(sph, MAX_PATH, _TRUNCATE, L"%s.hdr", sp);
    ClPageHdr nh = h, rd = {};
    nh.headerCrc = 0, nh.generation = 7, nh.objectCount = 3, nh.censusHash = 4;
    ClLot nr = {}, was;
    nr.seal = 0x55, was = nr;
    CreateDirectoryW(sph, NULL);
    assert(!ClPagedRowPut(sp, &nh, false, &nr) && !memcmp(&nr, &was, sizeof nr));
    RemoveDirectoryW(sph);
    assert(ClPagedRowPut(sp, &nh, true, &nr) && nr.id == nh.lotId && nr.gen == 7 && nr.count == 3 && nr.census == 4 && nr.flags == (CL_PAGED | CL_KEEPS));
    u8* wb = ClPageHdrRead(sp);
    assert(wb);
    memcpy(&rd, wb, sizeof rd), free(wb), DeleteFileW(sph);
    assert(nr.seal && nr.seal == rd.headerCrc && rd.headerCrc == ClCrc32((const u8*)&rd, 60));
    // retries of one (lot, generation) post and read once
    DeleteFileW(copy), forget(), assert(!use(NULL));
    idle(), assert(there(copy));
    DeleteFileW(copy), assert(!use(NULL));
    idle(), assert(!there(copy));
    // a write that failed (cap, lock, full disk) is tried again at the next good check
    g_clCopyCap = 10, forget(), assert(!use(NULL));
    idle(), assert(!there(copy));
    g_clCopyCap = 1024ull << 20, assert(!use(NULL));
    idle(), assert(there(copy));
    put(page, pkg, 10), g_clCopyOn = 1, forget(), assert(!use("bad") && !wcscmp(out, copy));
    idle(), DeleteFileW(chdr), wcscpy_s(out, page), assert(ClPageOrCopy("bad", j, out) && !wcscmp(out, page));  // the copy is checked again every time
    put(chdr, &h, sizeof h), put(page, pkg, sizeof pkg);
    // a failed open while a copy job holds files is a retry
    // one retry per page: the lock may be gone before the probe, or the probe may accept what EA's open rejects
    assert(ClOpenFail(L"C:\\none\\page.pkg") == -8 && ClOpenFail(L"C:\\none\\other.pkg") == -8);
    assert(ClOpenFail(L"C:\\none\\page.pkg") == -6);
    assert(ClOpenFail(L"C:\\none\\page.pkg") == -8);  // marked: the count starts again
    ClOpenOk(L"C:\\none\\page.pkg"), assert(ClOpenFail(L"C:\\none\\page.pkg") == -8);  // a good open forgets the failure
    g_clCopyPending = 1, assert(ClOpenFail(L"C:\\none\\page.pkg") == -8 && ClOpenFail(NULL) == -6), g_clCopyPending = 0;
    // a failed write leaves no .tmp; an old .tmp is swept by the prune, a fresh one stays
    _snwprintf_s(tmpf, MAX_PATH, _TRUNCATE, L"%s\\d.tmp", dir);
    wchar_t blocked[MAX_PATH];
    _snwprintf_s(blocked, MAX_PATH, _TRUNCATE, L"%s\\d", dir), CreateDirectoryW(blocked, NULL);
    assert(!ClWriteAll(blocked, pkg, 4, true) && !there(tmpf));
    RemoveDirectoryW(blocked), put(tmpf, pkg, 4), DeleteFileW(tmpf);
    HANDLE tf = CreateFileW(tmpf, GENERIC_WRITE, 0, NULL, CREATE_ALWAYS, 0, NULL);
    FILETIME ago = {0, 0x01C00000};
    assert(tf != INVALID_HANDLE_VALUE && SetFileTime(tf, NULL, NULL, &ago)), CloseHandle(tf);
    wchar_t tmpn[MAX_PATH];
    _snwprintf_s(tmpn, MAX_PATH, _TRUNCATE, L"%s\\new.tmp", dir);
    HANDLE nf = CreateFileW(tmpn, GENERIC_WRITE, 0, NULL, CREATE_ALWAYS, 0, NULL);
    CloseHandle(nf);
    ClStaleTmp(dir), assert(!there(tmpf) && there(tmpn));
    DeleteFileW(page), assert(ClCopyMake(j) == 0 && there(copy));  // page gone: the copy stays
    DWORD gone = 0;
    ClLot row = {};
    row.id = 0xA, row.gen = 1, row.flags = CL_PAGED;
    g_clBadLost = false, assert(ClPruneRun(dir, &row, 1, true, &gone) == 0 && there(copy));  // its lot still names it
    g_clKeepAll = true, assert(ClPruneRun(dir, NULL, 0, true, &gone) == 0 && there(copy)), g_clKeepAll = false;
    g_clStaleAll = true, assert(ClPruneRun(dir, NULL, 0, true, &gone) == 0 && there(copy)), g_clStaleAll = false;
    {  // a kept page's mark holds its copy too
        wchar_t mark[MAX_PATH];
        _snwprintf_s(mark, MAX_PATH, _TRUNCATE, L"%s.keep", page), assert(ClWriteAll(mark, "", 0));
        assert(ClPruneRun(dir, NULL, 0, true, &gone) == 0 && there(copy)), DeleteFileW(mark);
    }
    assert(ClPruneRun(dir, NULL, 0, true, &gone) == 0 && !there(copy));  // nobody does: freed
    assert(ClCopyMake(j) == -1);
    put(page, pkg, sizeof pkg), assert(ClCopyMake(j) == 1);
    DWORD hash = 0;
    g_clBadLost = false, assert(ClPruneRun(dir, NULL, 0, true, &hash) == 1 && !there(page) && !there(copy));
    RemoveTree(dir);
}
// lot-page-copy-followup-1228, through ClPageFile itself
static void TestClPageFile() {
    wchar_t tmp[MAX_PATH], root[MAX_PATH], dir[MAX_PATH], page[MAX_PATH], hdr[MAX_PATH], copy[MAX_PATH], chdr[MAX_PATH], out[MAX_PATH];
    wchar_t root0[MAX_PATH];
    char world0[sizeof g_clWorld];
    wcscpy_s(root0, g_clRoot), strcpy_s(world0, g_clWorld);
    const ClU64 guid0 = g_clGuid;
    GetTempPathW(MAX_PATH, tmp), _snwprintf_s(root, MAX_PATH, _TRUNCATE, L"%sts3n-pagefile-test", tmp), RemoveTree(root), CreateDirectoryW(root, NULL);
    _snwprintf_s(g_clRoot, MAX_PATH, _TRUNCATE, L"%s\\", root), strcpy_s(g_clWorld, "Page Test.world"), g_clGuid = 0x1234;
    assert(ClDir(dir));
    for (wchar_t* s = wcschr(dir + wcslen(root) + 1, L'\\'); s; s = wcschr(s + 1, L'\\')) *s = 0, CreateDirectoryW(dir, NULL), *s = L'\\';
    CreateDirectoryW(dir, NULL);
    _snwprintf_s(page, MAX_PATH, _TRUNCATE, L"%s\\page.000000000000000a.00000001.pkg", dir), _snwprintf_s(hdr, MAX_PATH, _TRUNCATE, L"%s.hdr", page);
    ClCopyName(page, copy), _snwprintf_s(chdr, MAX_PATH, _TRUNCATE, L"%s.hdr", copy);
    auto put = [&](const wchar_t* f, const void* d, DWORD n) { assert(ClWriteAll(f, d, n, true)); };
    auto idle = [] { for (int i = 0; i < 500 && g_clCopyPending; i++) Sleep(10); assert(!g_clCopyPending); };
    auto forget = [] { memset(g_clCopyDone, 0, sizeof g_clCopyDone); };
    // two writes of the same generation: a is the one the row names, b another save's
    u8 pa[64], pb[64];
    memset(pa, 7, sizeof pa), memset(pb, 8, sizeof pb);
    ClPageHdr a, b;
    memset(&a, 0, sizeof a);
    a.lotId = 0xA, a.generation = 1, a.worldHash = ClWorldHash(), a.gameGuid = g_clGuid, a.linkStamp = ClStamp(), a.pkgLength = sizeof pa;
    b = a, a.pkgCrc = ClCrc32(pa, sizeof pa), b.pkgCrc = ClCrc32(pb, sizeof pb);
    ClHdrSeal(&a), ClHdrSeal(&b);
    put(page, pb, sizeof pb), put(hdr, &b, sizeof b);
    forget();
    assert(ClPageFile(0xA, 1, a.headerCrc, out));  // another write of this generation: refused
    idle(), assert(GetFileAttributesW(copy) == INVALID_FILE_ATTRIBUTES);
    assert(ClCopyMake(ClCopyOf(page, 0xA, 1, g_clGuid, ClWorldHash(), ClStamp(), a.headerCrc)) == -4 && GetFileAttributesW(copy) == INVALID_FILE_ATTRIBUTES);
    assert(!ClPageFile(0xA, 1, 0, out) && !wcscmp(out, page));  // no seal in the row: as before
    idle();
    put(copy, pa, sizeof pa), put(chdr, &a, sizeof a), forget();
    assert(!ClPageFile(0xA, 1, a.headerCrc, out) && !wcscmp(out, copy));  // the row's own copy takes over
    idle();
    assert(!ClPairCheck(page, ClCopyOf(page, 0xA, 1, g_clGuid, ClWorldHash(), ClStamp())));  // the other save's page is not renewed over
    u8* kept = ClPageHdrRead(copy);
    assert(kept && !memcmp(kept, &a, sizeof a));
    free(kept);
    // a generation a manifest names is not taken again
    DeleteFileW(page), DeleteFileW(hdr), DeleteFileW(copy), DeleteFileW(chdr);
    assert(ClNextGenIn(dir, 0xA) == 1);
    wchar_t man[MAX_PATH];
    _snwprintf_s(man, MAX_PATH, _TRUNCATE, L"%s\\born.0000000000000077.txt", dir);
    ClLot row = {};
    row.id = 0xA, row.gen = 5, row.flags = CL_PAGED, row.seal = a.headerCrc;
    static char text[4096];
    const int len = ClFormat(text, sizeof text, g_clGuid, 0x77, 0, 0, L"C:\\none\\Page Test.world", &row, 1);
    put(man, text, (DWORD)len);
    assert(ClNextGenIn(dir, 0xA) == 6 && ClNextGenIn(dir, 0xB) == 1);
    {  // an unreadable manifest hides only its own rows from the guard; the prune still keeps everything
        wchar_t junk[MAX_PATH];
        for (const wchar_t* at : {L"0000000000000001", L"0000000000000099"}) {  // one before and one after the good one
            _snwprintf_s(junk, MAX_PATH, _TRUNCATE, L"%s\\born.%s.txt", dir, at);
            put(junk, "junk", 4);
        }
        assert(ClNextGenIn(dir, 0xA) == 6);
        ClLot* rows = NULL;
        assert(ClNamedRows(dir, NULL, 0, &rows) == -1);
        free(rows);
        {   // the list cannot grow: every later manifest is counted unread, none is written past the old size
            wchar_t big[MAX_PATH], one[MAX_PATH];
            _snwprintf_s(big, MAX_PATH, _TRUNCATE, L"%s\\grow", dir), CreateDirectoryW(big, NULL);
            static char mbuf[CL_MAX * 64];
            static ClLot many[CL_MAX];
            for (int i = 0; i < CL_MAX; i++) many[i] = {}, many[i].id = 0x100 + i;
            const int n8 = ClFormat(mbuf, sizeof mbuf, g_clGuid, 0x77, 0, 0, L"C:\\none\\Page Test.world", many, CL_MAX);
            const int files = CL_KEEP + 3;  // CL_KEEP + 1 fit
            for (int i = 1; i <= files; i++) _snwprintf_s(one, MAX_PATH, _TRUNCATE, L"%s\\born.%016x.txt", big, i), put(one, mbuf, (DWORD)n8);
            static int asked;
            asked = 0;
            g_clRealloc = [](void*, size_t) -> void* { asked++; return NULL; };
            int unread = 0;
            const int got = ClNamedRows(big, NULL, 0, &rows, &unread);
            assert(got == CL_MAX * (CL_KEEP + 1) && unread == 2 && asked == 2);
            free(rows);
            assert(ClNamedRows(big, NULL, 0, &rows) == -1);
            free(rows);
            g_clRealloc = realloc;
            assert(ClNamedRows(big, NULL, 0, &rows) == CL_MAX * files);
            free(rows);
            for (int i = 1; i <= files; i++) _snwprintf_s(one, MAX_PATH, _TRUNCATE, L"%s\\born.%016x.txt", big, i), DeleteFileW(one);
            RemoveDirectoryW(big);
        }
        DeleteFileW(junk), _snwprintf_s(junk, MAX_PATH, _TRUNCATE, L"%s\\born.0000000000000001.txt", dir), DeleteFileW(junk);
    }
    {  // the parse is kept while the born.* listing is the same: a changed or removed manifest is seen, a locked one is not kept
        row.gen = 80;
        const int len2 = ClFormat(text, sizeof text, g_clGuid, 0x77, 0, 0, L"C:\\none\\Page Test 2.world", &row, 1);
        put(man, text, (DWORD)len2);  // another size, so the listing differs however coarse the file time is
        assert(ClNextGenIn(dir, 0xA) == 81 && g_clNamedSig);
        g_clNamed[0].gen = 90;
        assert(ClNextGenIn(dir, 0xA) == 91);  // same listing: no second parse
        DeleteFileW(man);
        assert(ClNextGenIn(dir, 0xA) == 1);
        put(man, text, (DWORD)len2);
        HANDLE ml = CreateFileW(man, GENERIC_READ, 0, NULL, OPEN_EXISTING, 0, NULL);
        assert(ml != INVALID_HANDLE_VALUE && ClNextGenIn(dir, 0xA) == 1 && !g_clNamedSig);
        CloseHandle(ml);
        assert(ClNextGenIn(dir, 0xA) == 81);
    }
    // a locked page or header is busy, not damaged or missing; the worker keeps no verdict of it
    DeleteFileW(man), put(page, pa, sizeof pa), put(hdr, &a, sizeof a);
    auto busy = [&](const wchar_t* f, bool ranged) {
        DeleteFileW(copy), DeleteFileW(chdr), forget();
        HANDLE l = CreateFileW(f, GENERIC_READ, ranged ? FILE_SHARE_READ | FILE_SHARE_WRITE : 0, NULL, OPEN_EXISTING, 0, NULL);
        OVERLAPPED ov = {};
        assert(l != INVALID_HANDLE_VALUE && (!ranged || LockFileEx(l, LOCKFILE_EXCLUSIVE_LOCK, 0, MAXDWORD, 0, &ov)));
        assert(ClPageFile(0xA, 1, a.headerCrc, out) == CL_COPY_BUSY);
        static CoJob job;
        job = CoJob();
        wcscpy_s(job.a, page), wcscpy_s(job.b, hdr);
        job.id = 0xA, job.gen = 1, job.guid = g_clGuid, job.world = ClWorldHash(), job.stamp = ClStamp();
        CoRunCheck(&job);
        assert(job.why && !job.r[5]);
        // a cached good verdict reads nothing, the open then fails: a retry, never a bad lot
        if (f == page) assert(ClOpenFail(page) == -8);
        CloseHandle(l), forget();
        assert(ClOpenFail(page) == -8 && ClOpenFail(page) == -6);
        assert(!ClPageFile(0xA, 1, a.headerCrc, out) && !wcscmp(out, page));
        idle();
    };
    busy(page, false), busy(page, true), busy(hdr, false), busy(hdr, true);
    // while a copy job runs a bad pair is busy, not written off; a good page drops an earlier verdict
    put(page, pb, sizeof pb), put(copy, pb, sizeof pb), put(chdr, &a, sizeof a), forget();
    InterlockedIncrement(&g_clCopyPending);
    assert(ClPageFile(0xA, 1, a.headerCrc, out) == CL_COPY_BUSY);
    InterlockedDecrement(&g_clCopyPending);
    put(copy, pa, sizeof pa);
    assert(!ClPageFile(0xA, 1, a.headerCrc, out) && !wcscmp(out, copy));
    idle(), put(page, pb, sizeof pb), put(copy, pb, sizeof pb), forget();
    const char* lost = ClPageFile(0xA, 1, a.headerCrc, out);
    assert(lost && lost != CL_COPY_BUSY);
    put(page, pa, sizeof pa);
    assert(!ClPageFile(0xA, 1, a.headerCrc, out));
    idle(), put(page, pb, sizeof pb), put(copy, pa, sizeof pa), put(chdr, &a, sizeof a);
    assert(!ClPageFile(0xA, 1, a.headerCrc, out) && !wcscmp(out, copy));
    idle();
    {  // a cached bad verdict whose sizes and times still match is not trusted: the page is read again
        const HANDLE th0 = g_coThread;
        const int check0 = g_coCheck, verN0 = g_coVerN;
        put(page, pa, sizeof pa), put(hdr, &a, sizeof a), forget();
        static CoJob job;
        job = CoJob();
        wcscpy_s(job.a, page), wcscpy_s(job.b, hdr);
        job.id = 0xA, job.gen = 1, job.guid = g_clGuid, job.world = ClWorldHash(), job.stamp = ClStamp();
        CoRunCheck(&job);
        job.why = "stale verdict";
        g_coCheck = 1, g_coThread = (HANDLE)1, g_coVerN = 0, CoVerPut(&job);
        assert(!ClPageFile(0xA, 1, a.headerCrc, out) && !wcscmp(out, page));
        idle();
        // another write's page, cached good, header locked: the unread header is not a match
        put(page, pb, sizeof pb), put(hdr, &b, sizeof b), DeleteFileW(copy), DeleteFileW(chdr), forget();
        job = CoJob();
        wcscpy_s(job.a, page), wcscpy_s(job.b, hdr);
        job.id = 0xA, job.gen = 1, job.guid = g_clGuid, job.world = ClWorldHash(), job.stamp = ClStamp();
        CoRunCheck(&job);
        assert(!job.why);
        g_coVerN = 0, CoVerPut(&job);
        HANDLE hl = CreateFileW(hdr, GENERIC_READ, 0, NULL, OPEN_EXISTING, 0, NULL);
        assert(hl != INVALID_HANDLE_VALUE && ClPageFile(0xA, 1, a.headerCrc, out) == CL_COPY_BUSY);
        CloseHandle(hl), forget();
        idle();
        g_coThread = th0, g_coCheck = check0, g_coVerN = verN0;
    }
    {  // all nine .damaged names taken: the ninth is replaced, the page can still be written again
        wchar_t keep[MAX_PATH];
        for (int i = 1; i <= 9; i++) {
            _snwprintf_s(keep, MAX_PATH, _TRUNCATE, i == 1 ? L"%s.damaged" : L"%s.damaged%d", page, i);
            put(keep, pb, sizeof pb);
        }
        put(page, pa, sizeof pa);
        assert(ClKeepDamaged(page));
        DWORD kn = 0, ke = 0;
        u8* kp = ClReadAll(keep, &kn, &ke);
        assert(kp && kn == sizeof pa && !memcmp(kp, pa, kn));
        free(kp);
    }
    {  // no page-out while a copy job runs: a renewal of the lot's old page is still being written
        const bool live0 = g_clLive;
        g_clLive = true;
        InterlockedIncrement(&g_clCopyPending);
        assert(ClOutBeginImpl(0xA) == -8);
        InterlockedDecrement(&g_clCopyPending);
        g_clLive = live0;
    }
    wcscpy_s(g_clRoot, root0), strcpy_s(g_clWorld, world0), g_clGuid = guid0;
    forget(), RemoveTree(root);
}
// [Clouded] PageCopy, cases the mutants of clouded-pagecopy.inl asked for: the cap over every copy, a failed copy write tried
// again, verdicts per lot and generation, a new page's copy, a page header damaged in place, a locked page header, a copy not
// there yet, a copy locked for good, the orphan sweep with a bad lot
static void TestClPageCopyMore() {
    wchar_t tmp[MAX_PATH], dir[MAX_PATH], out[MAX_PATH], blk[MAX_PATH], badf[MAX_PATH];
    GetTempPathW(MAX_PATH, tmp), _snwprintf_s(dir, MAX_PATH, _TRUNCATE, L"%sts3n-pagecopy-test2", tmp), RemoveTree(dir), CreateDirectoryW(dir, NULL);
    u8 pkg[64];
    memset(pkg, 7, sizeof pkg);
    struct Set {
        wchar_t page[MAX_PATH], hdr[MAX_PATH], copy[MAX_PATH], chdr[MAX_PATH];
        ClPageHdr h;
        ClCopyJob j;
    };
    auto there = [](const wchar_t* f) { return GetFileAttributesW(f) != INVALID_FILE_ATTRIBUTES; };
    auto put = [&](const wchar_t* f, const void* d, DWORD n) { assert(ClWriteAll(f, d, n, true)); };
    auto make = [&](Set& s, ClU64 lot, DWORD gen) {
        _snwprintf_s(s.page, MAX_PATH, _TRUNCATE, L"%s\\page.%016I64x.%08lx.pkg", dir, lot, gen), _snwprintf_s(s.hdr, MAX_PATH, _TRUNCATE, L"%s.hdr", s.page);
        ClCopyName(s.page, s.copy), _snwprintf_s(s.chdr, MAX_PATH, _TRUNCATE, L"%s.hdr", s.copy);
        memset(&s.h, 0, sizeof s.h);
        s.h.lotId = lot, s.h.generation = gen, s.h.worldHash = 0xAB, s.h.gameGuid = 0x77, s.h.linkStamp = 5, s.h.pkgLength = sizeof pkg, s.h.pkgCrc = ClCrc32(pkg, sizeof pkg);
        ClHdrSeal(&s.h);
        s.j = ClCopyOf(s.page, lot, gen, 0x77, 0xAB, 5);
        put(s.page, pkg, sizeof pkg), put(s.hdr, &s.h, sizeof s.h), put(s.copy, pkg, sizeof pkg), put(s.chdr, &s.h, sizeof s.h);
    };
    auto use = [&](const Set& s, const char* why) { wcscpy_s(out, s.page); return ClPageOrCopy(why, s.j, out); };
    auto forget = [] { memset(g_clCopyDone, 0, sizeof g_clCopyDone); };
    auto rearm = [] { for (ClCopyDone& d : g_clCopyDone) d.retryAt = 0; };
    auto idle = [] { for (int i = 0; i < 500 && g_clCopyPending; i++) Sleep(10); assert(!g_clCopyPending); };
    static Set a, a2, b;
    make(a, 0xA, 1), make(a2, 0xA, 2), make(b, 0xB, 1);
    // the cap counts every copy in the folder, not the last one found
    int cn = 0;
    assert(ClCopyBytes(a.page, L"copy.*.pkg", &cn) == 3 * sizeof pkg && cn == 3);
    DeleteFileW(a.copy), DeleteFileW(a.chdr);
    g_clCopyCap = 150, assert(ClCopyMake(a.j) == -2 && !there(a.copy)), g_clCopyCap = 1024ull << 20;
    assert(ClCopyMake(a.j) == 1);
    // verdicts are per lot and generation: lot A gen 1's copy written off leaves lot B's and A gen 2's copies usable
    forget(), put(a.page, pkg, 10), put(a.copy, pkg, 10);
    assert(use(a, "bad") && !wcscmp(out, a.page));
    put(b.page, pkg, 10), put(a2.page, pkg, 10);
    assert(!use(b, "bad") && !wcscmp(out, b.copy));
    assert(!use(a2, "bad") && !wcscmp(out, a2.copy));
    idle(), assert(!ClPairCheck(b.page, b.j) && !ClPairCheck(a2.page, a2.j));
    put(a.page, pkg, sizeof pkg), put(a.copy, pkg, sizeof pkg);
    // a page just written posts its copy
    DeleteFileW(a.copy), DeleteFileW(a.chdr), forget();
    ClCopyNewPage(a.j), idle(), assert(!ClPairCheck(a.copy, a.j));
    // a copy write that failed (its .tmp name taken by a folder) is tried again at the next good check
    _snwprintf_s(blk, MAX_PATH, _TRUNCATE, L"%s.tmp", a.copy);
    DeleteFileW(a.copy), DeleteFileW(a.chdr), CreateDirectoryW(blk, NULL), forget();
    assert(!use(a, NULL)), idle(), assert(!there(a.copy));
    RemoveDirectoryW(blk), assert(!use(a, NULL)), idle(), assert(!ClPairCheck(a.copy, a.j));
    // the page header damaged in place (64 bytes, its CRC wrong), the row's stamp known: the copy loads, page and header written again
    const ClCopyJob as = ClCopyOf(a.page, 0xA, 1, 0x77, 0xAB, 5, a.h.headerCrc);
    ClPageHdr rot = a.h;
    rot.objectCount ^= 1;
    put(a.hdr, &rot, sizeof rot), forget(), wcscpy_s(out, a.page);
    assert(!ClPageOrCopy("header crc", as, out) && !wcscmp(out, a.copy));
    idle(), assert(!ClPairCheck(a.page, a.j));
    // the page header locked (no stamp): the copy is asked for again, not written off, and loads once the header reads
    put(a.page, pkg, 10), forget();
    HANDLE hl = CreateFileW(a.hdr, GENERIC_READ, 0, NULL, OPEN_EXISTING, 0, NULL);
    assert(hl != INVALID_HANDLE_VALUE && use(a, "bad") == CL_COPY_BUSY);
    CloseHandle(hl), rearm(), assert(!use(a, "bad") && !wcscmp(out, a.copy));
    idle(), assert(!ClPairCheck(a.page, a.j));
    // a copy not there yet (its job still queued) is read again after the retry window, not written off
    put(a.page, pkg, 10), DeleteFileW(a.copy), DeleteFileW(a.chdr), forget();
    const char* w = use(a, "bad");
    assert(w && w != CL_COPY_BUSY && !wcscmp(out, a.page));
    put(a.copy, pkg, sizeof pkg), put(a.chdr, &a.h, sizeof a.h), rearm();
    assert(!use(a, "bad") && !wcscmp(out, a.copy));
    idle(), assert(!ClPairCheck(a.page, a.j));
    // a copy whose .pkg is there and .hdr is not (between the two renames of a copy write) is not there yet either
    put(a.page, pkg, 10), DeleteFileW(a.chdr), forget();
    w = use(a, "bad"), assert(w && w != CL_COPY_BUSY && !wcscmp(out, a.page));
    put(a.chdr, &a.h, sizeof a.h), rearm();
    assert(!use(a, "bad") && !wcscmp(out, a.copy));
    idle(), assert(!ClPairCheck(a.page, a.j));
    // a copy locked for good: asked for again CL_COPY_BUSY_MAX - 1 times, then the page's own verdict stands
    put(a.page, pkg, 10), forget();
    HANDLE cl = CreateFileW(a.copy, GENERIC_READ, 0, NULL, OPEN_EXISTING, 0, NULL);
    assert(cl != INVALID_HANDLE_VALUE);
    // the count is the lot's own: 64 other lots checked between two tries do not start it again
    ClU64 other = 0x1000;
    for (int i = 1; i < CL_COPY_BUSY_MAX; i++) {
        rearm(), assert(use(a, "bad") == CL_COPY_BUSY);
        bool fresh;
        for (int k = 0; k < 64; k++) ClCopySeen(ClCopyOf(a.page, other++, 1, 0x77, 0xAB, 5), &fresh);
    }
    rearm(), w = use(a, "bad"), assert(w && w != CL_COPY_BUSY && !wcscmp(out, a.page));
    CloseHandle(cl), put(a.page, pkg, sizeof pkg);
    // orphan sweep: a bad lot's copy stays though its page is gone; once the mark is cleared, copy and header both go
    _snwprintf_s(badf, MAX_PATH, _TRUNCATE, L"%s\\bad.txt", dir);
    put(badf, "000000000000000a\n", 17), DeleteFileW(a.page), DeleteFileW(a.hdr);
    DWORD hs = 0;
    g_clBadLost = false, ClPruneRun(dir, NULL, 0, true, &hs), assert(there(a.copy) && there(a.chdr));
    DeleteFileW(badf), ClPruneRun(dir, NULL, 0, true, &hs), assert(!there(a.copy) && !there(a.chdr));
    forget();
    RemoveTree(dir);
    printf("clouded page copy more ok\n");
}
// another process stands in: holds `path` with `share` for `ms`
struct TestHold { HANDLE h; DWORD ms; };
static DWORD WINAPI TestHoldFor(void* p) { TestHold* t = (TestHold*)p; Sleep(t->ms), CloseHandle(t->h); return 0; }
static HANDLE TestHoldFile(TestHold* t, const wchar_t* path, DWORD share, DWORD ms) {
    t->h = CreateFileW(path, GENERIC_READ, share, NULL, OPEN_EXISTING, 0, NULL), t->ms = ms;
    assert(t->h != INVALID_HANDLE_VALUE);
    return CreateThread(NULL, 0, TestHoldFor, t, 0, NULL);
}
// a short lock loses no write and no load read; a lasting one keeps the old file and reports its code
static void TestClHeld() {
    wchar_t dir[MAX_PATH], f[MAX_PATH], tmp[MAX_PATH];
    GetTempPathW(MAX_PATH, dir);
    _snwprintf_s(f, MAX_PATH, _TRUNCATE, L"%sts3n-held-%lu", dir, GetCurrentProcessId());
    _snwprintf_s(tmp, MAX_PATH, _TRUNCATE, L"%s.tmp", f);
    DWORD n = 0;
    g_heldSpent = 0;
    assert(ClWriteAll(f, "old", 3, true));
    TestHold t;
    HANDLE th = TestHoldFile(&t, f, FILE_SHARE_READ, 60);  // a scanner: reads, forbids rename over
    assert(ClWriteAll(f, "new1", 4, true));
    WaitForSingleObject(th, INFINITE), CloseHandle(th);
    th = TestHoldFile(&t, f, 0, 60);
    u8* p = ClReadHeld(f, &n);
    assert(p && n == 4 && !memcmp(p, "new1", 4));
    free(p), WaitForSingleObject(th, INFINITE), CloseHandle(th);
    const HANDLE z = CreateFileW(f, GENERIC_READ, FILE_SHARE_READ, NULL, OPEN_EXISTING, 0, NULL);
    assert(z != INVALID_HANDLE_VALUE);
    assert(!ClWriteAll(f, "no", 2, true));
    const DWORD e = GetLastError();
    assert(e == ERROR_ACCESS_DENIED || e == ERROR_SHARING_VIOLATION);
    assert(GetFileAttributesW(tmp) == INVALID_FILE_ATTRIBUTES);
    CloseHandle(z);
    p = ClReadHeld(f, &n);
    assert(p && n == 4 && !memcmp(p, "new1", 4));
    free(p);
    // many held files: the waits stop at the window's total
    const HANDLE y = CreateFileW(f, GENERIC_READ, FILE_SHARE_READ, NULL, OPEN_EXISTING, 0, NULL);
    assert(y != INVALID_HANDLE_VALUE);
    g_heldSpent = 0, g_heldFrom = GetTickCount64();
    const ULONGLONG from = GetTickCount64();
    for (int i = 0; i < 20; i++) assert(!ClWriteAll(f, "no", 2, true));
    assert(GetTickCount64() - from < 2500);  // 40 waits, not 160 (4 s and more)
    CloseHandle(y), DeleteFileW(f);
    g_heldSpent = 0;
}
static void TestClouded() {
    TestClHeld();
    TestClRwh();
    TestClSource();
    TestClSliced();  // docs/384 §13, docs/370 §113
    {  // a temp page not read back is a retry, not a bad package
        wchar_t self[MAX_PATH];
        GetModuleFileNameW(NULL, self, MAX_PATH);
        assert(ClOutReadRc(NULL, ERROR_READ_FAULT, self) == -29 && !ClOutReadRc(NULL, 0, self) && !ClOutReadRc((const u8*)"", ERROR_READ_FAULT, self));
    }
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
        const char* pv = "# 1 2\nk 1\ns 7 a1\np 10 20 19 1 ab\ne 1\n";  // player list: game / mod build and row count
        assert(RkPlayerList(pk, strlen(pk), 0x10, 0x20, 19, 2, 0) == 0 && RkPlayerList(pv, strlen(pv), 0x10, 0x20, 19, 1, 0xAB) == 1);
        assert(RkPlayerList(pv, strlen(pv), 0x11, 0x20, 19, 1, 0xAB) == -1 && RkPlayerList(pv, strlen(pv), 0x10, 0x20, 20, 1, 0xAB) == -1 && RkPlayerList(pv, strlen(pv), 0x10, 0x20, 19, 0, 0xAB) == -1);
        assert(RkPlayerList(pv, strlen(pv) - 4, 0x10, 0x20, 19, 1, 0xAB) == -1);  // half written: no "e" line
        // gates: none reported this session, another ts3fixes build, or an old 4-field list: nothing is skipped
        const char* p4 = "p 10 20 19 1\ne 1\n";
        assert(RkPlayerList(pv, strlen(pv), 0x10, 0x20, 19, 1, 0) == -1 && RkPlayerList(pv, strlen(pv), 0x10, 0x20, 19, 1, 0xAD) == -1);
        assert(RkPlayerList(p4, strlen(p4), 0x10, 0x20, 19, 1, 0xAB) == -1 && RkPlayerList(p4, strlen(p4), 0x10, 0x20, 19, 1, 0) == -1);
        assert(RkGatesMsg(0xAB) == 1 && g_rkGates == 0xAB);
        g_rkSkipped = 1;  // a skip load's count does not reach the next world's dead scan
        RkQuit();
        assert(!g_rkSkipped);
        assert(g_rkGates == 0xAB && RkGatesMsg(0) == 1 && !g_rkGates);
        assert(RkHas(pkl, 2, 9, 0xB1) && !RkHas(pkl, 2, 9, 0xA1) && RkDrop(pkl, 2, 7, 0xA1) == 1 && pkl[0].obj == 0xB1 && RkDrop(pkl, 1, 7, 0xA1) == 1);
        memcpy(g_rkRow, rr, sizeof rr), g_rkRowN = 3;
        assert(RkFind(7, 0xA2) == &g_rkRow[1] && !RkFind(9, 0xA2) && RkLotRows(7) == 2 && RkLotRows(8) == 0);
        const RkKey bk[3] = {{7, 0xA1}, {7, 0xA2}, {9, 0xA2}};  // last has no row
        assert(RkKeyBytes(bk, 3) == 52 && RkKeyBytes(bk, 1) == 40 && RkKeyBytes(bk, 0) == 0);
        g_rkRowN = 0;
    }
    // recskip reconcile / save check (docs/handoff/clouding-save-root-cause-1220.md 6.1): an orphan row is added once, a vanilla-dead row never,
    // a row that died after the reconcile (play) never counts as short, a dead row of a lot never reconciled does
    {
        static RkRow r4[4] = {{7, 0xA1, 1, 100, 8}, {7, 0xA2, 2, 108, 8}, {7, 0xA3, 3, 116, 8}, {7, 0xA4, 4, 124, 8}};
        static bool tl[4];
        const RkLiveFn fn = [](ClU64, ClU64 o) { return tl[o - 0xA1]; };
        memcpy(g_rkRow, r4, sizeof r4), g_rkRowN = 4, g_rkGen++;
        memset(g_rkRowSt, 0, sizeof g_rkRowSt), g_rkRecLotN = 0, g_rkOutN = 0, g_rkDeadN = 0, g_rkDeadOk = false, g_rkOrphans = 0, g_rkSkipped = 0;
        tl[0] = tl[3] = true, tl[1] = tl[2] = false;
        assert(RkReconcileLot(7, fn) == -2 && g_rkRecLotN == 0 && g_rkOutN == 0);  // no vanilla-dead list: nothing is judged
        g_rkSkipped = 1;
        assert(RkDeadScan(fn) == -1);  // a skip load cannot measure vanilla
        g_rkSkipped = 0;
        assert(RkDeadScan(fn) == 2 && g_rkDeadN == 2);  // A2, A3 dead in the vanilla load
        tl[3] = false;
        assert(RkDeadScan(fn) == 3 && g_rkDeadN == 3 && g_rkDead[2].obj == 0xA4);  // the last row is scanned too
        tl[3] = true;
        {  // dead list cap: RK_DEAD dead rows fit, one more is -2 and not ok
            const RkLiveFn none = [](ClU64, ClU64) { return false; };
            g_rkRowN = RK_DEAD, g_rkDeadOk = true;
            assert(RkDeadScan(none) == RK_DEAD && g_rkDeadOk);
            g_rkRowN = RK_DEAD + 1;
            assert(RkDeadScan(none) == -2 && !g_rkDeadOk);
            memcpy(g_rkRow, r4, sizeof r4), g_rkRowN = 4;
        }
        g_rkDeadN = 1, g_rkDead[0].lot = 7, g_rkDead[0].obj = 0xA3, g_rkDeadOk = true;  // only A3 is vanilla-dead
        assert(RkReconcileLot(7, fn) == 1 && g_rkOutN == 1 && RkHas(g_rkOut, 1, 7, 0xA2) && !RkHas(g_rkOut, 1, 7, 0xA3) && g_rkOrphans == 1);
        assert((g_rkRowSt[0] & 1) && (g_rkRowSt[3] & 1) && !(g_rkRowSt[1] & 1));
        assert(RkReconcileLot(7, fn) == -1 && g_rkOutN == 1 && g_rkOrphans == 1);  // once per lot
        ClU64 first[2] = {0, 0};
        int lv = 0;
        assert(RkShortLot(7, fn, first, 2, &lv) == 1 && first[0] == 0xA2 && lv == 2);  // the orphan is still out: short until paged in
        g_rkOutN = RkDrop(g_rkOut, g_rkOutN, 7, 0xA2), tl[1] = true, RkMarkLive(RkFind(7, 0xA2));  // page-in created it
        assert(RkShortLot(7, fn, first, 2, &lv) == 0 && lv == 3);
        tl[0] = false;  // play deleted A1 after the reconcile
        assert(RkShortLot(7, fn, first, 2, &lv) == 0 && lv == 2);
        memset(g_rkRowSt, 0, sizeof g_rkRowSt);  // a lot never reconciled: the dead row is lost
        assert(RkShortLot(7, fn, first, 2, &lv) == 1 && first[0] == 0xA1);
        g_rkShortN = 0;
        bool allShort = true;
        for (int q = 0; q < 100; q++) allShort &= RkAddShort(0x1000 + q);  // more than 64 short lots all reach the guard list
        assert(allShort && g_rkShortN == 100 && g_rkShortLot[0] == 0x1000 && g_rkShortLot[99] == 0x1063);
        g_rkShortN = RK_LOTS;
        assert(!RkAddShort(1) && g_rkShortN == RK_LOTS);  // the list ends only at the lot table's own size
        // S3: a lot whose page-in failed is short without a vanilla-dead list too, once per lot; the judged one is not listed twice
        g_rkRowN = 0, g_rkRecLotN = 0, g_rkPickN = 0, g_rkDeadOk = false, g_rkOutN = 3;
        g_rkOut[0].lot = g_rkOut[1].lot = 7, g_rkOut[0].obj = 0xA1, g_rkOut[1].obj = 0xA2, g_rkOut[2].lot = 9, g_rkOut[2].obj = 0xB1;
        assert(RkSaveCheckAll(fn) == 2 && g_rkShortLot[0] == 7 && g_rkShortLot[1] == 9);
        g_rkRowN = 4, tl[1] = false, g_rkRecLotN = 1, g_rkRecLot[0] = 7;
        assert(RkSaveCheckAll(fn) == 2 && g_rkShortLot[0] == 7 && g_rkShortLot[1] == 9);
        g_rkOutN = 0, g_rkRecLotN = 0;
        {   // one lot's failed page-in does not leave the other lots out of the save
            g_rkPageInFn = [](ClU64 lot, const ClU64*, int) -> int {
                if (lot == 7) return -5;
                int n = 0;
                for (int i = 0; i < g_rkOutN; i++)
                    if (g_rkOut[i].lot != lot) g_rkOut[n++] = g_rkOut[i];
                g_rkOutN = n;
                return 1;
            };
            g_rkOutN = 3, g_rkOut[0].lot = 7, g_rkOut[1].lot = 8, g_rkOut[2].lot = 9;
            RkPageAllOut();
            assert(g_rkOutN == 1 && g_rkOut[0].lot == 7 && !g_rkSaving);
            g_rkOutN = 0, g_rkPageInFn = RkPageInImpl;
        }
        {   // a check that found records missing does not stand for the next save: the save it judged may be refused
            const bool on0 = g_rkOn;
            const wchar_t c0 = g_rkFor[0];
            g_rkPageInFn = [](ClU64, const ClU64*, int) -> int { return -5; };
            g_rkOn = true, g_rkFor[0] = L'x', g_rkOutN = 1, g_rkOut[0].lot = 7;
            assert(RkSaveCheckImpl() >= 0 && !g_rkChecked);
            g_rkOn = on0, g_rkFor[0] = c0, g_rkOutN = 0, g_rkShortN = 0, g_rkPageFail = false, g_rkPageInFn = RkPageInImpl;
        }
        {   // one safety copy per save and missing set
            g_rkOutN = 1, g_rkOut[0].lot = 7, g_rkOut[0].obj = 0xA1, g_rkShortN = 0, RkAddShort(7, 1);
            auto save = [] { g_rkUnsafe = true; return RkSaveBackstop(false); };
            assert(save() == 1 && save() == 1);  // no copy made yet (it may fail): asked again
            RkCopied();
            assert(save() == 0 && !g_rkUnsafe);
            g_rkOut[0].obj = 0xA2;
            assert(save() == 1);
            g_rkOut[0].obj = 0xA1, g_rkShortMiss[0] = 2;
            assert(save() == 1);
            g_rkShortMiss[0] = 1, g_swNhd[0] = L'y';
            assert(save() == 1);
            g_swNhd[0] = 0, g_rkOutN = 0;
            assert(save() == 0);  // less missing is nothing new
            g_rkOutN = 1;
            assert(save() == 0 && RkSaveBackstop(false) == 0);  // then a complete save
            assert(save() == 1);  // the same records missing again: copied again
            g_rkOutN = 0;
            g_rkCopied.made = false, g_rkShortN = 0;
        }
        {   // a failed read does not delete the index (own folder: a build machine has no game user folder)
            wchar_t ix[MAX_PATH], rkTmp[MAX_PATH], rkWas[MAX_PATH];
            GetTempPathW(MAX_PATH, rkTmp), wcscat_s(rkTmp, L"ts3n-rkindex-test\\"), RemoveTree(rkTmp), CreateDirectoryW(rkTmp, NULL);
            wcscpy_s(rkWas, g_clRoot), wcscpy_s(g_clRoot, rkTmp);
            assert(RkPath(L"Z:\\w.world", L"index", 1, ix) && ClWriteAll(ix, "x", 1));
            g_clReadAlloc = [](size_t) -> void* { return NULL; };
            RkLoadIndex(L"Z:\\w.world");
            g_clReadAlloc = malloc;
            assert(GetFileAttributesW(ix) != INVALID_FILE_ATTRIBUTES);
            RkLoadIndex(L"Z:\\w.world");  // read now: not this world's index, gone
            assert(GetFileAttributesW(ix) == INVALID_FILE_ATTRIBUTES);
            wcscpy_s(g_clRoot, rkWas), RemoveTree(rkTmp);
        }
        assert(RkSaveCheckAll(fn) == 0);
        g_rkSaveLotN = 0, g_rkSaveShort = 0;
        g_rkRowN = 0, g_rkRecLotN = 0, g_rkDeadN = 0, g_rkDeadOk = false, g_rkOrphans = 0, g_rkGen++;
        const char* ck = "# 1234 5678\nk 2\ns 7 a1\nd 7 a3\n";
        bool cl = false;
        static RkKey ck2[4];
        assert(RkParsePick(ck, strlen(ck), 0x1234, 0x5678, ck2, 4, &cl) == 1 && cl && RkParseTagged(ck, strlen(ck), 0x1234, 0x5678, 'd', ck2, 4, NULL) == 1 && ck2[0].obj == 0xA3);
        const char* ck1 = "# 1234 5678\nk 1\ns 7 a1\n";  // written by an older pair: not closed, so RkLoadPick erases it
        cl = false;
        assert(RkParsePick(ck1, strlen(ck1), 0x1234, 0x5678, ck2, 4, &cl) == 1 && !cl);
        const bool on0 = g_rkOn, closed0 = g_rkClosed;
        g_rkOn = true;
        assert(RkIcPick(11, 0, 0, 0, 0) == 1 && !g_rkClosed);  // an older ts3fixes declares nothing
        assert(RkIcPick(11, 0, 0, 20, 0) == 1 && g_rkClosed);
        {  // a skipped record is counted, its bytes added, and it is out once
            const LONG sk0 = g_rkSkipped, by0 = g_rkSkippedBytes;
            const int out0 = g_rkOutN, lots0 = g_rkSkipLotN;
            const ClU64 lot0 = g_rkLot;
            g_rkLot = 7, g_rkOutN = 0;
            RkNoteSkipped(0xA1, 100), RkNoteSkipped(0xA2, 50);
            assert(g_rkSkipped == sk0 + 2 && g_rkSkippedBytes == by0 + 150 && g_rkOutN == 2 && RkIcStat(10) == by0 + 150);
            g_rkSkipped = sk0, g_rkSkippedBytes = by0, g_rkOutN = out0, g_rkSkipLotN = lots0, g_rkLot = lot0;
        }
        {  // ops 17 / 18: records out per lot; a page-in that cannot run is a failure, never "complete"
            const int out0 = g_rkOutN, pick0 = g_rkPickN;
            const bool player0 = g_rkPlayer;
            const wchar_t for0 = g_rkFor[0];
            g_rkOn = true, g_rkPlayer = false, g_rkPickN = 0, g_rkFor[0] = 0;
            g_rkOutN = 3, g_rkOut[0].lot = 7, g_rkOut[0].obj = 1, g_rkOut[1].lot = 8, g_rkOut[1].obj = 2, g_rkOut[2].lot = 7, g_rkOut[2].obj = 3;
            assert(RkIcPick(18, 7, 0, 0, 0) == 2 && RkIcPick(18, 8, 0, 0, 0) == 1 && RkIcPick(18, 9, 0, 0, 0) == 0 && RkIcPick(18, 0, 0, 0, 0) == 3);
            assert(RkIcPick(17, 9, 0, 0, 0) == 0);  // nothing out on this lot: complete
            assert(RkIcPick(17, 7, 0, 0, 0) == -1 && RkIcPick(17, 0, 0, 0, 0) == -1 && g_rkOutN == 3);  // no world file
            g_rkOutN = out0, g_rkPickN = pick0, g_rkPlayer = player0, g_rkFor[0] = for0;
        }
        g_rkOn = on0, g_rkClosed = closed0;
        cl = false;
        assert(RkParsePick(ck + 12, strlen(ck + 12), 0x1234, 0x5678, ck2, 4, &cl) == -1 && !cl);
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
    {  // a list cut at a line end is refused; v0.3.7 reads the header as a C string: same path, no count
        const char* e1 = (const char*)memchr(buf, '\n', (size_t)k);
        const char* e2 = (const char*)memchr(e1 + 1, '\n', (size_t)(buf + k - e1 - 1));
        assert(ClParse(buf, (size_t)(e1 + 1 - buf), &gid, &t, &s, &tm, src, back, 4) == -1);
        assert(ClParse(buf, (size_t)(e2 + 1 - buf), &gid, &t, &s, &tm, src, back, 4) == -1);
        assert(!strcmp(strstr(buf, "src="), "src=C:\\G\\Sunset Valley.world"));
    }
    {  // byte for byte what v0.3.7's ClFormat writes: still loads
        const char old[] = "clouded-born 1 guid=0000000000000077 ticks=00000000000000a0 size=3 time=0000000000000004 src=C:\\w.world\n"
                           "00000000004f3a21 12 0000abcd 340 0 0\n0000000000000099 3 00000001 5 8388608 0 00000002\n";
        assert(ClParse(old, sizeof old - 1, &gid, &t, &s, &tm, src, back, 4) == 2 && !wcscmp(src, L"C:\\w.world") && back[1].gen == 2);
        assert(ClParse(old, (size_t)(strchr(old, '\n') + 1 - old), &gid, &t, &s, &tm, src, back, 4) == 0);
    }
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
    assert(!ClNameTicks(L"born.00000a1b2c3d4e5f.pending", &nt) && ClNameTicks(L"born.00000a1b2c3d4e5f.pending", &nt, true) && nt == 0xA1B2C3D4E5Full && ClNameTicks(L"born.00000a1b2c3d4e5f.txt", &nt, true));
    assert(!ClNameTicks(L"born.00000a1b2c3d4e5f.pending.tmp", &nt, true) && !ClNameTicks(L"born.1.pending", &nt, true));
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
    {  // a page EA's save context reports as failed: -21, its file gone, no row; the flag set: file and result as before
        wchar_t pg[MAX_PATH];
        GetTempPathW(MAX_PATH, pg), wcscat_s(pg, L"ts3n-clctx-test.tmp");
        const int set0 = g_clSetN;
        const DWORD gen0 = g_clGen;
        for (DWORD r = 0; r < 2; r++) {  // EA's return value never decides
            assert(ClWriteAll(pg, "page", 4) && ClOutCtx(1, 0x99, pg, r) == 0 && GetFileAttributesW(pg) != INVALID_FILE_ATTRIBUTES);
            assert(ClOutCtx(0, 0x99, pg, r) == -21 && GetFileAttributesW(pg) == INVALID_FILE_ATTRIBUTES);
        }
        assert(g_clSetN == set0 && g_clGen == gen0);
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
    ctx[0x42] = 1, g_clOpenNhd[0] = 0, assert(ClWhy(W, L, S, &id, s2, &dfr) == 4 && !wcscmp(g_clLoadNhd, npath) && !wcscmp(g_clOpenNhd, npath)), ctx[0x42] = 0;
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
        wchar_t left[MAX_PATH];
        assert(ClSnapPath(left) && ClWriteAll(left, "old", 3));  // a leftover copy goes even when this load gets none
        g_clDefSize++, ClSnapTake(), assert(GetFileAttributesW(left) == INVALID_FILE_ATTRIBUTES && !g_clSnap[0] && !wcscmp(g_clDefFrom, nsrc)), g_clDefSize--;  // the .nhd changed: no copy, original pinned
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
            // short-lot repair: 0 rows count as whole only when records were skipped and the bind pass ran
            const int beside = g_clBesideN;
            g_clBesideN = 2, g_clBindRan = true;
            assert(ClLoadNowRc(0, 40, 0, 0) == 0 && ClLoadNowRc(0, 40, 0, 5) == -24);
            g_clBindRan = false;
            assert(ClLoadNowRc(0, 40, 0, 0) == -24);
            g_clBesideN = 0, g_clBindRan = true;
            assert(ClLoadNowRc(0, 40, 0, 0) == -24);
            g_clBesideN = beside, g_clBindRan = false;
            // a destroyed object whose handle is still held makes the page-in wait; a live one never does
            ClBindOps ho = {};
            ho.held = [](DWORD lo, DWORD) { return lo != 1; };
            ho.find = [](DWORD lo, DWORD) -> DWORD { return lo == 2 ? 100u : 0u; };
            const ClU64 hids[3] = {1, 2, 3};
            assert(ClHandleLeft(hids, 2, &ho) == 0 && ClHandleLeft(hids, 3, &ho) == 3);
            static int bb, bn;
            const auto one0 = g_clLoadNowOne;
            g_clLoadNowOne = [](ClU64) { g_clBoundB = bb, g_clBoundW = bn; return 0; };
            for (int i = 0; i < 2; i++) {  // 0 of 0, then 3 of 4
                bb = i * 3, bn = i * 4, g_clSet[0] = row, g_clSet[0].defer = CL_SLDEF, g_clSetN = 1, g_clDefN = 1;
                assert(ClLoadNowImpl() == 1 && g_clSetN == 1 && g_clDefN == 1);
            }
            // a lot is judged by its own binds, not by those of the lot before (sv-mbx-guid 12-14: the first lot read 0 of 0)
            for (int i = 0; i < 2; i++) {  // before 0 of 0, own 2 of 2: in; before 2 of 2, own 0 of 0: refused
                bb = bn = i ? 0 : 2, g_clBoundB = g_clBoundW = 2 - bb, g_clSet[0] = row, g_clSet[0].defer = CL_SLDEF, g_clSetN = 1, g_clDefN = 1;
                assert(ClLoadNowImpl() == i);
            }
            g_clLoadNowOne = one0, g_clSetN = g_clDefN = 0, g_clBoundB = g_clBoundW = 0;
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
                dp.lot = L, dp.def = true, g_clSet[0] = row, g_clSet[0].defer = CL_SLDEF, g_clSetN = 1, g_clBoundB = g_clBoundW = 1;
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
                {   // every object is there, one saved script is not: out, the row stays, no second load; one call and sliced both end here
                    onLot({a, b}), g_clBoundB = 3, g_clBoundW = 4, g_clDefN = 1;
                    assert(ClPageInEnd(lotId, dp, 0, 1, 0) == -20 && g_clSet[0].defer == CL_SLDEF);  // a failed load keeps its own result
                    assert(ClPageInEnd(lotId, dp, 1, 1, 0) == -24 && (g_clSet[0].defer & CL_UNBOUND));
                    ClPrep again = {};
                    const auto live = g_clLive;
                    g_clLive = 1, g_clReq = 0;
                    assert(ClPageInPrep(lotId, again) == -24 && !g_clReq);
                    assert(ClExportPageIn((DWORD)lotId, (DWORD)(lotId >> 32)) == -24);  // the caller is told
                    assert(ClSlBeginImpl(lotId, 1000) == -24 && !g_clInPageIn);
                    g_clLive = live;
                    assert(ClDoneImpl(lotId, -24, 1) == 2 && g_clSetN == 1 && g_clDefN == 1 && (g_clSet[0].defer & CL_SLDEF));
                    g_clSet[0].defer = CL_SLDEF, g_clBoundB = 4, assert(ClPageInEnd(lotId, dp, 1, 1, 0) == 0 && g_clSet[0].defer == CL_SLDEF);
                    g_clBoundB = 3, dp.def = false, g_clSet[0].count = 2, assert(ClPageInEnd(lotId, dp, 1, 1, 0) == 0), dp.def = true;  // a page row binds nothing here
                    g_clBoundB = g_clBoundW = 1, g_clDefN = 0;
                }
                g_clDefCnt[0] = -1, g_clSet[0].count = 2, assert(ClPageInEnd(lotId, dp, 1, 1, 0) == 0);  // no id line: the row's count, as before
                g_clSet[0].count = 3, assert(ClPageInEnd(lotId, dp, 1, 1, 0) == -21), g_clDefCnt[0] = 2;
                dp.def = false, assert(ClPageInEnd(lotId, dp, 1, 1, 0) == -21), g_clSet[0].count = 2, assert(ClPageInEnd(lotId, dp, 1, 1, 0) == 0);  // a born row: its count
                CL_RD(L + 0x14) = o14, CL_RD(L + 0x18) = o18, ClLmDrop(), g_clSetN = 0, g_clBoundB = g_clBoundW = 0;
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
                const auto sb = g_saveBackupOrig;
                g_saveBackupOrig = [](void*, void*, const wchar_t*) -> DWORD { return 1; };
                const LONG mode0 = ts3native_counters.saveMode;
                const int tr0 = g_swTravel;
                QueryPerformanceFrequency(&g_qpf);
                ts3native_counters.saveMode = 0;
                g_saveInfoOrig = [](void*, void*, u8* info, int, int) -> DWORD { if (to) wcscpy_s((wchar_t*)(info + kInfoNhdPath), 520, to); return infoR; };
                g_saveGameOrig = [](void*, void*, void* d, int travelSave, int) -> DWORD {
                    assert(d == desc);
                    memset(pg, 0, 0x1000);
                    const DWORD ir = skipInfo ? 0 : SaveInfoHook(NULL, NULL, pg, 0, travelSave);
                    // as the game (0xAB1338): the backup step runs before the copy when the target has a .nhd; its 0 ends the save, target untouched
                    const bool go = ir != SW_KEEP_REFUSED && (!to || (travelSave & 0xFF) || GetFileAttributesW(to) == INVALID_FILE_ATTRIBUTES || (SaveBackupHook(NULL, NULL, L"t") & 0xFF));
                    wchar_t up[MAX_PATH] = L"";
                    if (put && to && go) WCpy(up, to), CutLast(up), CreateDirectoryW(up, NULL);  // a save set aside left no folder: the game makes it
                    if (put && to && go) assert(ClWriteAll(to, put, (DWORD)strlen(put)));
                    memset(pg, 0, 0x1000);
                    return gameR;
                };
                wchar_t as[MAX_PATH], fresh[MAX_PATH];
                _snwprintf_s(as, MAX_PATH, _TRUNCATE, L"%sas.sims3\\as_0x1.nhd", tmp), _snwprintf_s(fresh, MAX_PATH, _TRUNCATE, L"%sfresh.sims3\\fresh_0x1.nhd", tmp);
                for (const wchar_t* d : {L"%sas.sims3", L"%sfresh.sims3"}) { wchar_t fd[MAX_PATH]; _snwprintf_s(fd, MAX_PATH, _TRUNCATE, d, tmp); CreateDirectoryW(fd, NULL); }  // save folders with no .nhd yet (docs/12392)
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
                    copies(), RemoveTree(sv), assert(CreateDirectoryW(sv, NULL) && ClWriteAll(kn, "old save", 8));   // copies(): leftovers of an aborted run
                    const LONG ready0 = ts3native_counters.saveReady;
                    ts3native_counters.saveReady = 0, assert(SwKeep(true) == 0 && !g_swKeepArm);  // no save hooks: nothing can be armed
                    ts3native_counters.saveReady = 1, to = kn, put = "new save";
                    const DWORD site0 = g_swInfoSite;
                    u8 call[5] = {0xE8};
                    auto aim = [&](DWORD to_) { *(DWORD*)(call + 1) = to_ - ((DWORD)(uintptr_t)call + 5); };
                    g_swInfoSite = (DWORD)(uintptr_t)call;
                    aim((DWORD)(uintptr_t)SaveInfoHook + 16);  // another mod took the info call over: nothing is armed, before any write
                    assert(SwKeep(true, 1) == 0 && SwKeep(true, 2) == 0 && !g_swKeepArm);
                    aim((DWORD)(uintptr_t)SaveInfoHook), call[0] = 0xE9;  // no call there any more
                    assert(SwKeep(true) == 0 && !g_swKeepArm);
                    call[0] = 0xE8;
                    g_swKeepRes = 0;  // earlier tests of this run leave theirs
                    save(0, 0), assert(copies() == 0 && SwKeep(false) == 0);  // not armed: no copy
                    assert(ClWriteAll(kn, "old save", 8) && SwKeep(true) == 1 && g_swKeepArm);
                    save(0, 0), assert(SwKeep(false) == 1 && !g_swKeepArm && copies() == 1);  // the old save, taken before the write
                    assert(ClWriteAll(kn, "old save", 8)), save(0, 0), assert(copies() == 0);  // armed for one save only
                    {   // a travel save's info step holds the working file, not the save: without the name ts3fixes gives, -1 and no copy
                        assert(ClWriteAll(kn, "old save", 8)), SwKeep(true), save(1, 0), assert(SwKeep(false) == -1 && !g_swKeepArm && copies() == 0);
                        wchar_t sd[MAX_PATH], ts[MAX_PATH], tw[MAX_PATH], tp[MAX_PATH];
                        _snwprintf_s(sd, MAX_PATH, _TRUNCATE, L"%sSaves", tmp), _snwprintf_s(ts, MAX_PATH, _TRUNCATE, L"%s\\t\x00e9.sims3", sd);
                        _snwprintf_s(tw, MAX_PATH, _TRUNCATE, L"%s\\w.nhd", ts), _snwprintf_s(tp, MAX_PATH, _TRUNCATE, L"%s.keep-*", ts);
                        RemoveTree(sd), assert(CreateDirectoryW(sd, NULL) && CreateDirectoryW(ts, NULL) && ClWriteAll(tw, "old save", 8));
                        const SYSTEMTIME trt = {2026, 12, 2, 22, 1, 2, 3, 0};
                        for (const wchar_t* bad : {L"", L".sims3", L"gone.sims3", L"China.world", L"..\\Saves\\t\x00e9.sims3", L"x:y.sims3"})
                            wcscpy_s(g_swKeepName, bad), assert(SwKeepCopy(kn, trt, true) == -1);
                        wcscpy_s(g_swKeepName, L"t\x00e9.sims3"), assert(SwKeepCopy(kn, trt, true) == 1);
                        wchar_t got[MAX_PATH];
                        _snwprintf_s(got, MAX_PATH, _TRUNCATE, L"%s\\w.nhd", g_swKeepDst);
                        DWORD got_n = 0;
                        u8* q = ClReadAll(got, &got_n);
                        assert(wcsstr(g_swKeepDst, L"\\Saves\\") && q && got_n == 8 && !memcmp(q, "old save", 8)), free(q);
                        RemoveTree(g_swKeepDst);
                        {   // op 19, copy now: no save running; the user folder is above our ts3native folder
                            wchar_t root[MAX_PATH];
                            _snwprintf_s(root, MAX_PATH, _TRUNCATE, L"%sts3native\\lw\\clouded\\", tmp);
                            g_swKeepName[0] = 0, assert(SwKeepNow(root) == -1);  // no name given
                            wcscpy_s(g_swKeepName, L"t\x00e9.sims3"), assert(SwKeepNow(tmp) == -1);
                            assert(SwKeepNow(root) == 1 && !g_swKeepName[0] && wcsstr(g_swKeepDst, L"\\Saves\\"));
                            _snwprintf_s(got, MAX_PATH, _TRUNCATE, L"%s\\w.nhd", g_swKeepDst);
                            got_n = 0, q = ClReadAll(got, &got_n);  // read back: the copy holds the old save
                            assert(q && got_n == 8 && !memcmp(q, "old save", 8)), free(q), RemoveTree(g_swKeepDst);
                            {   // lo = 1: the save is set aside; a taken name is skipped, an open folder stays, no save of the name = 2
                                auto there = [](const wchar_t* p) { return GetFileAttributesW(p) != INVALID_FILE_ATTRIBUTES; };
                                wcscpy_s(g_swKeepName, L"gone.sims3"), assert(SwKeepNow(root, false) == 2);
                                wcscpy_s(g_swKeepName, L"gone.sims3"), assert(SwKeepNow(root, true) == 2);
                                wchar_t tn[MAX_PATH];
                                _snwprintf_s(tn, MAX_PATH, _TRUNCATE, L"%s\\now.nhd", ts);
                                HANDLE open_ = CreateFileW(tw, GENERIC_READ, FILE_SHARE_READ, NULL, OPEN_EXISTING, 0, NULL);
                                assert(open_ != INVALID_HANDLE_VALUE && SwKeepCopy(tn, trt, false, true) == -1 && there(tw)), CloseHandle(open_);
                                wchar_t first[MAX_PATH];
                                _snwprintf_s(first, MAX_PATH, _TRUNCATE, L"%s.keep-20261222-010203", ts);
                                assert(CreateDirectoryW(first, NULL) && SwKeepCopy(tn, trt, false, true) == 1 && !there(ts) && wcsstr(g_swKeepDst, L"-010203-2"));
                                assert(there(first));
                                assert(MoveFileExW(g_swKeepDst, ts, 0) && RemoveDirectoryW(first));
                                wcscpy_s(g_swKeepName, L"t\x00e9.sims3"), assert(SwKeepNow(root, true) == 1 && !g_swKeepName[0] && !there(ts));
                                _snwprintf_s(got, MAX_PATH, _TRUNCATE, L"%s\\w.nhd", g_swKeepDst);
                                got_n = 0, q = ClReadAll(got, &got_n);
                                assert(q && got_n == 8 && !memcmp(q, "old save", 8)), free(q), assert(MoveFileExW(g_swKeepDst, ts, 0));
                            }
                        }
                        {   // op 25 (docs/1071): the replaced save is renamed, not copied; temporary folders only
                            wchar_t root[MAX_PATH], ksrc[MAX_PATH], w[MAX_PATH], kept[MAX_PATH], was[MAX_PATH];
                            _snwprintf_s(root, MAX_PATH, _TRUNCATE, L"%sts3native\\lw\\clouded\\", tmp);
                            auto there = [](const wchar_t* p) { return GetFileAttributesW(p) != INVALID_FILE_ATTRIBUTES; };
                            auto holds = [](const wchar_t* dir) {
                                wchar_t f[MAX_PATH];
                                _snwprintf_s(f, MAX_PATH, _TRUNCATE, L"%s\\w.nhd", dir);
                                DWORD n = 0;
                                u8* d = ClReadAll(f, &n);
                                const bool ok = d && n == 8 && !memcmp(d, "old save", 8);
                                return free(d), ok;
                            };
                            auto make = [&](const wchar_t* name) {
                                wcscpy_s(g_swKeepName, name);
                                _snwprintf_s(ksrc, MAX_PATH, _TRUNCATE, L"%s\\%s", sd, name), _snwprintf_s(w, MAX_PATH, _TRUNCATE, L"%s\\w.nhd", ksrc);
                                assert(CreateDirectoryW(ksrc, NULL) && ClWriteAll(w, "old save", 8));
                            };
                            const wchar_t* const odd = L"My s\x00e4ve \x65e5.sims3";  // spaces and non-ASCII letters; through the op itself
                            make(odd), wcscpy_s(was, g_clRoot), wcscpy_s(g_clRoot, root);
                            assert(ClCarryImpl(25, 0) == 1 && !g_swKeepName[0] && !there(ksrc) && wcsstr(g_swKeepDst, L".sims3.keep-") && holds(g_swKeepDst));
                            wcscpy_s(g_clRoot, was), RemoveTree(g_swKeepDst);
                            wcscpy_s(g_swKeepName, L"gone.sims3"), g_swKeepDst[0] = 0;  // target missing: nothing made
                            assert(SwKeepNow(root, true) == 2 && !g_swKeepDst[0]);
                            make(L"busy.sims3");  // a file of the save is open: no rename, the full copy op 19 still works
                            HANDLE lk = CreateFileW(w, GENERIC_READ, FILE_SHARE_READ, NULL, OPEN_EXISTING, 0, NULL);
                            assert(lk != INVALID_HANDLE_VALUE && SwKeepNow(root, true) == -1 && holds(ksrc) && !there(g_swKeepDst));
                            wcscpy_s(g_swKeepName, L"busy.sims3");
                            assert(SwKeepNow(root) == 1 && holds(ksrc) && holds(g_swKeepDst)), CloseHandle(lk), RemoveTree(g_swKeepDst), RemoveTree(ksrc);
                            {   // a flush worker still holds a file of the save just written: the rename waits for it
                                make(L"flushing.sims3");
                                static HANDLE held;
                                held = CreateFileW(w, GENERIC_WRITE, FILE_SHARE_READ | FILE_SHARE_WRITE | FILE_SHARE_DELETE, NULL, OPEN_EXISTING, 0, NULL);
                                assert(held != INVALID_HANDLE_VALUE && !g_fj.thread);
                                g_fj.thread = CreateThread(NULL, 0, [](void*) -> DWORD { Sleep(200); CloseHandle(held); return 0; }, NULL, 0, NULL);
                                assert(g_fj.thread && SwKeepNow(root, true) == 1 && !g_fj.thread && !there(ksrc) && holds(g_swKeepDst)), RemoveTree(g_swKeepDst);
                            }
                            const SYSTEMTIME mt = {2026, 12, 2, 23, 4, 5, 6, 0};
                            make(L"twice.sims3");  // the .keep name is taken, even by a whole copy: the next one
                            assert(SwKeepCopy(kn, mt, true) == 1), wcscpy_s(kept, g_swKeepDst);
                            assert(SwKeepCopy(kn, mt, true, true) == 1 && EndsWithI(g_swKeepDst, L"-2") && !there(ksrc) && holds(kept) && holds(g_swKeepDst));
                            make(L"twice.sims3");
                            for (int i = 3; i <= 9; i++) {
                                wchar_t taken[MAX_PATH];
                                _snwprintf_s(taken, MAX_PATH, _TRUNCATE, L"%s.keep-20261223-040506-%d", ksrc, i);
                                assert(CreateDirectoryW(taken, NULL));
                            }
                            assert(SwKeepCopy(kn, mt, true, true) == -1 && holds(ksrc));  // every name of this second taken: the save stays
                            RemoveTree(ksrc);
                            wchar_t longName[MAX_PATH];  // the .keep name would pass MAX_PATH: refused, the save stays
                            const int len = 245 - (int)wcslen(sd) - 1;
                            assert(len > 10 && len < 255);
                            for (int i = 0; i < len; i++) longName[i] = L'a';
                            wcscpy_s(longName + len - 6, MAX_PATH - len + 6, L".sims3");
                            make(longName), g_swKeepDst[0] = 0;
                            assert(SwKeepNow(root, true) == -1 && holds(ksrc) && !g_swKeepDst[0]), RemoveTree(ksrc);
                        }
                        {   // ops 33-35: keep the file a write without a grave urn goes over, unless its note says no; temporary folders only
                            wchar_t root[MAX_PATH], usrc[MAX_PATH], w[MAX_PATH], note[MAX_PATH], nd[MAX_PATH], was[MAX_PATH], upat[MAX_PATH], name[MAX_PATH];
                            _snwprintf_s(root, MAX_PATH, _TRUNCATE, L"%sts3native\\lw\\clouded\\", tmp);
                            _snwprintf_s(nd, MAX_PATH, _TRUNCATE, L"%sts3native\\urnkeep", tmp);
                            auto names = [&](const wchar_t* n) {
                                wcscpy_s(name, n);
                                _snwprintf_s(usrc, MAX_PATH, _TRUNCATE, L"%s\\%s", sd, n), _snwprintf_s(w, MAX_PATH, _TRUNCATE, L"%s\\w.nhd", usrc);
                                _snwprintf_s(upat, MAX_PATH, _TRUNCATE, L"%s.keep-*", usrc), _snwprintf_s(note, MAX_PATH, _TRUNCATE, L"%s\\%s.txt", nd, n);
                            };
                            auto there = [](const wchar_t* p) { return GetFileAttributesW(p) != INVALID_FILE_ATTRIBUTES; };
                            auto kept = [&](bool remove) {  // the .keep folders of the save
                                WIN32_FIND_DATAW d;
                                HANDLE h = FindFirstFileW(upat, &d);
                                if (h == INVALID_HANDLE_VALUE) return 0;
                                int c = 0;
                                do {
                                    wchar_t p[MAX_PATH];
                                    _snwprintf_s(p, MAX_PATH, _TRUNCATE, L"%s\\%s", sd, d.cFileName);
                                    c++;
                                    if (remove) RemoveTree(p);
                                } while (FindNextFileW(h, &d));
                                FindClose(h);
                                return c;
                            };
                            auto miss = [](unsigned long long id) { assert(ClCarryImpl(33, id) == 1); };
                            auto urns = [&](unsigned long long a, unsigned long long b = 0) { miss(0); if (a) miss(a); if (b) miss(b); };
                            auto op = [&](int n, int how = 0) { wcscpy_s(g_swKeepName, name); return ClCarryImpl(n, how); };
                            auto write = [&](const char* s) { assert(ClWriteAll(w, s, (DWORD)strlen(s))); };
                            auto noteSize = [&] { DWORD n = 0; u8* p = ClReadAll(note, &n); const int r = p ? (int)n : -1; free(p); return r; };
                            wcscpy_s(was, g_clRoot), wcscpy_s(g_clRoot, root);
                            names(L"urn.sims3");
                            assert(CreateDirectoryW(usrc, NULL));
                            write("old save");
                            urns(0);
                            assert(op(34) == 0 && op(34, 1) == 0 && !kept(false) && !there(note));  // no urn missing, no note: never -1 on a save that is there
                            wchar_t up[MAX_PATH];
                            _snwprintf_s(up, MAX_PATH, _TRUNCATE, L"%sts3native", tmp);
                            RemoveTree(up), assert(!there(up));  // no ts3native folder yet: the first note makes both

                            urns(0), assert(op(34) == 0 && !kept(false) && !there(note));       // nothing missing, no note
                            urns(1), assert(op(34) == 1 && kept(false) == 1 && noteSize() == 16);  // no note: copy
                            write("new save 1"), assert(op(35) == 1 && noteSize() == 16);
                            urns(1), assert(op(34) == 0 && kept(false) == 1);                   // the same last holder: one keep file
                            write("new save 22"), assert(op(35) == 1);
                            urns(1), assert(op(34) == 0 && kept(false) == 1);
                            urns(1, 2), assert(op(34) == 1);                                    // a new urn
                            kept(true), assert(noteSize() == 24);
                            write("changed by another"), urns(1), assert(op(34) == 1);          // stale note
                            assert(kept(true) == 1);
                            assert(ClWriteAll(note, "junk", 4)), urns(0), assert(op(34) == 1);  // unreadable note: even with nothing missing
                            assert(kept(true) == 1);
                            DeleteFileW(note), urns(1), assert(op(34) == 1);                    // missing note
                            assert(kept(true) == 1);
                            urns(0), assert(op(35) == 1 && !there(note));                       // nothing missing: note removed

                            urns(1), assert(op(34, 2) == 0 && !kept(false) && noteSize() == 8);  // hold only
                            urns(0), assert(op(34) == 1);                                       // hold note, no missing urn: copy
                            assert(kept(true) == 1);

                            DeleteFileW(note);
                            HANDLE lk = CreateFileW(w, GENERIC_READ, 0, NULL, OPEN_EXISTING, 0, NULL);  // the copy cannot read it
                            assert(lk != INVALID_HANDLE_VALUE);
                            urns(1), assert(op(34) == -1 && !kept(false) && noteSize() == 8);    // reported, held
                            assert(op(34, 1) == -1 && there(w) && !kept(false));                // the rename fails too
                            CloseHandle(lk);
                            urns(0), assert(op(34) == 1);                                       // the hold note survives a restart
                            assert(kept(true) == 1);

                            urns(0);
                            for (int i = 0; i < 65; i++) miss(100 + i);                         // more than the list holds
                            assert(op(34) == 1 && noteSize() == 65 * 8), assert(op(34) == 1);   // signature 0 (hold): no note covers them
                            kept(true);

                            RemoveTree(usrc), urns(1), assert(op(34) == 3 && !there(note));     // no such file
                            g_swKeepName[0] = 0, assert(ClCarryImpl(34, 0) == -1);              // no name, urn missing
                            urns(0), assert(ClCarryImpl(34, 0) == 0);

                            // the copy fails (.part passes MAX_PATH), the rename does not
                            const int len = 236 - (int)wcslen(sd) - 1;
                            assert(len > 10 && len < 200);
                            wchar_t longName[MAX_PATH];
                            for (int i = 0; i < len; i++) longName[i] = L'u';
                            wcscpy_s(longName + len - 6, MAX_PATH - len + 6, L".sims3");
                            names(longName), assert(CreateDirectoryW(usrc, NULL));
                            write("old save");
                            urns(1), assert(op(34) == -1 && there(w));
                            assert(op(34, 1) == 2 && !there(usrc) && kept(false) == 1 && !there(note));
                            kept(true);
                            {   // the kept folder holds files past MAX_PATH, RemoveTree cannot reach them: shorten the name, or the next run fails
                                wchar_t lpat[MAX_PATH], lfrom[MAX_PATH], lto[MAX_PATH];
                                _snwprintf_s(lpat, MAX_PATH, _TRUNCATE, L"%s\\uuu*", sd), _snwprintf_s(lto, MAX_PATH, _TRUNCATE, L"%s\\x", sd);
                                WIN32_FIND_DATAW d;
                                for (HANDLE h; (h = FindFirstFileW(lpat, &d)) != INVALID_HANDLE_VALUE;) {
                                    FindClose(h), _snwprintf_s(lfrom, MAX_PATH, _TRUNCATE, L"%s\\%s", sd, d.cFileName);
                                    assert(MoveFileW(lfrom, lto)), RemoveTree(lto), assert(!there(lto));
                                }
                            }

                            // no note can be written (a file sits where its folder goes): the old save is kept all the same
                            names(L"urn.sims3"), assert(CreateDirectoryW(usrc, NULL));
                            write("old save");
                            RemoveTree(nd), assert(!there(nd) && ClWriteAll(nd, "x", 1));
                            urns(1), assert(op(34) == 1 && kept(false) == 1 && !there(note));
                            assert(op(34) == 1 && kept(false) >= 1);  // still no note: copy again (the same second reuses the folder)
                            kept(true), RemoveTree(usrc), DeleteFileW(nd);

                            urns(0), wcscpy_s(g_clRoot, was);
                        }
                        {   // op 24, the lost-save note: two names, read back after, delete; the folder missing, the file locked or too big
                            wchar_t user[MAX_PATH], root[MAX_PATH], dir[MAX_PATH], note[MAX_PATH];
                            _snwprintf_s(user, MAX_PATH, _TRUNCATE, L"%slost", tmp), _snwprintf_s(root, MAX_PATH, _TRUNCATE, L"%s\\ts3native\\lw\\clouded\\", user);
                            _snwprintf_s(dir, MAX_PATH, _TRUNCATE, L"%s\\ts3native", user), _snwprintf_s(note, MAX_PATH, _TRUNCATE, L"%s\\save-lost.txt", dir);
                            auto name = [&](const wchar_t* s) { for (; *s; ++s) assert(SwLost(root, 0, *s) == 1); return SwLost(root, 0, L'\n'); };
                            static wchar_t lostBuf[1400];  // the loaded note
                            int lostN = 0;
                            auto lostLoad = [&]() { lostN = SwLost(root, 1, 0); for (int i = 0; i < lostN; i++) lostBuf[i] = (wchar_t)SwLost(root, 2, i); lostBuf[lostN] = 0; return (const wchar_t*)lostBuf; };
                            RemoveTree(user);
                            assert(name(L"gone") == 0 && !*lostLoad() && SwLost(root, 3, 0) == 0);  // no user folder: nothing is made
                            assert(CreateDirectoryW(user, NULL) && !*lostLoad() && SwLost(root, 3, 0) == 0);  // no note yet
                            assert(name(L"Town \x00e9") == 1 && name(L"\x65e5\x672c") == 1);  // makes ts3native; the failed name above left nothing behind
                            assert(!wcscmp(lostLoad(), L"Town \x00e9\n\x65e5\x672c\n") && SwLost(root, 2, -1) == 0 && SwLost(root, 2, 99) == 0);
                            assert(ClCarryImpl(24, 2 | (ClU64)1 << 32) == L'o');  // the op word: what in the low half, x in the high half
                            assert(SwLost(L"C:\\no-marker\\", 0, L'\n') == 0 && SwLost(L"", 1, 0) == 0);  // no root
                            assert(*lostLoad());
                            HANDLE lk3 = CreateFileW(note, GENERIC_READ, 0, NULL, OPEN_EXISTING, 0, NULL);  // held by another process
                            assert(lk3 != INVALID_HANDLE_VALUE && name(L"x") == 0 && SwLost(root, 1, 0) == 0 && SwLost(root, 2, 0) == 0 && SwLost(root, 3, 0) == 0);
                            CloseHandle(lk3), assert(!wcscmp(lostLoad(), L"Town \x00e9\n\x65e5\x672c\n") && SwLost(root, 3, 0) == 1 && !*lostLoad());
                            wchar_t longName[MAX_PATH + 41] = {0}, cut[MAX_PATH + 2] = {0};  // a name over MAX_PATH is cut and keeps its newline
                            for (int i = 0; i < MAX_PATH + 40; i++) longName[i] = L'a';
                            memcpy(cut, longName, MAX_PATH * sizeof(wchar_t)), cut[MAX_PATH] = L'\n';
                            assert(name(longName) == 1 && !wcscmp(lostLoad(), cut));
                            for (int i = 0; i < 4; i++) assert(name(longName) == 1);
                            lostLoad(), assert(lostN == 5 * (MAX_PATH + 1) && lostBuf[lostN - 1] == L'\n');  // over 1024 characters: all of it
                            assert(SwLost(root, 3, 0) == 1), RemoveTree(user);
                        }
                        wcscpy_s(g_swKeepName, L"t\x00e9.sims3");
                        SwKeep(true), save(1, 0), assert(SwKeep(false) == 1 && !g_swKeepName[0]);  // through the hook; the name ends with its save
                        RemoveTree(sd);
                    }
                    SwKeep(true), infoR = 4, save(0, 0), infoR = 0, assert(SwKeep(false) == 0 && copies() == 0);  // the info step failed: nothing is written
                    SwKeep(true), skipInfo = true, save(0, 0), skipInfo = false, assert(!g_swKeepArm && copies() == 0);  // no info step: the arm ends with its save
                    // a save run that threw before EA's: the next run disarms (op 13 id 1), so no stale arm, strict flag or trip name
                    assert(ClWriteAll(kn, "old save", 8) && ClCarryImpl(12, 1) == 1), wcscpy_s(g_swKeepName, L"x.sims3"), ClCarryImpl(13, 1);
                    assert(!g_swKeepArm && !g_swKeepStrict && !g_swKeepName[0]);
                    save(0, 0), assert(copies() == 0);
                    RemoveTree(sv), put = NULL, SwKeep(true), save(0, 0), assert(SwKeep(false) == 2 && copies() == 0);  // Save As: no old save of that name
                    {   // strict arm: a failed copy refuses the save before the write; strict off writes as before
                        wchar_t xd[MAX_PATH];
                        _snwprintf_s(xd, MAX_PATH, _TRUNCATE, L"%s\\x.dat", sv);
                        auto oldIs = [&](const char* want) { DWORD longName = 0; u8* q = ClReadAll(kn, &longName); const bool ok = q && longName == strlen(want) && !memcmp(q, want, longName); free(q); return ok; };
                        assert(CreateDirectoryW(sv, NULL) && ClWriteAll(kn, "old save", 8) && ClWriteAll(xd, "x", 1));
                        to = kn, put = "new save";
                        const int ref0 = g_swKeepRefused;
                        HANDLE lk2 = CreateFileW(xd, GENERIC_READ, 0, NULL, OPEN_EXISTING, 0, NULL);  // another file of the old save cannot be read: the copy fails
                        assert(lk2 != INVALID_HANDLE_VALUE);
                        SwKeep(true, true), save(0, 0), assert(SwKeep(false) == -1 && g_swKeepRefused == ref0 + 1 && !g_swKeepStrict && oldIs("old save") && copies() == 0);  // strict: refused, counted, the old save untouched
                        SwKeep(true, true), save(0, 0), assert(g_swKeepRefused == ref0 + 2 && oldIs("old save"));  // the next save tries again, refused again
                        SwKeep(true, false), save(0, 0), assert(SwKeep(false) == -2 && g_swKeepRefused == ref0 + 2 && oldIs("old save"));  // strict off (direct SaveGame, world change, town move), no copy and no rename: not written
                        assert(ClWriteAll(kn, "old save", 8)), CloseHandle(lk2);
                        {   // strict off, only the copy fails (its .part names are taken and held): the old save is set aside, then written
                            SYSTEMTIME now;
                            GetSystemTime(&now);
                            FILETIME ft;
                            SystemTimeToFileTime(&now, &ft);
                            HANDLE held[10];
                            wchar_t part[10][MAX_PATH];
                            for (int i = 0; i < 10; i++) {
                                ULARGE_INTEGER u = { { ft.dwLowDateTime, ft.dwHighDateTime } };
                                u.QuadPart += (ULONGLONG)i * 10000000;
                                const FILETIME f2 = { u.LowPart, u.HighPart };
                                SYSTEMTIME st2;
                                FileTimeToSystemTime(&f2, &st2);
                                _snwprintf_s(part[i], MAX_PATH, _TRUNCATE, L"%s.keep-%04u%02u%02u-%02u%02u%02u.part", sv, st2.wYear, st2.wMonth, st2.wDay, st2.wHour, st2.wMinute, st2.wSecond);
                                held[i] = CreateFileW(part[i], GENERIC_WRITE, 0, NULL, CREATE_ALWAYS, FILE_ATTRIBUTE_NORMAL, NULL);
                                assert(held[i] != INVALID_HANDLE_VALUE);
                            }
                            // EA makes the folder again: here the test does, the set aside took it
                            put = NULL;
                            SwKeep(true, false), save(0, 0), assert(SwKeep(false) == 3 && g_swKeepRefused == ref0 + 2 && GetFileAttributesW(kn) == INVALID_FILE_ATTRIBUTES && copies() == 1);
                            put = "new save";
                            for (int i = 0; i < 10; i++) CloseHandle(held[i]), DeleteFileW(part[i]);
                            assert(CreateDirectoryW(sv, NULL) && ClWriteAll(kn, "old save", 8) && ClWriteAll(xd, "x", 1));
                        }
                        SwKeep(true, true), save(0, 0), assert(SwKeep(false) == 1 && g_swKeepRefused == ref0 + 2 && copies() == 1 && oldIs("new save"));  // the copy works: written, not refused
                        assert(ClWriteAll(kn, "old save", 8));
                        SwKeep(true, true), infoR = 4, save(0, 0), infoR = 0, assert(g_swKeepRefused == ref0 + 2);  // an info step that failed itself is not our refusal
                        // copy only (op 12 id 2): the same copy, then the save is refused whatever the copy gave; through the export's own switch
                        FILETIME ft0, ft1;
                        auto stamp = [&](FILETIME& f) { WIN32_FILE_ATTRIBUTE_DATA d; const bool ok = GetFileAttributesExW(kn, GetFileExInfoStandard, &d) != 0; f = d.ftLastWriteTime; return ok; };
                        const int ref1 = g_swKeepRefused;
                        ts3native_counters.saveReady = 0, assert(ClCarryImpl(12, 2) == 0 && !g_swKeepArm && !g_swKeepStrict), ts3native_counters.saveReady = 1;  // no save hooks: not armed
                        assert(ClWriteAll(kn, "old save", 8) && stamp(ft0));
                        assert(ClCarryImpl(12, 2) == 2), save(0, 0);
                        assert(!g_swKeepArm && !g_swKeepStrict && ClCarryImpl(13, 0) == 1 && g_swKeepRefused == ref1);
                        assert(ClCarryImpl(17, 0) == 1);  // the copy-only copy is there
                        assert(copies() == 1);  // copied
                        assert(oldIs("old save") && stamp(ft1) && !CompareFileTime(&ft0, &ft1));  // the old save was not written
                        save(0, 0), assert(oldIs("new save") && copies() == 0);  // the next normal save writes, with no copy
                        assert(ClCarryImpl(17, 0) == 2);  // copies() removed it: deleted by the player, op 17 says so
                        g_swKeepOnly[0] = 0, assert(ClWriteAll(kn, "old save", 8) && ClCarryImpl(12, 1) == 1), save(0, 0), assert(ClCarryImpl(17, 0) == 2 && copies() == 1);  // a plain copy is not the copy-only one
                        assert(ClWriteAll(kn, "old save", 8) && ClCarryImpl(12, 2) == 2 && ClCarryImpl(13, 0) == 0 && !g_swKeepArm && !g_swKeepStrict);  // no save came: op 13 ends the request
                        assert(ClCarryImpl(12, 1) == 1 && g_swKeepStrict == 1 && ClCarryImpl(13, 1) == 0 && !g_swKeepArm && !g_swKeepStrict);  // a left-over arm is dropped
                        assert(ClCarryImpl(12, 2) == 2 && ClCarryImpl(13, 1) == 0 && g_swKeepArm && g_swKeepStrict == 2 && ClCarryImpl(13, 0) == 0);  // copy only stays
                        save(0, 0), assert(oldIs("new save") && copies() == 0);
                        assert(ClWriteAll(kn, "old save", 8) && ClCarryImpl(12, 2) == 2 && ClCarryImpl(12, 1) == 1), save(0, 0), assert(oldIs("new save") && copies() == 1);  // a later arm replaces it
                        assert(ClWriteAll(kn, "old save", 8) && ClCarryImpl(12, 3) == 1 && !g_swKeepStrict), save(0, 0), assert(oldIs("new save") && copies() == 1);  // an unknown id is the plain arm
                        assert(ClWriteAll(kn, "old save", 8) && ClCarryImpl(12, 2) == 2), infoR = 4, save(0, 0), infoR = 0;
                        assert(!g_swKeepArm && !g_swKeepStrict && ClCarryImpl(13, 0) == 0 && copies() == 0);  // the info step failed itself: not copied
                        assert(ClCarryImpl(12, 2) == 2), skipInfo = true, save(0, 0), skipInfo = false, assert(!g_swKeepArm && !g_swKeepStrict);  // no info step: the request ends with its save
                        assert(ClWriteAll(kn, "old save", 8));
                        lk2 = CreateFileW(xd, GENERIC_READ, 0, NULL, OPEN_EXISTING, 0, NULL), assert(lk2 != INVALID_HANDLE_VALUE);
                        assert(ClCarryImpl(12, 2) == 2), save(0, 0);
                        assert(ClCarryImpl(13, 0) == -1 && g_swKeepRefused == ref1 + 1 && oldIs("old save") && copies() == 0), CloseHandle(lk2);  // failed: refused, counted
                        save(0, 0), assert(oldIs("new save") && copies() == 0);
                        RemoveTree(sv), assert(ClCarryImpl(12, 2) == 2), save(0, 0);
                        assert(ClCarryImpl(13, 0) == 2 && GetFileAttributesW(sv) == INVALID_FILE_ATTRIBUTES && copies() == 0);  // no old save: nothing to copy, nothing written
                        wchar_t bad[MAX_PATH];
                        _snwprintf_s(bad, MAX_PATH, _TRUNCATE, L"%sno?name.sims3\\w.nhd", tmp);
                        const SYSTEMTIME tb = {2026, 12, 2, 22, 1, 2, 3, 0};
                        assert(SwKeepCopy(bad, tb) == -1);  // Windows could not look: failed, not "no old save"
                        RemoveTree(sv), put = NULL;
                    }
                    {   // recskip backstop: no managed check, a record that cannot be paged back in
                        const auto rkOn0 = g_rkOn;
                        const int pick0 = g_rkPickN, rec0 = g_rkRecLotN;
                        wchar_t for0[MAX_PATH];
                        wcscpy_s(for0, g_rkFor);
                        wchar_t xd[MAX_PATH];
                        _snwprintf_s(xd, MAX_PATH, _TRUNCATE, L"%s\\x.dat", sv);
                        auto oldIs = [&](const char* want) { DWORD ln = 0; u8* q = ClReadAll(kn, &ln); const bool ok = q && ln == strlen(want) && !memcmp(q, want, ln); free(q); return ok; };
                        assert(CreateDirectoryW(sv, NULL) && ClWriteAll(kn, "old save", 8) && ClWriteAll(xd, "x", 1));
                        to = kn, put = "new save";
                        g_rkOn = true, g_rkFor[0] = 0, g_rkPickN = 0, g_rkRecLotN = 0, g_rkChecked = false, g_rkAsked = false, g_rkOutN = 1, g_rkOut[0].lot = 7, g_rkOut[0].obj = 0xA1;
                        save(0, 0), assert(oldIs("new save") && copies() == 1);  // no managed check: written behind the copy, never refused (a town move looks like this)
                        assert(ClWriteAll(kn, "old save", 8)), save(0, 0), assert(oldIs("new save") && copies() == 0);  // same save, same missing set: no second copy
                        g_rkCopied.made = false;
                        HANDLE lk = CreateFileW(xd, GENERIC_READ, 0, NULL, OPEN_EXISTING, 0, NULL);
                        assert(lk != INVALID_HANDLE_VALUE && ClWriteAll(kn, "old save", 8)), g_rkOutN = 1;
                        save(0, 0), assert(oldIs("old save") && g_swKeepRes == -2), CloseHandle(lk);  // no copy and no setting aside (a file held): not written
                        assert(ClCarryImpl(28, 0) == -2 && ClCarryImpl(28, 0) == 0);  // ts3fixes hears of it, once
                        {   // told from op 13 / 28: op 26 does not say it again; another answer stays
                            const int was = g_swKept;
                            g_swKept = 1;
                            assert(ClCarryImpl(26, 1) == 0 && g_swKept == 0 && ClCarryImpl(26, 0) == 0);
                            g_swKept = 4;
                            assert(ClCarryImpl(26, 3) == 0 && ClCarryImpl(26, 0) == 4 && ClCarryImpl(26, 0) == 0);
                            g_swKept = was;
                        }
                        // set aside: a name that fits in the copy's folder but not in its .part, so the copy fails. No handle may be open in
                        // the save here: Windows then refuses to rename its folder, whatever the share mode
                        wchar_t deep[MAX_PATH];
                        wcscpy_s(deep, sv), wcscat_s(deep, L"\\");
                        while (wcslen(deep) < 235) wcscat_s(deep, L"n");
                        assert(ClWriteAll(kn, "old save", 8) && ClWriteAll(deep, "x", 1)), g_rkOutN = 1;
                        save(0, 0), assert(g_swKeepRes == 3 && oldIs("new save") && GetFileAttributesW(deep) == INVALID_FILE_ATTRIBUTES && copies() == 1);
                        assert(ClCarryImpl(28, 0) == 3 && ClCarryImpl(28, 0) == 0);  // told, once
                        assert(ClWriteAll(kn, "old save", 8)), g_rkOutN = 1;
                        save(1, 0), assert(oldIs("new save"));  // a trip is never refused
                        wcscpy_s(g_rkFor, kn), g_rkUnsafe = true, g_swKeepName[0] = 0;
                        assert(RkSaveBackstop(true) == 1 && wcsstr(g_swKeepName, L".sims3") && !wcschr(g_swKeepName, L'\\'));  // a trip names its own copy source
                        g_swKeepName[0] = 0, g_rkFor[0] = 0;
                        assert(ClWriteAll(kn, "old save", 8) && ClCarryImpl(12, 2) == 2), save(0, 0), assert(oldIs("old save"));  // copy only is left as it is
                        g_rkChecked = true, save(0, 0), assert(oldIs("new save") && !g_rkChecked);  // the managed check decides
                        assert(ClWriteAll(kn, "old save", 8)), g_rkOutN = 0;
                        save(0, 0), assert(oldIs("new save"));  // nothing out: written as it is
                        g_rkOn = rkOn0, wcscpy_s(g_rkFor, for0), g_rkPickN = pick0, g_rkRecLotN = rec0;
                        copies(), RemoveTree(sv), put = NULL;  // copies() also removes this block's leftovers, which the next block counts
                    }
                    SYSTEMTIME t0 = {2026, 12, 1, 14, 20, 15, 7, 0};
                    assert(CreateDirectoryW(sv, NULL) && ClWriteAll(kn, "old save", 8) && SwKeepCopy(kn, t0) == 1 && ClWriteAll(kn, "new save", 8));
                    assert(SwKeepCopy(kn, t0) == 1 && EndsWithI(g_swKeepDst, L"-2"));  // the same second's copy holds the old save: the new one gets its own
                    assert(SwKeepCopy(kn, t0) == 1 && EndsWithI(g_swKeepDst, L"-2"));  // a whole copy of this second is used as it is
                    assert(copies() == 1);  // the first copy still holds the old save
                    assert(SwKeepCopy(NULL, t0) == -1 && SwKeepCopy(nsrc, t0) == -1);  // not <name>.sims3\<world>.nhd
                    wchar_t half[MAX_PATH];
                    _snwprintf_s(half, MAX_PATH, _TRUNCATE, L"%s.keep-20261214-201508", sv), t0.wSecond = 8;
                    HANDLE lk = CreateFileW(kn, GENERIC_READ, 0, NULL, OPEN_EXISTING, 0, NULL);  // the old save cannot be read: the copy fails
                    assert(lk != INVALID_HANDLE_VALUE && SwKeepCopy(kn, t0) == -1 && GetFileAttributesW(half) == INVALID_FILE_ATTRIBUTES), CloseHandle(lk);  // no half copy left
                    wchar_t part[MAX_PATH];  // what a crash left mid-copy is replaced, and the final name appears only when whole
                    _snwprintf_s(part, MAX_PATH, _TRUNCATE, L"%s.part", half);
                    assert(CreateDirectoryW(part, NULL) && SwKeepCopy(kn, t0) == 1);
                    assert(GetFileAttributesW(part) == INVALID_FILE_ATTRIBUTES && GetFileAttributesW(half) != INVALID_FILE_ATTRIBUTES);
                    RemoveTree(sv), RemoveTree(half);
                    // a file held inside .part (a scanner): the rename waits for it, and gives up on one that is never let go
                    wchar_t held[MAX_PATH];
                    _snwprintf_s(held, MAX_PATH, _TRUNCATE, L"%s\\held", part);
                    assert(CreateDirectoryW(part, NULL) && ClWriteAll(held, "x", 1));
                    HANDLE hs = CreateFileW(held, GENERIC_READ, FILE_SHARE_READ, NULL, OPEN_EXISTING, 0, NULL);
                    assert(hs != INVALID_HANDLE_VALUE && !SwRename(part, half) && GetFileAttributesW(part) != INVALID_FILE_ATTRIBUTES);
                    HANDLE th = CreateThread(NULL, 0, [](void* h) -> DWORD { return Sleep(300), CloseHandle((HANDLE)h), 0; }, hs, 0, NULL);
                    assert(th && SwRename(part, half) && GetFileAttributesW(part) == INVALID_FILE_ATTRIBUTES);
                    WaitForSingleObject(th, INFINITE), CloseHandle(th), RemoveTree(half);
                    ts3native_counters.saveReady = ready0, to = nsrc, g_swInfoSite = site0;
                }
                DeleteFileW(as), DeleteFileW(fresh), DeleteFileW(other);
                g_saveGameOrig = sg, g_saveBackupOrig = sb, g_saveInfoOrig = si, ts3native_counters.saveMode = mode0, g_swTravel = tr0;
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
        assert(ClExportPageIn(0x4F3A21, 0) == -1 && g_clReq == 0x4F3A21 && g_clInPageIn == 0x4F3A21 && g_clSetN == 2);  // A asks for itself: its load keeps slot, mark and row
        ClDoneImpl(0x4F3A21, -99, 1);  // the load faults: its mark goes too
        assert(!g_clReq && !g_clInPageIn && g_clSetN == 2);
        g_clReq = 0x4F3A21;  // a mark whose own Done never came: a -2 frees it
        ClDoneImpl(0x4F3A21, -2, 1);
        assert(!g_clReq && !ClPageInBusy() && g_clSetN == 2);
        // rec2 1220: a sliced page-in a native flush finished keeps g_clReq until its managed Done; recskip borrows that mark only
        g_clReq = 0x4F3A21, g_clSlL.rcReady = true, g_clSlL.id = 0x4F3A21;
        assert(RkHeldReq() == 0x4F3A21);
        g_clSlL.rcReady = false;
        assert(RkHeldReq() == ~0ull);  // a mark of a load that is not a flushed sliced one: busy (-6)
        g_clReq = 0;
        assert(RkHeldReq() == 0);
        g_clSlL.id = 0;
        const auto pkg0 = g_clOut.pkg;
        g_clOut.pkg = 1;  // between OutBegin and OutWrite
        assert(ClPageInImpl(0x99) == -2 && g_clSetN == 2);
        g_clOut.pkg = pkg0, g_clInPageIn = mark;
        {  // the manifest read beside deferred rows: no lot twice, never past CL_MAX, a full set still answers its count
            static ClLot set0[CL_MAX];
            wchar_t root0[MAX_PATH], src0[MAX_PATH], tmp[MAX_PATH], dir[MAX_PATH], man[MAX_PATH];
            char world0[sizeof g_clWorld];
            const ClU64 guid0 = g_clGuid, ticks0 = g_clTicks, size0 = g_clSrcSize, time0 = g_clSrcTime;
            const bool live0 = g_clLive, dr0 = g_clDrWorld;
            const int n0 = g_clSetN, def0 = g_clDefN;
            memcpy(set0, g_clSet, sizeof set0), wcscpy_s(root0, g_clRoot), strcpy_s(world0, g_clWorld), wcscpy_s(src0, g_clSrc);
            GetTempPathW(MAX_PATH, tmp), wcscat_s(tmp, L"ts3n-clopen-test\\"), CreateDirectoryW(tmp, NULL), wcscpy_s(g_clRoot, tmp);
            strcpy_s(g_clWorld, "Open Test.world"), g_clGuid = 0x1234, g_clTicks = 0x77, g_clLive = true;
            ClLot rows[2] = {};
            rows[0].id = 0x4F3A21, rows[1].id = 0x99, rows[0].count = rows[1].count = 7;
            char mbuf[600];
            const int len = ClFormat(mbuf, sizeof mbuf, g_clGuid, g_clTicks, 1, 1, L"C:\\none\\Open Test.world", rows, 2);
            assert(len > 0 && ClDir(dir));
            _snwprintf_s(man, MAX_PATH, _TRUNCATE, L"%s\\born.%016I64x.txt", dir, g_clTicks);
            assert(ClWriteAll(man, mbuf, (DWORD)len));
            memset(g_clSet, 0, sizeof g_clSet), g_clSet[0].id = 0x4F3A21, g_clSet[0].defer = CL_SLDEF, g_clSetN = g_clDefN = 1;
            assert(ClOpenImpl() == 2 && g_clSet[0].defer == CL_SLDEF && !g_clSet[0].count && g_clSet[1].id == 0x99 && g_clSet[1].count == 7);
            for (int i = 0; i < CL_MAX; i++) g_clSet[i].id = 0x100000 + i, g_clSet[i].defer = CL_SLDEF;
            g_clSetN = g_clDefN = CL_MAX - 1;  // room for one of the two
            assert(ClOpenImpl() == CL_MAX && g_clSet[CL_MAX - 1].id == 0x4F3A21);
            g_clDefN = CL_MAX;
            assert(ClOpenImpl() == CL_MAX && g_clSet[CL_MAX - 1].id == 0x4F3A21);
            CoDrain("open test"), DeleteFileW(man);
            memcpy(g_clSet, set0, sizeof set0), wcscpy_s(g_clRoot, root0), strcpy_s(g_clWorld, world0), wcscpy_s(g_clSrc, src0);
            g_clGuid = guid0, g_clTicks = ticks0, g_clSrcSize = size0, g_clSrcTime = time0, g_clLive = live0, g_clDrWorld = dr0, g_clSetN = n0, g_clDefN = def0;
        }
        TestClPend();
        ClLmDrop(), CL_WM_PP = rpp;
    }
    {  // a ledger that cannot be read is never written anew, and does not read as "never had born lots"
        wchar_t root0[MAX_PATH], tmp[MAX_PATH], lf[MAX_PATH], dir[MAX_PATH], man[MAX_PATH];
        char world0[sizeof g_clWorld];
        const ClU64 guid0 = g_clGuid, ticks0 = g_clTicks;
        const bool live0 = g_clLive, dr0 = g_clDrWorld;
        const int set0 = g_clSetN, def0 = g_clDefN;
        wcscpy_s(root0, g_clRoot), strcpy_s(world0, g_clWorld);
        GetTempPathW(MAX_PATH, tmp), wcscat_s(tmp, L"ts3n-clledger-test\\"), CreateDirectoryW(tmp, NULL), wcscpy_s(g_clRoot, tmp);
        strcpy_s(g_clWorld, "Ledger Test.world"), g_clGuid = 0x1234, g_clTicks = 0x77, g_clLive = true, g_clSetN = g_clDefN = 0;
        _snwprintf_s(lf, MAX_PATH, _TRUNCATE, L"%sledger.txt", tmp);
        assert(ClDir(dir));
        _snwprintf_s(man, MAX_PATH, _TRUNCATE, L"%s\\born.%016I64x.txt", dir, g_clTicks);
        DeleteFileW(lf), DeleteFileW(man);
        DWORD err = 1;
        assert(!ClLedger(false, &err) && !err && ClOpenImpl() == 0 && ClManifestWrite() == 0);  // no ledger: never had born lots
        assert(GetFileAttributesW(man) == INVALID_FILE_ATTRIBUTES);
        HANDLE h = CreateFileW(lf, GENERIC_WRITE, 0, NULL, CREATE_ALWAYS, 0, NULL);  // held without sharing
        const char old[] = "Other.world 0000000000000001\n";
        DWORD put = 0;
        assert(h != INVALID_HANDLE_VALUE && WriteFile(h, old, sizeof old - 1, &put, NULL));
        assert(ClLedger(true, &err) && err == ERROR_SHARING_VIOLATION && ClOpenImpl() == -2);
        assert(ClManifestWrite() == 0 && GetFileAttributesW(man) != INVALID_FILE_ATTRIBUTES);  // unknown: the 0-lot manifest is written
        CloseHandle(h);
        DWORD n = 0;
        u8* p = ClReadAll(lf, &n, &err);
        assert(p && !err && n == sizeof old - 1 && !memcmp(p, old, n)), free(p);  // the old lines are still there
        assert(!ClLedger(true, &err) && !err && ClLedger(false, &err) && !err);   // readable again: the line is added
        p = ClReadAll(lf, &n);
        assert(p && n > sizeof old - 1 && !memcmp(p, old, sizeof old - 1)), free(p);
        CoDrain("ledger test");
        h = CreateFileW(lf, GENERIC_WRITE, 0, NULL, CREATE_ALWAYS, 0, NULL), CloseHandle(h);
        assert(!ClReadAll(lf, &n, &err) && !err && !ClLedger(true, &err) && ClLedger(false, &err) && !err);  // an empty file is written
        CoDrain("ledger test");
        DeleteFileW(lf), DeleteFileW(man);
        wcscpy_s(g_clRoot, root0), strcpy_s(g_clWorld, world0);
        g_clGuid = guid0, g_clTicks = ticks0, g_clLive = live0, g_clDrWorld = dr0, g_clSetN = set0, g_clDefN = def0;
    }
    {  // born-lists-restart-1230: a deferred row keeps only the script-less count, and nothing of a lever 3c cost
        // mutant: ["deferred row drops the count","ext & 0x7F800000u; }","0; }"]
        // mutant: ["deferred row keeps cost bits as a count","(ext & CL_EXT_CWT) ? 0 : ","false ? 0 : "]
        // mutant: ["carried row drops the count",".ext = ClExtDeferred(g_clDefList[k].ext),",".ext = 0,"]
        assert(ClExtDeferred(0x81800121u) == 0x01800000u && ClExtDeferred(0x01800010u) == 0 && ClExtDeferred(0) == 0);
        const ClLot s0 = g_clSet[0], d0 = g_clDefList[0];
        const int sn = g_clSetN, dn = g_clDefListN, st = g_clStageN;
        g_clSet[0] = g_clDefList[0] = ClLot{}, g_clSet[0].id = g_clDefList[0].id = 0x1230, g_clSet[0].defer = CL_SLDEF;
        g_clDefList[0].ext = 0x81800121u, g_clSetN = g_clDefListN = 1, g_clStageN = 0;
        assert(ClCarryStage(0x1230, 0) == 1 && g_clStage[0].ext == 0x01800000u);
        g_clSet[0] = s0, g_clDefList[0] = d0, g_clSetN = sn, g_clDefListN = dn, g_clStageN = st;
    }
    {  // born-lists-restart-1230: stage, defer file, load list, admit: the count survives a save load
        // mutant: ["defer file drops the count","ClDeferRowFlags(l[i].flags), l[i].ext)  //","ClDeferRowFlags(l[i].flags), 0ul)  //"]
        // mutant: ["carried row written without its count","ClDeferRowFlags(l[i].flags), l[i].ext, l[i].t0)","ClDeferRowFlags(l[i].flags), 0ul, l[i].t0)"]
        // mutant: ["admit drops the count","d.ext = ClExtDeferred(d.ext),","d.ext = 0,"]
        // mutant: ["op 6 stores nothing",".ext = ClExtDeferred(count), g_clStageN;",".ext = 0, g_clStageN;"]
        const ClLot s0 = g_clSet[0], d0 = g_clDefList[0], g0 = g_clStage[0];
        const int sn = g_clSetN, dn = g_clDefListN, st = g_clStageN, dfn = g_clDefN, sl = g_clSaveLoad;
        const bool live = g_clLive;
        g_clSetN = 0, g_clStageN = 0, g_clLive = true, g_clSaveLoad = 1;
        assert(ClIcDeferStage(1, 0x1230, 0, 4, 7, 9) == 1 && ClIcDeferStage(6, 0x1231, 0, 5u << 23, 0, 0) == -3 && g_clStage[0].ext == 0);
        assert(ClIcDeferStage(6, 0x1230, 0, 6u << 23, 0, 0) == 1);
        static char db[512];
        for (ClU64 t0 = 0; t0 < 2; t0++) {  // a fresh row and a carried one
            g_clStage[0].t0 = t0;
            const int dk = ClDeferFormat(db, sizeof db, 1, 2, 3, g_clStage, 1);
            assert(dk > 0 && ClParseList(db, (size_t)dk, g_clDefList, 1) == 1 && g_clDefList[0].t0 == t0);
            g_clDefListN = 1, g_clSetN = 0;
            ClDeferAdmit(0x1230);
            assert(g_clSetN == 1 && g_clSet[0].ext == 6u << 23 && g_clSet[0].count == 4);
        }
        g_clSet[0] = s0, g_clDefList[0] = d0, g_clStage[0] = g0;
        g_clSetN = sn, g_clDefListN = dn, g_clStageN = st, g_clDefN = dfn, g_clSaveLoad = sl, g_clLive = live, g_clGen++;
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
        assert(sk > 0 && strstr(buf + strlen(buf) + 1, "\n0000000000000031 12 00000000 0 0 0\n") && strstr(buf + strlen(buf) + 1, " 00000005\n"));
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
    g_clOmitN = 1;
    assert(ClQuitImpl() == 0 && g_clSetN == 0 && g_clOmitN == 0);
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
                static DWORD Find(DWORD, ClU64 sid) { return sid == 0x6600000055ULL || sid == 0x6600000057ULL ? (DWORD)(uintptr_t)Obj(0) : 0; }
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
            {  // docs/1074: older page. Moved with its contents, or without them; live on the same lot; on a lot not loaded yet
                const int p = g_clRemapN, n = g_clBesideN;
                g_clOlderIn = g_clInPageIn, g_clElseN = 0, g_clBesideRows = 0, B::Par() = 0x999;
                // live on the same lot: linked as beside-skip, not counted as gone, a child's row into it stays
                ClReserveRetry(NULL, 0, 0x55, 0x66), B::Dead() = 0;
                assert(ClBesideSkip(0, sid, (DWORD)(uintptr_t)obj, p) && B::Dead() == nu && !g_clElseN && g_clBesideN == n + 1);
                // container moved: its child's row goes (id 0); a row into another parent stays (contents left behind stand unlinked)
                vec[1] = vec[0], ClXctxRestore();
                ClU64 kids[6] = {31, sid, 0, 32, 0x777, 0};
                xctx[10] = (DWORD)(uintptr_t)kids, xctx[11] = (DWORD)(uintptr_t)(kids + 6);
                ClReserveRetry(NULL, 0, 0x55, 0x66);
                assert(ClBesideSkip(0, sid, (DWORD)(uintptr_t)obj, p) && g_clElseN == 1 && g_clRemapN == p);
                assert(end() == 86 && kids[0] == 0 && kids[3] == 32);
                // moved with its contents: the child (its own saved id) is live too, its record goes the same way, its parent row with it
                const ClU64 cid = 0x0000006600000057ULL;
                const int pc = ClRemapCount();
                ClXctxRestore(), kids[0] = cid, kids[1] = sid, kids[3] = 32, kids[4] = 0x777;
                ClReserveRetry(NULL, 0, 0x57, 0x66), B::Dead() = 0;
                assert(cid != sid && ClBesideSkip(0, cid, (DWORD)(uintptr_t)obj, pc) && B::Dead() == nu && g_clElseN == 2 && g_clElse[0] == sid && g_clElse[1] == cid);
                assert(end() == 86 && kids[0] == 0 && kids[3] == 32);
                // on a lot that is still deferred: its id line names it
                static ClLot saveSetRow, saveDefRow;
                const int sn = g_clSetN, dn = g_clDefListN, off0 = g_clDefOff[0], cnt0 = g_clDefCnt[0];
                ClU64* const idv = g_clDefIdV;
                ClU64 line[1] = {0x0000000900000001ULL};
                saveSetRow = g_clSet[0], saveDefRow = g_clDefList[0];
                g_clSet[0] = g_clDefList[0] = ClLot{}, g_clSet[0].id = g_clDefList[0].id = 0x4321, g_clSet[0].defer = CL_SLDEF;
                g_clSetN = g_clDefListN = 1, g_clDefOff[0] = 0, g_clDefCnt[0] = 1, g_clDefIdV = line;
                g_clElseN = 0, B::Dead() = 0;
                assert(!ClElseSkip(0, sid, (DWORD)(uintptr_t)obj) && !B::Dead());          // obj is not the record's object
                assert(!ClElseSkip(0, nu + 1, (DWORD)(uintptr_t)obj) && !B::Dead());       // nor listed
                assert(ClElseSkip(0, nu, (DWORD)(uintptr_t)obj) && B::Dead() == nu && g_clElseN == 1);
                g_clSet[0].defer = 0, assert(!ClElseSkip(0, nu, (DWORD)(uintptr_t)obj));   // that lot is loaded: the live test decides
                g_clSet[0].defer = CL_SLDEF, g_clOlderIn = 0, assert(!ClElseSkip(0, nu, (DWORD)(uintptr_t)obj));  // a current page
                {  // docs/1074: moved onto a lot re-clouded since the older page: its page's id list tells
                    wchar_t root0[MAX_PATH], tmp[MAX_PATH], dir[MAX_PATH], self[MAX_PATH], other[MAX_PATH], f[MAX_PATH], name[40];
                    char world0[sizeof g_clWorld];
                    const ClU64 guid0 = g_clGuid;
                    memcpy(world0, g_clWorld, sizeof world0), wcscpy_s(root0, g_clRoot);
                    GetTempPathW(MAX_PATH, tmp), wcscat_s(tmp, L"ts3n-clids-test\\"), RemoveTree(tmp), CreateDirectoryW(tmp, NULL), wcscpy_s(g_clRoot, tmp);
                    strcpy_s(g_clWorld, "n1"), g_clGuid = 7, assert(ClDir(dir));
                    const ClU64 me = g_clInPageIn;
                    ClPageName(name, 40, me, 1), _snwprintf_s(self, MAX_PATH, _TRUNCATE, L"%s\\%s", dir, name);
                    ClPageName(name, 40, 0x4321, 2), _snwprintf_s(other, MAX_PATH, _TRUNCATE, L"%s\\%s", dir, name);
                    auto put = [](const wchar_t* path, DWORD when) {
                        HANDLE h = CreateFileW(path, GENERIC_WRITE, 0, NULL, CREATE_ALWAYS, 0, NULL);
                        const FILETIME t = {when, 0x01D00000};
                        assert(h != INVALID_HANDLE_VALUE && SetFileTime(h, NULL, NULL, &t));
                        CloseHandle(h);
                    };
                    ClPageHdr ph = {};
                    ph.pkgCrc = 0x1234;
                    _snwprintf_s(f, MAX_PATH, _TRUNCATE, L"%s.hdr", other);
                    assert(ClWriteAll(f, &ph, sizeof ph));
                    put(self, 100), put(other, 200);
                    memcpy(g_clIdsBuf + sizeof(ClIdsHdr), &nu, sizeof nu);
                    assert(ClIdsWrite(other, 0x4321, 2, 0x1234, 1));
                    g_clSet[0].flags = CL_PAGED, g_clSet[0].defer = 0, g_clSet[0].gen = 2;
                    auto skips = [&] {
                        ClNewerBuild(me, 1), g_clOlderIn = me, g_clElseN = 0, B::Dead() = 0;
                        return ClElseSkip(0, nu, (DWORD)(uintptr_t)obj);
                    };
                    assert(skips() && B::Dead() == nu && g_clElseN == 1);     // moved to a re-clouded lot
                    assert(!ClDoubtTake(me));                                 // every list read: nothing to warn about
                    g_clElseN = CL_ELSE_ROWS - 1;
                    assert(ClElseSkip(0, nu, (DWORD)(uintptr_t)obj) && g_clElseN == CL_ELSE_ROWS && ClDoubtTake(g_clInPageIn));  // the cap is told
                    assert(!ClElseSkip(0, nu, (DWORD)(uintptr_t)obj));
                    put(self, 300), assert(!skips() && !g_clNewerN);          // the other page is older than this one
                    {   // a lost page is read from its copy, which keeps its time: the older one and a newer one
                        wchar_t c[MAX_PATH];
                        ClCopyName(self, c), put(self, 300), assert(MoveFileW(self, c) && !skips() && !g_clNewerN), DeleteFileW(c);
                        put(self, 100), ClCopyName(other, c), assert(MoveFileW(other, c) && skips() && !ClDoubtTake(me) && MoveFileW(c, other));
                    }
                    put(self, 100), ph.pkgCrc = 0x9999, assert(ClWriteAll(f, &ph, sizeof ph) && !skips());  // list of another page
                    ph.pkgCrc = 0x1234, assert(ClWriteAll(f, &ph, sizeof ph) && skips());
                    _snwprintf_s(f, MAX_PATH, _TRUNCATE, L"%s.ids", other);
                    assert(ClWriteAll(f, "junk", 4) && !skips() && !g_clNewerN);  // damaged list: unknown
                    assert(ClMarkImpl(26, me, CL_ASK_DOUBT, 0, 0, 0) == 1 && !ClMarkImpl(26, me, CL_ASK_DOUBT, 0, 0, 0));  // told once
                    assert(DeleteFileW(f) && !skips() && ClDoubtTake(me));        // no list (an older build's page)
                    assert(!ClIdsWrite(other, 0x4321, 2, 0x1234, -1));
                    // the list goes with its page
                    assert(ClIdsWrite(other, 0x4321, 2, 0x1234, 1) && GetFileAttributesW(f) != INVALID_FILE_ATTRIBUTES);
                    DWORD hash = 0;
                    assert(ClPruneRun(dir, g_clSet, 0, true, &hash) == 2 && GetFileAttributesW(f) == INVALID_FILE_ATTRIBUTES);
                    g_clNewerN = 0, g_clElseN = 0, RemoveTree(tmp);
                    memcpy(g_clWorld, world0, sizeof world0), wcscpy_s(g_clRoot, root0), g_clGuid = guid0;
                }
                g_clSet[0] = saveSetRow, g_clDefList[0] = saveDefRow, g_clSetN = sn, g_clDefListN = dn, g_clDefOff[0] = off0, g_clDefCnt[0] = cnt0, g_clDefIdV = idv;
                g_clElseN = 0, g_clBesideRows = 0, g_clBesideN = n, vec[1] = (DWORD)(uintptr_t)live, B::Dead() = 0;
                ClXctxRestore(), xctx[10] = (DWORD)(uintptr_t)rows, xctx[11] = (DWORD)(uintptr_t)(rows + 6);
            }
            {  // docs/1074: older page, the object is live off the lot: skipped also with BesideSkip off, its child's row not linked
                const int n = g_clBesideN;
                vec[1] = vec[0], g_clBesideOn = false, g_clOlderIn = g_clInPageIn, g_clElseN = 0, g_clBesideRows = 0;
                ClXctxRestore(), rows[0] = 7, rows[1] = sid, rows[3] = nu, rows[4] = 0x777;
                ClReserveRetry(NULL, 0, 0x55, 0x66);
                assert(ClBesideSkip(0, sid, (DWORD)(uintptr_t)obj, p0) && B::Dead() == nu && ClRemapCount() == p0 && g_clElseN == 1 && g_clBesideN == n);
                assert(end() == 86 && rows[0] == 0 && rows[3] == nu);
                g_clOlderIn = 0, g_clElseN = 0, g_clBesideOn = true, vec[1] = (DWORD)(uintptr_t)live, B::Dead() = 0;
            }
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
            static bool Held(DWORD, DWORD) { return false; }
            static ClU64 Bind(DWORD lo, DWORD hi, DWORD) { return F::Find(lo, hi); }
            static void Stack(DWORD, DWORD, int) {}
            static void Flag(DWORD) {}
        };
        const ClBindOps fo = {F::Find, F::Comp, F::Held, F::Bind, F::Stack, F::Flag};
        DWORD bo[4];
        int bn = 0, bw = 0;
        assert(ClBindRows(br, 3, false, &fo, bo, 4, &bn, &bw) == 2 && bo[0] == 20 && bo[1] == 21);  // index 20 binds obj 2, never obj 1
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
    TestClPageCopy();
    TestClPageFile();
    TestClPageCopyMore();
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
        // game layout: WM+0xB0 = the world lot object (never this lot), WM+0x170/+0x174 = the active lot's id
        static u8 wl[0x50];
        *(DWORD*)(wmm + 0xB0) = (DWORD)(uintptr_t)wl;
        *(DWORD*)(wmm + 0x170) = 0x2B, *(DWORD*)(wmm + 0x174) = 0xA;
        assert(ClImpWhy(iW, iR, 1, 1, now) == 7 && ClIsActiveLot(iW, iid));  // the active lot
        *(DWORD*)(wmm + 0x174) = 0xB, assert(ClImpWhy(iW, iR, 1, 1, now) == 0 && !ClIsActiveLot(iW, iid));  // high half differs
        *(DWORD*)(wmm + 0x170) = 0x2C, *(DWORD*)(wmm + 0x174) = 0xA, assert(ClImpWhy(iW, iR, 1, 1, now) == 0);  // low half differs
        *(DWORD*)(wmm + 0x170) = 0, *(DWORD*)(wmm + 0x174) = 0;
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
        assert(ClCallerGateOk(kSteam, TS3A(0x011F4160)) && ClCallerGateOk(kEa, 0x0124E1F0) && ClCallerGateOk(kHooked, 0x0124E1F0));
        assert(!ClCallerGateOk(kEa, TS3A(0x011F4160)) && !ClCallerGateOk(kSteam, 0x0124E1F0) && !ClCallerGateOk(kOther, 0x0124E1F0));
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
