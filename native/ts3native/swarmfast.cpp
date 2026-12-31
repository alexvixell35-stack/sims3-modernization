// [SwarmFast]: the Swarm effects of the main thread with fewer cache misses and a shorter force function. Same results.
// Included by ts3native.cpp after apex.cpp.
//
// Facts this relies on [verified disassembly, Steam 1.67]:
//   - Particles are a linked list (node+0 = next, +8 age, +0xC life, +0x14 position, +0x20 speed, +0x60 frame). The draw loop
//     0x8F9314 (in 0x8F9190) and the three update loops 0x8FF680 / 0x8FF7A0 / 0x8FF894 read one particle, work on it, then
//     load the next one, which is where the profile stands (0x8F9317, 0x8FA332, 0x8FC1F6, 0x8FF899).
//   - SwarmManager_UpdateEffectGroup 0x91BAB0 (thiscall, 3 stack arguments, ret 0Ch) walks the active list (group+0x50, index
//     into the effect table group+0x30, count at [esp+10h]) twice: 0x91BBE7 level of detail (index esi), 0x91BFA0 update (index
//     ebp). Effect: +0x40 description, +0x44 flags (bit 5 = skipped), +0x220/+0x224 its components, 0x58 bytes each, object at
//     +0x38. 0x92F770 (this = effect+4) walks the components from 0x92F7D0, end at [esp+1Ch].
//   - At each of the seven sites the registers the stub uses are written by the game before it reads them again, and no flag is
//     live. No branch goes into the replaced bytes.
//   - 0x921DF0 (cdecl: force, vector, strength, sum; al = 0: the particle is taken away) is a pure function of its arguments.
//
// The stubs only prefetch. Every address they READ is one the game reads itself in this or the next round; a prefetch of a
// wrong address does nothing. They use no x87, MMX or SSE register and keep no state, so any thread may run them.
// Enabled: 1 = on; 2 = shadow: only the force function is hooked, both answers are compared, the game's is used (a prefetch
// has no answer to compare); 3 = everything on and off in turns of 2 s, cycles per call for each side.
#include "swarmfast-core.h"

static const DWORD SWF_GROUP = TS3A(0x0091BAB0), SWF_DRAW = TS3A(0x008F9190), SWF_PULL = TS3A(0x00921DF0);
static const u8 kSwfGroupBytes[6] = {0x83, 0xEC, 0x74, 0x53, 0x8B, 0xD9};         // sub esp,74h; push ebx; mov ebx,ecx
static const u8 kSwfDrawBytes[6] = {0x81, 0xEC, 0xE4, 0x01, 0x00, 0x00};          // sub esp,1E4h
static const u8 kSwfPullBytes[7] = {0x83, 0xEC, 0x10, 0x8B, 0x44, 0x24, 0x18};    // sub esp,10h; mov eax,[esp+18h]

typedef void(__fastcall* SwfGroupFn)(u8* group, void* edx, DWORD a, DWORD b, DWORD c);
typedef DWORD(__cdecl* SwfDrawFn)(DWORD, DWORD, DWORD, DWORD, DWORD, DWORD, DWORD, DWORD);
typedef bool(__cdecl* SwfPullFn)(const SwfForce* f, const float* v, float strength, float* out);
static SwfGroupFn g_swfGroupOrig;
static SwfDrawFn g_swfDrawOrig;
static SwfPullFn g_swfPullOrig;

static int g_swfOn;    // read by the stubs: 0 = the game alone
static int g_swfMode;  // Enabled

// main thread only
struct SwfSide { unsigned __int64 groupCyc, drawCyc; DWORD groups, effects, draws; };
static SwfSide g_swfSide[2];  // [g_swfOn]
static int g_swfDepth;
static DWORD g_swfTurnTick, g_swfLineTick;
static DWORD g_swfPulls, g_swfWrong, g_swfTimed;  // shadow
static unsigned __int64 g_swfCycMine, g_swfCycGame;
static volatile LONG g_swfAsked;  // calls given back to the game
static volatile LONG g_swfCw = -1;  // x87 control word of the first call
enum { kSwfTurnMs = 2000, kSwfLineMs = 60000, kSwfOutlier = 1 << 26 };

// --- the prefetch stubs: each runs in place of the first instructions of a loop body, then jumps to the trampoline
static void *g_swfAtDraw, *g_swfAtCall, *g_swfAtKind, *g_swfAtPlain, *g_swfAtLod, *g_swfAtUpdate, *g_swfAtParts;

// esi = particle; eax is free. The three lines cover +0..+0x60 at any alignment.
static __declspec(naked) void SwfDrawStub() {
    __asm {
        cmp dword ptr [g_swfOn], 0
        je off
        mov eax, [esi]
        prefetcht0 [eax]
        prefetcht0 [eax + 30h]
        prefetcht0 [eax + 60h]
    off:
        jmp dword ptr [g_swfAtDraw]
    }
}
static __declspec(naked) void SwfKindStub() {
    __asm {
        cmp dword ptr [g_swfOn], 0
        je off
        mov eax, [esi]
        prefetcht0 [eax]
        prefetcht0 [eax + 30h]
        prefetcht0 [eax + 60h]
    off:
        jmp dword ptr [g_swfAtKind]
    }
}
static __declspec(naked) void SwfCallStub() {
    __asm {
        cmp dword ptr [g_swfOn], 0
        je off
        mov eax, [esi]
        prefetcht0 [eax]
        prefetcht0 [eax + 30h]
        prefetcht0 [eax + 60h]
    off:
        jmp dword ptr [g_swfAtCall]
    }
}
static __declspec(naked) void SwfPlainStub() {
    __asm {
        cmp dword ptr [g_swfOn], 0
        je off
        mov eax, [esi]
        prefetcht0 [eax]
        prefetcht0 [eax + 30h]
        prefetcht0 [eax + 60h]
    off:
        jmp dword ptr [g_swfAtPlain]
    }
}

// ebx = group, esi = index, [esp+10h] = count; eax, ecx, edx, edi are free. The effect four places on.
static __declspec(naked) void SwfLodStub() {
    __asm {
        cmp dword ptr [g_swfOn], 0
        je off
        lea eax, [esi + 4]
        cmp eax, [esp + 10h]
        jge off
        mov ecx, [ebx + 50h]
        mov ecx, [ecx + eax * 4]
        mov edx, [ebx + 30h]
        mov eax, [edx + ecx * 4]
        prefetcht0 [eax]
        prefetcht0 [eax + 40h]
        prefetcht0 [eax + 220h]
        prefetcht0 [eax + 258h]
    off:
        jmp dword ptr [g_swfAtLod]
    }
}

// ebx = group, ebp = index, [esp+10h] = count; eax, ecx, edx, esi are free. Two places on: the first component's entry; one
// place on: the first component itself. An effect the game would skip is not looked into.
static __declspec(naked) void SwfUpdateStub() {
    __asm {
        cmp dword ptr [g_swfOn], 0
        je off
        lea eax, [ebp + 2]
        cmp eax, [esp + 10h]
        jge one
        mov ecx, [ebx + 50h]
        mov ecx, [ecx + eax * 4]
        mov edx, [ebx + 30h]
        mov esi, [edx + ecx * 4]
        cmp dword ptr [esi + 40h], 0
        je one
        mov ecx, [esi + 220h]
        prefetcht0 [ecx + 38h]
    one:
        lea eax, [ebp + 1]
        cmp eax, [esp + 10h]
        jge off
        mov ecx, [ebx + 50h]
        mov ecx, [ecx + eax * 4]
        mov edx, [ebx + 30h]
        mov esi, [edx + ecx * 4]
        cmp dword ptr [esi + 40h], 0
        je off
        test byte ptr [esi + 44h], 20h
        jne off
        mov ecx, [esi + 220h]
        cmp ecx, [esi + 224h]
        jae off
        mov ecx, [ecx + 38h]
        prefetcht0 [ecx]
        prefetcht0 [ecx + 40h]
    off:
        jmp dword ptr [g_swfAtUpdate]
    }
}

// edi = component entry, [esp+1Ch] = end; eax, ecx, edx are free. The object of the next entry.
static __declspec(naked) void SwfPartsStub() {
    __asm {
        cmp dword ptr [g_swfOn], 0
        je off
        lea eax, [edi + 58h]
        cmp eax, [esp + 1Ch]
        jae off
        mov ecx, [eax + 38h]
        prefetcht0 [ecx]
        prefetcht0 [ecx + 40h]
    off:
        jmp dword ptr [g_swfAtParts]
    }
}

struct SwfSite { DWORD at; u8 bytes[7]; u8 len; void (*stub)(); void** slot; const char* name; };
static const SwfSite kSwfSites[] = {
    {TS3A(0x008F9314), {0xD9, 0x46, 0x08, 0x51, 0xD8, 0x76, 0x0C}, 7, SwfDrawStub, &g_swfAtDraw, "particle draw loop (swarmfast)"},
    {TS3A(0x008FF680), {0x8B, 0x47, 0x20, 0xD9, 0x44, 0x24, 0x30}, 7, SwfKindStub, &g_swfAtKind, "particle loop by kind (swarmfast)"},
    {TS3A(0x008FF7A0), {0x8B, 0x4F, 0x20, 0xD9, 0x44, 0x24, 0x30}, 7, SwfCallStub, &g_swfAtCall, "particle loop with drag (swarmfast)"},
    {TS3A(0x008FF894), {0xF3, 0x0F, 0x10, 0x46, 0x08}, 5, SwfPlainStub, &g_swfAtPlain, "particle loop, plain (swarmfast)"},
    {TS3A(0x0091BBE7), {0x8B, 0x4B, 0x50, 0x8B, 0x14, 0xB1}, 6, SwfLodStub, &g_swfAtLod, "effect detail loop (swarmfast)"},
    {TS3A(0x0091BFA0), {0x8B, 0x43, 0x50, 0x8B, 0x0C, 0xA8}, 6, SwfUpdateStub, &g_swfAtUpdate, "effect update loop (swarmfast)"},
    {TS3A(0x0092F7D0), {0x83, 0x45, 0x08, 0x01, 0x8B, 0x4F, 0x38}, 7, SwfPartsStub, &g_swfAtParts, "effect component loop (swarmfast)"},
};
enum { kSwfSiteN = sizeof(kSwfSites) / sizeof(kSwfSites[0]) };

// --- the force function
static inline bool SwfUnits() {  // x87: 24 bit, nearest; SSE: nearest
    unsigned short cw;
    __asm { fnstcw cw }
    if (g_swfCw == -1) g_swfCw = cw;
    return (cw & 0x0F00) == 0 && (_mm_getcsr() & 0x6000) == 0;
}

static inline int SwfTry(const SwfForce* f, const float* v, float strength, float* out) {
    return SwfUnits() ? SwfPull(f, v, strength, out) : SWF_ASK;
}

static bool SwfShadow(const SwfForce* f, const float* v, float strength, float* out) {
    float mine[3] = {out[0], out[1], out[2]};
    const DWORD turn = ++g_swfPulls & 127;  // one call in 64 is timed, the side that runs first in turns
    unsigned __int64 t0 = 0, t1 = 0;
    int r = SWF_ASK;
    if (turn != 64) {
        t0 = turn ? 0 : __rdtsc();
        r = SwfTry(f, v, strength, mine);
        if (!turn) g_swfCycMine += __rdtsc() - t0;
    }
    if (turn == 64) t1 = __rdtsc();
    const bool game = g_swfPullOrig(f, v, strength, out);
    if (turn == 64) {
        g_swfCycGame += __rdtsc() - t1, ++g_swfTimed;
        return game;
    }
    if (r == SWF_ASK) {
        InterlockedIncrement(&g_swfAsked);
    } else if ((r == SWF_OK) != game || (game && memcmp(mine, out, sizeof(mine)) != 0)) {
        if (++g_swfWrong <= 10)
            Log("swarmfast MISMATCH: n %d range %g kill %g v %g %g %g strength %g: mine %d %g %g %g, game %d %g %g %g", f->n, f->range,
                f->kill, v[0], v[1], v[2], strength, r, mine[0], mine[1], mine[2], game, out[0], out[1], out[2]);
    }
    return game;
}

static bool __cdecl SwfPullHook(const SwfForce* f, const float* v, float strength, float* out) {
    if (g_swfMode == 2) return GetCurrentThreadId() == g_mainTid ? SwfShadow(f, v, strength, out) : g_swfPullOrig(f, v, strength, out);
    if (!g_swfOn) return g_swfPullOrig(f, v, strength, out);
    const int r = SwfTry(f, v, strength, out);
    if (r != SWF_ASK) return r != SWF_KILL;
    InterlockedIncrement(&g_swfAsked);  // nothing was written to out
    return g_swfPullOrig(f, v, strength, out);
}

// --- turns, times and the line in the log
static DWORD SwfPer(unsigned __int64 cyc, DWORD n) { return n ? (DWORD)(cyc / n) : 0; }

static void SwfLine() {
    if (g_swfMode == 2)
        Log("swarmfast: shadow: %lu pulls, wrong %lu, left to the game %ld, x87 control word 0x%lX, cycles per pull: mine %lu, game %lu",
            g_swfPulls, g_swfWrong, g_swfAsked, g_swfCw, SwfPer(g_swfCycMine, g_swfTimed), SwfPer(g_swfCycGame, g_swfTimed));
    else if (g_swfMode == 1)
        Log("swarmfast: on: pulls left to the game %ld, x87 control word 0x%lX", g_swfAsked, g_swfCw);
    else
        for (int i = 0; i < 2; i++) {
            const SwfSide& s = g_swfSide[i];
            Log("swarmfast: %s: update %lu cycles per call, %lu per effect (%lu calls, %lu effects), draw %lu cycles per call (%lu calls)%s",
                i ? "on " : "off", SwfPer(s.groupCyc, s.groups), SwfPer(s.groupCyc, s.effects), s.groups, s.effects,
                SwfPer(s.drawCyc, s.draws), s.draws, i && g_swfAsked ? ", some pulls left to the game" : "");
        }
}

static void __fastcall SwfGroupHook(u8* group, void* edx, DWORD a, DWORD b, DWORD c) {
    if (GetCurrentThreadId() != g_mainTid || g_swfDepth) { g_swfGroupOrig(group, edx, a, b, c); return; }
    const DWORD now = GetTickCount();
    if (g_swfMode == 3 && now - g_swfTurnTick >= kSwfTurnMs) g_swfTurnTick = now, g_swfOn ^= 1;
    if (now - g_swfLineTick >= kSwfLineMs) g_swfLineTick = now, SwfLine();
    if (g_swfMode != 3) { g_swfGroupOrig(group, edx, a, b, c); return; }
    SwfSide& s = g_swfSide[g_swfOn];
    const DWORD effects = (*(const DWORD*)(group + 0x54) - *(const DWORD*)(group + 0x50)) / 4;
    ++g_swfDepth;
    const unsigned __int64 t = __rdtsc();
    g_swfGroupOrig(group, edx, a, b, c);
    const unsigned __int64 d = __rdtsc() - t;
    --g_swfDepth;
    if (d < kSwfOutlier) s.groupCyc += d, ++s.groups, s.effects += effects;  // longer: the thread was switched out
}

// cdecl with at least three arguments; eight are handed on, the caller removes its own
static DWORD __cdecl SwfDrawHook(DWORD a, DWORD b, DWORD c, DWORD d, DWORD e, DWORD f, DWORD g, DWORD h) {
    if (GetCurrentThreadId() != g_mainTid) return g_swfDrawOrig(a, b, c, d, e, f, g, h);
    SwfSide& s = g_swfSide[g_swfOn];
    const unsigned __int64 t = __rdtsc();
    const DWORD r = g_swfDrawOrig(a, b, c, d, e, f, g, h);
    const unsigned __int64 n = __rdtsc() - t;
    if (n < kSwfOutlier) s.drawCyc += n, ++s.draws;
    return r;
}

static bool ApplySwarmFast(const wchar_t* ini) {
    const UINT mode = GetPrivateProfileIntW(L"SwarmFast", L"Enabled", 0, ini);
    if (!mode || mode > 3) return false;
    // all or nothing: every place is compared before the first one is changed
    bool ok = Matches((const u8*)(uintptr_t)SWF_GROUP, kSwfGroupBytes, sizeof(kSwfGroupBytes)) &&
              Matches((const u8*)(uintptr_t)SWF_DRAW, kSwfDrawBytes, sizeof(kSwfDrawBytes)) &&
              Matches((const u8*)(uintptr_t)SWF_PULL, kSwfPullBytes, sizeof(kSwfPullBytes));
    for (int i = 0; i < kSwfSiteN; i++) ok = ok && Matches((const u8*)(uintptr_t)kSwfSites[i].at, kSwfSites[i].bytes, kSwfSites[i].len);
    if (!ok) {
        Log("SKIP swarmfast: the bytes at one of its places differ: not installed");
        return false;
    }
    g_swfMode = (int)mode;
    g_swfOn = 0;  // the stubs do nothing until all are in
    g_swfTurnTick = g_swfLineTick = GetTickCount();
    if (!InstallDetour("effect group update (swarmfast)", SWF_GROUP, kSwfGroupBytes, sizeof(kSwfGroupBytes), (void*)SwfGroupHook, &g_swfGroupOrig)) return false;
    if (!InstallDetour("effect pull (swarmfast)", SWF_PULL, kSwfPullBytes, sizeof(kSwfPullBytes), (void*)SwfPullHook, &g_swfPullOrig)) return false;
    if (mode == 3) InstallDetour("particle draw (swarmfast)", SWF_DRAW, kSwfDrawBytes, sizeof(kSwfDrawBytes), (void*)SwfDrawHook, &g_swfDrawOrig);
    int sites = 0;
    if (mode != 2) {
        for (int i = 0; i < kSwfSiteN; i++) {
            const SwfSite& s = kSwfSites[i];
            if (InstallDetour(s.name, s.at, s.bytes, s.len, (void*)s.stub, s.slot)) ++sites;
        }
        g_swfOn = 1;
    }
    Log("OK   swarmfast: %s, %d of %d prefetch places", mode == 2 ? "SHADOW of the pull function: the game's answers are used" : mode == 3 ? "on and off in turns" : "on",
        sites, (int)kSwfSiteN);
    return true;
}
