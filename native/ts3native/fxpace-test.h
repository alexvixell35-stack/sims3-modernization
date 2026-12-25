// Selftest of [FxPace] (fxpace.cpp): who waits, that no time is lost, and the stack of the hook.
static float g_fxpTestTime; static LONG g_fxpTestRuns; static u8* g_fxpTestThis; static float g_fxpTestDetail;
static void __fastcall FxpTestEffect(u8* effect, void*, float dt, float detail, LONG* stats) { g_fxpTestTime += dt, g_fxpTestRuns++, g_fxpTestThis = effect, g_fxpTestDetail = detail, ++*stats; }
static void TestFxPace() {
    const float cam[3] = {0, 0, 0}, back[3] = {0, 0, 1};  // looks along -z
    const float near1[3] = {0, 0, 30}, behind[3] = {0, 0, 50}, front[3] = {0, 0, -100}, mid[3] = {10, 0, -200}, far1[3] = {10, 0, -400}, side[3] = {200, 0, -20};
    assert(FxpEvery(cam, back, near1) == 1 && FxpEvery(cam, back, behind) == 8 && FxpEvery(cam, back, front) == 1);
    assert(FxpEvery(cam, back, mid) == 2 && FxpEvery(cam, back, far1) == 4 && FxpEvery(cam, back, side) == 8);
    static u8 view[0x100], manager[0x200], group[0x40], fx[64][0x280];
    memcpy(view + 0x68, back, 12), memcpy(view + 0x8C, cam, 12);
    *(float*)(manager + 0x1C4) = 0.4f, *(u8**)(group + 0x14) = manager, *(u8**)(group + 0x18) = view;
    const FxpEffectFn was = g_fxpEffect;
    const LONG mode = ts3native_fxpace.mode;
    g_fxpEffect = FxpTestEffect, ts3native_fxpace.mode = 1;
    LONG stats = 0, most = 0;
    for (int i = 0; i < 64; i++) memcpy(fx[i] + 0x258, behind, 12);
    for (int f = 0; f < 80; f++) {
        g_fxpFrame++;
        const LONG before = g_fxpTestRuns;
        for (int i = 0; i < 64; i++) FxpUpdate(fx[i] + 4, FXP_FROM[0], group, 0.016f, 0, &stats);
        most = max(most, g_fxpTestRuns - before);
    }
    assert(g_fxpTestRuns == 640 && stats == 640 && most < 40);  // an eighth, spread over the frames
    float owed = 0;
    for (DWORD i = 0; i < FXP_SLOTS; i++) owed += g_fxpTab[i].wait;
    assert(fabsf(g_fxpTestTime + owed - 64 * 80 * 0.016f) < 0.05f);  // no time lost
    memcpy(fx[0] + 0x258, front, 12);  // turns into view: runs in this frame with what it is owed
    g_fxpFrame++, g_fxpTestTime = 0;
    const float owed0 = FxpFind(fx[0] + 4)->wait;
    FxpUpdate(fx[0] + 4, FXP_FROM[0], group, 0.016f, 0, &stats);
    assert(fabsf(g_fxpTestTime - owed0 - 0.016f) < 1e-5f && FxpFind(fx[0] + 4)->wait == 0);
    g_fxpTestRuns = 0;
    FxpUpdate(fx[1] + 4, 0x12345678, group, 0.016f, 1, &stats);  // a part of another effect
    memcpy(fx[1] + 0x258, far1, 12), memcpy(fx[3] + 0x258, behind, 12);
    for (int f = 0; f < 8; f++) g_fxpFrame++, FxpUpdate(fx[1] + 4, FXP_FROM[1], group, 0.39f, 1, &stats);
    assert(g_fxpTestRuns == 9);  // in view a long step never waits: the sum would be over the game's longest step
    g_fxpTestTime = 0, g_fxpTestRuns = 0;
    for (int f = 0; f < 16; f++) g_fxpFrame++, FxpUpdate(fx[3] + 4, FXP_FROM[1], group, 0.39f, 1, &stats);
    // out of view it waits, and the sum stops at the longest step; its address picks the frame, so the first run may hold one step only (0.39)
    assert(g_fxpTestRuns == 2 && g_fxpTestTime > 0.7899f && g_fxpTestTime < 0.8001f);
    g_fxpTestRuns = 2;
    // the naked hook hands the arguments on and cleans up its three
    u8* const self = fx[2] + 4; LONG* const ps = &stats; u8* const grp = group; DWORD sp0, sp1; const float dt = 0.5f, detail = 0.25f;
    __asm {
        push ebx
        mov sp0, esp
        mov ebx, grp
        push ps
        push detail
        push dt
        mov ecx, self
        call FxpEffectHook
        mov sp1, esp
        pop ebx
    }
    assert(sp0 == sp1 && g_fxpTestThis == self && g_fxpTestDetail == 0.25f && g_fxpTestRuns == 3);
    g_fxpEffect = was, ts3native_fxpace.mode = mode;
    memset(g_fxpTab, 0, sizeof g_fxpTab);
}
