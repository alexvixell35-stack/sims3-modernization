// docs/731 [RouteAsync] FpPark (default 0). Included by ts3native.cpp after unseenfb.cpp (UfCamFresh, the classifier of
// unseen.cpp) and draingap.cpp; discourage.cpp's PfAddSite / PfRemoveSite ask FpkPark. Sim thread only.
//
// Where the wait was [measured, docs/731 §1]: BoatRoutingComponent.EnableDynamicFootprint -> DynamicSimFootprint.set_Enabled
// -> RouteManager_AddPrivateFootprint -> PfAddSite -> Fp2FlushFor -> DiscDrain(force, "fp2 reader") -> WaitAsyncDone(disc),
// because the boat has a queued deferred record (its FromTool / UpdateObjectLot of the same move) behind a running job.
//
// What changes, for an object the player cannot see (FpkWhy) while a job runs: the add / remove is queued as a private-
// footprint record (PfAddDefer / PfRemoveDefer, the code of [Discourage] DeferPrivateFp / DeferPrivateFpAdd, docs/89 §14 and
// docs/670 §16) and answered 1. It is applied in call order at D's next drain point: no job running, or the forced drain of
// a 250 ms old record at a later poll, before a destroy of the object, before a save. Until then the routing world is
// without that footprint change, as it already is for the deferred FromTool / UpdateObjectLot / discourage records of the
// same script call.
// What stays: every object that is visible, near a household Sim, or of unknown class flushes and runs the game's call as
// before; an add with flag 0 (not a boat: 0x831BA0's result then depends on the lot) is never deferred (PfAddDefer); a
// later call for an object with a parked record keeps its order (queued behind it when parked again, else the flush
// applies the record first).
// shortcut: no Ts3nCounters fields (the layout is reserved per version): counts go to the minute log line "route fp park:".
#include "fppark-core.h"

static LONG g_fpkWhy[2][FPK_N];  // [0] add, [1] remove: asks by answer (FPK_OFF is not counted)
static LONG g_fpkParked[2];      // records queued for it
static LONG g_fpkRefused[2];     // FPK_PARK, but the record rules kept the call (pass-through, flag 0, shape, queue full)

static int FpkViewer(const float* p) {
    const bool need = g_utNeedViewers;
    g_utNeedViewers = true;  // no fresh viewer table = household (never unseen by error), as AsTierOf
    const int why = UtViewerWhy(p);
    g_utNeedViewers = need;
    return why == UTW_VIEWER ? 1 : why == UTW_NOVIEW ? 2 : 0;
}

// PfAddSite / PfRemoveSite (rem = 0 / 1): true = queue this call instead of the flush
static bool FpkPark(const u8* obj, int rem) {
    if (g_fpkMode != 1 || !obj) return false;
    FpkIn in = {};
    in.mode = g_fpkMode;
    in.owner = GetCurrentThreadId() == g_async.owner;
    in.jobRuns = g_async.state == A_RUNNING;
    in.cls = -1, in.viewer = 2;
    if (in.owner && in.jobRuns) {  // the classifier only where the answer can matter
        UfCamFresh();
        in.camOk = g_unCam.ok && g_unCam.reach < kUfWideReachM;
        float p[3] = {};
        if (in.camOk) in.cls = UnObjClass((void*)obj, NULL, p);
        if (in.cls == 1) in.viewer = FpkViewer(p);
    }
    const int why = FpkWhy(in);
    if (why != FPK_OFF) g_fpkWhy[rem ? 1 : 0][why]++;
    return why == FPK_PARK;
}
// the record rules' answer for a call FpkPark wanted parked (r >= 0 = queued)
static void FpkDone(int rem, int r) { (r >= 0 ? g_fpkParked : g_fpkRefused)[rem ? 1 : 0]++; }

static void FpkLog() {
    if (!g_fpkMode) return;
    const LONG* a = g_fpkWhy[0];
    const LONG* r = g_fpkWhy[1];
    Log("route fp park: mode %d; parked add %ld remove %ld (kept by the record rules %ld / %ld); not parked add / remove: no job %ld / %ld, "
        "visible %ld / %ld, near a household Sim %ld / %ld, no fresh viewer table %ld / %ld, no camera %ld / %ld, no class %ld / %ld",
        g_fpkMode, g_fpkParked[0], g_fpkParked[1], g_fpkRefused[0], g_fpkRefused[1], a[FPK_NOJOB], r[FPK_NOJOB], a[FPK_VISIBLE], r[FPK_VISIBLE],
        a[FPK_VIEWER], r[FPK_VIEWER], a[FPK_NOVIEW], r[FPK_NOVIEW], a[FPK_NOCAM], r[FPK_NOCAM], a[FPK_NOCLASS], r[FPK_NOCLASS]);
}
