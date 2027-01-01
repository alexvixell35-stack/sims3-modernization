// TestStartSplash ([StartSplash], docs/2296): the real bytes of the decision, run with a stand-in for the wake.
static LONG g_sspWakes;
static void __fastcall SspWakeStandIn(void*) { ++g_sspWakes; }
static LONG SspRun(u8* code, u8* screen, bool moved) {  // esi = screen, bl = 0; moved: the way after a picture began to slide
    g_sspWakes = 0;
    u8* const entry = code + (moved ? 0 : 2);
    __asm {
        push ebx
        push esi
        push edi
        mov esi, screen
        xor ebx, ebx
        call entry
        pop edi
        pop esi
        pop ebx
    }
    return g_sspWakes;
}
static void TestStartSplash() {
    u8* const code = (u8*)VirtualAlloc(nullptr, 64, MEM_COMMIT | MEM_RESERVE, PAGE_EXECUTE_READWRITE);
    u8 tick[5], screen[0x300] = {};
    memcpy(code, SSP_YIELD_WAS, 18), memcpy(tick, SSP_TICK_WAS, 5);
    code[18] = 0x8B, code[19] = 0xCE, code[20] = 0xE8, code[25] = 0xC3;  // mov ecx, esi; call wake; out: ret
    *(DWORD*)(code + 21) = (DWORD)(uintptr_t)SspWakeStandIn - (DWORD)(uintptr_t)(code + 25);
    assert(SspRun(code, screen, false) == 1 && SspRun(code, screen, true) == 0);  // the game: no wake while a picture slides
    screen[0x2E0] = 1;
    assert(SspRun(code, screen, false) == 0);
    screen[0x2E0] = 0, screen[0x2E2] = 1;
    assert(SspRun(code, screen, false) == 0);
    tick[0] = 0x90;
    assert(!SspApply(code, tick) && !memcmp(code, SSP_YIELD_WAS, 18));  // other code: none of the two
    memcpy(tick, SSP_TICK_WAS, 5);
    assert(SspApply(code, tick) && !memcmp(tick, SSP_TICK_NOW, 5));
    for (int i = 0; i < 4; i++) {
        screen[0x2E0] = i & 1, screen[0x2E2] = (i & 2) != 0;
        assert(SspRun(code, screen, false) == 1 && SspRun(code, screen, true) == 1);
    }
    VirtualFree(code, 0, MEM_RELEASE);
}
