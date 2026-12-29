// [PaintShift] Enabled (default 1), docs/2993. A lot from the Library is placed in the middle of a bigger plot. Its objects, walls and heights
// go to (plot - lot) >> 1 whole tiles (0xAC44C0 -> 0xCB3120 on tiles + 1). The terrain paint has 4 samples a tile and its own transform, made
// by the call at 0xAF36ED on tiles * 4 + 1: (plot - lot) * 4 >> 1 samples. When plot and lot differ by an odd number of tiles that is half a
// tile more, so all paint of the lot lies half a tile beside the house, the paths and the fences. [verified, capstone; measured in game]
// Fix: the paint gets 4 times the offset of the objects, from EA's own 0xCB3120. Every other case gives the same numbers as before.
static const DWORD PSH_SITE = TS3A(0x00AF36ED), PSH_XFORM = TS3A(0x00CB3120);
struct PshXf { LONG rot, pos, x, z; };  // turn 0-3, place on the plot 0-8 (4 = middle), offsets
typedef void(__fastcall* PshFn)(PshXf*, void*, LONG plotW, LONG plotD, LONG lotW, LONG lotD, LONG rot, LONG pos);
static PshFn g_pshXform;
static void __fastcall PshXform(PshXf* t, void*, LONG plotW, LONG plotD, LONG lotW, LONG lotD, LONG rot, LONG pos) {
    g_pshXform(t, nullptr, plotW, plotD, lotW, lotD, rot, pos);
    if ((DWORD)rot > 3 || (DWORD)pos > 8) return;  // EA leaves the offsets alone
    PshXf o;
    g_pshXform(&o, nullptr, plotW / 4 + 1, plotD / 4 + 1, lotW / 4 + 1, lotD / 4 + 1, rot, pos);  // tiles * 4 + 1 -> tiles + 1
    if (o.x * 4 == t->x && o.z * 4 == t->z) return;
    Log("paint shift: lot %ldx%ld on a plot of %ldx%ld, paint moved by %ld,%ld quarter tiles", lotW / 4, lotD / 4, plotW / 4, plotD / 4, o.x * 4 - t->x,
        o.z * 4 - t->z);
    t->x = o.x * 4, t->z = o.z * 4;
}
static bool PshPatch(DWORD site, DWORD xform) {
    if (!FpCallOk(site, xform)) return false;
    g_pshXform = (PshFn)(uintptr_t)xform;
    return FpRedirect(site, (const void*)&PshXform);
}
static void InstallPaintShift(const wchar_t* ini) {
    if (!PSH_SITE || !PSH_XFORM || !GetPrivateProfileIntW(L"PaintShift", L"Enabled", 1, ini)) return;
    Log("paint shift: %s", PshPatch(PSH_SITE, PSH_XFORM) ? "installed" : "SKIP, other game code");
}
