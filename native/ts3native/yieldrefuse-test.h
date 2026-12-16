// TestYieldRefuseDiag ([YieldRefuseDiag] yieldrefuse.cpp, docs/537 §40). Included by selftest.cpp.
// Fake interpreter state, frame records (stride 0x130) and method chains in static memory; the hook runs on a fake ebp frame
// and returns through a landing pad as its trampoline.
static DWORD g_yrtEsp;
static __declspec(naked) void YrtLand() {
    __asm {
        mov esp, g_yrtEsp
        pop esi
        pop ebx
        pop edi
        pop ebp
        ret
    }
}
static __declspec(naked) void __cdecl YrtCall(u8* /*fakeEbp*/, DWORD /*ip*/) {  // enters YrThrowHook as EA's block does: ebp = frame, edi = ip
    __asm {
        push ebp
        push edi
        push ebx
        push esi
        mov eax, [esp + 20]
        mov edi, [esp + 24]
        mov g_yrtEsp, esp
        mov ebp, eax
        jmp YrThrowHook
    }
}

static void TestYieldRefuseDiag() {
    static_assert(offsetof(Ts3nCounters, yrOn) == 0x6BC8 && offsetof(Ts3nCounters, yrLinesDropped) == 0x6BD4 && sizeof(Ts3nCounters) == 6902 * 4,
                  "counters v229 layout (docs/registry.md)");
    Ts3nCounters& k = ts3native_counters;
    // method chains: inv+4 = rm, rm+8 = mm, mm+8 = klass (+0x34 class, +0x38 namespace), mm+0x18 = name
    static u8 klass[0x40], mmRun[0x20], mmCtor[0x20], rmRun[0x10], rmCtor[0x10], invRun[8], invCtor[8];
    *(const char**)(klass + 0x34) = "Services", *(const char**)(klass + 0x38) = "Sims3.Gameplay.Services";
    *(u8**)(mmRun + 8) = klass, *(const char**)(mmRun + 0x18) = "Simulate";
    *(u8**)(mmCtor + 8) = klass, *(const char**)(mmCtor + 0x18) = ".cctor";
    *(u8**)(rmRun + 8) = mmRun, *(u8**)(rmCtor + 8) = mmCtor;
    *(u8**)(invRun + 4) = rmRun, *(u8**)(invCtor + 4) = rmCtor;
    static u8 state[0x150], recs[24 * 0x130];
    auto rec = [&](int i) { return recs + i * 0x130; };
    auto set = [&](int i, u8* inv, DWORD fin) { *(u8**)rec(i) = inv, *(DWORD*)(rec(i) + 0x128) = fin; };
    char line[2048];
    int at;
    // 1. not a yieldable state
    memset(state, 0, sizeof(state)), memset(recs, 0, sizeof(recs));
    *(int*)(state + 0x140) = 0, set(0, invRun, 0);
    assert(YrDescribe(state, recs, invRun, 0x37, line, sizeof(line), &at) == YR_FLAG && at == -1);
    assert(strstr(line, "state+0x148 clear") && strstr(line, "depth (state+0x140) 0") && strstr(line, "in Sims3.Gameplay.Services.Services.Simulate ip 0x37"));
    assert(strstr(line, "[0] fin=0 Sims3.Gameplay.Services.Services.Simulate"));
    // 2. a finally running at record 1 (record 2 a .cctor: the first condition in EA's order wins)
    state[0x148] = 1, *(int*)(state + 0x140) = 2;
    set(0, invRun, 0), set(1, invRun, 3), set(2, invCtor, 0);
    assert(YrDescribe(state, recs, invRun, 0x37, line, sizeof(line), &at) == YR_FINALLY && at == 1);
    assert(strstr(line, "finally running) at record 1") && strstr(line, "[1] fin=3 ") && strstr(line, "[2] fin=0 Sims3.Gameplay.Services.Services..cctor"));
    // 3. the .cctor at record 2
    set(1, invRun, 0);
    assert(YrDescribe(state, recs, invRun, 0x37, line, sizeof(line), &at) == YR_CTOR && at == 2 && strstr(line, ".ctor/.cctor at record 2"));
    // 4. depth -1 (no resumed records) and a yieldable state: the test passes now
    *(int*)(state + 0x140) = -1;
    assert(YrDescribe(state, recs, NULL, 0, line, sizeof(line), &at) == YR_NONE && at == -1 && strstr(line, "none (the test passes now)") && !strstr(line, "[0]"));
    // 5. deep chain: 16 records listed, the rest counted; a NULL record method prints "?"
    for (int i = 0; i < 21; i++) set(i, invRun, 0);
    set(5, NULL, 0);
    *(int*)(state + 0x140) = 20;
    assert(YrDescribe(state, recs, invRun, 0, line, sizeof(line), &at) == YR_NONE && strstr(line, "[15] fin=0") && !strstr(line, "[16]") && strstr(line, "(+5 more)"));
    assert(strstr(line, "[5] fin=0 ?"));
    // 6. unreadable state pointer
    assert(YrDescribe((const u8*)(uintptr_t)0x10, recs, NULL, 0, line, sizeof(line), &at) == YR_BAD && strstr(line, "(unreadable)"));
    // 7. the hook on a fake frame: [ebp+8] state, [ebp-8] frame, records at ebp + g_idRecBase, edi = ip; counters and the line cap
    static u8 frame[0x99A4 + 0x20];
    u8* const ebp = frame + 0x99A4 + 0x8;
    const long base0 = g_idRecBase;
    // 7a. the records follow [Interp] Depth128 (docs/873): EA's base -0x4C74 and Depth128's -0x99A4. A finally set only in
    //     the record at the active base gives YR_FINALLY at record 0; the hook used the literal -0x4C74 (garbage records
    //     and caught faults with Depth128 on, player log 2026-12-12)
    for (int pass = 0; pass < 2; pass++) {
        const long base = pass ? -0x99A4 : -0x4C74, other = pass ? -0x4C74 : -0x99A4;
        memset(frame, 0, sizeof(frame)), memset(state, 0, sizeof(state));
        *(u8**)(ebp + 8) = state, *(u8**)(ebp - 8) = invRun;
        state[0x148] = 1, *(int*)(state + 0x140) = 0;  // yieldable, one record
        *(u8**)(ebp + base) = invRun, *(DWORD*)(ebp + base + 0x128) = 7;
        *(u8**)(ebp + other) = invRun;  // fin 0 at the other base
        g_idRecBase = base;
        void* const tA = g_yrT;
        const LONG mA = g_yrMaxLines, lA = g_yrLines, rA = k.yrRefusals, fA = k.yrFlagClear, dA = k.yrLinesDropped;
        g_yrT = (void*)&YrtLand, g_yrLines = 0, g_yrMaxLines = 0;  // counted only, no line
        YrtCall(ebp, 0x37);
        assert(g_yrLastCause == YR_FINALLY && g_yrLastAt == 0);
        g_yrT = tA, g_yrMaxLines = mA, g_yrLines = lA;
        k.yrRefusals = rA, k.yrFlagClear = fA, k.yrLinesDropped = dA;
    }
    g_idRecBase = base0;
    memset(frame, 0, sizeof(frame));
    *(u8**)(ebp + 8) = state, *(u8**)(ebp - 8) = invRun;
    memset(state, 0, sizeof(state)), *(int*)(state + 0x140) = 0;  // flag clear
    *(u8**)(ebp + g_idRecBase) = invRun;
    void* const t0 = g_yrT;
    const LONG max0 = g_yrMaxLines, lines0 = g_yrLines, r0 = k.yrRefusals, f0 = k.yrFlagClear, d0 = k.yrLinesDropped;
    g_yrT = (void*)&YrtLand, g_yrLines = 0, g_yrMaxLines = 1;
    YrtCall(ebp, 0x37);
    assert(k.yrRefusals == r0 + 1 && k.yrFlagClear == f0 + 1 && k.yrLinesDropped == d0);
    YrtCall(ebp, 0x37);  // past MaxLines: counted, no line
    assert(k.yrRefusals == r0 + 2 && k.yrFlagClear == f0 + 2 && k.yrLinesDropped == d0 + 1);
    g_yrT = t0, g_yrMaxLines = max0, g_yrLines = lines0;
    k.yrRefusals = r0, k.yrFlagClear = f0, k.yrLinesDropped = d0;
    // the install site's bytes are EA 1.67's (checked again by InstallDetour at load)
    assert(YR_THROW == 0x00E593B7 && kYrThrow[0] == 0x8B && kYrThrow[3] == 0x68 && *(const DWORD*)(kYrThrow + 4) == 0x0108E7CC);
}
