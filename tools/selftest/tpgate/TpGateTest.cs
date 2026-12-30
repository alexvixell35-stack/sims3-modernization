using System;
using Ts3Fixes;

// Offline check of the clouded teleport gate rules (mods/ts3fixes/src/CloudedTeleportGateCore.cs, docs/370 §136).
static class TpGateTest
{
    static int fails;
    static void Eq(object want, object got, string what) { if (!Equals(want, got)) { fails++; Console.WriteLine("FAIL " + what + ": want " + want + " got " + got); } }

    static int Main()
    {
        // four states, mid-drop first, then Loading, then Clouded
        Eq(TpGateCore.kLoaded, TpGateCore.State(false, false, false), "loaded");
        Eq(TpGateCore.kClouded, TpGateCore.State(false, false, true), "clouded");
        Eq(TpGateCore.kLoading, TpGateCore.State(false, true, true), "loading wins over listed clouded");
        Eq(TpGateCore.kUnloading, TpGateCore.State(true, false, true), "unloading wins");
        // holds: Loading and Unloading only
        Eq(true, TpGateCore.Holds(TpGateCore.kLoading), "loading holds");
        Eq(true, TpGateCore.Holds(TpGateCore.kUnloading), "unloading holds");
        Eq(false, TpGateCore.Holds(TpGateCore.kClouded), "clouded never holds");
        Eq(false, TpGateCore.Holds(TpGateCore.kLoaded), "loaded never holds");
        Eq(false, TpGateCore.Ceiling(59999), "ceiling not yet");
        Eq(true, TpGateCore.Ceiling(60000), "ceiling");
        // placement after any hold
        Eq(TpGateCore.kPlace, TpGateCore.Placement(TpGateCore.kLoaded, false), "loaded places");
        Eq(TpGateCore.kPlace, TpGateCore.Placement(TpGateCore.kLoaded, true), "loaded places (far on)");
        Eq(TpGateCore.kRefuse, TpGateCore.Placement(TpGateCore.kClouded, false), "clouded, far off: refuse");
        Eq(TpGateCore.kFarFirst, TpGateCore.Placement(TpGateCore.kClouded, true), "clouded, far on: far first");
        Eq(TpGateCore.kRefuse, TpGateCore.Placement(TpGateCore.kGiveUp, true), "give-up refuses");
        Eq(TpGateCore.kRefuse, TpGateCore.Placement(TpGateCore.kLoading, false), "still loading (no wait context) refuses");
        Eq(TpGateCore.kRefuse, TpGateCore.Placement(TpGateCore.kUnloading, true), "still unloading refuses (never far mid-drop)");
        // trip-start far arm
        Eq(true, TpGateCore.TripTake(true, true, true, false, TpGateCore.kClouded), "unseen npc to clouded: far");
        Eq(false, TpGateCore.TripTake(false, true, true, false, TpGateCore.kClouded), "far off");
        Eq(false, TpGateCore.TripTake(true, false, true, false, TpGateCore.kClouded), "household / unknown never");
        Eq(false, TpGateCore.TripTake(true, true, false, false, TpGateCore.kClouded), "seen never faded");
        Eq(false, TpGateCore.TripTake(true, true, true, true, TpGateCore.kClouded), "same lot");
        Eq(false, TpGateCore.TripTake(true, true, true, false, TpGateCore.kLoading), "loading: sliced rules");
        Eq(false, TpGateCore.TripTake(true, true, true, false, TpGateCore.kLoaded), "loaded: vanilla");
        Eq(true, TpGateCore.QueuedTake(true, false), "queued trip the far arm takes: no page-in");
        Eq(false, TpGateCore.QueuedTake(false, false), "far refuses: page in");
        Eq(false, TpGateCore.QueuedTake(true, true), "started trip: page in");
        Eq(1f, TpGateCore.TravelMin(10f), "travel floor");
        Eq(5f, TpGateCore.TravelMin(300f), "travel 300 m");
        Eq(120f, TpGateCore.TravelMin(100000f), "travel cap");
        // R1 early-out (docs/389 S1b): idle only when nothing is clouded / loading / unloading / out
        Eq(true, TpGateCore.Idle(false, 5, true, true, 3, true, 2), "switch off: idle whatever else");
        Eq(true, TpGateCore.Idle(true, 0, false, false, 0, false, 0), "nothing clouded: idle");
        Eq(true, TpGateCore.Idle(true, -1, false, false, 0, false, 0), "born not live (count -1): idle");
        Eq(false, TpGateCore.Idle(true, 1, false, false, 0, false, 0), "a clouded lot");
        Eq(false, TpGateCore.Idle(true, 0, true, false, 0, false, 0), "drop slicing");
        Eq(false, TpGateCore.Idle(true, 0, false, true, 0, false, 0), "re-cloud job");
        Eq(false, TpGateCore.Idle(true, 0, false, false, 1, false, 0), "a lot loading");
        Eq(false, TpGateCore.Idle(true, 0, false, false, 0, true, 0), "page-in in flight");
        Eq(false, TpGateCore.Idle(true, 0, false, false, 0, false, 1), "a lot re-clouded out");
        if (fails == 0) Console.WriteLine("tpgate rules ok");
        return fails == 0 ? 0 : 1;
    }
}
