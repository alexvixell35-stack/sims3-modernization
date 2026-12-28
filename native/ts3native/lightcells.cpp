// [LightCells] Enabled (default 1), docs/2104, EA-223 and EA-224: which floor tiles lie near an object that blocks lamp light.
// Lighting_MarkCellsWithOccluders 0x6A0430 asks every rectangle and disc of the objects in a room for its range of tiles. Only these
// tiles (one more on each side) get the light the object itself is drawn with; the others stay black. Two of EA's answers are too small
// [verified, capstone; run in an emulator]:
//   rectangle 0x69BCF0: adds the two side directions (length 1) without the side lengths, so every rectangle counts as 1 by 1;
//   disc 0x69C390: with no largest part in the normal (an object turned by 45 degrees) both side directions become the normal itself.
//     It also leaves out the second disc of a pair (two wheels), which is the thickness away.
// Both are replaced: the corners with the real lengths, and the true reach of a disc.
static const DWORD LC_RECT = TS3A(0x0069BCF0), LC_DISC = TS3A(0x0069C390);
static const u8 kLcRectPro[] = {0x55, 0x8B, 0xEC, 0x83, 0xE4, 0xF0, 0x81, 0xEC, 0xB4, 0x00, 0x00, 0x00};
static const u8 kLcDiscPro[] = {0x55, 0x8B, 0xEC, 0x83, 0xE4, 0xF0, 0x81, 0xEC, 0x84, 0x00, 0x00, 0x00};
static const unsigned LC_ABOVE = 0x50;  // EA's start value of the least tile: above every lot
struct LcSpan { float lo, hi; };
static void LcAdd(LcSpan& s, float d) { (d < 0 ? s.lo : s.hi) += d; }
static unsigned LcTile(float v) { return !(v > 0) ? 0 : v >= LC_ABOVE ? LC_ABOVE : (unsigned)v; }
static void LcPut(const LcSpan& s, bool in, unsigned* least, unsigned* most) {
    *least = in ? LcTile(s.lo) : LC_ABOVE;
    *most = in ? LcTile(s.hi) : 0;
}
// m = world to lot, 4 rows of 4 floats; axis 0 = x, 2 = z of the lot.
static float LcDot(const float* v, const float* m, int axis) { return v[0] * m[axis] + v[1] * m[4 + axis] + v[2] * m[8 + axis]; }
static void __fastcall LcRectTiles(const u8* o, void*, const float* m, unsigned* x0, unsigned* z0, unsigned* x1, unsigned* z1) {
    const float *corner = (const float*)(o + 0x60), *normal = (const float*)(o + 0x90), *a = (const float*)(o + 0xA0), *b = (const float*)(o + 0xB0);
    const float thick = *(const float*)(o + 0x10), la = *(const float*)(o + 0xC0), lb = *(const float*)(o + 0xC4);
    LcSpan s[2];
    for (int i = 0; i < 2; i++) {
        s[i].lo = s[i].hi = LcDot(corner, m, i * 2) + m[12 + i * 2];
        LcAdd(s[i], LcDot(a, m, i * 2) * la);
        LcAdd(s[i], LcDot(b, m, i * 2) * lb);
        LcAdd(s[i], LcDot(normal, m, i * 2) * thick);
    }
    const bool in = s[0].hi >= 0 && s[1].hi >= 0;
    LcPut(s[0], in, x0, x1), LcPut(s[1], in, z0, z1);
}
static void __fastcall LcDiscTiles(const u8* o, void*, const float* m, unsigned* x0, unsigned* z0, unsigned* x1, unsigned* z1) {
    const float *centre = (const float*)(o + 0x20), *normal = (const float*)(o + 0x40);
    const float thick = *(const float*)(o + 0x10), r2 = *(const float*)(o + 0x70);
    LcSpan s[2];
    for (int i = 0; i < 2; i++) {
        const float n = LcDot(normal, m, i * 2), flat = 1.0f - n * n;  // m only turns and moves
        const float reach = flat > 0 && r2 > 0 ? sqrtf(r2 * flat) : 0;
        s[i].lo = s[i].hi = LcDot(centre, m, i * 2) + m[12 + i * 2];
        LcAdd(s[i], reach), LcAdd(s[i], -reach);
        LcAdd(s[i], n * thick);
    }
    const bool in = s[0].hi >= 0 && s[1].hi >= 0;
    LcPut(s[0], in, x0, x1), LcPut(s[1], in, z0, z1);
}
static void InstallLightCells(const wchar_t* ini) {
    if (!LC_RECT || !LC_DISC || !GetPrivateProfileIntW(L"LightCells", L"Enabled", 1, ini)) return;
    InstallDetour("RectOccluder_GetCellBounds (light cells)", LC_RECT, kLcRectPro, sizeof(kLcRectPro), (void*)LcRectTiles);
    InstallDetour("DiscOccluder_GetCellBounds (light cells)", LC_DISC, kLcDiscPro, sizeof(kLcDiscPro), (void*)LcDiscTiles);
}
