// docs/731 [RouteAsync] FpPark: when a private-footprint add / remove (the script ICs RouteManager_AddPrivateFootprint 0x75DE1A
// and RemovePrivateFootprint 0x75465E) may become a record in D's FIFO instead of flushing the object's queued records, which
// waits on the sim thread for the running route job (DiscDrain at site "fp2 reader"). No Windows or game type here
// (fppark-test.h runs it as it is).
//
// The caller is in the middle of a script (DynamicSimFootprint.set_Enabled), so it cannot sleep as a StartPark START does;
// the call itself is deferred, as [Discourage] DeferPrivateFp / DeferPrivateFpAdd defer it for every object. FpPark is that
// deferral for an object the player cannot see only: everything else keeps the flush and the exact call.
#pragma once

enum { FPK_PARK, FPK_OFF, FPK_NOJOB, FPK_NOCAM, FPK_NOCLASS, FPK_VISIBLE, FPK_VIEWER, FPK_NOVIEW, FPK_N };
struct FpkIn {
    int mode;       // [RouteAsync] FpPark
    bool owner;     // the caller is the jobs' owner thread (the sim thread)
    bool jobRuns;   // a route job runs now: the flush would wait for it
    bool camOk;     // the camera was read and is not the wide (map) view, where everything counts as seen
    int cls;        // the object by the camera: 1 unseen (off screen and beyond the reach rule), 0 visible, < 0 unknown
    int viewer;     // 0 = a fresh household viewer table and none within its radius, 1 = near one, 2 = no fresh table
};

// What became of a call FpkPark wanted parked. r = the record rules' answer (< 0 = the call runs now), queued = a record was
// added for it, own = the object's own deferral switch ([Discourage] DeferPrivateFp / DeferPrivateFpAdd, or the order rule)
// queues this call without FpPark too. Only FPKD_PARKED is FpPark's doing.
enum { FPKD_PARKED, FPKD_KEPT, FPKD_OWN, FPKD_NOREC, FPKD_N };
static int FpkDoneKind(int r, bool queued, bool own) {
    if (r < 0) return FPKD_KEPT;
    if (!queued) return FPKD_NOREC;  // answered with no record: the duplicate of a queued remove
    return own ? FPKD_OWN : FPKD_PARKED;
}
// FpPark acts only inside the two private-footprint IC call sites: without them the switch is inert (sites = PfSitesInstall's state)
static bool FpkSitesOk(int sites) { return sites > 0; }

// FPK_PARK = defer the call. Every unknown counts as seen / household: no job to wait for, no camera, no class, no fresh
// viewer table, near a household Sim (a household Sim driving the boat is its own viewer at distance 0).
static int FpkWhy(const FpkIn& s) {
    if (s.mode != 1 || !s.owner) return FPK_OFF;
    if (!s.jobRuns) return FPK_NOJOB;  // the flush does not wait: today's exact call
    if (!s.camOk) return FPK_NOCAM;
    if (s.cls < 0) return FPK_NOCLASS;
    if (s.cls != 1) return FPK_VISIBLE;
    if (s.viewer == 1) return FPK_VIEWER;
    if (s.viewer != 0) return FPK_NOVIEW;
    return FPK_PARK;
}
