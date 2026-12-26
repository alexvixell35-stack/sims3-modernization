// [PngFast] (2026-12-25): the game's pictures are packed with the fast zlib level. docs/2086.
//
// Portraits of Sims and pictures of objects go into the thumbnail caches as PNG. libpng packs them on the main thread (0x445690, seven
// callers; the only user of the deflate code) with zlib's default level 6. [measured, Icopolis 1225br: 12 portraits a minute, 3 to 7 ms
// each] The level is one constant in png_write_IHDR (0x4403BD, png_ptr+0xB4). Fix: level 1. A PNG holds the same pixels at every level.
// [measured, 30 pictures of ObjectThumbnails.package: 1.41 -> 0.44 ms, file size + 9 %]
static const DWORD PNF_SITE = TS3A(0x004403BD);  // mov dword ptr [esi+0B4h], -1

static bool PnfPatch(u8* site) {
    static const u8 want[] = {0xC7, 0x86, 0xB4, 0, 0, 0, 0xFF, 0xFF, 0xFF, 0xFF}, fast[] = {1, 0, 0, 0};
    return Matches(site, want, sizeof(want)) && Write(site + 6, fast, sizeof(fast));
}
static void InstallPngFast(const wchar_t* ini) {
    if (!GetPrivateProfileIntW(L"PngFast", L"Enabled", 1, ini) || !PNF_SITE) return;
    Log(PnfPatch((u8*)(uintptr_t)PNF_SITE) ? "OK   png fast: pictures are packed with zlib level 1" : "SKIP png fast: the code at 0x%08X differs", PNF_SITE);
}
