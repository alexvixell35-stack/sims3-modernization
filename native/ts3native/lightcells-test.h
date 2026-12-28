// Selftest of [LightCells] (lightcells.cpp, docs/2104). LcxEa* give what EA's 0x69BCF0 and 0x69C390 give (checked against them in an emulator).
struct LcxOcc { alignas(16) float f[0x100 / 4]; };
static LcxOcc LcxRect(float x, float z, float la, float lb, float turn, float thick) {  // a flat rectangle at (x, z), side a turned from the x axis
    LcxOcc o = {};
    const float c = cosf(turn), s = sinf(turn);
    o.f[0x10 / 4] = thick, o.f[0x60 / 4] = x, o.f[0x64 / 4] = 1, o.f[0x68 / 4] = z;
    o.f[0x94 / 4] = -1, o.f[0xA0 / 4] = c, o.f[0xA8 / 4] = s, o.f[0xB0 / 4] = -s, o.f[0xB8 / 4] = c, o.f[0xC0 / 4] = la, o.f[0xC4 / 4] = lb;
    return o;
}
static LcxOcc LcxDisc(float x, float z, float r, float nx, float ny, float nz, float thick) {
    LcxOcc o = {};
    o.f[0x10 / 4] = thick, o.f[0x20 / 4] = x, o.f[0x24 / 4] = 1, o.f[0x28 / 4] = z, o.f[0x40 / 4] = nx, o.f[0x44 / 4] = ny, o.f[0x48 / 4] = nz, o.f[0x70 / 4] = r * r;
    return o;
}
static bool LcxIs(void(__fastcall* f)(const u8*, void*, const float*, unsigned*, unsigned*, unsigned*, unsigned*), const LcxOcc& o, unsigned x0, unsigned z0, unsigned x1, unsigned z1) {
    static const float lot[16] = {1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1, 0, -100, 0, -200, 1};  // the lot starts at 100, 200
    unsigned g[4] = {99, 99, 99, 99};
    f((const u8*)o.f, NULL, lot, &g[0], &g[1], &g[2], &g[3]);
    return g[0] == x0 && g[1] == z0 && g[2] == x1 && g[3] == z1;
}
static void __fastcall LcxEaRect(const u8* o, void*, const float* m, unsigned* x0, unsigned* z0, unsigned* x1, unsigned* z1) {
    LcxOcc one;
    memcpy(one.f, o, sizeof(one.f));
    one.f[0xC0 / 4] = one.f[0xC4 / 4] = 1;  // the lengths are not read
    LcRectTiles((const u8*)one.f, NULL, m, x0, z0, x1, z1);
}
static void TestLightCells() {
    const LcxOcc bed = LcxRect(103.5f, 202.5f, 4.25f, 2.5f, 0, 0);
    assert(LcxIs(LcxEaRect, bed, 3, 2, 4, 3));   // EA: 1 by 1
    assert(LcxIs(LcRectTiles, bed, 3, 2, 7, 5));
    assert(LcxIs(LcRectTiles, LcxRect(103.5f, 202.5f, 1, 1, 0, 0), 3, 2, 4, 3));             // a rectangle of 1 by 1: as EA
    assert(LcxIs(LcRectTiles, LcxRect(110.5f, 210.5f, 4, 1, 3.1415927f, 0), 6, 9, 10, 10));  // turned round
    assert(LcxIs(LcRectTiles, LcxRect(110.5f, 210.5f, 4, 1, 0.7853982f, 0), 9, 10, 13, 14));
    LcxOcc side = LcxRect(105.5f, 205.5f, 3, 1, 0, -2);  // upright, with a second side 2 away
    side.f[0x94 / 4] = 0, side.f[0x98 / 4] = 1, side.f[0xB0 / 4] = side.f[0xB8 / 4] = 0, side.f[0xB4 / 4] = 1;
    assert(LcxIs(LcRectTiles, side, 5, 3, 8, 5));
    assert(LcxIs(LcRectTiles, LcxRect(98.5f, 197.5f, 4, 4, 0, 0), 0, 0, 2, 1));     // over the edge of the lot
    assert(LcxIs(LcRectTiles, LcxRect(90.5f, 205.5f, 4, 4, 0, 0), 0x50, 0x50, 0, 0));  // wholly before it: no tile
    assert(LcxIs(LcDiscTiles, LcxDisc(105.5f, 205.5f, 2, 0, 1, 0, 0), 3, 3, 7, 7));    // lies flat
    assert(LcxIs(LcDiscTiles, LcxDisc(105.5f, 205.5f, 2, 1, 0, 0, 0), 5, 3, 5, 7));    // stands across x
    const float h = 0.70710678f;
    assert(LcxIs(LcDiscTiles, LcxDisc(105.5f, 205.5f, 2, h, 0, h, 0), 4, 4, 6, 6));    // turned by 45 degrees
    assert(LcxIs(LcDiscTiles, LcxDisc(105.5f, 205.5f, 0.375f, -1, 0, 0, -2), 5, 5, 7, 5));  // a pair of wheels
}
