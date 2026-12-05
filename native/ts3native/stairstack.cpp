// [StairStack] Log=1 (docs/999, default 0, LOG ONLY: no game result changes). Included by ts3native.cpp.
// One line per refused modular-stair placement (build mode stair tool, wall drag), naming the step of EA's stair validator
// 0xCB9C80 (22 cdecl args, 6 callers) that refused it, so a player's test of a stacked layout (a basement flight under the
// ground-floor flight) shows which of EA's rules applies [verified disassembly, docs/999 §3]:
//   stairs  0xB199A0 (thiscall on the stairs manager [lot+0x2B4], call 0xCBB9FA): EA's stair-against-stair test. For each
//           existing flight whose box overlaps the new one, the two step surfaces are compared at the 8 corners of the
//           overlap; a corner with less than 2.5 m between them, or corners on both sides, refuses. 1 = refused.
//   objects 0xCB97B0 (cdecl, call 0xCBBA46): objects in the steps' headroom and in the 4 m strip over the flight on its
//           top level (the hole it cuts). 1 = refused.
//   side    0xCB5B30 (cdecl, call 0xCBBA68): a flight from a basement level needs floor beside its top end. 0 = refused.
//   terrain 0xCB5E50 (cdecl, call 0xCBBA8F): terrain above the steps. 1 = refused.
//   earlier: refused before these four (landings, level height, edit zone; the outer call returns 0 with none of them hit).
//   later:   refused after them (MustReachGround, flatten steps).
// Lines are deduplicated (same step and same flight ends as the last line) and capped at 400 per session.
static const DWORD SST_OUTER = TS3A(0x00CB9C80);
static const DWORD SST_STAIRS = TS3A(0x00B199A0), SST_OBJECTS = TS3A(0x00CB97B0), SST_SIDE = TS3A(0x00CB5B30), SST_TERRAIN = TS3A(0x00CB5E50);

typedef char(__cdecl* SstOuterFn)(DWORD, DWORD, DWORD, DWORD, DWORD, DWORD, DWORD, DWORD, DWORD, DWORD, DWORD, DWORD, DWORD, DWORD,
                                  DWORD, DWORD, DWORD, DWORD, DWORD, DWORD, DWORD, DWORD);
typedef char(__thiscall* SstStairsFn)(void* mgr, const float* a, const float* b, DWORD dir, float eps);
typedef char(__cdecl* SstObjectsFn)(DWORD lot, const float* a, const float* b, DWORD dir, DWORD report);
typedef char(__cdecl* SstTerrainFn)(DWORD lot, DWORD tile, const float* a, const float* b, DWORD dir, DWORD report);

static struct {
    int stage;          // last step that refused inside the current outer call (0 none)
    float a[3], b[3];   // the new flight's ends as the steps got them (lot x, z, level as int bits)
    DWORD dir;
    bool have;
    int lastStage;
    float lastA[3], lastB[3];
    LONG lines;
} g_sst;

static const char* const kSstStage[] = {"earlier (landings, level height or edit zone)", "stairs (another flight within 2.5 m or crossing)",
                                        "objects (headroom or the hole on the top level)", "side (no floor beside a basement flight's top)",
                                        "terrain (above the steps)", "later (must reach ground, flatten)"};

static void SstSeen(const float* a, const float* b, DWORD dir) {
    if (!a || !b) return;
    __try {
        for (int i = 0; i < 3; i++) { g_sst.a[i] = a[i]; g_sst.b[i] = b[i]; }
        g_sst.dir = dir;
        g_sst.have = true;
    } __except (EXCEPTION_EXECUTE_HANDLER) {}
}

static char __fastcall SstStairs(void* mgr, void*, const float* a, const float* b, DWORD dir, float eps) {
    SstSeen(a, b, dir);
    const char r = ((SstStairsFn)(uintptr_t)SST_STAIRS)(mgr, a, b, dir, eps);
    if (r) g_sst.stage = 1;
    return r;
}
static char __cdecl SstObjects(DWORD lot, const float* a, const float* b, DWORD dir, DWORD report) {
    const char r = ((SstObjectsFn)(uintptr_t)SST_OBJECTS)(lot, a, b, dir, report);
    if (r) g_sst.stage = 2;
    return r;
}
static char __cdecl SstSide(DWORD lot, const float* a, const float* b, DWORD dir, DWORD report) {
    const char r = ((SstObjectsFn)(uintptr_t)SST_SIDE)(lot, a, b, dir, report);
    if (!r) g_sst.stage = 3;
    return r;
}
static char __cdecl SstTerrain(DWORD lot, DWORD tile, const float* a, const float* b, DWORD dir, DWORD report) {
    const char r = ((SstTerrainFn)(uintptr_t)SST_TERRAIN)(lot, tile, a, b, dir, report);
    if (r) g_sst.stage = 4;
    else if (g_sst.stage == 0) g_sst.stage = -1;  // passed the four steps: a refusal now comes from a later one
    return r;
}

// Pure: same step and same ends as the last line (no new line).
static bool SstSame(int stage, const float* a, const float* b, int lastStage, const float* la, const float* lb) {
    if (stage != lastStage) return false;
    for (int i = 0; i < 3; i++)
        if (a[i] != la[i] || b[i] != lb[i]) return false;
    return true;
}

static char __cdecl SstOuter(DWORD p1, DWORD p2, DWORD p3, DWORD p4, DWORD p5, DWORD p6, DWORD p7, DWORD p8, DWORD p9, DWORD p10,
                             DWORD p11, DWORD p12, DWORD p13, DWORD p14, DWORD p15, DWORD p16, DWORD p17, DWORD p18, DWORD p19,
                             DWORD p20, DWORD p21, DWORD p22) {
    const int outerStage = g_sst.stage;  // not reentered in practice; kept so a nested call cannot lose the outer's step
    g_sst.stage = 0;
    g_sst.have = false;
    const char r = ((SstOuterFn)(uintptr_t)SST_OUTER)(p1, p2, p3, p4, p5, p6, p7, p8, p9, p10, p11, p12, p13, p14, p15, p16, p17,
                                                       p18, p19, p20, p21, p22);
    if (!r && g_sst.lines < 400) {
        const int st = g_sst.stage > 0 ? g_sst.stage : g_sst.stage < 0 ? 5 : 0;
        const float zero[3] = {0, 0, 0};
        const float* a = g_sst.have ? g_sst.a : zero;
        const float* b = g_sst.have ? g_sst.b : zero;
        if (!SstSame(st, a, b, g_sst.lastStage, g_sst.lastA, g_sst.lastB)) {
            g_sst.lastStage = st;
            for (int i = 0; i < 3; i++) { g_sst.lastA[i] = a[i]; g_sst.lastB[i] = b[i]; }
            g_sst.lines++;
            if (g_sst.have)
                Log("stairstack: refused by %s: flight ends (%.1f, %.1f, level %d) and (%.1f, %.1f, level %d), direction %lu",
                    kSstStage[st], a[0], a[1], *(const int*)&a[2], b[0], b[1], *(const int*)&b[2], g_sst.dir);
            else
                Log("stairstack: refused by %s", kSstStage[st]);
        }
    }
    g_sst.stage = outerStage;
    return r;
}

// [StairStack] Log=1: hooks the validator's 6 callers and its 4 named steps (call-site rewrites, every site checked first).
static bool ApplyStairStack(const wchar_t* ini) {
    if (!GetPrivateProfileIntW(L"StairStack", L"Log", 0, ini)) return false;
#ifdef TS3A_TABLE
    if (ts3a_noaddr || SST_OUTER == 0) { Log("SKIP stairstack: no address on this build (docs/999)"); return false; }
#endif
    static const CallSite kSites[] = {
        {TS3A(0x00CBBF86), SST_OUTER, (void*)SstOuter},     {TS3A(0x00CF6CCE), SST_OUTER, (void*)SstOuter},
        {TS3A(0x00CF8AE8), SST_OUTER, (void*)SstOuter},     {TS3A(0x00CF8C0B), SST_OUTER, (void*)SstOuter},
        {TS3A(0x00CF9264), SST_OUTER, (void*)SstOuter},     {TS3A(0x00D370B5), SST_OUTER, (void*)SstOuter},
        {TS3A(0x00CBB9FA), SST_STAIRS, (void*)SstStairs},   {TS3A(0x00CBBA46), SST_OBJECTS, (void*)SstObjects},
        {TS3A(0x00CBBA68), SST_SIDE, (void*)SstSide},       {TS3A(0x00CBBA8F), SST_TERRAIN, (void*)SstTerrain}};
    if (!PatchCalls("stairstack (docs/999, log only)", kSites, (int)(sizeof(kSites) / sizeof(kSites[0])))) return false;
    Log("stairstack: logging refused stair placements (step names in docs/999)");
    return true;
}
