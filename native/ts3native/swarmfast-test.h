// swarmfast.cpp: the pull function against a plain copy of the game's sums, and the seven stubs with stand-in lists.
static LONG g_swtGame;
static bool __cdecl SwtPull(const SwfForce*, const float*, float, float* out) { ++g_swtGame; out[0] = 77.0f; return true; }

static DWORD g_swtIn[4], g_swtOut[5], g_swtEsp, g_swtWord;  // ebx, esi, edi, ebp (and the depth of the stack)
static void* g_swtStub;
static __declspec(naked) void SwtBack() {  // the "trampoline": keep what the stub left, go back to SwtRun's caller
    __asm {
        mov [g_swtOut], ebx
        mov [g_swtOut + 4], esi
        mov [g_swtOut + 8], edi
        mov [g_swtOut + 12], ebp
        mov eax, [g_swtEsp]
        sub eax, esp
        mov [g_swtOut + 16], eax
        mov esp, [g_swtEsp]
        popad
        ret
    }
}
static __declspec(naked) void SwtRun() {
    __asm {
        pushad
        mov [g_swtEsp], esp
        sub esp, 40h
        mov eax, [g_swtWord]
        mov [esp + 10h], eax
        mov [esp + 1Ch], eax
        mov ebx, [g_swtIn]
        mov esi, [g_swtIn + 4]
        mov edi, [g_swtIn + 8]
        mov ebp, [g_swtIn + 12]
        jmp dword ptr [g_swtStub]
    }
}
// runs one stub; `keep` = mask of ebx, esi, edi, ebp that must come back unchanged
static void SwtStub(void (*stub)(), void** slot, DWORD bx, DWORD si, DWORD di, DWORD bp, DWORD word, int keep) {
    void* const saved = *slot;
    *slot = (void*)SwtBack;
    g_swtStub = (void*)stub, g_swtWord = word;
    g_swtIn[0] = bx, g_swtIn[1] = si, g_swtIn[2] = di, g_swtIn[3] = bp;
    for (g_swfOn = 0; g_swfOn < 2; g_swfOn++) {
        SwtRun();
        assert(g_swtOut[4] == 0x40);
        for (int i = 0; i < 4; i++) assert(!(keep >> i & 1) || g_swtOut[i] == g_swtIn[i]);
    }
    g_swfOn = 0;
    *slot = saved;
}

static void TestSwarmFast() {
    unsigned short cw, cw24;
    __asm { fnstcw cw }
    cw24 = (unsigned short)(cw & ~0x0F00);
    __asm { fldcw cw24 }
    g_swfPullOrig = SwtPull;
    g_swfMode = 1, g_swfOn = 1, g_swtGame = 0, g_swfAsked = 0;

    static const float curve[3] = {1.0f, 3.0f, 5.0f};
    SwfForce f = {curve, 3, 10.0f, 1.0f};
    float v[3] = {3.0f, 0.0f, 4.0f}, out[3] = {1.0f, 2.0f, 3.0f};
    assert(SwfPullHook(&f, v, 2.0f, out) && g_swtGame == 0);  // root 5, t 0.5, place 1.0: value 3, times 2
    const float inv = 1.0f / 5.0f;
    assert(out[0] == 1.0f + inv * 3.0f * 6.0f && out[1] == 2.0f && out[2] == 3.0f + inv * 4.0f * 6.0f);
    v[0] = 30.0f, v[2] = 40.0f, out[0] = out[2] = 0.0f;  // past the range: the last value, nothing read behind it
    assert(SwfPullHook(&f, v, 1.0f, out) && out[0] == 1.0f / 50.0f * 30.0f * 5.0f);
    f.kill = 50.0f;  // the limit itself is not inside
    assert(SwfPullHook(&f, v, 1.0f, out));
    f.kill = 50.5f, out[0] = 9.0f;
    assert(!SwfPullHook(&f, v, 1.0f, out) && out[0] == 9.0f);
    f.kill = 0.0f, f.n = 1;
    v[0] = v[1] = v[2] = 0.0f;
    assert(SwfPullHook(&f, v, 1.0f, out) && out[0] == 9.0f && g_swtGame == 0);  // on the point
    // the game's code: empty curve, negative range, extreme numbers, another x87 precision
    v[0] = 2.0f;
    f.n = 0;
    assert(SwfPullHook(&f, v, 1.0f, out) && g_swtGame == 1);
    f.n = 3, f.range = -1.0f;
    assert(SwfPullHook(&f, v, 1.0f, out) && g_swtGame == 2);
    f.range = 10.0f;
    assert(SwfPullHook(&f, v, 1e-30f, out) && g_swtGame == 3);
    v[0] = 1e-15f;
    assert(SwfPullHook(&f, v, 1.0f, out) && g_swtGame == 4 && g_swfAsked == 4);
    v[0] = 2.0f;
    __asm { fldcw cw }
    if (cw & 0x0F00) assert(SwfPullHook(&f, v, 1.0f, out) && g_swtGame == 5);
    __asm { fldcw cw24 }
    // off, and shadow: the game's answer
    g_swfOn = 0, g_swtGame = 0;
    assert(SwfPullHook(&f, v, 1.0f, out) && g_swtGame == 1);
    const DWORD savedMain = g_mainTid;
    g_mainTid = GetCurrentThreadId();
    g_swfMode = 2, g_swfPulls = g_swfWrong = 0, out[0] = 0.0f;
    assert(SwfPullHook(&f, v, 1.0f, out) && out[0] == 77.0f && g_swfWrong == 1);  // the stand-in is wrong on purpose
    g_mainTid = savedMain;
    __asm { fldcw cw }

    // the stubs. Lists end right before a page that must not be read.
    u8* const page = (u8*)VirtualAlloc(NULL, 0x2000, MEM_RESERVE | MEM_COMMIT, PAGE_READWRITE);
    DWORD old;
    assert(page && VirtualProtect(page + 0x1000, 0x1000, PAGE_NOACCESS, &old));
    const DWORD end = (DWORD)(uintptr_t)(page + 0x1000);
    DWORD last[1] = {0};  // particle whose next is NULL
    void (*const stubs[4])() = {SwfDrawStub, SwfKindStub, SwfCallStub, SwfPlainStub};
    void** const slots[4] = {&g_swfAtDraw, &g_swfAtKind, &g_swfAtCall, &g_swfAtPlain};
    for (int i = 0; i < 4; i++) {
        last[0] = 0;
        SwtStub(stubs[i], slots[i], 1, (DWORD)(uintptr_t)last, 3, 4, 0, 15);
        last[0] = end;  // a next that cannot be read
        SwtStub(stubs[i], slots[i], 1, (DWORD)(uintptr_t)last, 3, 4, 0, 15);
    }
    static DWORD effect[3][0xA0];
    DWORD table[3], group[0x60 / 4] = {0};
    DWORD* const list = (DWORD*)(uintptr_t)(end - 12);  // three active effects
    u8* const parts = page + 0x1000 - 0x58 * 2;         // two components
    *(DWORD*)(parts + 0x38) = end, *(DWORD*)(parts + 0x58 + 0x38) = end;
    SwtStub(SwfPartsStub, &g_swfAtParts, 1, 2, (DWORD)(uintptr_t)parts, 4, end, 15);
    SwtStub(SwfPartsStub, &g_swfAtParts, 1, 2, (DWORD)(uintptr_t)(parts + 0x58), 4, end, 15);
    for (int i = 0; i < 3; i++) list[i] = 2 - i, table[i] = (DWORD)(uintptr_t)effect[i];
    group[0x50 / 4] = (DWORD)(uintptr_t)list, group[0x54 / 4] = end, group[0x30 / 4] = (DWORD)(uintptr_t)table;
    for (DWORD kind = 0; kind < 4; kind++) {  // no description; no components; skipped by its flag; two components
        for (int i = 0; i < 3; i++) {
            effect[i][0x40 / 4] = kind != 0;
            effect[i][0x44 / 4] = kind == 2 ? 0x20 : 0;
            effect[i][0x220 / 4] = kind == 3 ? (DWORD)(uintptr_t)parts : end;
            effect[i][0x224 / 4] = kind == 2 ? end + 0x58 : end;
        }
        for (DWORD i = 0; i < 3; i++) {
            SwtStub(SwfLodStub, &g_swfAtLod, (DWORD)(uintptr_t)group, i, 3, 4, 3, 1 | 2 | 8);
            SwtStub(SwfUpdateStub, &g_swfAtUpdate, (DWORD)(uintptr_t)group, 2, 3, i, 3, 1 | 4 | 8);
        }
    }
    VirtualFree(page, 0, MEM_RELEASE);
    g_swfPullOrig = NULL, g_swfMode = 0, g_swfOn = 0, g_swfAsked = 0, g_swfCw = -1, g_swfPulls = g_swfWrong = 0;
}
