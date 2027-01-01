// [StartSplash] (2027-01-01): the steps of the game's start do not wait for the animations of the start screen. docs/2296.
//
// 25 of the start steps are GameUtils.StartupYield: the script sleeps and the start screen (0xEC8360) is told to move on. The screen wakes
// the script only when nothing moves: after the picture has slid (1 s, every 5 s) and after the line of text was shown for its time (the
// tick 0xEC7AF0). [disassembly, sampled] The wake (0xEC7A10) is one posted message, so nothing else depends on when it comes.
// Yield: the script is woken in every case, the animations go on. Tick: no second wake, which could end a later sleep of the same task.
static const DWORD SSP_YIELD = TS3A(0x00EC8482), SSP_TICK = TS3A(0x00EC7C6E);
static const u8 SSP_YIELD_WAS[18] = {  // jmp out; cmp [esi+2E0h], bl; jne out; cmp [esi+2E2h], bl; jne out; (wake)
    0xEB, 0x17, 0x38, 0x9E, 0xE0, 0x02, 0, 0, 0x75, 0x0F, 0x38, 0x9E, 0xE2, 0x02, 0, 0, 0x75, 0x07};
static const u8 SSP_YIELD_NOW[18] = {  // jmp wake; both jne: nothing
    0xEB, 0x10, 0x38, 0x9E, 0xE0, 0x02, 0, 0, 0x90, 0x90, 0x38, 0x9E, 0xE2, 0x02, 0, 0, 0x90, 0x90};
static const u8 SSP_TICK_WAS[5] = {0xE8, 0x9D, 0xFD, 0xFF, 0xFF};  // call 0xEC7A10
static const u8 SSP_TICK_NOW[5] = {0x0F, 0x1F, 0x44, 0, 0};        // nop

static bool SspApply(u8* yield, u8* tick) {  // both or none
    if (!Matches(yield, SSP_YIELD_WAS, 18) || !Matches(tick, SSP_TICK_WAS, 5))
        return Log("SKIP start screen waits: other code, nothing written"), false;
    if (!Write(yield, SSP_YIELD_NOW, 18) || !Write(tick, SSP_TICK_NOW, 5))
        return Log("FAIL start screen waits: VirtualProtect (err %lu)", GetLastError()), false;
    return Log("OK   start screen waits: the start does not wait for the pictures (0x%08X, 0x%08X)", SSP_YIELD, SSP_TICK), true;
}
static void InstallStartSplash(const wchar_t* ini) {
    if (!SSP_YIELD || !GetPrivateProfileIntW(L"StartSplash", L"NoWait", 1, ini)) return;
    if (GetModuleHandleW(L"FasterLoadingScreen.asi")) return Log("start screen waits: left to Faster Loading Screen");
    SspApply((u8*)(uintptr_t)SSP_YIELD, (u8*)(uintptr_t)SSP_TICK);
}
