// Selftest of [PngFast] (pngfast.cpp): only the level changes, and only in the expected instruction.
static void TestPngFast() {
    static u8 site[] = {0xC7, 0x86, 0xB4, 0, 0, 0, 0xFF, 0xFF, 0xFF, 0xFF, 0xA8};
    assert(PnfPatch(site) && *(int*)(site + 6) == 1 && site[5] == 0 && site[10] == 0xA8);
    assert(!PnfPatch(site));  // already changed: left alone
    printf("png fast: level 1 at the one place\n");
}
