// Selftest of [SoundFrameGuard] (soundframe.cpp, docs/2996): every header in every form, with a copy of what EA's code makes of it.
static int g_sfgtTable;    // number of EA's band table (0xEE4150, 0xEE9090); 0-5 exist
static bool g_sfgtSecond;  // the frame writes a second channel
static int SfgtEa(int version, int rate, int mode) {
    if (version) g_sfgtTable = rate + (version == 3 ? 3 : 0);  // MPEG 2.5 keeps the table of the frame before
    g_sfgtSecond = mode != 3;
    return 1;
}
static int __fastcall SfgtFrame(const u8* self, void*, const u8* data, void*, void*, void*, void*, void*, int) {
    g_sfgtTable = 0, g_sfgtSecond = false;
    const bool loose = self[0x54] && data[0] & 0x80;  // 0xEEE5B0
    if (loose && !(((data[4] << 8) | data[5]) & 0x3FF)) return 1;
    const u8 h = data[!self[0x54] ? 1 : loose ? 6 : 2];
    return SfgtEa(h >> 6, h >> 4 & 3, h >> 2 & 3);
}
static int __fastcall SfgtMp3Hdr(void*, void*, DWORD h) {
    g_sfgtTable = 0;
    return h >> 21 == 0x7FF ? SfgtEa(h >> 19 & 3, h >> 10 & 3, h >> 6 & 3) : -1;
}
static int g_sfgtAnswer;
static int __cdecl SfgtDecode(u8*, const u8*, int) { return g_sfgtAnswer; }
static void TestSoundFrameSilence() {
    g_sfgDecode = g_sfgMp3 = SfgtDecode;
    static float samples[2][1152];
    static u8 self[0x3000];
    u8 buf[0x10] = {};
    *(float**)(buf + 4) = samples[0], *(WORD*)(buf + 0x0E) = 1152, self[0x2E] = 2;
    for (int mp3 = 0; mp3 < 2; mp3++) {
        LONG& left = *(LONG*)(self + (mp3 ? 0x2F24 : 0x40));
        const SfgDecodeFn decode = mp3 ? SfgMp3 : SfgDecode;
        g_sfgtAnswer = mp3 ? 1152 : 47, left = 1000;
        assert(decode(self, buf, 160) == g_sfgtAnswer && left == 1000);  // a good frame: EA's answer
        g_sfgtAnswer = mp3 ? 0 : -1;
        for (float& x : samples[0]) x = 1;
        for (float& x : samples[1]) x = 1;
        assert(decode(self, buf, 160) == 576 && left == 424);
        assert(!samples[0][0] && !samples[0][575] && samples[0][576] == 1 && !samples[1][0] && !samples[1][575] && samples[1][576] == 1);
        assert(decode(self, buf, 160) == 424 && left == 0);  // the end of the block: the next call takes the next one
    }
    g_sfgDecode = g_sfgMp3 = nullptr;
}
static void TestSoundFrameGuard() {
    TestSoundFrameSilence();
    g_sfgFrame = SfgtFrame, g_sfgMp3Hdr = SfgtMp3Hdr;
    int wild[2] = {}, refused = 0;
    for (int on = 0; on < 2; on++)
        for (int form = 0; form < 4; form++)  // EL31; L32P; L32P with loose samples; the same without a frame
            for (int channels = 1; channels <= 2; channels++)
                for (int b = 0; b < 256; b++) {
                    u8 self[0x58] = {}, data[8] = {};
                    self[0x54] = form != 0;
                    data[0] = form > 1 ? 0x80 : 0, data[5] = form == 2 ? 100 : 0;
                    data[form == 0 ? 1 : form == 1 ? 2 : 6] = (u8)b;
                    const int r = (on ? SfgFrame : SfgtFrame)(self, nullptr, data, nullptr, nullptr, nullptr, nullptr, nullptr, channels);
                    if (r < 0) refused++;
                    else wild[on] += g_sfgtTable > 5 || (channels == 1 && g_sfgtSecond);
                    assert((r < 0) == (on && form < 3 && ((b >> 4 & 3) == 3 || (channels == 1 && (b >> 2 & 3) != 3))));  // all others go to EA's code
                }
    assert(wild[0] > 0 && !wild[1] && refused == 3 * (64 + 64 + 144) && g_sfgBad == refused);
    for (int on = 0, bad = 0; on < 2; on++, bad = 0) {
        for (DWORD rate = 0; rate < 4; rate++)
            for (DWORD v = 0; v < 4; v++)
                bad += (on ? SfgMp3Hdr : SfgtMp3Hdr)(nullptr, nullptr, 0xFFE29000 | v << 19 | rate << 10) > 0 && g_sfgtTable > 5;
        assert(bad == !on);
    }
    assert(SfgMp3Hdr(nullptr, nullptr, 0x00000C00) == -1 && g_sfgBad == refused + 4);  // no sync: EA's own refusal
    g_sfgBad = 0, g_sfgFrame = nullptr, g_sfgMp3Hdr = nullptr;
}
