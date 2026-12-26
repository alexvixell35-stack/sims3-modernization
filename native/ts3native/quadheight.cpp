// [QuadHeight] (2026-12-26, EA-219): an object that goes up or down inside its cell of the scene tree stays in view. docs/2071.
//
// The scene finds what the camera sees with a tree of flat cells (SceneQuadtree). A cell has a height range (+0x24 lowest, +0x28 highest),
// and SceneQuadtree_QueryFrustum 0x705CB0 leaves out the whole cell when the box of that range is out of view. The range grows only where
// an object enters a cell (0x7062C0). The move function 0x705B70 returns at once when the cell stays the same (0x705C7F), so a Sim on the
// stairs or a lifted object can be above the range: with the camera close to it, it is not drawn. [disassembly]
// Fix: both callers of 0x705B70 go through QhMove; when the cell stayed the same, its range takes in the new box, as 0x7062C0 does it (cut
// at the bounds of the tree). The range never shrinks, as in the game. Log "quad height:".
static const DWORD QH_MOVE = TS3A(0x00705B70), QH_SITE1 = TS3A(0x006FAD86), QH_SITE2 = TS3A(0x006FCC43);
struct QuadHeightCounters { volatile LONG mode; LONG moves, grown; float most; };
extern "C" __declspec(dllexport) QuadHeightCounters ts3native_quadheight = {};
typedef void(__fastcall* QhMoveFn)(u8* tree, void*, u8* object, const float* box);
static QhMoveFn g_qhMove;
static DWORD g_qhLogAt;

static float QhCut(float v, float lo, float hi) { return v < lo ? lo : v > hi ? hi : v; }
// Takes [lo, hi] into the range of the cell; the metres it was out of it, 0 = nothing to do.
static float QhGrow(u8* tree, u8* cell, float lo, float hi) {
    const float bottom = *(float*)(tree + 0x54), top = bottom + *(float*)(tree + 0x34);
    lo = QhCut(lo, bottom, top), hi = QhCut(hi, bottom, top);
    float& low = *(float*)(cell + 0x24);
    float& high = *(float*)(cell + 0x28);
    const float down = low - lo, up = hi - high;
    if (!(down > 0) && !(up > 0)) return 0;
    if (down > 0) low = lo;
    if (up > 0) high = hi;
    float& treeLow = *(float*)(tree + 0x64);
    float& treeHigh = *(float*)(tree + 0x68);
    if (lo < treeLow) treeLow = lo;
    if (hi > treeHigh) treeHigh = hi;
    return down > up ? down : up;
}
static void __fastcall QhMove(u8* tree, void*, u8* object, const float* box) {
    u8* const was = object ? *(u8**)(object + 0x1EC) : NULL;
    g_qhMove(tree, NULL, object, box);
    QuadHeightCounters& c = ts3native_quadheight;
    if (!was || *(u8**)(object + 0x1EC) != was || c.mode != 1) return;
    c.moves++;
    const float out = QhGrow(tree, was, box[1], box[5]);
    if (!(out > 0)) return;
    c.grown++;
    if (out > c.most) c.most = out;
    const DWORD tick = GetTickCount();
    if (g_qhLogAt && tick - g_qhLogAt < 60000) return;
    g_qhLogAt = tick;
    Log("quad height: %ld of %ld moves inside a cell left its height range, by up to %.1f m", c.grown, c.moves, c.most);
}
static void InstallQuadHeight(const wchar_t* ini) {
    const int on = GetPrivateProfileIntW(L"QuadHeight", L"Enabled", 1, ini);  // 2 = installed, switch off
    if (!on || !QH_MOVE) return;
    g_qhMove = (QhMoveFn)(uintptr_t)QH_MOVE;
    const CallSite s[] = {{QH_SITE1, QH_MOVE, (void*)QhMove}, {QH_SITE2, QH_MOVE, (void*)QhMove}};
    if (PatchCalls("quad height", s, _countof(s))) ts3native_quadheight.mode = on == 1;
}
