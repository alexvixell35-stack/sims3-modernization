// [PausedFx]: while the game is paused, particles that stand still are not moved, tested and measured again every frame.
// Included by ts3native.cpp after swarmfast.cpp.
//
// Facts this relies on [verified disassembly, Steam 1.67]. "base" = particle component + 8 = edi in the update.
//   - Update 0x8FEFB0 (thiscall, ecx = base, dt = first argument, ret 0Ch) runs its header (parameters, blend, counters, pull
//     centre) for every dt >= 0, then one of three particle loops, 0x8FF617..0x8FFA4A, which fill the raw box base+98h..+ACh,
//     then the emitter, the box widening and the renderer call from 0x8FFA4B on. After the header dt is at [esp+30h] and in xmm5.
//   - Loop choice: table 0x116AD74 by the byte desc+100h (desc = [base+20h]). Entry 0: with dt = 0 always the plain loop 0x8FF894,
//     which calls nothing but the kill. Entry 0x8FC1E0: speed, pull towards a point, and only with bit 12 of desc+8 (0x8F3DD0) or
//     [base+1A8h] != 0 (0x8F6B50) a test against the world. Those two, and any other entry, are left to the game.
//   - With dt = 0 a loop gives back the state it found: age, position and speed get x + y * 0. One pass turns -0 into +0 and takes
//     away what is over its age or too near the pull centre; the next one finds nothing more to do.
//   - Particle: +0 next, +8 age, +0Ch life, +14h position, +20h speed. List head base+14h, tail +18h, count +1Ch.
// What a pass with dt = 0 depends on is the key below. What changes particles without changing the key [verified]:
//   - 0x8FD930 (set parameter): case 0Eh writes positions, case 7 the vectors at +3Ch, the count stays the same;
//   - 0x8F40C0 (start) sets the time +30h back to 0; 0x8FD870 (destructor): the address is used again; 0x900420 (new description).
//   These four drop the entry at their first instruction. A pass with dt > 0 drops it too, and all entries go when the game clock
//   0x11CDDAC runs again. Births and kills (0x8FE230, 0x8FD250) change head, tail or count.
// Particles are updated on the main thread; any other thread gets the game's code.
// Enabled: 1 = on (one hit in 256 is still run by the game and compared; a difference switches this off for good);
//          2 = the game does all the work; half of the hits are compared, the other half timed.

static const DWORD PP_LOOPS = TS3A(0x008FF617), PP_AFTER = TS3A(0x008FFA4B), PP_START = TS3A(0x008F40C0), PP_DTOR = TS3A(0x008FD870),
                   PP_PARAM = TS3A(0x008FD930), PP_DESC = TS3A(0x00900420), PP_PULL = TS3A(0x008FC1E0), PP_KINDS = TS3A(0x0116AD74),
                   PP_CLOCK = TS3A(0x011CDDAC);
static const u8 kPpLoopsBytes[11] = {0x8B, 0x77, 0x14, 0xF3, 0x0F, 0x10, 0x0D, 0x90, 0xAD, 0x16, 0x01};  // mov esi,[edi+14h]; movss xmm1,[116AD90h]
static const u8 kPpAfterBytes[6] = {0x80, 0x7F, 0x11, 0x00, 0x75, 0x1F};                // cmp byte [edi+11h],0; jne 8FFA70h
static const u8 kPpStartBytes[8] = {0x83, 0xEC, 0x0C, 0x55, 0x8B, 0x6C, 0x24, 0x14};    // sub esp,0Ch; push ebp; mov ebp,[esp+14h]
static const u8 kPpDtorBytes[9] = {0x56, 0x8B, 0xF1, 0xC7, 0x06, 0x1C, 0xEE, 0x03, 0x01};  // push esi; mov esi,ecx; mov [esi],103EE1Ch
static const u8 kPpParamBytes[7] = {0x8B, 0x44, 0x24, 0x04, 0x83, 0xEC, 0x48};          // mov eax,[esp+4]; sub esp,48h
static const u8 kPpDescBytes[7] = {0x8B, 0x44, 0x24, 0x04, 0x56, 0x8B, 0xF1};           // mov eax,[esp+4]; push esi; mov esi,ecx

enum { kPpSlots = 1024, kPpKeyN = 14, kPpMinParticles = 4, kPpOutlier = 1 << 24, kPpMaxWrong = 100, kPpLineMs = 60000 };
enum { PP_NOTHING = 0, PP_COMPARE = 1, PP_TIME = 2 };
struct PpEntry {
    DWORD self;          // base; 0 = free
    DWORD gen;           // valid only while equal to g_ppGen
    DWORD key[kPpKeyN];
    DWORD box[6];        // raw box, before it is widened
    DWORD check;         // PP_..: what PpDone has to do for this pass
    DWORD sum;
    unsigned __int64 t0;
};
static PpEntry g_ppT[kPpSlots];  // one place per hash; two components on one place only cost the saving
static DWORD g_ppGen = 1;
static int g_ppLive;             // 1 = there may be entries; read by the stubs
static bool g_ppShadow;
static volatile LONG g_ppDead;
static const DWORD* g_ppKinds;   // loop table 0x116AD74
static const DWORD* g_ppClock;   // game dt of this frame, 0 while paused
static DWORD g_ppPull;           // 0x8FC1E0

// main thread only
static DWORD g_ppPasses, g_ppHits, g_ppMiss, g_ppLeft, g_ppCompared, g_ppTimed, g_ppWrong, g_ppTick;
static unsigned __int64 g_ppParticles, g_ppCyc, g_ppTimedParticles;
static volatile LONG g_ppDrops, g_ppForeign;

static inline PpEntry& PpSlot(const u8* base) { return g_ppT[((DWORD)(uintptr_t)base >> 3) * 0x9E3779B1u >> 22]; }
static inline DWORD PpD(const u8* p, int off) { return *(const DWORD*)(p + off); }

static void PpOff(const char* why) {
    if (InterlockedExchange(&g_ppDead, 1) == 0) Log("pausedfx: switched off: %s", why);
    g_ppLive = 0;
}

static bool PpEligible(const u8* base) {
    if ((LONG)PpD(base, 0x1C) < kPpMinParticles) return false;
    const u8* const desc = *(const u8* const*)(base + 0x20);
    if (!desc || desc[0x100] > 1) return false;
    const DWORD loop = g_ppKinds[desc[0x100]];
    if (!loop) return true;
    return loop == g_ppPull && !(PpD(desc, 8) & 0x1000) && !PpD(base, 0x1A8);
}

static void PpKey(const u8* base, DWORD* k) {
    k[0] = PpD(base, 0x20);                              // description
    k[1] = PpD(base, 0x30), k[2] = PpD(base, 0x34);      // summed time (double)
    k[3] = PpD(base, 0x14), k[4] = PpD(base, 0x18);      // first and last particle
    k[5] = PpD(base, 0x1C);                              // count
    for (int i = 0; i < 5; i++) k[6 + i] = PpD(base, 0x84 + 4 * i);   // pull centre, its strength, start delay
    for (int i = 0; i < 3; i++) k[11 + i] = PpD(base, 0xFC + 4 * i);  // place of the component (pull in its own space)
}

static DWORD PpSum(const u8* base) {
    const u8* const end = base + 0x14;
    DWORD h = 0x811C9DC5u, left = PpD(base, 0x1C) + 1;
    for (const u8* p = *(const u8* const*)end; p != end && left; p = *(const u8* const*)p, --left) {
        h = (h ^ (DWORD)(uintptr_t)p) * 0x01000193u;
        for (int o = 0x08; o <= 0x28; o += 4)
            if (o != 0x10) h = (_rotl(h, 5) ^ PpD(p, o)) * 0x9E3779B1u;
    }
    return h ^ left;
}

static void PpLine() {
    const DWORD now = GetTickCount();
    if (now - g_ppTick < kPpLineMs) return;
    g_ppTick = now;
    const DWORD per = g_ppTimed ? (DWORD)(g_ppCyc / g_ppTimed) : 0;
    Log("pausedfx: %s: %lu passes with time step 0: %lu standing still (%lu K particles), %lu new or changed, %lu left to the game; compared "
        "%lu, wrong %lu; drops %ld, other threads %ld",
        g_ppShadow ? "shadow" : "on", g_ppPasses, g_ppHits, (DWORD)(g_ppParticles / 1000), g_ppMiss, g_ppLeft, g_ppCompared, g_ppWrong,
        g_ppDrops, g_ppForeign);
    if (g_ppTimed)
        Log("pausedfx: the game's loops for a standing component: %lu cycles, %lu particles (%lu timed); all hits so far about %lu M cycles", per,
            (DWORD)(g_ppTimedParticles / g_ppTimed), g_ppTimed, (DWORD)((unsigned __int64)per * g_ppHits / 1000000));
}

// Before the loops, dt = 0. 1: the raw box is in place, the loops can be left out.
static int __cdecl PpPaused(u8* base) {
    if (g_ppDead) return 0;
    if (GetCurrentThreadId() != g_mainTid) { InterlockedIncrement(&g_ppForeign); return 0; }
    if ((++g_ppPasses & 63) == 0) PpLine();
    PpEntry& e = PpSlot(base);
    if (!PpEligible(base)) { ++g_ppLeft; return 0; }
    DWORD key[kPpKeyN];
    if (e.self == (DWORD)(uintptr_t)base) e.check = PP_NOTHING;
    PpKey(base, key);
    if (e.self != (DWORD)(uintptr_t)base || e.gen != g_ppGen || memcmp(e.key, key, sizeof(key)) != 0) { ++g_ppMiss; return 0; }
    ++g_ppHits;
    g_ppParticles += key[5];
    if (!g_ppShadow && (g_ppHits & 255)) {
        memcpy(base + 0x98, e.box, sizeof(e.box));
        return 1;
    }
    if (g_ppShadow && (g_ppHits & 1)) {  // not compared: the sum would bring the particles into the cache first
        g_ppTimedParticles += key[5];
        e.check = PP_TIME;
        e.t0 = __rdtsc();
    } else {
        e.sum = PpSum(base);
        e.check = PP_COMPARE;
    }
    return 0;
}

static void PpCompare(const PpEntry& e, const u8* base, const DWORD* key) {
    const bool state = memcmp(e.key, key, sizeof(e.key)) == 0, box = memcmp(e.box, base + 0x98, sizeof(e.box)) == 0;
    const bool parts = e.check == PP_TIME || e.sum == PpSum(base);
    if (e.check == PP_COMPARE) ++g_ppCompared;
    if (state && box && parts) return;
    if (++g_ppWrong <= 10)
        Log("pausedfx MISMATCH: component %p kind %u flags %08lX, %lu particles (were %lu): %s%s%s", base - 8,
            (*(const u8* const*)(base + 0x20))[0x100], PpD(*(const u8* const*)(base + 0x20), 8), PpD(base, 0x1C), e.key[5],
            state ? "" : "state ", box ? "" : "box ", parts ? "" : "particles");
    if (!g_ppShadow || g_ppWrong >= kPpMaxWrong) PpOff("the game's loops gave another result");
}

// After the loops ran with dt = 0: compare when asked, then keep the result.
static void __cdecl PpDone(u8* base) {
    const unsigned __int64 t = __rdtsc();
    if (g_ppDead || GetCurrentThreadId() != g_mainTid) return;
    PpEntry& e = PpSlot(base);
    const bool own = e.self == (DWORD)(uintptr_t)base;
    if (!PpEligible(base)) {
        if (own) e.self = 0;
        return;
    }
    DWORD key[kPpKeyN];
    PpKey(base, key);
    if (own && e.gen == g_ppGen && e.check != PP_NOTHING) {
        if (e.check == PP_TIME) {
            const unsigned __int64 d = t - e.t0;
            if (d < kPpOutlier) g_ppCyc += d, ++g_ppTimed;  // longer: the thread was switched out
            else g_ppTimedParticles -= e.key[5];
        }
        PpCompare(e, base, key);
        if (g_ppDead) return;
    }
    e.self = (DWORD)(uintptr_t)base;
    e.gen = g_ppGen;
    e.check = PP_NOTHING;
    memcpy(e.key, key, sizeof(key));
    memcpy(e.box, base + 0x98, sizeof(e.box));
    g_ppLive = 1;
}

// A pass with dt > 0 while there are entries: the first one after a pause, or an effect that runs in real time.
static void __cdecl PpMoving(u8* base) {
    if (GetCurrentThreadId() != g_mainTid) return;
    if (*g_ppClock << 1) {  // the clock runs: all entries are old
        ++g_ppGen;
        g_ppLive = 0;
        return;
    }
    PpEntry& e = PpSlot(base);
    if (e.self == (DWORD)(uintptr_t)base) e.self = 0;
}

static void __cdecl PpDrop(u8* base) {
    PpEntry& e = PpSlot(base);
    if (e.self != (DWORD)(uintptr_t)base) return;
    e.self = 0;
    InterlockedIncrement(&g_ppDrops);
}

// --- the stubs
static void *g_ppAtLoops, *g_ppAtStart, *g_ppAtDtor, *g_ppAtParam, *g_ppAtDesc;
static void *g_ppFired = (void*)(uintptr_t)TS3A(0x008FFA51), *g_ppNotFired = (void*)(uintptr_t)TS3A(0x008FFA70);  // after 0x8FFA4B: [base+11h] == 0 / != 0

// 0x8FF617. edi = base, ebx = speed or free, dt = [esp+30h] and xmm5. eax, ecx, edx, esi, the flags and the other xmm registers are
// written by the game before they are read again, on both ways out; the x87 stack is empty.
static __declspec(naked) void PpLoopsStub() {
    __asm {
        cmp dword ptr [esp + 30h], 0
        je still
        cmp dword ptr [g_ppLive], 0
        jne moving
    run:
        jmp dword ptr [g_ppAtLoops]
    moving:
        push edi
        call PpMoving
        add esp, 4
        movss xmm5, dword ptr [esp + 30h]
        jmp run
    still:
        push edi
        call PpPaused
        add esp, 4
        movss xmm5, dword ptr [esp + 30h]
        test eax, eax
        je run
        lea ebp, [edi + 98h]
        cmp byte ptr [edi + 11h], 0
        jne nofire
        jmp dword ptr [g_ppFired]
    nofire:
        jmp dword ptr [g_ppNotFired]
    }
}

// 0x8FFA4B, reached from the loops only. ebp = base+98h.
static __declspec(naked) void PpAfterStub() {
    __asm {
        cmp dword ptr [esp + 30h], 0
        jne tail
        push edi
        call PpDone
        add esp, 4
        movss xmm5, dword ptr [esp + 30h]
    tail:
        cmp byte ptr [edi + 11h], 0
        jne nofire
        jmp dword ptr [g_ppFired]
    nofire:
        jmp dword ptr [g_ppNotFired]
    }
}

// Function entries: ecx = base (destructor: the component), eax and edx are free.
static __declspec(naked) void PpStartStub() {
    __asm {
        cmp dword ptr [g_ppLive], 0
        je off
        push ecx
        push ecx
        call PpDrop
        add esp, 4
        pop ecx
    off:
        jmp dword ptr [g_ppAtStart]
    }
}
static __declspec(naked) void PpDtorStub() {
    __asm {
        cmp dword ptr [g_ppLive], 0
        je off
        push ecx
        lea eax, [ecx + 8]
        push eax
        call PpDrop
        add esp, 4
        pop ecx
    off:
        jmp dword ptr [g_ppAtDtor]
    }
}
static __declspec(naked) void PpParamStub() {
    __asm {
        cmp dword ptr [g_ppLive], 0
        je off
        push ecx
        push ecx
        call PpDrop
        add esp, 4
        pop ecx
    off:
        jmp dword ptr [g_ppAtParam]
    }
}
static __declspec(naked) void PpDescStub() {
    __asm {
        cmp dword ptr [g_ppLive], 0
        je off
        push ecx
        push ecx
        call PpDrop
        add esp, 4
        pop ecx
    off:
        jmp dword ptr [g_ppAtDesc]
    }
}

static bool ApplyPausedFx(const wchar_t* ini) {
    const UINT mode = GetPrivateProfileIntW(L"PausedFx", L"Enabled", 0, ini);
    if (mode != 1 && mode != 2) return false;
    // Apex has no switch for this code (5.0.0-beta.4 does not touch it); another owner shows in the bytes.
    if (!Matches((const u8*)(uintptr_t)PP_LOOPS, kPpLoopsBytes, sizeof(kPpLoopsBytes)) ||
        !Matches((const u8*)(uintptr_t)PP_AFTER, kPpAfterBytes, sizeof(kPpAfterBytes)) ||
        !Matches((const u8*)(uintptr_t)PP_START, kPpStartBytes, sizeof(kPpStartBytes)) ||
        !Matches((const u8*)(uintptr_t)PP_DTOR, kPpDtorBytes, sizeof(kPpDtorBytes)) ||
        !Matches((const u8*)(uintptr_t)PP_PARAM, kPpParamBytes, sizeof(kPpParamBytes)) ||
        !Matches((const u8*)(uintptr_t)PP_DESC, kPpDescBytes, sizeof(kPpDescBytes)) ||
        !Readable((const void*)(uintptr_t)PP_KINDS, 8) || !Readable((const void*)(uintptr_t)PP_CLOCK, 4)) {
        Log("SKIP pausedfx: the bytes at one of its places differ: not installed");
        return false;
    }
    g_ppShadow = mode == 2;
    g_ppKinds = (const DWORD*)(uintptr_t)PP_KINDS;
    g_ppClock = (const DWORD*)(uintptr_t)PP_CLOCK;
    g_ppPull = PP_PULL;
    g_ppTick = GetTickCount();
    g_ppDead = 1;  // nothing is kept until all places are in; the four that drop entries come first
    if (!InstallDetour("effect start (pausedfx)", PP_START, kPpStartBytes, sizeof(kPpStartBytes), (void*)PpStartStub, &g_ppAtStart) ||
        !InstallDetour("particle component destructor (pausedfx)", PP_DTOR, kPpDtorBytes, sizeof(kPpDtorBytes), (void*)PpDtorStub, &g_ppAtDtor) ||
        !InstallDetour("effect parameter (pausedfx)", PP_PARAM, kPpParamBytes, sizeof(kPpParamBytes), (void*)PpParamStub, &g_ppAtParam) ||
        !InstallDetour("effect description (pausedfx)", PP_DESC, kPpDescBytes, sizeof(kPpDescBytes), (void*)PpDescStub, &g_ppAtDesc) ||
        !InstallDetour("after the particle loops (pausedfx)", PP_AFTER, kPpAfterBytes, sizeof(kPpAfterBytes), (void*)PpAfterStub) ||  // its short jump: the stub has its own
        !InstallDetour("particle loops (pausedfx)", PP_LOOPS, kPpLoopsBytes, sizeof(kPpLoopsBytes), (void*)PpLoopsStub, &g_ppAtLoops))
        return false;
    g_ppDead = 0;
    Log("OK   pausedfx: particles that stand still while the game is paused are %s", g_ppShadow ? "COMPARED: the game does all the work" : "not worked through again");
    return true;
}
