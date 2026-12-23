// Self-test of framepace.cpp: a made-up device and S3SS's nine bytes.
#pragma once
static char g_fptSeen[16];
static int g_fptSleep;
static void FptAdd(char ch) { const size_t n = strlen(g_fptSeen); assert(n < 15); g_fptSeen[n] = ch, g_fptSeen[n + 1] = 0; }
static void __stdcall FptLimit(u8*) { FptAdd('W'); Sleep(g_fptSleep); }
static long __stdcall FptEndScene(u8*) { FptAdd('E'); return 0; }
static void __fastcall FptPresent(u8* device) {  // as 0x611680: ends an open scene, then shows
    if (device[0x8C]) device[0x8C] = 0, FptAdd('E');
    FptAdd('P');
}
static void FptFrame(u8* device, u8* site, const char* want) {
    g_fptSeen[0] = 0, device[0x8C] = 1;
    FpPresentHook(device);
    if (site[2] == 0xE8) ((FpLimitFn)((uintptr_t)(site + 7) + *(LONG*)(site + 3)))(device);  // the game goes through S3SS's call
    assert(!strcmp(g_fptSeen, want));
}
static void TestFramePace() {
    FramePaceCounters& c = ts3native_framepace;
    const FramePaceCounters keep = c;
    u8* const site0 = g_fpSite;
    const FpPresentFn present0 = g_fpPresent;
    static u8 site[9], device[0x100];
    static DWORD vtable[0xAC / 4], *d3d = vtable;
    const u8 game[9] = {0x80, 0xBE, 0x8D, 0, 0, 0, 0, 0x5E, 0x74};
    u8 s3ss[9] = {0x3E, 0x56, 0xE8, 0, 0, 0, 0, 0x5E, 0xEB};
    *(LONG*)(s3ss + 3) = (LONG)((uintptr_t)FptLimit - (uintptr_t)(site + 7));
    vtable[0xA8 / 4] = (DWORD)(uintptr_t)FptEndScene, *(DWORD***)(device + 0xC) = (DWORD**)&d3d;
    memset((void*)&c, 0, sizeof(c));
    g_fpSite = site, g_fpPresent = FptPresent, g_fpShown.QuadPart = 0, g_fptSleep = 0, g_fpEnd = true;

    memcpy(site, game, 9);
    c.mode = 1, FptFrame(device, site, "EP");  // no limiter there
    assert(!g_fpLimit);
    memcpy(site, s3ss, 9);
    FptFrame(device, site, "EWP");
    c.mode = 0, FptFrame(device, site, "EPW");
    c.mode = 1, *(DWORD*)(device + 0xEC) = 1, FptFrame(device, site, "WEP");  // somebody waits for the end of the scene: left to the game
    *(DWORD*)(device + 0xEC) = 0, device[0x8D] = 1, FptFrame(device, site, "EPW");  // device lost
    device[0x8D] = 0;
    memcpy(site, game, 9), FptFrame(device, site, "EP");  // switched off in S3SS's window, and on again
    memcpy(site, s3ss, 9), FptFrame(device, site, "EWP"), FptFrame(device, site, "EWP");

    g_fpEnd = false, FptFrame(device, site, "WEP");  // another build's Present: its EndScene stays where it is
    g_fpEnd = true, g_fptSleep = 5;
    for (int i = 0; i < 4; i++) FptFrame(device, site, "EWP");
    assert(c.s[1].frames >= 4 && c.s[1].us >= 15000 && c.s[1].waitUs >= 15000);
    memcpy((void*)&c, &keep, sizeof(c));
    g_fpSite = site0, g_fpPresent = present0, g_fpLimit = NULL, g_fpShown.QuadPart = 0, g_fpLastUs = 0, g_fpDone = g_fpEnd = false;
    printf("frame pace: ok\n");
}
