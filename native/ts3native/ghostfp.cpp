// docs/660 [GhostFootprint] Enabled=1 (default 0): one internal call for ts3fixes ghostfootprint (default off).
// Included by ts3native.cpp after unseentable.cpp (simloop.cpp SimPumpAdd, autshadow-run.cpp g_asAddIc, discourage.cpp
// g_lotRemove / CeDestroyObj / DiscWorldOk / g_fpgWorldSlot, unseenfbc.cpp g_ufcAcq / g_ufcRel, routegate.cpp g_rtSimTidSlot).
//
// A no-path plan's blocker id (RoutePlanResult.mBlockerObjectId, filled by 0x752620 from the path's blocker list) is the
// footprint record's key, not always an object id: a record whose class mask is not all ones is keyed by the complement of
// its owner's id (docs/107 §3.1 step 3, `0x627780`). Grid removal `0x62D9F0(lot, id)` drops both forms of one lot's records;
// `LotRouting_RemoveObjectFootprints 0x635700(P; lot, id)` drops that lot's quadtree entries for the id, then calls it
// [verified decompile 0x635700, 0x62D9F0]. Lot 0 walks the footprint map M for the id instead (lot-0 grid records only).
//
// GhostFootprintNative.Sweep(key, lot), sim thread only, no route job running (else -1, the next failure asks again):
//   2  key or ~key is an object the object service still knows: not a ghost, nothing touched
//   1  neither is: 0x635700 for both forms on the given lot and on lot 0 under +0x918, at least one entry went
//   0  the same calls, nothing went (the record was already gone or lives in another lot)
//  -1  not now (other thread, job running, routing world off); -2 key 0
// The calls are the ones EA's own removals make (UpdateLotWalls, UpdateObjectFootprintCore, the D-X dead-id sweep), so
// [LotRemoveGuard]'s pending-remove flush runs too (g_lotRemove goes through the address).

static bool g_gfpIcOk;
static LONG g_gfpCalls, g_gfpLive, g_gfpNotNow, g_gfpRemoved, g_gfpNone;

static int __cdecl GfpIcSweep(DWORD lo, DWORD hi, DWORD lotLo, DWORD lotHi) {
    if (!(lo | hi)) return -2;
    if (!*g_rtSimTidSlot || GetCurrentThreadId() != *g_rtSimTidSlot) { InterlockedIncrement(&g_gfpNotNow); return -1; }
    InterlockedIncrement(&g_gfpCalls);
    const DWORD nlo = ~lo, nhi = ~hi;
    if (CeDestroyObj(lo, hi) || CeDestroyObj(nlo, nhi)) { InterlockedIncrement(&g_gfpLive); return 2; }
    u8* world = *g_fpgWorldSlot;
    if (AsyncBusy() || !DiscWorldOk(world) || !*(void**)(world + 0x95C)) { InterlockedIncrement(&g_gfpNotNow); return -1; }
    void* lock = world + 0x918;
    static const DWORD kInfinite = 0xFFFFFFFF;
    g_ufcAcq(lock, NULL, &kInfinite);  // uncontended: no job runs, and only the sim thread starts one
    void* p = *(void**)(world + 0x95C);
    bool hit = false;
    if (lotLo | lotHi) {
        hit = g_lotRemove(p, NULL, lotLo, lotHi, lo, hi) != 0 || hit;
        hit = g_lotRemove(p, NULL, lotLo, lotHi, nlo, nhi) != 0 || hit;
    }
    hit = g_lotRemove(p, NULL, 0, 0, lo, hi) != 0 || hit;
    hit = g_lotRemove(p, NULL, 0, 0, nlo, nhi) != 0 || hit;
    world[0x994] = 0;  // as EA's removers do after 0x635700
    g_ufcRel(lock, NULL);
    InterlockedIncrement(hit ? &g_gfpRemoved : &g_gfpNone);
    if (g_gfpCalls - g_gfpLive <= 16)
        Log("ghostfootprint: key 0x%08lX%08lX lot 0x%08lX%08lX: no owner under the key or its complement, %s (calls %ld, owner live %ld, "
            "removed %ld, none %ld)", hi, lo, lotHi, lotLo, hit ? "entries removed" : "nothing found", g_gfpCalls, g_gfpLive,
            g_gfpRemoved, g_gfpNone);
    return hit ? 1 : 0;
}

static void __cdecl GfpPump() {
    if (g_gfpIcOk || !g_asAddIc) return;  // first pump: Mono is up (as UtbPump)
    g_asAddIc("Ts3Fixes.GhostFootprintNative::Sweep", (const void*)GfpIcSweep);
    g_gfpIcOk = true;
}

static bool ApplyGhostFootprint(const wchar_t* ini) {
    if (!GetPrivateProfileIntW(L"GhostFootprint", L"Enabled", 0, ini)) return false;
    const bool ok = SimPumpAdd(GfpPump, "ghostfootprint: GhostFootprintNative.Sweep registration");
    Log("%s ghostfootprint: GhostFootprintNative.Sweep %s (inert until ts3fixes ghostfootprint calls it; docs/660)",
        ok ? "OK  " : "FAIL", ok ? "registered at the first sim pump" : "not registered (no sim pump slot)");
    return ok;
}
