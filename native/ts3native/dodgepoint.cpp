// docs/12633 [DodgePoint]: a walking Sim's path point round another Sim uses the point that passed the test. Included by
// ts3native.cpp after simloop.cpp (SimPumpAdd).
//
// 0x85B670 (from 0x85C590 / 0x85BFC0 <- 0x85D980, every walk that comes near another Sim) turns one path point round one
// Sim. It tries three turns: 2.0 a, 2.4 a, then 2.0 a to the other side, and takes the first one whose point lies outside
// the circle round that Sim (R^2 at [esp+6Ch], centre at [esp+40h]). Only the first try is stored ([esp+100h], 0x85BA2E):
// the second (xmm2 at 0x85BBDF) and the third (xmm1 at 0x85BD6F) are tested and dropped, so when one of them passes, the
// footprint test 0x85B470, the level test 0x85AD90 and the write 0x85BF8D all use the first point, the one just found to be
// too close [verified disassembly]. Fix: both tries store their point before their test. If the test then fails, the
// next try overwrites it or the function returns 2 without using it, as before.
//
// Three 5-8 byte sites become jumps to stubs; esp does not move in them. The third site (the write) changes nothing: it
// counts points still inside the circle. Enabled: 1 = on, 2 = test mode (on and off in turns of 60 s, one line per turn).
static const DWORD DP_TRY2 = TS3A(0x0085BBDF), DP_TRY3 = TS3A(0x0085BD6F), DP_OUT = TS3A(0x0085BF8D);
static const u8 kDpTry2[5] = {0x0F, 0x5C, 0x54, 0x24, 0x40};                    // subps xmm2,[esp+40h]
static const u8 kDpTry3[5] = {0x0F, 0x5C, 0x4C, 0x24, 0x40};                    // subps xmm1,[esp+40h]
static const u8 kDpOut[8] = {0x0F, 0x28, 0x84, 0x24, 0x00, 0x01, 0x00, 0x00};  // movaps xmm0,[esp+100h]
static DWORD g_dpTry2C = DP_TRY2 + 5, g_dpTry3C = DP_TRY3 + 5, g_dpOutC = DP_OUT + 8;  // stub targets (selftest swaps them)
static volatile LONG g_dpOn;                                       // the stubs store the point (test mode flips it)
static volatile LONG g_dpN2, g_dpN3, g_dpHalf, g_dpClear, g_dpClose;  // tries 2 / 3 made, half turns (footprint), points outside / inside
static volatile float g_dpMin = 1.0f;                              // smallest (distance / R)^2 written since the last line

static __declspec(naked) void DpStub2() {
    __asm {
        cmp dword ptr [g_dpOn], 0
        je keep
        movaps xmmword ptr [esp + 0x100], xmm2
    keep:
        lock inc dword ptr [g_dpN2]
        subps xmm2, xmmword ptr [esp + 0x40]
        jmp dword ptr [g_dpTry2C]
    }
}
static __declspec(naked) void DpStub3() {
    __asm {
        cmp dword ptr [g_dpOn], 0
        je keep
        movaps xmmword ptr [esp + 0x100], xmm1
    keep:
        lock inc dword ptr [g_dpN3]
        subps xmm1, xmmword ptr [esp + 0x40]
        jmp dword ptr [g_dpTry3C]
    }
}
// xmm0 = the point as the game loads it; xmm1-xmm3 and the flags are dead at the return target (xor eax,eax; test bl,bl)
static __declspec(naked) void DpStubOut() {
    __asm {
        movaps xmm0, xmmword ptr [esp + 0x100]
        test bl, bl
        jne half
        movaps xmm1, xmm0
        subps xmm1, xmmword ptr [esp + 0x40]
        mulps xmm1, xmm1
        movaps xmm2, xmm1
        shufps xmm2, xmm2, 1
        movaps xmm3, xmm1
        shufps xmm3, xmm3, 2
        addss xmm1, xmm2
        addss xmm1, xmm3
        comiss xmm1, dword ptr [esp + 0x6C]
        ja outside
        lock inc dword ptr [g_dpClose]
        divss xmm1, dword ptr [esp + 0x6C]
        minss xmm1, dword ptr [g_dpMin]
        movss dword ptr [g_dpMin], xmm1
        jmp dword ptr [g_dpOutC]
    outside:
        lock inc dword ptr [g_dpClear]
        jmp dword ptr [g_dpOutC]
    half:
        lock inc dword ptr [g_dpHalf]
        jmp dword ptr [g_dpOutC]
    }
}

static void DpJump(u8* site, const void* stub, size_t n) {
    u8 b[8] = {0xE9, 0, 0, 0, 0, 0x90, 0x90, 0x90};
    *(LONG*)(b + 1) = (LONG)((uintptr_t)stub - ((uintptr_t)site + 5));
    Write(site, b, n);  // DllMain: no Sim walks yet
}
static bool DpPatch(u8* t2, u8* t3, u8* out) {  // all three or none
    if (!Matches(t2, kDpTry2, sizeof(kDpTry2)) || !Matches(t3, kDpTry3, sizeof(kDpTry3)) || !Matches(out, kDpOut, sizeof(kDpOut))) return false;
    DpJump(out, (const void*)&DpStubOut, sizeof(kDpOut));
    DpJump(t2, (const void*)&DpStub2, sizeof(kDpTry2));
    DpJump(t3, (const void*)&DpStub3, sizeof(kDpTry3));
    return true;
}

static bool g_dpTest;
static DWORD g_dpTick;
static LONG g_dpLines;
static void __cdecl DpPump() {
    const DWORD now = GetTickCount();
    if (now - g_dpTick < (g_dpTest ? 60000u : 600000u)) return;
    g_dpTick = now;
    const LONG n2 = InterlockedExchange(&g_dpN2, 0), n3 = InterlockedExchange(&g_dpN3, 0), h = InterlockedExchange(&g_dpHalf, 0);
    const LONG in = InterlockedExchange(&g_dpClose, 0), ok = InterlockedExchange(&g_dpClear, 0);
    const float m = g_dpMin;
    g_dpMin = 1.0f;
    if ((n2 || h || in || ok) && ++g_dpLines <= 400)
        Log("dodgepoint: %s: points written %ld (outside the circle %ld, still inside %ld, nearest %ld%% of R^2), half turns %ld, "
            "second tries %ld, third tries %ld", g_dpOn ? "on" : "off", in + ok, ok, in, (LONG)(m * 100.0f), h, n2, n3);
    if (g_dpTest) g_dpOn = !g_dpOn;
}

static bool ApplyDodgePoint(const wchar_t* ini) {
    const UINT mode = GetPrivateProfileIntW(L"DodgePoint", L"Enabled", 0, ini);
    if (!mode) return false;
    if (!DpPatch((u8*)(uintptr_t)DP_TRY2, (u8*)(uintptr_t)DP_TRY3, (u8*)(uintptr_t)DP_OUT)) {
        Log("SKIP dodgepoint: bytes at 0x%08lX, 0x%08lX or 0x%08lX differ: not installed", DP_TRY2, DP_TRY3, DP_OUT);
        return false;
    }
    g_dpTest = mode == 2, g_dpOn = g_dpTest ? 0 : 1, g_dpTick = GetTickCount();
    const bool pump = SimPumpAdd(DpPump, "dodgepoint: count line");
    Log("OK   dodgepoint (docs/12633): a path point round another Sim is the one that passed the test%s%s",
        g_dpTest ? " (TEST MODE: off and on in turns of 60 s)" : "", pump ? "" : " (no count line: no sim pump slot)");
    return true;
}
