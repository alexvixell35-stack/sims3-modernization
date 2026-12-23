// [FxPace] (docs/2060): visual effects out of sight are simulated less often. Included by ts3native.cpp.
// The effect manager (0x9160B0) walks every active effect of the world each frame and moves all its particles; the distance to the camera
// only picks a detail level. In Icopolis 887 effects run and 134 are in view: 126 ms of each second of the main thread, one frame in five
// of those over 25 ms spends 5 ms or more there [measured, 2026-12-23].
// Fix: an effect outside the view runs in every 8th frame, a far one in view in every 2nd or 4th, each with the time of all frames since its
// last run (at most the game's longest step), so it is where it would be. Near effects, starts and ends of an effect by script and its position are the game's own.
// The two hooks are slots of the game's method tables: the manager's per-frame update and the effect's own update.
static const DWORD FXP_MANAGER_SLOT = TS3A(0x01040FC0), FXP_MANAGER = TS3A(0x009160B0), FXP_EFFECT_SLOT = TS3A(0x0104253C), FXP_EFFECT = TS3A(0x0092F770);
static const DWORD FXP_FROM[3] = {TS3A(0x0091C2CE), TS3A(0x0091C290), TS3A(0x0091C2F5)};  // the manager's three calls; a part of another effect is updated by its owner
struct FxPaceCounters { volatile LONG mode; LONG frames[2], us[2], longestUs[2], ran, skipped, full; };
extern "C" __declspec(dllexport) FxPaceCounters ts3native_fxpace = {};
typedef void(__fastcall* FxpManagerFn)(u8* manager, void*, float dt, float dt2);
typedef void(__fastcall* FxpEffectFn)(u8* effect, void*, float dt, float detail, LONG* stats);
static FxpManagerFn g_fxpManager;
static FxpEffectFn g_fxpEffect;

struct FxpEntry { u8* effect; float wait; DWORD frame; };
static const DWORD FXP_SLOTS = 4096;
static FxpEntry g_fxpTab[FXP_SLOTS];
static DWORD g_fxpFrame, g_fxpLogAt;

// How many frames one update may stand for: 1, 2, 4 or 8. `back` = the camera's axis that points away from the view.
static DWORD FxpEvery(const float* camera, const float* back, const float* at) {
    const float x = camera[0] - at[0], y = camera[1] - at[1], z = camera[2] - at[2], far2 = x * x + y * y + z * z;
    if (!(far2 > 40.0f * 40.0f)) return 1;  // near, or no number
    const float ahead = x * back[0] + y * back[1] + z * back[2];
    if (ahead <= 0 || ahead * ahead < far2 * 0.25f) return 8;  // more than 60 degrees off the view's centre
    return far2 < 120.0f * 120.0f ? 1 : far2 < 300.0f * 300.0f ? 2 : 4;
}

// The effect's entry; NULL = no place, it runs as always.
static FxpEntry* FxpFind(u8* effect) {
    const DWORD h = ((DWORD)(uintptr_t)effect >> 4) * 2654435761u >> 20;
    FxpEntry* old = NULL;
    for (DWORD i = 0; i < 6; i++) {
        FxpEntry* e = &g_fxpTab[(h + i) & (FXP_SLOTS - 1)];
        if (e->effect == effect) {
            if (g_fxpFrame - e->frame > 1) e->wait = 0;  // stopped for a while: its old time is not owed
            e->frame = g_fxpFrame;
            return e;
        }
        if (!old && (!e->effect || g_fxpFrame - e->frame > 600)) old = e;
    }
    if (old) old->effect = effect, old->wait = 0, old->frame = g_fxpFrame;
    return old;
}

static void __cdecl FxpUpdate(u8* effect, DWORD from, u8* group, float dt, float detail, LONG* stats) {
    FxPaceCounters& c = ts3native_fxpace;
    if (from == FXP_FROM[0] || from == FXP_FROM[1] || from == FXP_FROM[2]) {
        FxpEntry* e = FxpFind(effect);
        if (!e) c.full++;
        else {
            // group +0x14 manager, +0x18 view (+0x68 axis, +0x8C camera); effect - 4 +0x258 position; manager +0x1C4 longest step it takes
            const u8* view = *(u8**)(group + 0x18);
            const DWORD every = c.mode == 1 ? FxpEvery((const float*)(view + 0x8C), (const float*)(view + 0x68), (const float*)(effect - 4 + 0x258)) : 1;
            const float all = e->wait + dt, most = *(const float*)(*(u8**)(group + 0x14) + 0x1C4);
            // at high game speed one frame is a longest step already, and the game drops the rest: out of view more may be dropped, in view nothing
            if (every > 1 && ((g_fxpFrame + (DWORD)(e - g_fxpTab)) & (every - 1)) && (every == 8 || all + dt <= most)) {
                e->wait = all < most || !(most > 0) ? all : most;
                c.skipped++;
                return;
            }
            dt = all <= most || !(most > 0) ? all : dt > most ? dt : most, e->wait = 0;
        }
    }
    c.ran++;
    g_fxpEffect(effect, NULL, dt, detail, stats);
}

// The game calls the slot with ecx = effect + 4, ebx = the group (only the manager's calls: `from` tells), three arguments, callee cleans up.
static __declspec(naked) void FxpEffectHook() {
    __asm {
        push dword ptr [esp + 0Ch]
        push dword ptr [esp + 0Ch]
        push dword ptr [esp + 0Ch]
        push ebx
        push dword ptr [esp + 10h]
        push ecx
        call FxpUpdate
        add esp, 18h
        ret 0Ch
    }
}

static void __fastcall FxpManagerHook(u8* manager, void*, float dt, float dt2) {
    FxPaceCounters& c = ts3native_fxpace;
    const int m = c.mode == 1;
    g_fxpFrame++;
    LARGE_INTEGER t;
    QueryPerformanceCounter(&t);
    g_fxpManager(manager, NULL, dt, dt2);
    const LONG us = UsSince(t);
    c.frames[m]++, c.us[m] += us;
    if (us > c.longestUs[m]) c.longestUs[m] = us;
    const DWORD tick = GetTickCount();
    if (tick - g_fxpLogAt < 60000) return;
    if (g_fxpLogAt) Log("effect pace: mode %ld; a frame's effects take %ld us with it (longest %ld, %ld frames), %ld us without (%ld, %ld); updates run %ld, put off %ld, no place %ld",
        c.mode, c.frames[1] ? c.us[1] / c.frames[1] : 0, c.longestUs[1], c.frames[1], c.frames[0] ? c.us[0] / c.frames[0] : 0, c.longestUs[0], c.frames[0], c.ran, c.skipped, c.full);
    g_fxpLogAt = tick;
    memset((void*)&c.frames, 0, sizeof c - offsetof(FxPaceCounters, frames));
}

// One slot of a method table of the game: `*orig` = what it holds, then `hook` goes in (NULL = only look).
static bool SwapSlot(const char* name, DWORD slot, DWORD was, void* hook, void** orig) {
    void** p = (void**)(uintptr_t)slot;
    if (!slot || !was || !Readable(p, 4)) return false;
    *orig = *p;
    DWORD old;
    if ((DWORD)(uintptr_t)*p != was) { Log("SKIP %s: slot 0x%08X holds %p, not 0x%08X", name, slot, *p, was); return false; }
    if (!hook) return true;
    if (!VirtualProtect(p, 4, PAGE_READWRITE, &old)) return false;
    *p = hook;
    VirtualProtect(p, 4, old, &old);
    return true;
}
static void InstallFxPace(const wchar_t* ini) {
    const int on = GetPrivateProfileIntW(L"FxPace", L"Enabled", 1, ini);  // 2 = installed and measuring, switch off
    if (!on) return;
    const char* const n = "effect pace";
    if (!SwapSlot(n, FXP_MANAGER_SLOT, FXP_MANAGER, NULL, (void**)&g_fxpManager) || !SwapSlot(n, FXP_EFFECT_SLOT, FXP_EFFECT, NULL, (void**)&g_fxpEffect)) return;
    ts3native_fxpace.mode = on == 1;
    if (!SwapSlot(n, FXP_EFFECT_SLOT, FXP_EFFECT, (void*)FxpEffectHook, (void**)&g_fxpEffect) || !SwapSlot(n, FXP_MANAGER_SLOT, FXP_MANAGER, (void*)FxpManagerHook, (void**)&g_fxpManager)) return;
    Log("OK   effect pace: effects out of view run every 8th frame, far ones every 2nd or 4th (switch %ld)", ts3native_fxpace.mode);
}
