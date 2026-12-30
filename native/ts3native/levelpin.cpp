// docs/699 [LevelPin] Enabled=1 (default 0): one internal call for ts3fixes levelpin / levelpinhh (default off).
// Included by ts3native.cpp after unseentable.cpp (simloop.cpp SimPumpAdd, autshadow-run.cpp g_asAddIc, routegate.cpp
// g_rtSimTidSlot).
//
// An object's location record (component bit [0x11ECF08], read by Objects_GetLocation 0x7451D0): +4 owner, +8 lot id,
// +0x10/+0x14 lot-local x/z, +0x18 level, +0x20 room, +0x2C flags. Its update from the transform (0xC8A8A0, through
// 0xC8AC70) takes the level from the position (0xB123F0) only while flag 0x80 is clear, and looks the room up at the
// stored level. The route follower's placement 0xB0B300 (from the per-step 0xD06120 and the portal / slot placements)
// writes the path location's x, z and level through 0xC8A0E0, which sets 0x80: while a route runs, the path's level wins
// over the position (stairs, Platform steps, boats). Nothing clears 0x80 when the route ends: only Objects_SetPosition with
// a changed position (0x744E30), a parent change (0xC8A5E0) or an invalid lot does [verified decompile].
// A Sim whose last path location carried a level that is not the floor under him keeps that level while he stands, and
// the room looked up at it (player log 1210c: level 1 bedroom, record level -1 room 14 = the basement room under him;
// every plan NoDestinationSpecified).
//
// LevelPinNative.Refresh(id), sim thread only:
//   2  the record was pinned: 0x80 cleared, EA's own refresh 0xC8AD90 ran (level from the position, room at that level,
//      lot / room callbacks as for a move), and the level changed
//   1  the same, the level did not change
//   0  the record was not pinned: nothing touched
//  -1  not now (not the sim thread); -2 no object or no location record; -3 refresh not found on this exe (bytes differ)
// 0xC8AD90 is what EA's own placements call (0xA8FDD0 after 0xB0B300, 0xC057F0, 0xD1D430); it reads the transform the
// object already has, so nothing moves.

typedef void*(__cdecl* LpSvcFn)();                                                 // ObjectService_Get 0x938B50
typedef u8*(__fastcall* LpFindFn)(void* svc, void* edx, DWORD lo, DWORD hi);       // ObjectService_FindById 0x939560
typedef u8*(__fastcall* LpCompFn)(const void* obj, void* edx, DWORD bit);          // component by bit 0x935770
typedef void(__fastcall* LpRefreshFn)(u8* rec, void* edx);                         // location refresh from the transform 0xC8AD90
static LpSvcFn g_lpSvc = (LpSvcFn)(uintptr_t)TS3A(0x00938B50);
static LpFindFn g_lpFind = (LpFindFn)(uintptr_t)TS3A(0x00939560);
static LpCompFn g_lpComp = (LpCompFn)(uintptr_t)TS3A(0x00935770);
static const DWORD* g_lpLocBit = (const DWORD*)(uintptr_t)TS3A(0x011ECF08);
static LpRefreshFn g_lpRefresh = (LpRefreshFn)(uintptr_t)TS3A(0x00C8AD90);
static const u8 kLpRefreshPro[12] = {0x55, 0x8B, 0xEC, 0x83, 0xE4, 0xF0, 0x83, 0xEC, 0x1C, 0x56, 0x8B, 0xF1};
static const DWORD LP_PINNED = 0x80;

static bool g_lpIcOk, g_lpCodeOk, g_lpOn;  // g_lpOn: the sim pump slot took LpPump (icguard.inl)
static LONG g_lpCalls, g_lpUnpinned, g_lpChanged, g_lpNotPinned, g_lpNotNow, g_lpNone;

static int __cdecl LpIcRefresh(DWORD lo, DWORD hi) {
    if (!g_lpCodeOk) return -3;
    if (!*g_rtSimTidSlot || GetCurrentThreadId() != *g_rtSimTidSlot) { InterlockedIncrement(&g_lpNotNow); return -1; }
    InterlockedIncrement(&g_lpCalls);
    void* svc = g_lpSvc();
    u8* obj = svc ? g_lpFind(svc, NULL, lo, hi) : NULL;
    u8* rec = obj ? g_lpComp(obj, NULL, *g_lpLocBit) : NULL;
    if (!rec || !*(void**)(rec + 4)) { InterlockedIncrement(&g_lpNone); return -2; }
    DWORD* flags = (DWORD*)(rec + 0x2C);
    if (!(*flags & LP_PINNED)) { InterlockedIncrement(&g_lpNotPinned); return 0; }
    const int level0 = *(const int*)(rec + 0x18), room0 = *(const int*)(rec + 0x20);
    *flags &= ~LP_PINNED;  // as Objects_SetPosition does for a changed position
    g_lpRefresh(rec, NULL);
    const int level1 = *(const int*)(rec + 0x18), room1 = *(const int*)(rec + 0x20);
    InterlockedIncrement(&g_lpUnpinned);
    if (level1 != level0) InterlockedIncrement(&g_lpChanged);
    if (g_lpUnpinned <= 16)
        Log("levelpin: object 0x%08lX%08lX: route level pin cleared, level %d room %d -> level %d room %d (calls %ld, unpinned %ld, "
            "level changed %ld, not pinned %ld)", hi, lo, level0, room0, level1, room1, g_lpCalls, g_lpUnpinned, g_lpChanged, g_lpNotPinned);
    return level1 != level0 ? 2 : 1;
}

static void __cdecl LpPump() {
    if (g_lpIcOk || !g_asAddIc) return;  // first pump: Mono is up (as UtbPump)
    g_asAddIc("Ts3Fixes.LevelPinNative::Refresh", (const void*)LpIcRefresh);
    g_lpIcOk = true;
}

static bool ApplyLevelPin(const wchar_t* ini) {
    if (!GetPrivateProfileIntW(L"LevelPin", L"Enabled", 0, ini)) return false;
    const void* at = (const void*)(uintptr_t)g_lpRefresh;
    g_lpCodeOk = at && Readable(at, sizeof(kLpRefreshPro)) && !memcmp(at, kLpRefreshPro, sizeof(kLpRefreshPro));
    if (!g_lpCodeOk) {
        Log("SKIP levelpin: location refresh 0x%08lX not found on this exe (bytes differ or no address); LevelPinNative.Refresh not registered",
            (unsigned long)(uintptr_t)at);
        return false;
    }
    const bool ok = SimPumpAdd(LpPump, "levelpin: LevelPinNative.Refresh registration");
    g_lpOn = ok;
    Log("%s levelpin: LevelPinNative.Refresh %s (inert until ts3fixes levelpin calls it; docs/699)",
        ok ? "OK  " : "FAIL", ok ? "registered at the first sim pump" : "not registered (no sim pump slot)");
    return ok;
}
