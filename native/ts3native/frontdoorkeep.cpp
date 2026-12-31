// docs/12634 [FrontDoorKeep]: a lot keeps its front door when another door, stair or elevator loses its portals. Included by
// ts3native.cpp after routegate.cpp.
//
// The lot's routing record holds the front doors (chosen by the player: +18h, worked out by the game: +1Ch) as positions in the
// lot's portal list (+44h..+48h). Both remove functions fill the hole with the LAST portal of the list:
//   0x635EE0 (all portals of one object; from LotRouting_RemovePortals 0x6399E0 / 0x639A80)
//   0x636130 (one portal; from the footprint rebuild 0x80CB40, 0x82ABB0 and 0x82D2E0)
// They clear a position that pointed at the removed portal, but never correct one that pointed at the moved last portal. It then
// points past the end (no front door), or, once a portal is added again, at another object. 0x635EE0 also counts the position on
// after a removal although the list pointer stays, so with two or more portals on the object it compares wrong positions [verified
// disassembly]. Fix: note both portals before the call, look their positions up again after it. A portal that is gone gives -1,
// which is what the game writes for a removed front door.
typedef u8(__fastcall* FdkHasFn)(void* p, void* edx, DWORD lotLo, DWORD lotHi);                              // 0x628A90, ret 8
typedef u8*(__fastcall* FdkRecFn)(void* table, void* edx, const DWORD* lot);                                 // 0x62EAB0, ret 4 (a hit: no insert)
typedef u8(__fastcall* FdkObjFn)(u8* p, void* edx, DWORD lotLo, DWORD lotHi, DWORD objLo, DWORD objHi);      // 0x635EE0, ret 10h
typedef u8(__fastcall* FdkOneFn)(u8* p, void* edx, const u8* lot, void* portal);                             // 0x636130, ret 8
static const DWORD FDK_OBJ = TS3A(0x00635EE0), FDK_ONE = TS3A(0x00636130);
static const u8 kFdkObj[5] = {0x83, 0xEC, 0x18, 0x53, 0x55};        // sub esp,18h; push ebx; push ebp
static const u8 kFdkOne[6] = {0x83, 0xEC, 0x0C, 0x53, 0x8B, 0xD9};  // sub esp,0Ch; push ebx; mov ebx,ecx
static FdkHasFn g_fdkHas = (FdkHasFn)(uintptr_t)TS3A(0x00628A90);   // selftest swaps these four
static FdkRecFn g_fdkRec = (FdkRecFn)(uintptr_t)TS3A(0x0062EAB0);
static FdkObjFn g_fdkObj;
static FdkOneFn g_fdkOne;
static volatile LONG g_fdkCalls, g_fdkMoved, g_fdkWrong;

struct FdkNote {
    u8* rec;
    const void* at[2];  // the portals the two positions name before the call, NULL = none
};
static FdkNote FdkBefore(u8* p, DWORD lo, DWORD hi) {
    FdkNote n = {NULL, {NULL, NULL}};
    if (!g_fdkHas(p, NULL, lo, hi)) return n;
    const DWORD id[2] = {lo, hi};
    n.rec = g_fdkRec(p + 0x48, NULL, id);
    void* const* const b = *(void***)(n.rec + 0x44);
    const DWORD count = (DWORD)(*(void***)(n.rec + 0x48) - b);
    for (int i = 0; i < 2; i++) {
        const DWORD k = *(DWORD*)(n.rec + 0x18 + 4 * i);
        if (k < count) n.at[i] = b[k];
    }
    return n;
}
static void FdkAfter(const FdkNote& n, DWORD lo, DWORD hi) {
    if (!n.rec || (!n.at[0] && !n.at[1])) return;
    void* const* const b = *(void***)(n.rec + 0x44);
    const DWORD count = (DWORD)(*(void***)(n.rec + 0x48) - b);
    for (int i = 0; i < 2; i++) {
        if (!n.at[i]) continue;
        DWORD* const slot = (DWORD*)(n.rec + 0x18 + 4 * i);
        const DWORD was = *slot;
        DWORD k = 0;
        while (k < count && b[k] != n.at[i]) k++;
        if (k == count) k = 0xFFFFFFFF;
        if (k == was) continue;
        *slot = k;
        const LONG c = InterlockedIncrement(was == 0xFFFFFFFF || k == 0xFFFFFFFF ? &g_fdkWrong : &g_fdkMoved);
        if (c <= 20)
            Log("frontdoorkeep: lot 0x%08lX%08lX: %s front door kept: position %ld -> %ld of %lu (moved %ld, wrongly cleared or kept %ld)", hi, lo,
                i ? "calculated" : "chosen", (LONG)was, (LONG)k, count, g_fdkMoved, g_fdkWrong);
    }
}
static u8 __fastcall FdkObjHook(u8* p, void* edx, DWORD lotLo, DWORD lotHi, DWORD objLo, DWORD objHi) {
    InterlockedIncrement(&g_fdkCalls);
    const FdkNote n = FdkBefore(p, lotLo, lotHi);
    const u8 r = g_fdkObj(p, edx, lotLo, lotHi, objLo, objHi);
    FdkAfter(n, lotLo, lotHi);
    return r;
}
static u8 __fastcall FdkOneHook(u8* p, void* edx, const u8* lot, void* portal) {
    if (!lot || p[0x10D]) return g_fdkOne(p, edx, lot, portal);  // the game does nothing then
    InterlockedIncrement(&g_fdkCalls);
    const DWORD lo = *(const DWORD*)(lot + 0x48), hi = *(const DWORD*)(lot + 0x4C);
    const FdkNote n = FdkBefore(p, lo, hi);
    const u8 r = g_fdkOne(p, edx, lot, portal);
    FdkAfter(n, lo, hi);
    return r;
}

static bool ApplyFrontDoorKeep(const wchar_t* ini) {
    if (!GetPrivateProfileIntW(L"FrontDoorKeep", L"Enabled", 0, ini)) return false;
    const void *a = (const void*)(uintptr_t)FDK_OBJ, *b = (const void*)(uintptr_t)FDK_ONE;
    if (!a || !b || !Matches(a, kFdkObj, sizeof(kFdkObj)) || !Matches(b, kFdkOne, sizeof(kFdkOne))) {
        Log("SKIP frontdoorkeep: bytes at 0x%08lX or 0x%08lX differ: not installed", FDK_OBJ, FDK_ONE);
        return false;
    }
    g_fdkObj = (FdkObjFn)InstallDetour("frontdoorkeep: portals of an object 0x635EE0", FDK_OBJ, kFdkObj, sizeof(kFdkObj), (void*)FdkObjHook, &g_fdkObj);
    g_fdkOne = (FdkOneFn)InstallDetour("frontdoorkeep: one portal 0x636130", FDK_ONE, kFdkOne, sizeof(kFdkOne), (void*)FdkOneHook, &g_fdkOne);
    Log("%s frontdoorkeep (docs/12634): the front door stays when another portal of the lot is removed", g_fdkObj && g_fdkOne ? "OK  " : "PARTIAL");
    return true;
}
