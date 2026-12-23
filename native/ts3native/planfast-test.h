// Self-test of planfast.cpp's lot edges: every tile must get the answer its own rectangle gives. The table clear and the polygon test
// run against the game's code in planfast-test.cpp (needs the exe), and so does the set of footprints.
#pragma once
struct PlftThing { void** vt0; void** vt; int kind, asked, tile; };  // the game asks at +4
struct PlftNode { PlftNode* next; DWORD pad[3]; PlftThing* thing; };
struct PlftList { DWORD less; void *end, *first, *root; DWORD flag, count, pool; };
static PlftThing g_plftThings[8];
static PlftNode g_plftNodes[8];
static int g_plftN, g_plftWalks, g_plftFrees, g_plftEdge;
static DWORD __fastcall PlftKind(void* p) { return ((PlftThing*)((u8*)p - 4))->kind; }
static DWORD __fastcall PlftAsk(void* p, void*, DWORD zero) { assert(!zero); return 0xAB00 | ((PlftThing*)((u8*)p - 4))->asked; }
static DWORD __fastcall PlftRect(void*, void*, void*, float x0, float y0, float x1, float y1, u8* list, DWORD) {
    PlftList& l = *(PlftList*)list;
    assert(l.first == &l.end && !l.root && !l.count);
    const float from = g_plftEdge & 1 ? y0 : x0, to = g_plftEdge & 1 ? y1 : x1;
    PlftNode* last = NULL;
    g_plftWalks++;
    for (int i = 0; i < g_plftN; i++) {
        if (g_plftThings[i].tile + 0.6f <= from || g_plftThings[i].tile + 0.4f >= to) continue;
        PlftNode& x = g_plftNodes[i];
        x.thing = &g_plftThings[i], x.next = (PlftNode*)&l.end;
        if (last) last->next = &x;
        else l.first = &x;
        last = &x, l.root = &x, l.count++;
    }
    return l.count != 0;
}
static u8* __cdecl PlftNext(u8* x) { return *(u8**)x; }
static void __fastcall PlftFree(void*, void*, u8*) { g_plftFrees++; }
static void PlftReset(PlftList& l) { l.end = l.first = &l.end, l.root = NULL, l.count = 0; }
static void TestPlanFast() {
    const PlanFastCounters keep = ts3native_planfast;
    memset((void*)&ts3native_planfast, 0, sizeof(keep));
    void* vt[8] = {NULL, NULL, (void*)PlftKind, NULL, NULL, NULL, NULL, (void*)PlftAsk};
    g_plfRect = PlftRect, g_plfFree = PlftFree, g_plfNext = PlftNext;
    DWORD seed = 5;
    LONG walks[2] = {};
    static const int kLen[] = {2, 3, 10, 39, 63};
    for (int round = 0; round < 400; round++) {
        const int end = kLen[round % 5];
        g_plftN = round % 9, g_plftEdge = round / 9 % 4;
        if (g_plftN > 8) g_plftN = 8;
        for (int i = 0; i < g_plftN; i++) {
            seed = seed * 1103515245 + 12345;
            PlftThing& t = g_plftThings[i];
            t.vt = vt, t.kind = seed >> 16 & 31, t.asked = seed >> 9 & 1, t.tile = (int)((seed >> 21) % (DWORD)end);
        }
        for (int mode = 0; mode < 2; mode++) {
            ts3native_planfast.mode = mode, ts3native_planfast.check = round & 1;
            t_plf.list = NULL;
            for (int t = 1; t < end; t++) {
                PlftList l = {};
                PlftReset(l);
                const float a = (float)t, b = a + 1;
                g_plftWalks = 0;
                const DWORD hit = g_plftEdge & 1 ? PlfTile(NULL, NULL, -0.1f, a, 0.5f, b, (u8*)&l, 0, g_plftEdge, t, end) : PlfTile(NULL, NULL, a, -0.1f, b, 0.5f, (u8*)&l, 0, g_plftEdge, t, end);
                walks[mode] += g_plftWalks;
                bool want = false;
                for (int i = 0; i < g_plftN; i++) {
                    const PlftThing& g = g_plftThings[i];
                    const DWORD kind = (DWORD)g.kind - 1;
                    if (g.tile == t && kind <= 0x1C) want |= kPlfKinds[kind] == 0 || (kPlfKinds[kind] == 1 && g.asked);
                }
                assert((hit && PlfBlocks((u8*)&l)) == want && (hit || l.first == &l.end));
            }
        }
    }
    const PlanFastCounters& c = ts3native_planfast;
    assert(!c.bad && c.checks && c.tiles[0] == c.tiles[1] && walks[0] == c.tiles[0] && walks[1] < walks[0] && c.saved > c.tiles[1] / 2);
    memcpy((void*)&ts3native_planfast, &keep, sizeof(keep));
    g_plfRect = NULL, g_plfFree = NULL, g_plfNext = NULL;
}
