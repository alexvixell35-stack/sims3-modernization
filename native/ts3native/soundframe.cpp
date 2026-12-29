// [SoundFrameGuard] Enabled (default 1), docs/2996. EA's sound decoder (Layer III, EA's own packed form and .mp3) takes the header of every frame as
// it is. In a damaged sound that ends the game:
//   - 2 bits give the sample rate, and 3 is reserved. EA makes band table 6 of it (0xEE4150, 0xEE9090), but only tables 0-5 exist (0x10F9E90). The
//     bytes behind them are other data, so 0xEE45B0 scales samples 60 KB beyond its buffer on the stack: a crash at 0xED6BA7.
//   - a stereo frame in a mono sound: the decoder writes the second channel through a pointer that nobody set, a crash at 0xEE8EF2.
//   - EA's own answer to a frame that cannot be decoded is wrong too: 0xED1420 takes the -1 of 0xEEEE40 for 65535 samples and plays what lies behind
//     its buffer, and with the 0 of 0xEED710 (.mp3) it asks again without end.
// [verified: a player's crash report, whose address and end of the bad band are table 6, band 11; both crashes repeated in game]
// Fix: such a frame is refused, and the rest of the block is silence with the length it should have. The next block is decoded as always.
static const DWORD SFG_FRAME = TS3A(0x00EEEB60), SFG_DECODE = TS3A(0x00EEEE40), SFG_MP3 = TS3A(0x00EED710), SFG_HDRCALL = TS3A(0x00EEC60B);
typedef int(__fastcall* SfgFrameFn)(const u8* self, void*, const u8* data, void* out, void* dec, void* count, void* skip, void* left, int channels);
typedef int(__cdecl* SfgDecodeFn)(u8* self, const u8* buf, int want);
typedef int(__fastcall* SfgMp3HdrFn)(void* dec, void*, DWORD header);
static SfgFrameFn g_sfgFrame;
static SfgDecodeFn g_sfgDecode, g_sfgMp3;
static SfgMp3HdrFn g_sfgMp3Hdr;
static volatile LONG g_sfgBad;
static const u8 kSfgFrame[] = {0x83, 0xEC, 0x38, 0x8B, 0x44, 0x24, 0x3C, 0x53, 0x55};         // sub esp,38; mov eax,[esp+3C]; push ebx; push ebp
static const u8 kSfgDecode[] = {0x83, 0xEC, 0x20, 0x53, 0x55, 0x56, 0x8B, 0x74, 0x24, 0x30};  // sub esp,20; ...; mov esi,[esp+30]
static const u8 kSfgMp3[] = {0x53, 0x56, 0x8B, 0x74, 0x24, 0x0C, 0x33, 0xDB, 0x39, 0x9E, 0x24, 0x2F, 0x00, 0x00};  // ...; cmp [esi+2F24],ebx
static const u8 kSfgMp3Hdr[] = {0x51, 0x56, 0x8B, 0x74, 0x24, 0x0C};                          // push ecx; push esi; mov esi,[esp+0C]
static int SfgRefuse(const char* kind, DWORD header) {
    const LONG n = InterlockedIncrement(&g_sfgBad);
    if (n <= 8) Log("sound frame guard: damaged %s frame (header %lX), the rest of the block is silent (%ld so far)", kind, header, n);
    return -1;
}
// The header of a frame: version 2 bits, sample rate 2, channel mode 2 (3 = mono), extension 2. 0xEEE5B0 finds it the same way.
static const u8* SfgHeader(const u8* self, const u8* data) {
    if (!self[0x54]) return data + 1;                     // the form EL31
    if (!(data[0] & 0x80)) return data + 2;               // L32P, L32S
    return (data[4] & 3) | data[5] ? data + 6 : nullptr;  // the same with loose samples; without a frame at all
}
static int __fastcall SfgFrame(const u8* self, void*, const u8* data, void* out, void* dec, void* count, void* skip, void* left, int channels) {
    const u8* const h = SfgHeader(self, data);
    if (h && ((*h & 0x30) == 0x30 || (channels == 1 && (*h & 0x0C) != 0x0C))) return SfgRefuse("game", *h);
    return g_sfgFrame(self, nullptr, data, out, dec, count, skip, left, channels);
}
static int __fastcall SfgMp3Hdr(void* dec, void*, DWORD header) {
    return (header & 0xFFE00C00) == 0xFFE00C00 ? SfgRefuse("mp3", header) : g_sfgMp3Hdr(dec, nullptr, header);
}
// buf: samples at +4, samples per channel at +0E. left: samples that the block still has to give.
static int SfgSilence(const u8* self, const u8* buf, LONG* left) {
    const LONG n = *left > 0 && *left < 576 ? *left : 576;
    for (int c = 0; c < self[0x2E]; c++) memset(*(float**)(buf + 4) + c * *(const WORD*)(buf + 0x0E), 0, n * 4);
    if (*left > 0) *left -= n;
    return n;
}
static int __cdecl SfgDecode(u8* self, const u8* buf, int want) {
    const int n = g_sfgDecode(self, buf, want);
    return n < 0 ? SfgSilence(self, buf, (LONG*)(self + 0x40)) : n;
}
static int __cdecl SfgMp3(u8* self, const u8* buf, int want) {
    const int n = g_sfgMp3(self, buf, want);
    return n <= 0 ? SfgSilence(self, buf, (LONG*)(self + 0x2F24)) : n;
}
static void InstallSoundFrameGuard(const wchar_t* ini) {
    if (!GetPrivateProfileIntW(L"SoundFrameGuard", L"Enabled", 1, ini)) return;
    // the answer to a refused frame first: a frame is refused only when that is in place
    if (InstallDetour("SoundFrameGuard decode", SFG_DECODE, kSfgDecode, sizeof(kSfgDecode), (void*)SfgDecode, &g_sfgDecode))
        InstallDetour("SoundFrameGuard frame", SFG_FRAME, kSfgFrame, sizeof(kSfgFrame), (void*)SfgFrame, &g_sfgFrame);
    if (!InstallDetour("SoundFrameGuard mp3", SFG_MP3, kSfgMp3, sizeof(kSfgMp3), (void*)SfgMp3, &g_sfgMp3)) return;
    static const u8 kCall[] = {0xE8};  // EA's call of the .mp3 header reader names its address (0xEE9090)
    if (!Matches((const void*)(uintptr_t)SFG_HDRCALL, kCall, 1)) return;
    const DWORD hdr = SFG_HDRCALL + 5 + *(const DWORD*)(uintptr_t)(SFG_HDRCALL + 1);
    InstallDetour("SoundFrameGuard mp3 header", hdr, kSfgMp3Hdr, sizeof(kSfgMp3Hdr), (void*)SfgMp3Hdr, &g_sfgMp3Hdr);
}
