// [SwarmStep] (swarmstep.cpp): the step choice and both stubs on a fake frame of 0x8FC1E0
#pragma once
static DWORD g_spTestTo;
static __declspec(naked) void SpTestBack() {
    __asm {
        fld dword ptr [eax]
        add esp, 0x40
        pop ebx
        ret
    }
}
// [esp+34h] = keep, [esp+38h] = xmm1 = dt, ebx = desc, then the stub; returns the step it chose
static __declspec(naked) float __cdecl SpTestRun(float /*dt*/, const u8* /*desc*/, float /*keep*/) {
    __asm {
        push ebx
        sub esp, 0x40
        movss xmm1, dword ptr [esp + 0x48]
        mov ebx, dword ptr [esp + 0x4C]
        movss xmm0, dword ptr [esp + 0x50]
        movss dword ptr [esp + 0x34], xmm0
        movss dword ptr [esp + 0x38], xmm1
        jmp dword ptr [g_spTestTo]
    }
}
static int SpTestSteps(float dt, const u8* desc) {
    g_spTestTo = (DWORD)(uintptr_t)SpFirst;
    float h = SpTestRun(dt, desc, 7.0f), left = dt - h;
    int n = 1;
    g_spTestTo = (DWORD)(uintptr_t)SpLoop;
    while (left > 0.0f) h = SpTestRun(left, desc, h), left -= h, n++;
    return n;
}
static void TestSwarmStep() {
    Ts3nCounters& k = ts3native_counters;
    const DWORD cont0 = g_spCont;
    const LONG mode0 = k.swMode;
    static u8 desc[0x140];
    float& damping = *(float*)(desc + 0x130);
    g_spCont = (DWORD)(uintptr_t)SpTestBack;
    damping = 1.0f;
    k.swMode = 0;
    int ea = 0;
    for (float left = 0.5f; left > 0.0f; ea++) left -= left > 0.01f ? 0.01f : left;
    assert(SpTestSteps(0.5f, desc) == ea);         // off: EA's count
    k.swMode = 1, g_spN = 0, k.swCapped = k.swSaved = k.swDtMaxMs = 0;
    g_spTestTo = (DWORD)(uintptr_t)SpFirst;
    assert(SpTestRun(0.004f, desc, 7.0f) == 0.004f && SpTestRun(0.03f, desc, 7.0f) == 0.01f && g_spN == 0);  // short dt: EA's step
    g_spN = 1023;                                  // the next bounded update is the counted one
    assert(SpTestSteps(0.5f, desc) == 4 && k.swCapped == 1 && k.swSaved >= 45 && k.swDtMaxMs == 500);
    damping = 0.0f;
    assert(SpTestSteps(2.0f, desc) == 4);          // no damping (particle type 1): the bound alone, no division by it
    damping = 10.0f;
    assert(SpTestSteps(0.5f, desc) == 10);         // damping * step <= 0.5
    damping = 1000.0f;
    assert(SpStepOf(0.5f, 1000.0f, 4.0f) == 0.01f);  // never more steps than EA
    g_spCont = cont0, k.swMode = mode0, k.swCapped = k.swSaved = k.swDtMaxMs = 0;
    puts("swarm step: off and short steps as EA, a long step in 4, more with strong damping, never more than EA: ok");
}
