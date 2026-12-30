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
    static_assert(offsetof(Ts3nCounters, yrOn) == 0x6BC8 && offsetof(Ts3nCounters, yrLinesDropped) == 0x6BD4 && sizeof(Ts3nCounters) == 6981 * 4,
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
    // 7. the hook on a fake frame: [ebp+8] state, [ebp-8] frame, records at ebp + g_idRecBase, edi = ip; counters and the line
    // cap. Both layouts (EA -0x4C74, [Interp] Depth128 -0x99A4): record 0 at the layout's base is a .cctor and the other
    // base holds a plain method, so only the right offset gives YR_CTOR.
    static u8 frame[0x99A4 + 0x20];
    u8* const ebp = frame + 0x99A4 + 0x8;
    *(u8**)(ebp + 8) = state, *(u8**)(ebp - 8) = invRun;
    void* const t0 = g_yrT;
    const long base0 = g_idRecBase;
    const LONG max0 = g_yrMaxLines, lines0 = g_yrLines, r0 = k.yrRefusals, f0 = k.yrFlagClear, d0 = k.yrLinesDropped;
    g_yrT = (void*)&YrtLand, g_yrLines = 0, g_yrMaxLines = 1;
    for (int layout = 0; layout < 2; layout++) {
        const long base = layout ? -0x99A4 : -0x4C74, other = layout ? -0x4C74 : -0x99A4;
        g_idRecBase = base;
        memset(state, 0, sizeof(state)), state[0x148] = 1, *(int*)(state + 0x140) = 0;  // yieldable, depth 0
        *(u8**)(ebp + base) = invCtor, *(DWORD*)(ebp + base + 0x128) = 0;
        *(u8**)(ebp + other) = invRun, *(DWORD*)(ebp + other + 0x128) = 0;
        g_yrLastCause = -1;
        YrtCall(ebp, 0x37);
        assert(g_yrLastCause == YR_CTOR);
    }
    g_idRecBase = base0;
    assert(k.yrRefusals == r0 + 2 && k.yrFlagClear == f0 && k.yrLinesDropped == d0 + 1);  // the second line is past MaxLines
    memset(state, 0, sizeof(state)), *(int*)(state + 0x140) = 0;  // flag clear
    YrtCall(ebp, 0x37);
    assert(g_yrLastCause == YR_FLAG && k.yrRefusals == r0 + 3 && k.yrFlagClear == f0 + 1 && k.yrLinesDropped == d0 + 2);
    g_yrT = t0, g_yrMaxLines = max0, g_yrLines = lines0;
    k.yrRefusals = r0, k.yrFlagClear = f0, k.yrLinesDropped = d0;
    // 8. §40.2 slice-start decoder on a fake stack: every match innermost first with its offset (cap 4), the innermost
    // returned; state+0xC names the exception's class
    static u8 rkl[0x40], rvt[8], rexc[8];
    *(const char**)(rkl + 0x34) = "ResetException", *(const char**)(rkl + 0x38) = "Sims3.SimIFace";
    *(u8**)rvt = rkl, *(u8**)rexc = rvt;
    DWORD stk[16] = {};
    stk[3] = kYrRunRet[2], stk[9] = kYrRunRet[4];  // a RunTask inside a teardown
    memset(state, 0, sizeof(state)), *(u8**)(state + 0xC) = rexc;
    assert(YrRun(stk, stk + 16, state, line, sizeof(line)) == 2);
    assert(!strcmp(line, "; run RunTask (call 0xD7FE01) at +0xC, teardown 0xD7F210 (call 0xD80444 in 0xD803B0) at +0x24; "
                         "state+0xC Sims3.SimIFace.ResetException"));
    assert(YrRun(stk + 4, stk + 16, state, line, sizeof(line)) == 4 && strstr(line, "run teardown 0xD7F210 (call 0xD80444 in 0xD803B0) at +0x14;"));
    stk[1] = kYrRunRet[3], *(u8**)(state + 0xC) = NULL;
    assert(YrRun(stk, stk + 16, state, line, sizeof(line)) == 3 && strstr(line, "run first run of a new or restored object") && strstr(line, "state+0xC empty"));
    stk[11] = stk[12] = kYrRunRet[0];  // 5 matches: 4 listed
    assert(YrRun(stk, stk + 16, state, line, sizeof(line)) == 3 && strstr(line, "(call 0xD7FA74) at +0x2C;") && !strstr(line, "+0x30"));
    assert(YrRun(stk + 13, stk + 16, state, line, sizeof(line)) == -1 && !strcmp(line, "; run not found on the stack; state+0xC empty"));
    assert(YrRun(stk, stk + 16, (const u8*)(uintptr_t)0x10, line, sizeof(line)) == 3 && strstr(line, "+0x2C; state+0xC unreadable"));
    assert(kYrRunRet[2] == TS3A(0x00D7FE01) + 5 && kYrRunRet[3] == TS3A(0x00D800FC) + 5 && kYrRunRet[6] == TS3A(0x00D8069C));  // E8 calls, 5 bytes (Steam and EA)
    // the install site's bytes are EA 1.67's (checked again by InstallDetour at load)
    assert(YR_THROW == TS3A(0x00E593B7) && kYrThrow[0] == 0x8B && kYrThrow[3] == 0x68 && *(const DWORD*)(kYrThrow + 4) == 0x0108E7CC);
}
