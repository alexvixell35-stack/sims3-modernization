// [SwarmStep] (2026-12-22): bounds the substeps of EA's particle update. Included by ts3native.cpp after dirwatch.cpp.
//
// 0x8FC1E0 (particle, dt, description, effect; cdecl) moves one particle. It cuts dt into steps of 0.01 s (0x106D6CC) and
// runs the attractor force 0x921DF0, its curve 0x8C4130, damping and collision for each step. dt is game time, so at ultra
// speed one frame is many steps per particle: on Icopolis the effects service took 11.9 ms of a 34.8 ms frame at ultra and
// 1.0 ms at normal speed, 93 % of its samples in this loop. EA itself takes one whole-dt step when damping * dt <= 0.05
// (0x106C770, the callers' check).
// Fix: a dt over MaxSteps * 0.01 s is cut into MaxSteps equal steps, or into more when damping needs it (damping * step stays
// <= 0.5, so the damping factor 1 - damping * step stays positive), never into more than EA's count. A shorter dt runs EA's
// steps bit for bit.
// Sites: 0x8FC212 (the step choice, 18 bytes up to 0x8FC224) and 0x8FC45A (the loop's `ja 0x8FC212`). The step lives in
// [esp+34h], the slot EA's loop keeps it in (its particle argument, already in esi).
static const DWORD SP_FIRST = TS3A(0x008FC212), SP_CONT = TS3A(0x008FC224), SP_LOOPCMP = TS3A(0x008FC44D), SP_LOOP = TS3A(0x008FC45A);
// comiss xmm1,[106D6CCh]; mov eax,103ED20h; ja +4; lea eax,[esp+38h]
static const u8 kSpFirst[18] = {0x0F, 0x2F, 0x0D, 0xCC, 0xD6, 0x06, 0x01, 0xB8, 0x20, 0xED, 0x03, 0x01, 0x77, 0x04, 0x8D, 0x44, 0x24, 0x38};
// comiss xmm1,[0F98964h]; movss [esp+38h],xmm1; ja 0x8FC212
static const u8 kSpLoop[19] = {0x0F, 0x2F, 0x0D, 0x64, 0x89, 0xF9, 0x00, 0xF3, 0x0F, 0x11, 0x4C, 0x24, 0x38, 0x0F, 0x87, 0xB2, 0xFD, 0xFF, 0xFF};

static const float kSpEaStep = 0.01f;
static float g_spCap = 0.04f;      // MaxSteps * 0.01 s: up to here EA's own steps
static float g_spMax = 4.0f;       // MaxSteps
static DWORD g_spN;                // bounded updates
static DWORD g_spCont;             // SP_CONT (the selftest's own label there)

// the step for a dt over g_spCap. The 1.0001 keeps rounding from leaving a tiny extra step at the end.
static float SpStepOf(float dt, float damping, float maxSteps) {
    const float need = 2.0f * damping * dt;  // steps for damping * step <= 0.5
    const float step = dt / (need > maxSteps ? need : maxSteps) * 1.0001f;
    return step > kSpEaStep ? step : kSpEaStep;
}

static float __cdecl SpStep(float dt, const u8* desc) {
    Ts3nCounters& k = ts3native_counters;
    const float step = SpStepOf(dt, *(const float*)(desc + 0x130), g_spMax);
    if (++g_spN & 1023) return step;  // render thread only; every 1024th update is counted (the full count passed 2^31 in minutes)
    k.swCapped++;
    if (dt < 1000.0f) {
        k.swSaved += (LONG)(dt / kSpEaStep - dt / step);
        const LONG ms = (LONG)(dt * 1000.0f);
        if (ms > k.swDtMaxMs) k.swDtMaxMs = ms;
    }
    return step;
}

// Entered at 0x8FC212 with xmm1 = dt, ebx = description, [esp+38h] = dt. eax, ecx, edx, xmm0-7 are free there (0x8FC224 loads
// them again). Leaves eax = the address of the step, as EA's code does.
static __declspec(naked) void SpFirst() {
    __asm {
        cmp dword ptr [ts3native_counters.swMode], 0
        je ea
        comiss xmm1, dword ptr [g_spCap]
        jbe ea
        push ebx
        push ecx
        movss dword ptr [esp], xmm1
        call SpStep
        add esp, 8
        fstp dword ptr [esp + 0x34]
        lea eax, [esp + 0x34]
        jmp dword ptr [g_spCont]
    ea:
        comiss xmm1, dword ptr [kSpEaStep]
        lea eax, kSpEaStep
        ja go
        lea eax, [esp + 0x38]
    go:
        jmp dword ptr [g_spCont]
    }
}

// The loop's way back: the same step again, or what is left of dt (xmm1). With EA's step this is EA's choice.
static __declspec(naked) void SpLoop() {
    __asm {
        movss xmm0, dword ptr [esp + 0x34]
        minss xmm0, xmm1
        movss dword ptr [esp + 0x34], xmm0
        lea eax, [esp + 0x34]
        jmp dword ptr [g_spCont]
    }
}

static void InstallSwarmStep(const wchar_t* ini) {
    if (!GetPrivateProfileIntW(L"SwarmStep", L"Enabled", 1, ini)) return;
    if (!SP_FIRST || !Matches((const void*)(uintptr_t)SP_FIRST, kSpFirst, sizeof(kSpFirst)) ||
        !Matches((const void*)(uintptr_t)SP_LOOPCMP, kSpLoop, sizeof(kSpLoop))) {
        Log("SKIP swarm step: the particle update differs at 0x%08lX / 0x%08lX (another build or mod), nothing written", SP_FIRST, SP_LOOPCMP);
        return;
    }
    g_spMax = (float)Clamp(GetPrivateProfileIntW(L"SwarmStep", L"MaxSteps", 4, ini), 1, 100);
    g_spCap = g_spMax * kSpEaStep;
    g_spCont = SP_CONT;
    u8 loop[6] = {0x0F, 0x87}, first[5] = {0xE9};
    const LONG relLoop = (LONG)((uintptr_t)SpLoop - (SP_LOOP + 6)), relFirst = (LONG)((uintptr_t)SpFirst - (SP_FIRST + 5));
    memcpy(loop + 2, &relLoop, 4);
    memcpy(first + 1, &relFirst, 4);
    // the loop first: with EA's step choice still in place it behaves as EA's
    if (!Write((void*)(uintptr_t)SP_LOOP, loop, sizeof(loop)) || !Write((void*)(uintptr_t)SP_FIRST, first, sizeof(first))) {
        Log("FAIL swarm step: VirtualProtect at 0x%08lX / 0x%08lX (err %lu)", SP_LOOP, SP_FIRST, GetLastError());
        return;
    }
    ts3native_counters.swMode = 1;
    Log("OK   swarm step: 0x%08lX, 0x%08lX: a particle step over %.0f ms of game time runs in %.0f substeps (EA: one per 10 ms)", SP_FIRST,
        SP_LOOP, g_spCap * 1000.0f, g_spMax);
}

static void SpLogCounters() {
    const Ts3nCounters& k = ts3native_counters;
    if (!g_spCont) return;
    Log("swarm step: mode %ld, particle updates bounded %ld k, substeps saved %ld k, longest step %ld ms", k.swMode, k.swCapped, k.swSaved, k.swDtMaxMs);
}
