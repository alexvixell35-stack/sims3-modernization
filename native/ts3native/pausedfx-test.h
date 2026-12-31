// pausedfx.cpp: the stubs and the table with a stand-in component and a plain copy of the game's loop.
struct PfxtPart { PfxtPart *next, *prev; float age, life; DWORD pad; float pos[3], speed[3]; };
static_assert(offsetof(PfxtPart, pos) == 0x14 && offsetof(PfxtPart, speed) == 0x20, "the game's particle");

static DWORD g_pfxtEsp, g_pfxtDt, g_pfxtBase, g_pfxtExit, g_pfxtEbp, g_pfxtEbx, g_pfxtEdi, g_pfxtDepth, g_pfxtEcx;
static float g_pfxtXmm5;
static void* g_pfxtStub;
static __declspec(naked) void PfxtLeave() {
    __asm {
        mov [g_pfxtEbp], ebp
        mov [g_pfxtEbx], ebx
        mov [g_pfxtEdi], edi
        mov [g_pfxtEcx], ecx
        movss dword ptr [g_pfxtXmm5], xmm5
        mov eax, [g_pfxtEsp]
        sub eax, esp
        mov [g_pfxtDepth], eax
        mov esp, [g_pfxtEsp]
        popad
        ret
    }
}
static __declspec(naked) void PfxtRunLoops() { __asm { mov dword ptr [g_pfxtExit], 1 } __asm { jmp PfxtLeave } }
static __declspec(naked) void PfxtFired() { __asm { mov dword ptr [g_pfxtExit], 2 } __asm { jmp PfxtLeave } }
static __declspec(naked) void PfxtNotFired() { __asm { mov dword ptr [g_pfxtExit], 3 } __asm { jmp PfxtLeave } }
static __declspec(naked) void PfxtEntry() { __asm { mov dword ptr [g_pfxtExit], 4 } __asm { jmp PfxtLeave } }
static __declspec(naked) void PfxtGo() {
    __asm {
        pushad
        mov [g_pfxtEsp], esp
        sub esp, 40h
        mov eax, [g_pfxtDt]
        mov [esp + 30h], eax
        movss xmm5, dword ptr [esp + 30h]
        mov edi, [g_pfxtBase]
        mov ecx, edi
        mov ebx, 1234h
        mov ebp, 5678h
        jmp dword ptr [g_pfxtStub]
    }
}
static DWORD PfxtStub(void (*stub)(), u8* base, float dt) {  // which way the stub went; what it must keep
    g_pfxtStub = (void*)stub, g_pfxtBase = (DWORD)(uintptr_t)base, g_pfxtExit = 0;
    memcpy(&g_pfxtDt, &dt, 4);
    PfxtGo();
    assert(g_pfxtDepth == 0x40 && g_pfxtEbx == 0x1234 && g_pfxtEdi == g_pfxtBase && memcmp(&g_pfxtXmm5, &g_pfxtDt, 4) == 0);
    return g_pfxtExit;
}

static int g_pfxtLoops;
static void PfxtLoop(u8* base, float dt) {  // the plain loop 0x8FF894 without the kill's free list
    ++g_pfxtLoops;
    float* const box = (float*)(base + 0x98);
    box[0] = box[1] = box[2] = 3.402823466e+38f, box[3] = box[4] = box[5] = -3.402823466e+38f;
    PfxtPart* const end = (PfxtPart*)(base + 0x14);
    for (PfxtPart* p = end->next; p != end;) {
        PfxtPart* const n = p->next;
        p->age += dt;
        if (p->age >= p->life) {
            p->prev->next = n, n->prev = p->prev;
            --*(LONG*)(base + 0x1C);
        } else {
            for (int i = 0; i < 3; i++) {
                p->pos[i] += p->speed[i] * dt;
                if (p->pos[i] < box[i]) box[i] = p->pos[i];
                if (p->pos[i] > box[i + 3]) box[i + 3] = p->pos[i];
            }
        }
        p = n;
    }
}
// one update as the game does it around the two places; true: the loops were left out
static bool PfxtUpdate(u8* base, float dt) {
    *(double*)(base + 0x30) += dt;
    const DWORD way = PfxtStub(PpLoopsStub, base, dt), out = base[0x11] ? 3u : 2u;
    const bool skipped = way != 1;
    if (skipped) {
        assert(way == out && g_pfxtEbp == (DWORD)(uintptr_t)base + 0x98);
    } else {
        assert(g_pfxtEbp == 0x5678);
        PfxtLoop(base, dt);
        assert(PfxtStub(PpAfterStub, base, dt) == out && g_pfxtEbp == 0x5678);
    }
    for (int i = 0; i < 3; i++) ((float*)(base + 0x98))[i] -= 1.0f, ((float*)(base + 0x98))[i + 3] += 1.0f;  // the widening
    return skipped;
}
static void PfxtDropStub(void (*stub)(), u8* ecx) { assert(PfxtStub(stub, ecx, 0.0f) == 4 && g_pfxtEcx == (DWORD)(uintptr_t)ecx); }

struct PfxtComp { u8 b[8 + 0x230]; PfxtPart part[40]; u8 desc[0x200]; };
static u8* PfxtMake(PfxtComp& c, int n) {
    memset(&c, 0, sizeof(c));
    u8* const base = c.b + 8;
    PfxtPart* const end = (PfxtPart*)(base + 0x14);  // only next and prev belong to the list head
    end->next = end->prev = end;
    for (int i = 0; i < n; i++) {
        PfxtPart& p = c.part[i];
        p.life = 5.0f + (float)i, p.pos[0] = (float)i, p.pos[1] = -0.0f, p.pos[2] = 2.0f - (float)i;
        p.speed[0] = 1.0f, p.speed[1] = -1.0f, p.speed[2] = 0.5f;
        p.next = end, p.prev = end->prev;
        end->prev->next = &p, end->prev = &p;
    }
    *(LONG*)(base + 0x1C) = n;
    *(u8**)(base + 0x20) = c.desc;
    return base;
}

static PfxtComp g_pfxtC, g_pfxtD;
static void TestPausedFx() {
    const DWORD savedMain = g_mainTid;
    void* const savedFired = g_ppFired, * const savedNot = g_ppNotFired;
    g_mainTid = GetCurrentThreadId();
    static const DWORD kinds[2] = {0, 0x8FC1E0};
    float clock = 0.0f;
    g_ppKinds = kinds, g_ppPull = 0x8FC1E0, g_ppClock = (const DWORD*)&clock;
    g_ppAtLoops = (void*)PfxtRunLoops, g_ppFired = (void*)PfxtFired, g_ppNotFired = (void*)PfxtNotFired;
    g_ppAtStart = g_ppAtDtor = g_ppAtParam = g_ppAtDesc = (void*)PfxtEntry;
    g_ppTick = GetTickCount();
    g_ppShadow = false, g_ppDead = 0, g_ppLive = 0;

    u8* const a = PfxtMake(g_pfxtC, 20);
    assert(!PfxtUpdate(a, 0.03f) && g_ppPasses == 0 && !g_ppLive);  // running: nothing is looked up
    assert(!PfxtUpdate(a, 0.0f) && g_ppMiss == 1 && g_ppLive);
    float box[6];
    memcpy(box, a + 0x98, sizeof(box));
    for (int i = 0; i < 10; i++) {
        memset(a + 0x98, 0xCC, 24);
        a[0x11] = (u8)(i & 1);
        assert(PfxtUpdate(a, 0.0f) && memcmp(box, a + 0x98, sizeof(box)) == 0);  // the same widened box, not widened twice
    }
    a[0x11] = 0;
    assert(g_ppHits == 10 && g_pfxtLoops == 2);

    // each part of the key alone
    static const int at[] = {0x20, 0x30, 0x34, 0x84, 0x88, 0x8C, 0x90, 0x94, 0xFC, 0x100, 0x104};
    memcpy(g_pfxtD.desc, g_pfxtC.desc, sizeof(g_pfxtD.desc));
    for (int i = 0; i < (int)(sizeof(at) / sizeof(at[0])); i++) {
        assert(PfxtUpdate(a, 0.0f));
        if (at[i] == 0x20) *(u8**)(a + 0x20) = g_pfxtD.desc;
        else *(DWORD*)(a + at[i]) ^= 1;
        assert(!PfxtUpdate(a, 0.0f));
    }
    *(u8**)(a + 0x20) = g_pfxtC.desc;
    // a particle taken out, count back to the old number with another one at the end
    PfxtUpdate(a, 0.0f);
    PfxtPart* const first = *(PfxtPart**)(a + 0x14);
    PfxtPart* const end = (PfxtPart*)(a + 0x14);
    end->next = first->next, first->next->prev = end;
    first->next = end, first->prev = end->prev, end->prev->next = first, end->prev = first;
    assert(!PfxtUpdate(a, 0.0f) && PfxtUpdate(a, 0.0f));

    // the four functions that change particles behind the key
    void (*const drops[])() = {PpStartStub, PpParamStub, PpDescStub, PpDtorStub};
    for (int i = 0; i < 4; i++) {
        assert(PfxtUpdate(a, 0.0f));
        first->pos[0] += 100.0f;
        PfxtDropStub(drops[i], i == 3 ? a - 8 : a);
        assert(!PfxtUpdate(a, 0.0f) && ((float*)(a + 0x98))[3] == first->pos[0] + 1.0f);
    }
    assert(g_ppDrops == 4);
    PfxtDropStub(PpParamStub, PfxtMake(g_pfxtD, 8));  // not in the table
    assert(g_ppDrops == 4 && PfxtUpdate(a, 0.0f));

    // an effect in real time while the clock stands, then the clock runs again
    u8* const b = g_pfxtD.b + 8;
    const bool samePlace = &PpSlot(a) == &PpSlot(b);
    assert(!PfxtUpdate(b, 0.02f) && g_ppLive && (samePlace || PfxtUpdate(a, 0.0f)));
    assert(!PfxtUpdate(b, 0.0f) && PfxtUpdate(b, 0.0f) && !PfxtUpdate(b, 0.02f) && !PfxtUpdate(b, 0.0f));
    clock = 0.03f;
    PfxtUpdate(a, 0.0f);
    assert(!PfxtUpdate(b, 0.03f) && !g_ppLive && !PfxtUpdate(a, 0.0f));
    clock = 0.0f;

    // left to the game: another loop, a test against the world, few or no particles
    const DWORD left = g_ppLeft;
    g_pfxtD.desc[0x100] = 2;
    assert(!PfxtUpdate(b, 0.0f) && !PfxtUpdate(b, 0.0f));
    g_pfxtD.desc[0x100] = 1, g_pfxtD.desc[9] = 0x10;  // bit 12
    assert(!PfxtUpdate(b, 0.0f) && !PfxtUpdate(b, 0.0f));
    g_pfxtD.desc[9] = 0, *(DWORD*)(b + 0x1A8) = 1;
    assert(!PfxtUpdate(b, 0.0f) && !PfxtUpdate(b, 0.0f));
    *(DWORD*)(b + 0x1A8) = 0;
    assert(g_ppLeft == left + 6 && !PfxtUpdate(b, 0.0f) && PfxtUpdate(b, 0.0f));
    PfxtMake(g_pfxtD, 0);
    assert(!PfxtUpdate(b, 0.0f) && !PfxtUpdate(b, 0.0f) && g_ppLeft == left + 8);

    // another thread
    PfxtUpdate(a, 0.0f);
    g_mainTid = GetCurrentThreadId() + 1;
    assert(!PfxtUpdate(a, 0.0f) && g_ppForeign == 1);
    g_mainTid = GetCurrentThreadId();
    assert(PfxtUpdate(a, 0.0f) && g_ppWrong == 0);

    // compared: the game's loop always runs, a change behind the key is seen
    g_ppShadow = true;
    for (int i = 0; i < 20; i++) assert(!PfxtUpdate(a, 0.0f));
    assert(g_ppCompared == 10 && g_ppTimed > 0 && g_ppWrong == 0);
    first->pos[1] = 50.0f;
    PfxtUpdate(a, 0.0f);
    assert(g_ppWrong == 1 && !g_ppDead);

    // on: the hit that is still compared finds the same change and ends it
    g_ppShadow = false;
    g_ppHits = 0;
    int skipped = 0;
    for (int i = 0; i < 256; i++) skipped += PfxtUpdate(a, 0.0f);
    assert(skipped == 255 && !g_ppDead);
    g_ppHits = 255, first->pos[1] = 60.0f;
    assert(!PfxtUpdate(a, 0.0f) && g_ppDead && !g_ppLive && !PfxtUpdate(a, 0.0f));

    memset(g_ppT, 0, sizeof(g_ppT));
    g_ppKinds = NULL, g_ppClock = NULL, g_ppPull = 0, g_ppDead = 0, g_ppLive = 0, g_ppHits = g_ppMiss = g_ppLeft = g_ppPasses = 0;
    g_ppCompared = g_ppTimed = g_ppWrong = 0, g_ppDrops = g_ppForeign = 0, g_ppParticles = g_ppCyc = g_ppTimedParticles = 0;
    g_ppAtLoops = g_ppAtStart = g_ppAtDtor = g_ppAtParam = g_ppAtDesc = NULL;
    g_ppFired = savedFired, g_ppNotFired = savedNot;
    g_mainTid = savedMain;
}
