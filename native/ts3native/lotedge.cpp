// [LotEdge] Enabled (default 1), docs/2105. A lot is placed, moved or turned in Edit Town: EA first gives every corner of the upper levels
// the height "ground + 3 m a level" (0xA99190) and then writes the saved heights (0xA8D600), but for no corner on the border of the lot, on
// any level. For the ground that is right, it has to meet the terrain around the lot. A foundation, a deck or a floor that reaches the border
// upstairs comes back with that side at the wrong height. [verified, capstone; seen in game]
// Fix: after EA's loop, a border corner of another level gets its saved height too, if that is not the plain "ground + 3 m a level".
static const DWORD LOE_WRITE = TS3A(0x00A8D600), LOE_TURN = TS3A(0x00CB3210);
static const u8 kLoePro[] = {0x83, 0xEC, 0x34, 0x53, 0x55, 0x8B, 0x6C, 0x24, 0x40};
typedef void(__fastcall* LoeWrite)(void* fm, void*, u8* grid, float** saved, u8* head, int nx, int nz);
typedef void(__fastcall* LoeTurn)(void* turn, void*, int x, int z, int* tx, int* tz);
static LoeWrite g_loeOrig;
static const float kLoeStorey = 3.0f;  // what 0xAB1C40 returns
// grid: +4 corners in x, +8 in z, +0xC levels, +0x10 heights. head: +0x24 the lowest level (0 = the ground), +0x34 what the lot is raised by
static int LoeBorder(u8* grid, const float* saved, u8* head, int nx, int nz, LoeTurn turn) {
    const int w = *(int*)(grid + 4), d = *(int*)(grid + 8), levels = *(int*)(grid + 0xC), ground = -*(int*)(head + 0x24);
    float* out = *(float**)(grid + 0x10);
    int n = 0;
    if (ground < 0 || ground >= levels) return 0;
    for (int x = 0; x < nx; x++)
        for (int z = 0; z < nz; z++) {
            int tx = -1, tz = -1;
            turn(head + 0x64, 0, x, z, &tx, &tz);
            if (tx < 0 || tz < 0 || tx >= w || tz >= d || (tx && tz && tx != w - 1 && tz != d - 1)) continue;
            const float base = saved[(ground * nx + x) * nz + z];
            for (int l = 0; l < levels; l++) {
                const float h = saved[(l * nx + x) * nz + z];
                if (l == ground || fabsf(h - base - kLoeStorey * (l - ground)) < 0.01f) continue;
                out[(l * w + tx) * d + tz] = h + *(float*)(head + 0x34);
                n++;
            }
        }
    return n;
}
static void __fastcall LoeWriteHook(void* fm, void*, u8* grid, float** saved, u8* head, int nx, int nz) {
    g_loeOrig(fm, 0, grid, saved, head, nx, nz);
    if (const int n = LoeBorder(grid, *saved, head, nx, nz, (LoeTurn)LOE_TURN)) Log("lot edge: %d heights on the border of the lot put back", n);
}
static void InstallLotEdge(const wchar_t* ini) {
    if (LOE_WRITE && LOE_TURN && GetPrivateProfileIntW(L"LotEdge", L"Enabled", 1, ini))
        InstallDetour("FloorManager_WriteElevations (lot edge)", LOE_WRITE, kLoePro, sizeof(kLoePro), (void*)LoeWriteHook, (void**)&g_loeOrig);
}
