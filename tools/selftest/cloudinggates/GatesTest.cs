using System;
using System.Collections.Generic;
using Ts3Fixes;

// Behaviour tests of the clouding gate decisions (docs/370 §106 / §136, docs/384, docs/389 S4), one area per define so a mutant
// compiles only its own cores (tools/selftest/cloudinggates/run.ts). Every exemption branch has a case here that a mutation in
// run.ts must turn red: household, selected and unknown scope (unknown counts as household), HouseholdToo never lifting a
// teleport, fake, skip or cut, hold ceilings, refusal to vanilla, never stranded.
static class GatesTest
{
    static int sFail;
    static void Eq(object want, object got, string what) { if (!Equals(want, got)) { sFail++; Console.WriteLine("FAIL " + what + ": want " + want + " got " + got); } }

    static int Main()
    {
#if TP
        // ---- teleport gate (CloudedTeleportGateCore.cs) ----
        // lot states: Unloading wins, then Loading, then Clouded; Loaded only with nothing listed
        Eq(TpGateCore.kUnloading, TpGateCore.State(true, true, true), "state: unloading wins over loading");
        Eq(TpGateCore.kLoading, TpGateCore.State(false, true, false), "state: loading not listed clouded");
        Eq(TpGateCore.kClouded, TpGateCore.State(false, false, true), "state: clouded");
        Eq(TpGateCore.kLoaded, TpGateCore.State(false, false, false), "state: loaded");
        // far-Sim scope: household / selected / unknown scope (player) never; the lot it stands on never
        Eq(true, TpGateCore.FarScope(true, false, false), "far scope: unseen NPC");
        Eq(false, TpGateCore.FarScope(true, true, false), "far scope: player Sim (household, selected or unknown) never");
        Eq(false, TpGateCore.FarScope(true, false, true), "far scope: same lot never");
        Eq(false, TpGateCore.FarScope(false, false, false), "far scope: switch off");
        Eq(false, TpGateCore.TripTake(true, false, true, false, TpGateCore.kClouded), "trip take: player never");
        Eq(true, TpGateCore.TripTake(true, true, true, false, TpGateCore.kClouded), "trip take: unseen NPC to clouded");
        Eq(false, TpGateCore.TripTake(true, true, false, false, TpGateCore.kClouded), "trip take: seen never faded");
        Eq(false, TpGateCore.TripTake(true, true, true, true, TpGateCore.kClouded), "trip take: same lot");
        Eq(false, TpGateCore.TripTake(true, true, true, false, TpGateCore.kGiveUp), "trip take: give-up walks vanilla");
        Eq(true, TpGateCore.FarState(TpGateCore.kClouded), "far state: clouded");
        Eq(true, TpGateCore.FarState(TpGateCore.kUnloading), "far state: unloading (held first)");
        Eq(false, TpGateCore.FarState(TpGateCore.kLoading), "far state: loading keeps the sliced rules");
        Eq(false, TpGateCore.FarState(TpGateCore.kLoaded), "far state: loaded is vanilla");
        // holds: Loading / Unloading only, long hard ceiling, then refused = the caller's vanilla path (never stranded)
        Eq(true, TpGateCore.Holds(TpGateCore.kLoading), "holds loading");
        Eq(true, TpGateCore.Holds(TpGateCore.kUnloading), "holds unloading");
        Eq(false, TpGateCore.Holds(TpGateCore.kClouded), "clouded never holds");
        Eq(false, TpGateCore.Holds(TpGateCore.kGiveUp), "give-up never holds");
        Eq(false, TpGateCore.Ceiling(TpGateCore.kHoldCeilingMs - 1), "ceiling: just under");
        Eq(true, TpGateCore.Ceiling(TpGateCore.kHoldCeilingMs), "ceiling: at 60 s");
        Eq(true, TpGateCore.kPlace != TpGateCore.kFarFirst && TpGateCore.kFarFirst != TpGateCore.kRefuse && TpGateCore.kPlace != TpGateCore.kRefuse, "placement answers are distinct (the shell far-takes only on kFarFirst)");
        Eq(60000.0, TpGateCore.kHoldCeilingMs, "ceiling is the long 60 s crash-guard style one");
        Eq(TpGateCore.kRefuse, TpGateCore.Placement(TpGateCore.kGiveUp, true), "give-up refuses (vanilla), never far");
        Eq(TpGateCore.kRefuse, TpGateCore.Placement(TpGateCore.kGiveUp, false), "give-up refuses (vanilla)");
        Eq(TpGateCore.kRefuse, TpGateCore.Placement(TpGateCore.kLoading, true), "still loading: refuse");
        Eq(TpGateCore.kRefuse, TpGateCore.Placement(TpGateCore.kClouded, false), "clouded, far off: refuse");
        Eq(TpGateCore.kFarFirst, TpGateCore.Placement(TpGateCore.kClouded, true), "clouded, far on: far first");
        Eq(TpGateCore.kPlace, TpGateCore.Placement(TpGateCore.kLoaded, true), "loaded: place");
        // after a hold: a Sim or spot that turned seen gives up; still unseen places; a hold that did not end Loaded is unchanged
        Eq(TpGateCore.kGiveUp, TpGateCore.AfterHold(TpGateCore.kLoading, TpGateCore.kLoaded, false), "turned seen while held: give up");
        Eq(TpGateCore.kLoaded, TpGateCore.AfterHold(TpGateCore.kLoading, TpGateCore.kLoaded, true), "still unseen: placed");
        Eq(TpGateCore.kClouded, TpGateCore.AfterHold(TpGateCore.kUnloading, TpGateCore.kClouded, false), "unloading to clouded: clouded rule");
        Eq(TpGateCore.kLoaded, TpGateCore.AfterHold(TpGateCore.kLoaded, TpGateCore.kLoaded, false), "no hold: unchanged");
#endif
#if SPAWN
        // ---- spawn gate (CloudedSpawnGateCore.cs): a spawn a household-scope Sim references, holds or uses is never cleared ----
        Eq(true, CloudedSpawnGateCore.Clearable(false, false, false, false), "plain spawn clearable");
        Eq(false, CloudedSpawnGateCore.Clearable(false, false, false, true), "household / selected / unknown-scope reference keeps it");
        Eq(false, CloudedSpawnGateCore.Clearable(true, false, false, false), "inventory keeps it");
        Eq(false, CloudedSpawnGateCore.Clearable(false, true, false, false), "held / carried / slotted keeps it");
        Eq(false, CloudedSpawnGateCore.Clearable(false, false, true, false), "in use keeps it");
        Eq(true, CloudedSpawnGateCore.Excluded(new[] { "Spirit", "GameObject" }), "class C spirit left alone");
        Eq(false, CloudedSpawnGateCore.OneShot(new[] { "TrashPileOpportunity", "TrashPile" }), "opportunity target never cleared");
        Eq(true, CloudedSpawnGateCore.OneShot(new[] { "TrashPile" }), "trash pile is class B");
        Eq(false, CloudedSpawnGateCore.OneShot(new[] { "Spirit", "Snowman" }), "class C wins over class B");
        Eq(false, CloudedSpawnGateCore.SpaceRock("SpaceRockSmall", true), "a collected meteor rock is someone's");
        // shell decisions (CloudedSpawnGate.cs), exhaustive over the bools against the rule written out
        for (int i = 0; i < 4; i++) { bool ex = (i & 1) != 0, cl = (i & 2) != 0; Eq(ex || !cl, CloudedSpawnGateCore.MemberKeeps(ex, cl), "member keeps " + i); Eq(ex && cl, CloudedSpawnGateCore.ClearWhole(ex, cl), "clear whole " + i); }
        Eq(false, CloudedSpawnGateCore.ClearWhole(true, false), "no ClearSpawnedObjects: kept whole");
        Eq(true, CloudedSpawnGateCore.SpawnKept(false, false, true), "spawn not clearable: kept");
        Eq(true, CloudedSpawnGateCore.SpawnKept(true, true, false), "crystal plant kept keeps its soil");
        Eq(false, CloudedSpawnGateCore.SpawnKept(true, true, true), "soil and plant clearable: cleared");
        Eq(false, CloudedSpawnGateCore.SpawnKept(true, false, false), "no plant: the soil alone decides");
        Eq(true, CloudedSpawnGateCore.OneShotPick(true, false, false), "one-shot picked");
        Eq(false, CloudedSpawnGateCore.OneShotPick(false, false, true), "not class B: never picked");
        Eq(false, CloudedSpawnGateCore.OneShotPick(true, true, false), "made-only class not made this session: a builder placed it");
        Eq(true, CloudedSpawnGateCore.OneShotPick(true, true, true), "made-only class made this session");
        Eq(true, CloudedSpawnGateCore.OneShotClearable(false, true, true, false, false), "weeds: their soil parent does not keep them");
        Eq(false, CloudedSpawnGateCore.OneShotClearable(false, true, false, false, false), "other one-shot held: kept");
        Eq(false, CloudedSpawnGateCore.OneShotClearable(false, true, true, false, true), "weeds with a household / selected / unknown-scope reference: kept");
        Eq(false, CloudedSpawnGateCore.OneShotClearable(false, false, true, true, false), "weeds in use: kept");
        Eq(false, CloudedSpawnGateCore.OneShotClearable(true, false, true, false, false), "weeds in an inventory: kept");
        Eq(true, CloudedSpawnGateCore.Blocks(false, 5, true), "clouded lot blocks");
        Eq(false, CloudedSpawnGateCore.Blocks(true, 5, true), "own page-in op never blocked");
        Eq(false, CloudedSpawnGateCore.Blocks(false, 0, true), "world lot never blocked");
        Eq(false, CloudedSpawnGateCore.Blocks(false, 5, false), "loaded lot never blocked");
        Eq(true, CloudedSpawnGateCore.StepWait(false, false, 599, 600), "not placed yet: waits");
        Eq(false, CloudedSpawnGateCore.StepWait(false, false, 600, 600), "waits at most max frames");
        Eq(false, CloudedSpawnGateCore.StepWait(true, false, 1, 600), "in world: judged now");
        Eq(false, CloudedSpawnGateCore.StepWait(false, true, 1, 600), "in an inventory: judged now (never cleared)");
#endif
#if VEN
        // ---- venue destination page-in (CloudedVenuesCore.Dest, VnDestPass) ----
        Eq(CloudedVenuesCore.kPageIn, CloudedVenuesCore.Dest(true, false, true, true, false, false, false), "lever on: any destination pages in");
        Eq(CloudedVenuesCore.kPageIn, CloudedVenuesCore.Dest(true, true, true, true, false, false, false), "lever on, NPC actor: pages in");
        Eq(CloudedVenuesCore.kHhPageIn, CloudedVenuesCore.Dest(false, true, true, true, false, false, true), "lever off: household / selected / unknown-scope actor pages in");
        Eq(CloudedVenuesCore.kSkip, CloudedVenuesCore.Dest(false, true, true, true, false, false, false), "lever off: NPC actor keeps the lever rule");
        Eq(CloudedVenuesCore.kSkip, CloudedVenuesCore.Dest(false, false, true, true, false, false, true), "lever off, no actor: lever rule");
        Eq(CloudedVenuesCore.kSkip, CloudedVenuesCore.Dest(false, true, false, true, false, false, true), "lever off, clouding off: nothing");
        Eq(CloudedVenuesCore.kSkip, CloudedVenuesCore.Dest(true, true, true, false, false, false, true), "not born: nothing");
        Eq(CloudedVenuesCore.kSkip, CloudedVenuesCore.Dest(true, true, true, true, true, false, true), "backed off: nothing");
        Eq(CloudedVenuesCore.kSkip, CloudedVenuesCore.Dest(true, true, true, true, false, true, true), "sliced page-in owns it (ETA): nothing");
        Eq(CloudedVenuesCore.kSkip, CloudedVenuesCore.Dest(false, true, true, true, false, true, true), "household actor, sliced page-in owns it: its edge wait, not a second page-in");
        // exhaustive against the rule written out
        for (int i = 0; i < 128; i++)
        {
            bool on = (i & 1) != 0, act = (i & 2) != 0, cb = (i & 4) != 0, born = (i & 8) != 0, off = (i & 16) != 0, own = (i & 32) != 0, pl = (i & 64) != 0;
            int want = !born || off || own ? 0 : on ? 1 : act && cb && pl ? 2 : 0;
            Eq(want, CloudedVenuesCore.Dest(on, act, cb, born, off, own, pl), "dest row " + i);
        }
        // docs/370 sec. 203: H8 arrival work leaves EA's native lot event (deferred) unless the switch is off or a harness arm reads it in place
        Eq(true, CloudedVenuesCore.ArrivalDefers(true, false), "arrival defer on: natural arrival deferred");
        Eq(false, CloudedVenuesCore.ArrivalDefers(false, false), "arrival defer off: in place (old order)");
        Eq(false, CloudedVenuesCore.ArrivalDefers(true, true), "harness arm: in place (reads the result in the same call)");
        Eq(false, CloudedVenuesCore.ArrivalDefers(false, true), "off + harness: in place");
        Eq(true, CloudedVenuesCore.ArrivalHolds(true, true), "queued arrival: live Sim still on the lot runs cloudedarrive");
        Eq(false, CloudedVenuesCore.ArrivalHolds(true, false), "queued arrival: Sim walked on, nothing arrived");
        Eq(false, CloudedVenuesCore.ArrivalHolds(false, true), "queued arrival: Sim gone");
        // docs/405 sec. 3: native-event gate (page-in / flush callers GoHomeHook, LeaveHook, WorklotHook, LocHook, CleanupHook all ask it)
        Eq(true, CloudedVenuesCore.NativeEventDefers(true, false, 1), "native defer: inside the event, switch on");
        Eq(false, CloudedVenuesCore.NativeEventDefers(true, false, 0), "native defer: outside the event runs in place");
        Eq(false, CloudedVenuesCore.NativeEventDefers(false, false, 1), "native defer: switch off keeps the old order");
        Eq(false, CloudedVenuesCore.NativeEventDefers(true, true, 1), "native defer: harness arm reads the result in place");
        Eq(true, CloudedVenuesCore.NativeEventDefers(true, false, 3), "native defer: nested depth still defers");
        {
            CloudedVenuesCore.NativeEvDepth d = new CloudedVenuesCore.NativeEvDepth();
            Eq(0, d.Depth, "depth: starts 0");
            int inner = -1, outer = -1;
            d.Run(delegate { d.Run(delegate { inner = d.Depth; }); outer = d.Depth; });
            Eq(2, inner, "depth: nested handler is 2");
            Eq(1, outer, "depth: back to 1 after the inner handler");
            Eq(0, d.Depth, "depth: 0 after the outer handler");
            bool threw = false;
            try { d.Run(delegate { d.Run(delegate { throw new System.InvalidOperationException("handler"); }); }); } catch (System.InvalidOperationException) { threw = true; }
            Eq(true, threw, "depth: the exception still propagates");
            Eq(0, d.Depth, "depth: reset to 0 after an exception in a handler");
            d.Leave(); d.Leave();
            Eq(0, d.Depth, "depth: Leave never goes below 0");
            d.Enter(); d.Enter(); d.Leave();
            Eq(1, d.Depth, "depth: Enter twice, Leave once = 1");
        }
        // docs/405 §7: one source per dispatcher swap (depth 0 / 1 / nested, an exception resets depth and source)
        foreach (string src in new string[] { "world11", "world13", "lotadd", "lotrem", "video", "route", "obst", "sacs", "sacs-smc", "lmworld" })
        {
            CloudedVenuesCore.NativeEvDepth d = new CloudedVenuesCore.NativeEvDepth();
            Eq(false, CloudedVenuesCore.NativeEventDefers(true, false, d.Depth), "native defer " + src + ": depth 0 runs in place");
            Eq("", d.Src, "src " + src + ": empty outside");
            int depth1 = -1, depth2 = -1; string s1 = null, s2 = null, sBack = null;
            d.Run(src, delegate {
                depth1 = d.Depth; s1 = d.Src;
                d.Run("sacs", delegate { depth2 = d.Depth; s2 = d.Src; });
                sBack = d.Src;
            });
            Eq(1, depth1, "native defer " + src + ": depth 1 inside");
            Eq(true, CloudedVenuesCore.NativeEventDefers(true, false, depth1), "native defer " + src + ": defers at depth 1");
            Eq(src, s1, "src " + src + ": named inside");
            Eq(2, depth2, "native defer " + src + ": nested depth 2");
            Eq("sacs", s2, "src " + src + ": inner dispatcher named while nested");
            Eq(src, sBack, "src " + src + ": outer source back after the inner one");
            Eq(0, d.Depth, "native defer " + src + ": 0 after");
            Eq("", d.Src, "src " + src + ": empty after");
            bool threw = false;
            try { d.Run(src, delegate { d.Run("route", delegate { throw new System.InvalidOperationException("handler"); }); }); } catch (System.InvalidOperationException) { threw = true; }
            Eq(true, threw, "src " + src + ": exception propagates");
            Eq(0, d.Depth, "native defer " + src + ": depth reset after an exception");
            Eq("", d.Src, "src " + src + ": source reset after an exception");
            Eq(src != "world11" && src != "lmworld", CloudedVenuesCore.ExtendedSrc(src), "extended counter " + src);
        }
        Eq(false, CloudedVenuesCore.ExtendedSrc(""), "extended counter: outside any event");
        Eq(false, CloudedVenuesCore.ExtendedSrc(null), "extended counter: null");
        // the crash-class callers of the audit: each asks the gate inside the event (depth 1) and defers; outside it runs
        foreach (string caller in new string[] { "GoHomeHook", "LeaveHook", "WorklotHook", "LocHook", "CleanupHook" })
        {
            Eq(true, CloudedVenuesCore.NativeEventDefers(true, false, 1), "native defer " + caller + ": inside event");
            Eq(false, CloudedVenuesCore.NativeEventDefers(true, false, 0), "native defer " + caller + ": next CbStep runs it");
        }
        // docs/405 §9: our own destroy loops raise the same depth (source ourdestroy); off raises nothing
        {
            CloudedVenuesCore.NativeEvDepth d = new CloudedVenuesCore.NativeEvDepth();
            string t = CloudedReentryCore.DestroyEnter(false, d);
            Eq(null, t, "destroy gate off: no token");
            Eq(0, d.Depth, "destroy gate off: depth 0");
            Eq(false, CloudedVenuesCore.NativeEventDefers(true, false, d.Depth), "destroy gate off: page-in runs in place");
            CloudedReentryCore.DestroyLeave(t, d);
            Eq(0, d.Depth, "destroy gate off: Leave keeps 0");
            t = CloudedReentryCore.DestroyEnter(true, d);
            Eq("", t, "destroy gate on: outer source token");
            Eq(1, d.Depth, "destroy gate on: depth 1");
            Eq("ourdestroy", d.Src, "destroy gate on: source named");
            Eq(true, CloudedReentryCore.OurDestroy(d.Src), "destroy gate on: counted as ours");
            Eq(true, CloudedVenuesCore.NativeEventDefers(true, false, d.Depth), "destroy gate on: page-in defers");
            CloudedReentryCore.DestroyLeave(t, d);
            Eq(0, d.Depth, "destroy gate on: Leave restores depth");
            Eq("", d.Src, "destroy gate on: Leave restores source");
            int dIn = -1; string sIn = null, sBack = null;
            d.Run("world13", delegate {
                string t2 = CloudedReentryCore.DestroyEnter(true, d);
                dIn = d.Depth; sIn = d.Src;
                CloudedReentryCore.DestroyLeave(t2, d);
                sBack = d.Src;
            });
            Eq(2, dIn, "destroy gate nested in world13: depth 2");
            Eq("ourdestroy", sIn, "destroy gate nested: inner source");
            Eq("world13", sBack, "destroy gate nested: world13 back");
            Eq(0, d.Depth, "destroy gate nested: 0 after");
            int dOff = -1; string sOff = null;
            d.Run("world13", delegate { CloudedReentryCore.DestroyLeave(CloudedReentryCore.DestroyEnter(false, d), d); dOff = d.Depth; sOff = d.Src; });
            Eq(1, dOff, "destroy gate off inside world13: the event's depth untouched");
            Eq("world13", sOff, "destroy gate off inside world13: source untouched");
            Eq(false, CloudedReentryCore.OurDestroy("world13"), "our destroy: other source");
            Eq(false, CloudedReentryCore.OurDestroy(""), "our destroy: outside");
            Eq(false, CloudedReentryCore.OurDestroy(null), "our destroy: null");
        }
        // docs/405 §10: queue truth table (switch, placing load, EA returned, kept > 0) and hand truth table
        for (int m = 0; m < 16; m++)
        {
            bool on = (m & 1) != 0, placing = (m & 2) != 0, ret = (m & 4) != 0; int kept = (m & 8) != 0 ? 1 : 0;
            Eq(on && placing && ret && kept > 0, CloudedReentryCore.EpQueue(on, placing, ret, kept), "ep queue m=" + m);
        }
        Eq(false, CloudedReentryCore.EpQueue(true, true, true, -1), "ep queue: negative kept");
        for (int m = 0; m < 16; m++)
        {
            bool live = (m & 1) != 0, free = (m & 2) != 0, saving = (m & 4) != 0; long due = (m & 8) != 0 ? 200 : 0;
            Eq(live && free && !saving && 100 >= due, CloudedReentryCore.EpHand(live, free, saving, due, 100), "ep hand m=" + m);
        }
        Eq(true, CloudedReentryCore.EpHand(true, true, false, 100, 100), "ep hand: due reached exactly");
        Eq(CloudedReentryCore.kPageInBusy, CloudedReentryCore.BeginRetry(-7, 5UL, false, false), "begin busy");
        Eq("", CloudedReentryCore.BeginRetry(-7, 0UL, false, false), "begin -7, no page-in");
        Eq("", CloudedReentryCore.BeginRetry(-7, 5UL, true, false), "begin -7, lot already clouded");
        Eq("", CloudedReentryCore.BeginRetry(-7, 5UL, false, true), "begin -7, set full");
        Eq("", CloudedReentryCore.BeginRetry(-8, 5UL, false, false), "begin other refusal");
        string busy = "recloud: recloud refused: native begin -7 (lot untouched)" + CloudedReentryCore.kPageInBusy;
        Eq(" (page-in busy) (retry)", CloudedReentryCore.kPageInBusy, "suffix (cloudedhouseboats test copies it)");
        Eq(false, busy.Contains(" in flight"), "page-in refusal does not hold the job slot");
        Eq(true, busy.EndsWith("(retry)"), "other owners (save-complete, trigger) read it as ask again");
        Eq(true, CloudedReentryCore.EpPageInAgain(busy, 0, 90000000L), "page-in wait past 60 s");
        Eq(false, CloudedReentryCore.EpPageInAgain(busy, 0, 600000000L), "page-in wait stops at the maximum");
        Eq(false, CloudedReentryCore.EpPageInAgain("recloud: recloud refused: native begin -7 (lot untouched)", 0, 1), "plain -7 is final");
        Eq(false, CloudedReentryCore.EpPageInAgain(null, 0, 1), "no answer");
        Eq(true, CloudedReentryCore.EpPageInHold(5, 7UL, 90000000L), "no new try while the page-in flies");
        Eq(false, CloudedReentryCore.EpPageInHold(0, 7UL, 1), "a fresh lot is not held");
        Eq(false, CloudedReentryCore.EpPageInHold(5, 0UL, 1), "page-in over");
        Eq(false, CloudedReentryCore.EpPageInHold(5, 7UL, 600000005L), "one last try at the maximum");
        // second new game on one world: the list on disk means no mark (nothing kept); the venues EA places are collected at placement
        List<ulong> ep = new List<ulong> { 1, 2 };
        List<ulong> late = CloudedReentryCore.EpUnmarked(true, false, true, true, ep, id => false);
        Eq(true, late != null && late.Count == 2 && CloudedReentryCore.EpQueue(true, true, true, late.Count), "ep unmarked: second new game queues the placed venues");
        Eq(1, CloudedReentryCore.EpUnmarked(true, false, true, true, ep, id => id == 2).Count, "ep unmarked: born-clouded lot unchanged");
        Eq(true, CloudedReentryCore.EpUnmarked(true, false, false, true, ep, id => false) == null, "ep unmarked: loaded save unchanged");
        Eq(true, CloudedReentryCore.EpUnmarked(true, true, true, true, ep, id => false) == null, "ep unmarked: first new game keeps the mark's list");
        Eq(true, CloudedReentryCore.EpUnmarked(false, false, true, true, ep, id => false) == null, "ep unmarked: switch off");
        Eq(true, CloudedReentryCore.EpUnmarked(true, false, true, false, ep, id => false) == null, "ep unmarked: wizard placement unchanged");
        Eq(true, CloudedReentryCore.EpUnmarked(true, false, true, true, null, id => false) == null, "ep unmarked: targets unknown");
        // docs/405 §10 shared sRcJob: each owner reads its own op's answer, whoever holds the slot now
        Eq(3, CloudedReentryCore.EpAfter(true, false, false, false, 1), "ep after: our op runs, wait");
        Eq(3, CloudedReentryCore.EpAfter(true, true, true, true, 0), "ep after: our op runs even if the lot looks out");
        Eq(0, CloudedReentryCore.EpAfter(false, true, false, true, 1), "ep after: no answer, lot out = done");
        Eq(2, CloudedReentryCore.EpAfter(false, false, false, false, 1), "ep after: no answer once, hand again");
        Eq(1, CloudedReentryCore.EpAfter(false, false, false, true, 1), "ep after: no answer twice, stays in (no loop)");
        Eq(1, CloudedReentryCore.EpAfter(false, false, true, false, 1), "ep after: refused");
        Eq(2, CloudedReentryCore.EpAfter(false, false, true, true, 2), "ep after: op retry");
        Eq(0, CloudedReentryCore.EpAfter(false, false, true, true, 0), "ep after: answer out");
        // savematrix-slot4-1220: a save cancel of the frozen re-cloud is handed again (bounded); other cancels stay final
        Eq(true, CloudedReentryCore.EpSaveCut("recloud: REFUSED frozen lot cancelled (save)", 0), "ep save cut: first cut re-handed");
        Eq(true, CloudedReentryCore.EpSaveCut("recloud: REFUSED frozen lot cancelled (save)", CloudedReentryCore.kSaveCutMax - 1), "ep save cut: last allowed");
        Eq(false, CloudedReentryCore.EpSaveCut("recloud: REFUSED frozen lot cancelled (save)", CloudedReentryCore.kSaveCutMax), "ep save cut: bounded");
        Eq(false, CloudedReentryCore.EpSaveCut("recloud: REFUSED frozen lot cancelled (household)", 0), "ep save cut: household cancel stays final");
        Eq(false, CloudedReentryCore.EpSaveCut("recloud: REFUSED frozen lot cancelled (off)", 0), "ep save cut: off cancel stays final");
        Eq(false, CloudedReentryCore.EpSaveCut("recloud: REFUSED household lot", 0), "ep save cut: other refusal stays final");
        Eq(false, CloudedReentryCore.EpSaveCut(null, 0), "ep save cut: no answer");
        {   // the gap2-epvenue order: the venue job ends, the second pass begins in the same step, the venue queue looks after that
            JobAnswers j = new JobAnswers();
            j.Begin("recloud:A"); j.End("recloud:A", "refused (retry)"); j.Begin("recloud:B");
            Eq("refused (retry)", j.Of("recloud:A"), "answers: A's kept while B runs");
            Eq(null, j.Of("recloud:B"), "answers: B has none yet");
            j.End("recloud:B", "out"); Eq("refused (retry)", j.Of("recloud:A"), "answers: B's end leaves A's"); Eq("out", j.Of("recloud:B"), "answers: B's own");
            j.Begin("recloud:A"); Eq(null, j.Of("recloud:A"), "answers: a new begin drops the old one");
            j.End(null, "x"); j.End("recloud:A", null); Eq(null, j.Of(null), "answers: null op"); Eq(null, j.Of("recloud:A"), "answers: null answer = none");
            j.Clear(); Eq(null, j.Of("recloud:B"), "answers: world change");
        }
        long ym = CloudedReentryCore.kYieldMaxUs;
        long rh = CloudedReentryCore.kRaceHoldUs;
        Eq(false, CloudedReentryCore.EpRaceHold(false, true, 0, 100), "race hold: test flag off reads at once");
        Eq(false, CloudedReentryCore.EpRaceHold(true, false, 0, 100), "race hold: another job has the slot, read now");
        Eq(true, CloudedReentryCore.EpRaceHold(true, true, 0, 100), "race hold: first free step holds");
        Eq(true, CloudedReentryCore.EpRaceHold(true, true, 100, 99 + rh), "race hold: below the maximum");
        Eq(false, CloudedReentryCore.EpRaceHold(true, true, 100, 100 + rh), "race hold: maximum reached, read (HOLLOW stays honest)");
        Eq("cloudedborn: ep-venue race-test read lot=0x6C11001ADE9027C0 slot=recloud:0x6C11001BCDB063E0 own-answer=yes", CloudedReentryCore.EpRaceRead(0x6C11001ADE9027C0UL, "recloud:0x6C11001BCDB063E0", "x"), "race read: another job has the slot, own answer kept");
        Eq("cloudedborn: ep-venue race-test read lot=0x0000000000000001 slot=none own-answer=no", CloudedReentryCore.EpRaceRead(1UL, null, null), "race read: free slot, answer lost");
        Eq(false, CloudedReentryCore.SecondYields(false, 0, 0, 100), "second yields: no venue lot queued");
        Eq(true, CloudedReentryCore.SecondYields(true, 0, 0, 100), "second yields: fresh venue lot");
        Eq(true, CloudedReentryCore.SecondYields(true, 100, 0, 100), "second yields: gap just over");
        Eq(false, CloudedReentryCore.SecondYields(true, 101, 0, 100), "second runs in the venue lot's retry gap");
        Eq(true, CloudedReentryCore.SecondYields(true, 0, 100, 99 + ym), "second yields below the maximum");
        Eq(false, CloudedReentryCore.SecondYields(true, 0, 100, 100 + ym), "second runs at the maximum (never starved)");
        Eq(0L, CloudedReentryCore.GiveBack(0, 0, 100), "give back: fresh lot");
        Eq(0L, CloudedReentryCore.GiveBack(100, 0, 100), "give back: no wait");
        Eq(50L, CloudedReentryCore.GiveBack(100, 0, 150), "give back: waited 50");
        Eq(ym, CloudedReentryCore.GiveBack(100, 0, 200 + ym), "give back: capped");
        Eq(0L, CloudedReentryCore.GiveBack(100, ym, 200), "give back: maximum used up");
#endif
#if CREATE
        // ---- creation detector (CloudedCreateCore) ----
        Eq(CloudedCreateCore.kIgnore, CloudedCreateCore.Saw(false, true, 3, false, 0, 10), "detector off: ignored");
        Eq(CloudedCreateCore.kIgnore, CloudedCreateCore.Saw(true, false, 3, false, 0, 10), "invalid guid: ignored");
        Eq(CloudedCreateCore.kIgnore, CloudedCreateCore.Saw(true, true, 0, false, 0, 10), "no born lot: ignored");
        Eq(CloudedCreateCore.kOwn, CloudedCreateCore.Saw(true, true, 1, true, 10, 10), "own op: ours even with the list full");
        Eq(CloudedCreateCore.kQueue, CloudedCreateCore.Saw(true, true, 1, false, 9, 10), "queued below the cap");
        Eq(CloudedCreateCore.kDrop, CloudedCreateCore.Saw(true, true, 1, false, 10, 10), "dropped at the cap");
        Eq(true, CloudedCreateCore.VectorLook(true, -1, 0), "baseline: listed");
        Eq(false, CloudedCreateCore.VectorLook(false, 5, 5), "same count: not listed");
        Eq(true, CloudedCreateCore.VectorLook(false, 5, 6), "rise: listed");
        Eq(false, CloudedCreateCore.VectorLook(false, 5, 4), "fall: not listed");
        Eq(false, CloudedCreateCore.VectorLook(false, -1, 6), "no count yet: not listed");
        Eq(true, CloudedCreateCore.VectorLook(false, 0, 1), "rise from 0: listed");
        Eq(true, CloudedCreateCore.Fresh(false, false, false), "new object on a rise: fresh");
        Eq(false, CloudedCreateCore.Fresh(true, false, false), "baseline: nothing fresh");
        Eq(false, CloudedCreateCore.Fresh(false, true, false), "listed before: not fresh");
        Eq(false, CloudedCreateCore.Fresh(false, false, true), "ours / reported: not fresh");
        {   // docs/370 §196: dropped creates are counted per lot, bounded, never silent
            Dictionary<ulong, int> d = new Dictionary<ulong, int>();
            CloudedCreateCore.DropNote(d, 0x42); CloudedCreateCore.DropNote(d, 0x42); CloudedCreateCore.DropNote(d, 0);
            Eq(2, d[0x42], "drop: counted per lot"); Eq(1, d[0], "drop: unknown lot is key 0");
            for (ulong i = 1; i <= 400; i++) CloudedCreateCore.DropNote(d, 0x1000 + i);
            Eq(true, d.Count <= CloudedCreateCore.kDropLots + 1, "drop: distinct lots bounded");
            Eq(true, d.ContainsKey(CloudedCreateCore.kDropOther) && d[CloudedCreateCore.kDropOther] > 0, "drop: overflow lots share one bucket");   // no bucket: a FAIL, not a crash
            Eq(1, d[0x1001], "drop: a lot seen before the bound keeps its own count");
            CloudedCreateCore.DropNote(d, 0x42);
            Eq(3, d[0x42], "drop: a known lot keeps counting past the bound");
            Eq("clouded-create: dropped lot=0x000000000000002A n=7", CloudedCreateCore.DropLine(0x2A, 7), "drop line keys");
        }
        Eq(true, CloudedCreateCore.PageOne(true, false, false), "clouded: page in");
        Eq(false, CloudedCreateCore.PageOne(false, false, false), "paged in meanwhile: skip");
        Eq(false, CloudedCreateCore.PageOne(true, true, false), "backed off: skip");
        Eq(false, CloudedCreateCore.PageOne(true, false, true), "only EA's placeholders: stays deferred (sv-mbx-smoke 1214: 11 of 11 lots paged in)");
        Eq(true, CloudedCreateCore.Placeholders(true, false, true, false, true), "deferred lot with EA's mailbox and trash can");
        Eq(false, CloudedCreateCore.Placeholders(false, false, true, false, true), "not a save-load deferred lot: as before");
        Eq(false, CloudedCreateCore.Placeholders(true, true, true, false, true), "a household on the lot: pages in");
        Eq(false, CloudedCreateCore.Placeholders(true, false, false, false, true), "active household unknown: pages in");
        Eq(false, CloudedCreateCore.Placeholders(true, false, true, true, true), "a mailbox somebody else made: pages in");
        Eq(false, CloudedCreateCore.Placeholders(true, false, true, false, false), "another object on the lot: pages in");
        Eq(false, CloudedCreateCore.Foreign("Sims3.Gameplay.Core.Lot.EnsureLotObjects", "managed"), "EA's ensure step: not foreign");
        Eq(false, CloudedCreateCore.Foreign("native", "native"), "native-only hit: the count decides");
        Eq(true, CloudedCreateCore.Foreign("unknown", "vector"), "moved in or unknown creator: foreign");
        Eq(true, CloudedCreateCore.Foreign("SomeMod.Spawner.Run", "managed"), "a mod's mailbox: foreign");
#endif
#if SLICED
        // ---- venue hooks H1 / H2 on the sliced page-in (CloudedSlicedCore.cs) ----
        // a player Sim (household, selected, unknown scope) is never refused: it waits (ETA on) or runs; an NPC is refused only on Loading
        Eq(CloudedSlicedCore.kActWait, CloudedSlicedCore.RunAct(true, true, true), "H1 player on a loading lot waits");
        Eq(CloudedSlicedCore.kActRun, CloudedSlicedCore.RunAct(true, true, false), "H1 player, ETA off: runs (vanilla)");
        Eq(CloudedSlicedCore.kActRefuse, CloudedSlicedCore.RunAct(false, true, true), "H1 NPC onto loading: refused");
        Eq(CloudedSlicedCore.kActRun, CloudedSlicedCore.RunAct(false, false, true), "H1 NPC, lot not loading: runs");
        Eq(CloudedSlicedCore.kActWait, CloudedSlicedCore.QueueAct(true, true, true, true), "H2 player to a clouded lot: queued with its ETA");
        Eq(CloudedSlicedCore.kActRun, CloudedSlicedCore.QueueAct(true, true, true, false), "H2 player, lot no longer clouded: nothing");
        Eq(CloudedSlicedCore.kActRun, CloudedSlicedCore.QueueAct(true, false, false, true), "H2 player, ETA off: nothing");
        Eq(CloudedSlicedCore.kActRefuse, CloudedSlicedCore.QueueAct(false, true, true, true), "H2 NPC onto loading: refused");
        Eq(CloudedSlicedCore.kActRun, CloudedSlicedCore.QueueAct(false, false, true, true), "H2 NPC, not loading: nothing");
        // the household edge wait never strands: 5 s cap, then the 30 s hard cap flushes
        Eq(1, CloudedSlicedCore.WaitState(0), "wait: waiting");
        Eq(1, CloudedSlicedCore.WaitState(CloudedSlicedCore.kEdgeCapMs - 1), "wait: under the cap");
        Eq(2, CloudedSlicedCore.WaitState(CloudedSlicedCore.kEdgeCapMs), "wait: past the 5 s cap");
        Eq(3, CloudedSlicedCore.WaitState(CloudedSlicedCore.kHardCapMs), "wait: hard cap flushes");
        Eq(5000.0, CloudedSlicedCore.kEdgeCapMs, "edge cap 5 s (Rodney 12-07)");
        Eq(true, CloudedSlicedCore.RouteWaitMore(2000, 1000, 0), "route wait: work longer than the trip");
        Eq(false, CloudedSlicedCore.RouteWaitMore(2000, 1000, CloudedSlicedCore.kEdgeCapMs), "route wait: capped at 5 s");
        Eq(false, CloudedSlicedCore.RouteWaitMore(500, 1000, 0), "route wait: trip longer than the work");
#endif
#if LOT
        // ---- lot states (CloudedCore.cs): Loaded -> Clouded (Decide), Loaded -> Unloading (RecloudDecide), Clouded -> Loading
        // (BornHouseholdPageIn), Loading -> Loaded (CheckReady), save drain; household rules first, unknown counts as household ----
        CloudedCore.LotFacts f = Open();
        Eq(CloudedCore.kCloudable, CloudedCore.Decide(f), "open lot cloudable");
        f = Open(); f.HouseholdKnown = CloudedCore.kUnknown; Eq(CloudedCore.kUnknownFact, CloudedCore.Decide(f), "decide: active household unknown refuses");
        f = Open(); f.HouseholdKnown = CloudedCore.kNo; Eq(CloudedCore.kNoHousehold, CloudedCore.Decide(f), "decide: no active household refuses");
        f = Open(); f.HouseholdNear = CloudedCore.kUnknown; Eq(CloudedCore.kUnknownFact, CloudedCore.Decide(f), "decide: unknown near-household refuses");
        f = Open(); f.HouseholdNear = CloudedCore.kYes; Eq(CloudedCore.kHouseholdNear, CloudedCore.Decide(f), "decide: near a household Sim");
        f = Open(); f.ActiveLot = CloudedCore.kYes; Eq(CloudedCore.kActive, CloudedCore.Decide(f), "decide: active lot");
        f = Open(); f.HouseholdHome = CloudedCore.kYes; f.DesimClear = CloudedCore.kYes; Eq(CloudedCore.kHome, CloudedCore.Decide(f), "decide: de-sim never lifts the household home");
        f = Open(); f.HouseholdProperty = CloudedCore.kYes; f.DesimClear = CloudedCore.kYes; Eq(CloudedCore.kHouseholdProperty, CloudedCore.Decide(f), "decide: de-sim never lifts household property");
        f = Open(); f.HouseholdNear = CloudedCore.kYes; f.DesimClear = CloudedCore.kYes; Eq(CloudedCore.kHouseholdNear, CloudedCore.Decide(f), "decide: de-sim never lifts near-household");
        f = Open(); f.SimsOn = CloudedCore.kYes; f.DesimClear = CloudedCore.kYes; Eq(CloudedCore.kCloudable, CloudedCore.Decide(f), "decide: de-sim lifts NPCs on the lot");
        f = Open(); f.Residential = CloudedCore.kYes; f.Occupied = CloudedCore.kNo; Eq(CloudedCore.kCloudable, CloudedCore.Decide(f, true), "decide: vacant home later");
        f = Open(); f.PurchasableVenue = CloudedCore.kYes; f.Resort = CloudedCore.kUnknown; Eq(CloudedCore.kPurchasable, CloudedCore.Decide(f, false, true), "decide: unknown resort refuses");
        f = Open(); f.Objects = -1; Eq(CloudedCore.kUnknownFact, CloudedCore.Decide(f), "decide: unscanned objects refuse");
        f = Open(); Eq(CloudedCore.kCloudable, CloudedCore.RecloudDecide(f), "re-cloud: open lot");
        f = Open(); f.SelectedNear = CloudedCore.kYes; Eq(CloudedCore.kSelectedNear, CloudedCore.RecloudDecide(f), "re-cloud: near the selected Sim");
        f = Open(); f.SelectedNear = CloudedCore.kUnknown; Eq(CloudedCore.kUnknownFact, CloudedCore.RecloudDecide(f), "re-cloud: unknown selected-near refuses");
        f = Open(); f.HouseholdNear = CloudedCore.kYes; Eq(CloudedCore.kHouseholdNear, CloudedCore.RecloudDecide(f), "re-cloud: near a household Sim");
        f = Open(); f.HouseholdKnown = CloudedCore.kUnknown; Eq(CloudedCore.kUnknownFact, CloudedCore.RecloudDecide(f), "re-cloud: active household unknown");
        f = Open(); f.Houseboat = CloudedCore.kYes; f.DesimClear = CloudedCore.kYes; Eq(CloudedCore.kHouseboat, CloudedCore.RecloudDecide(f), "re-cloud: household houseboat never");
        f = Open(); f.Occupied = CloudedCore.kYes; Eq(CloudedCore.kOccupied, CloudedCore.RecloudDecide(f), "re-cloud: NPC home stays without de-sim");
        f = Open(); f.ObjectsInUse = CloudedCore.kYes; Eq(CloudedCore.kObjectsInUse, CloudedCore.RecloudDecide(f), "re-cloud: objects in use");
        // docs/924 §4 stone pin: the stone lot is never born (Decide) and never re-clouded (RecloudDecide); household rules still first
        f = Open(); f.StoneLot = CloudedCore.kYes; Eq(CloudedCore.kWeatherStoneLot, CloudedCore.Decide(f), "stone pin: never born");
        f = Open(); f.StoneLot = CloudedCore.kYes; Eq(CloudedCore.kWeatherStoneLot, CloudedCore.RecloudDecide(f), "stone pin: re-cloud refuses");
        f = Open(); f.StoneLot = CloudedCore.kYes; f.DesimClear = CloudedCore.kYes; Eq(CloudedCore.kWeatherStoneLot, CloudedCore.RecloudDecide(f), "stone pin: de-sim never lifts it");
        f = Open(); f.StoneLot = CloudedCore.kYes; Eq(true, CloudedCore.AllReasons(f, false).Contains(CloudedCore.kWeatherStoneLot), "stone pin: listed in AllReasons");
        f = Open(); f.StoneLot = CloudedCore.kYes; f.HouseholdKnown = CloudedCore.kUnknown; Eq(CloudedCore.kUnknownFact, CloudedCore.RecloudDecide(f), "stone pin: unknown household still first");
        // docs/414 / docs/370 §215 stone keep row: a row that keeps the stone lifts the StoneLot fact at birth; any other row does not
        f = Open(); f.StoneLot = CloudedCore.StoneKeptLift(CloudedCore.kYes, "rabbit hole+weather stone"); Eq(CloudedCore.kCloudable, CloudedCore.Decide(f), "stone keep: the kept stone lifts the stone lot at birth");
        f = Open(); f.StoneLot = CloudedCore.StoneKeptLift(CloudedCore.kYes, "vehicle"); Eq(CloudedCore.kWeatherStoneLot, CloudedCore.Decide(f), "stone keep: a row without the stone keeps the lot whole");
        f = Open(); f.StoneLot = CloudedCore.StoneKeptLift(CloudedCore.kYes, null); Eq(CloudedCore.kWeatherStoneLot, CloudedCore.Decide(f), "stone keep: no row keeps the lot whole");
        f = Open(); f.StoneLot = CloudedCore.StoneKeptLift(CloudedCore.kYes, "weather stone"); f.HouseholdHome = CloudedCore.kYes; Eq(CloudedCore.kHome, CloudedCore.Decide(f), "stone keep: household rules still refuse after the lift");
        Eq(true, CloudedCore.KeepStone(true, true, true, false), "stone keep: calm stone on a non-exempt lot is kept");
        Eq(false, CloudedCore.KeepStone(false, true, true, false), "stone keep: switch off");
        Eq(false, CloudedCore.KeepStone(true, true, true, true), "stone keep: household / unknown scope exempt");
        Eq(false, CloudedCore.KeepStone(true, true, false, false), "stone keep: busy stone not kept");
        Eq(false, CloudedCore.KeepStone(true, false, true, false), "stone keep: not a stone");
        Eq(true, CloudedCore.StoneCalm(true, 0), "stone calm: ready / resting, no fog");
        Eq(false, CloudedCore.StoneCalm(true, 2), "stone calm: fog emitters out = busy");
        Eq(false, CloudedCore.StoneCalm(true, -1), "stone calm: unread fog = busy");
        Eq(false, CloudedCore.StoneCalm(false, 0), "stone calm: summoning / after summon = busy");
        f = Open(); Eq(CloudedCore.kCloudable, CloudedCore.RecloudDecide(f), "stone pin: default kNo keeps an open lot cloudable");
        Eq(CloudedCore.kYes, CloudedCore.StoneLotFact(true, 5, 0), "stone fact: live stone on the lot");
        Eq(CloudedCore.kYes, CloudedCore.StoneLotFact(false, 5, 5), "stone fact: pinned lot, stone not loaded");
        Eq(CloudedCore.kNo, CloudedCore.StoneLotFact(false, 5, 6), "stone fact: another lot");
        Eq(CloudedCore.kNo, CloudedCore.StoneLotFact(false, 0, 0), "stone fact: no pin, lot 0");
        int src;
        Eq(7UL, CloudedCore.StonePinLot(7, 9, out src), "stone source: sidecar first"); Eq(CloudedCore.kStoneSrcSidecar, src, "stone source: sidecar named");
        Eq(9UL, CloudedCore.StonePinLot(0, 9, out src), "stone source: mark second"); Eq(CloudedCore.kStoneSrcMark, src, "stone source: mark named");
        Eq(0UL, CloudedCore.StonePinLot(0, 0, out src), "stone source: none"); Eq(CloudedCore.kStoneSrcNone, src, "stone source: none named");
        // docs/924 §4.4 old-save cleanup: keep the bound stone (else the first idle), drop only idle stones on known non-household lots
        int N = CloudedCore.kNo, Y = CloudedCore.kYes, U = CloudedCore.kUnknown;
        Eq(1, CloudedCore.StoneKeep(1, new bool[] { true, false, true }), "stone keep: the bound one, even busy");
        Eq(2, CloudedCore.StoneKeep(-1, new bool[] { false, false, true }), "stone keep: first idle when unbound");
        Eq(-1, CloudedCore.StoneKeep(-1, new bool[] { false, false }), "stone keep: none idle");
        Eq("0,3", string.Join(",", CloudedCore.StoneDrops(1, true, new bool[] { true, true, true, true }, new int[] { N, N, Y, N }, new bool[] { true, true, true, true }).ConvertAll(i => i.ToString()).ToArray()), "stone drops: never the kept one, never a household lot");
        Eq("", string.Join(",", CloudedCore.StoneDrops(0, true, new bool[] { true, true }, new int[] { N, U }, new bool[] { true, true }).ConvertAll(i => i.ToString()).ToArray()), "stone drops: unknown scope never");
        Eq("", string.Join(",", CloudedCore.StoneDrops(0, true, new bool[] { true, false }, new int[] { N, N }, new bool[] { true, true }).ConvertAll(i => i.ToString()).ToArray()), "stone drops: busy never");
        Eq("", string.Join(",", CloudedCore.StoneDrops(0, false, new bool[] { true, true }, new int[] { N, N }, new bool[] { true, true }).ConvertAll(i => i.ToString()).ToArray()), "stone drops: kept stone not proven, none");
        Eq(true, CloudedCore.StoneKeptProven(true, true, 7, 7), "stone proven: bound on the pin lot");
        Eq(false, CloudedCore.StoneKeptProven(true, false, 7, 7), "stone proven: the kept stone is not the bound one");
        Eq(false, CloudedCore.StonesKept(2, 1), "stone lift: one live stone not kept");
        Eq(false, CloudedCore.StonesKept(0, 0), "stone lift: no live stone");
        Eq(true, CloudedCore.StonesKept(2, 2), "stone lift: every live stone kept");
        Eq(false, CloudedCore.StoneKeptProven(false, true, 7, 7), "stone proven: unbound at start");
        Eq(false, CloudedCore.StoneKeptProven(true, true, 8, 7), "stone proven: not on the pin lot");
        Eq(false, CloudedCore.StoneKeptProven(true, true, 0, 0), "stone proven: no pin");
        Eq("2", string.Join(",", CloudedCore.StoneDrops(0, true, new bool[] { true, true, true }, new int[] { N, N, N }, new bool[] { false, false, true }).ConvertAll(i => i.ToString()).ToArray()), "stone drops: unknown origin kept, world-made dropped");
        Eq(N, CloudedCore.StoneScope(true, false, false, false, false), "stone scope: plain lot");
        Eq(Y, CloudedCore.StoneScope(true, false, false, true, false), "stone scope: owned property is household");
        Eq(U, CloudedCore.StoneScope(true, true, false, false, false), "stone scope: world lot unknown");
        Eq(U, CloudedCore.StoneScope(false, false, false, false, false), "stone scope: unreadable unknown");
        Eq(Y, CloudedCore.StoneScope(true, false, true, false, false), "stone scope: household lot");
        Eq(Y, CloudedCore.StoneScope(true, false, false, false, true), "stone scope: player Sim on it");
        Eq("", string.Join(",", CloudedCore.StoneDrops(-1, true, new bool[] { true, true }, new int[] { N, N }, new bool[] { true, true }).ConvertAll(i => i.ToString()).ToArray()), "stone drops: none kept = none dropped");
        Eq("", string.Join(",", CloudedCore.StoneDrops(0, true, new bool[] { true, true }, new int[] { N }, new bool[] { true, true }).ConvertAll(i => i.ToString()).ToArray()), "stone drops: mismatched lists = none");
        // NPC home row (flag 2): only with a known household state and no household / active claim
        f = Open(); f.Residential = CloudedCore.kYes; f.Occupied = CloudedCore.kYes; f.DesimClear = CloudedCore.kYes; Eq(true, CloudedCore.VacantRow(f, false), "vacant row: NPC home under de-sim");
        f = Open(); f.Residential = CloudedCore.kYes; f.Occupied = CloudedCore.kYes; f.DesimClear = CloudedCore.kYes; f.HouseholdKnown = CloudedCore.kUnknown; Eq(false, CloudedCore.VacantRow(f, false), "vacant row: household state unknown");
        f = Open(); f.Residential = CloudedCore.kYes; f.Occupied = CloudedCore.kYes; f.DesimClear = CloudedCore.kYes; f.HouseholdHome = CloudedCore.kYes; Eq(false, CloudedCore.VacantRow(f, false), "vacant row: household home");
        f = Open(); f.Residential = CloudedCore.kYes; f.Occupied = CloudedCore.kYes; f.DesimClear = CloudedCore.kYes; f.HouseholdProperty = CloudedCore.kUnknown; Eq(false, CloudedCore.VacantRow(f, false), "vacant row: property unknown");
        f = Open(); f.Residential = CloudedCore.kYes; f.Occupied = CloudedCore.kYes; f.DesimClear = CloudedCore.kYes; f.ActiveLot = CloudedCore.kYes; Eq(false, CloudedCore.VacantRow(f, false), "vacant row: active lot");
        // Clouded -> Loading of a born lot with a household: an NPC home only; active household / lot / unknown state never
        Eq(true, CloudedCore.BornHouseholdPageIn(false, false, false, false), "born page-in: no household");
        Eq(true, CloudedCore.BornHouseholdPageIn(true, true, false, false), "born page-in: NPC home");
        Eq(false, CloudedCore.BornHouseholdPageIn(true, false, false, false), "born page-in: household state unknown");
        Eq(false, CloudedCore.BornHouseholdPageIn(true, true, true, false), "born page-in: active household");
        Eq(false, CloudedCore.BornHouseholdPageIn(true, true, false, true), "born page-in: active lot");
        // Loading -> Loaded never strands: the check runs at the pass ceiling whatever the counts say; save drain and settle end
        Eq(false, CloudedCore.CheckReady(1, 5, 5), "check: one pass is too early");
        Eq(true, CloudedCore.CheckReady(2, 5, 5), "check: two passes and all visible");
        Eq(false, CloudedCore.CheckReady(CloudedCore.kCheckMaxPasses - 1, 0, 5), "check: still waiting under the ceiling");
        Eq(true, CloudedCore.CheckReady(CloudedCore.kCheckMaxPasses, 0, 5), "check: ceiling");
        // rc1219 C2: hold while unbound before the replay, judge late once ensured / after the looks / at a save
        Eq(true, CloudedCore.CheckHoldUnbound(false, 2, CloudedCore.kEnsureUnbound, 60), "hold: unbound before replay");
        Eq(false, CloudedCore.CheckHoldUnbound(true, 2, CloudedCore.kEnsureUnbound, 60), "hold: never after replay");
        Eq(false, CloudedCore.CheckHoldUnbound(false, CloudedCore.kCheckMaxPasses, CloudedCore.kEnsureUnbound, 60), "hold: ceiling");
        Eq(true, CloudedCore.CheckHoldUnbound(false, CloudedCore.kCheckMaxPasses - 1, CloudedCore.kEnsureUnbound, 60), "hold: under ceiling");
        Eq(false, CloudedCore.CheckHoldUnbound(false, 2, CloudedCore.kEnsureReady, 60), "hold: ready goes");
        Eq(false, CloudedCore.CheckHoldUnbound(false, 2, CloudedCore.kEnsurePending, 60), "hold: pending is CheckReady's");
        Eq(true, CloudedCore.CheckHoldUnbound(false, 60, CloudedCore.kEnsureUnbound, 61), "hold: step 60 of 61");
        Eq(false, CloudedCore.CheckHoldUnbound(false, 61, CloudedCore.kEnsureUnbound, 61), "hold: the 61st step ends it");
        Eq(60, CloudedCore.HoldCeiling(0, true), "ceiling: no answer");
        Eq(60, CloudedCore.HoldCeiling(0x1000 | 60, true), "ceiling: default");
        Eq(300, CloudedCore.HoldCeiling(0x1000 | 300, true), "ceiling: ini");
        Eq(60, CloudedCore.HoldCeiling(0x1000 | 300, false), "ceiling: household lot");
        Eq(60, CloudedCore.HoldCeiling(0x1000 | 5, true), "ceiling: low clamp");
        Eq(600, CloudedCore.HoldCeiling(0x1000 | 4000, true), "ceiling: high clamp");
        Eq(-1, CloudedCore.LastBound(-1, 4, 7, -1), "lastbound: first look");
        Eq(9, CloudedCore.LastBound(4, 3, 9, -1), "lastbound: dropped");
        Eq(9, CloudedCore.LastBound(3, 3, 12, 9), "lastbound: same count keeps");
        Eq(true, CloudedCore.JudgeDue(true, false, 0), "judge: ensured");
        Eq(true, CloudedCore.JudgeDue(false, true, 0), "judge: saving");
        Eq(false, CloudedCore.JudgeDue(false, false, CloudedCore.kJudgeLateLooks - 1), "judge: waits under the looks");
        Eq(true, CloudedCore.JudgeDue(false, false, CloudedCore.kJudgeLateLooks), "judge: looks cap");
        Eq(true, CloudedCore.CheckAfterReplay(CloudedCore.kWbdMaxPasses, 3), "replay check: ceiling");
        Eq(true, CloudedCore.SaveDrainMore(false, 2, CloudedCore.kSaveDrainFrames - 1), "save drain: waits");
        Eq(false, CloudedCore.SaveDrainMore(false, 2, CloudedCore.kSaveDrainFrames), "save drain: ceiling");
        Eq(false, CloudedCore.SaveDrainMore(true, 2, 0), "save drain: travel never waits");
        Eq(true, CloudedCore.SettleWait(CloudedCore.kSettleMaxTries - 1, CloudedCore.kLagView), "settle: lag waits");
        Eq(false, CloudedCore.SettleWait(CloudedCore.kSettleMaxTries, CloudedCore.kLagView), "settle: ceiling");
        Eq(false, CloudedCore.SettleWait(0, CloudedCore.kLagNone), "settle: no lag no wait");
        Eq(true, CloudedCore.LotTypeRerun(true, 4, 0), "m18 late: forbidden left, known lot reruns");
        Eq(false, CloudedCore.LotTypeRerun(true, 0, 0), "m18 late: nothing forbidden, no rerun");
        Eq(false, CloudedCore.LotTypeRerun(false, 4, 0), "m18 late: household or unknown scope never reruns");
        Eq(true, CloudedCore.LotTypeRerun(true, 1, CloudedCore.kLotTypeLatePasses - 1), "m18 late: last pass");
        Eq(false, CloudedCore.LotTypeRerun(true, 1, CloudedCore.kLotTypeLatePasses), "m18 late: ceiling");
#endif
#if CSL
        // ---- save-load hold (CloudedCore.HoldObject / DeferListable, docs/370 10.1, docs/389 S4): unknown = EA's order (vanilla) ----
        Eq(true, CloudedCore.HoldObject(true, CloudedCore.kNo), "hold: script logic, proxy unbound");
        Eq(false, CloudedCore.HoldObject(true, CloudedCore.kUnknown), "hold: proxy unknown post-loads now (vanilla)");
        Eq(false, CloudedCore.HoldObject(true, CloudedCore.kYes), "hold: bound proxy post-loads now");
        Eq(false, CloudedCore.HoldObject(false, CloudedCore.kNo), "hold: not script logic");
        Eq(true, CloudedCore.DeferListable(CloudedCore.kCloudable, CloudedCore.kYes, CloudedCore.kNo, false), "defer: cloudable community lot");
        Eq(false, CloudedCore.DeferListable(CloudedCore.kHouseholdNear, CloudedCore.kYes, CloudedCore.kNo, false), "defer: household near refuses");
        Eq(false, CloudedCore.DeferListable(CloudedCore.kUnknownFact, CloudedCore.kYes, CloudedCore.kNo, false), "defer: unknown fact refuses");
        Eq(false, CloudedCore.DeferListable(CloudedCore.kCloudable, CloudedCore.kYes, CloudedCore.kUnknown, false), "defer: owner unknown refuses");
        Eq(false, CloudedCore.DeferListable(CloudedCore.kCloudable, CloudedCore.kYes, CloudedCore.kYes, false), "defer: owned refuses");
        Eq(false, CloudedCore.DeferListable(CloudedCore.kCloudable, CloudedCore.kUnknown, CloudedCore.kNo, true), "defer: community unknown refuses");
        Eq(true, CloudedCore.DeferListable(CloudedCore.kCloudable, CloudedCore.kNo, CloudedCore.kNo, true), "defer: vacant home");
        Eq(false, CloudedCore.DeferListable(CloudedCore.kCloudable, CloudedCore.kNo, CloudedCore.kNo, false), "defer: occupied home never");
#endif
        if (sFail > 0) return 1;
        Console.WriteLine("cloudinggates ok");
        return 0;
    }

#if LOT
    // a known, empty, non-household lot with objects: cloudable; each case flips one fact
    static CloudedCore.LotFacts Open()
    {
        CloudedCore.LotFacts f = new CloudedCore.LotFacts();
        int n = CloudedCore.kNo;
        f.WorldLot = n; f.HouseholdKnown = CloudedCore.kYes; f.ActiveLot = n; f.HouseholdHome = n; f.Residential = n; f.Occupied = n;
        f.HouseholdProperty = n; f.Houseboat = n; f.SimsOn = n; f.HouseholdNear = n; f.CameraNear = n; f.SimRefers = n;
        f.PurchasableVenue = n; f.FutureWorld = n; f.TombOrShell = n; f.UntaggedVenue = n; f.Resort = n; f.ScriptRefers = n;
        f.DesimClear = n; f.ApartmentUnit = n; f.SelectedNear = n; f.ObjectsInUse = n; f.OpenInteractions = n; f.PendingRoutes = n;
        f.Objects = 3; f.ObjectsScanned = CloudedCore.kYes;
        return f;
    }
#endif
}
