using System;
using System.Collections;
using System.Collections.Generic;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.ObjectComponents;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;
using Sims3.SimIFace.RouteDestinations;

namespace Ts3Fixes
{
    // Problems near stairs (docs/876, default off; each base switch has an hh variant that defaults on and acts only with
    // the base switch). Rules in StairNearCore.cs, selftest tools/selftest/stairnear. Counters 7760-7779.
    //
    // stairadj / stairadjhh: objects next to a stair landing.
    //   [verified, decompiled] Stairs are room portals (Stairs.GetRoomConnections / IsAllowedThrough), and the planner keeps
    //   each room portal's tunnel footprint (docs/92 §3.3, InRoomPlan 0x632460). Object use plans to the object's routing
    //   slots; a slot whose Sim footprint reaches into that keep-clear area fails as a destination [inferred, the same cause
    //   as docs/914 for doors; the in-game proof is StairNearCheck lot]. EA's planner has the option for it,
    //   IgnorePortalTunnelFootprintsAtDestination (EA sets it for the horse stall and the mysterious device door only).
    //   Fix: after a failed plan (RouteBackoff.cs) to an object with a stair or spiral stair lane end within 1.5 m of a wanted
    //   slot on its level (2.5 m of the object for ring routes), not "destination portal locked", no room locked against the
    //   Sim, no Sim blocker: the plan is made again with that option. The walk is EA's plan; only the end may reach into the
    //   landing's keep-clear area (clipping at stairs is allowed). Humans.
    // stairobjpass / stairobjpasshh: an object on a landing.
    //   [verified, decompiled PortalComponent.AcquireLaneRouteAction.AcquireLane] Before the lane lock, IsFullyBlocked asks
    //   IsLaneUnobstructed for every lane; for straight stairs that test counts objects only (StairsPortalComponent passes
    //   checkForSims false). All lanes obstructed -> the route action fails at the foot of the stairs after the whole walk
    //   there, and the next plan picks the same stairs again. Yet the lane search that follows (GetFreeRoutingLane) already
    //   keeps an obstructed lane as its fallback (slot3), EA's own intent to use an obstructed lane rather than none, and
    //   the planner routed through the stairs. Fix: for straight stairs (not hidden) and spiral stairs (same base test, its
    //   lane test with the base's object-only call) IsFullyBlocked answers false, so the Sim takes EA's fallback lane and
    //   walks the stairs, clipping the object at the landing. Doors, ladders and every other portal keep EA's answer.
    // stairreset / stairresethh: stair state left behind (hooks in StairDup82.cs SwePortalHook).
    //   [verified, decompiled Stairs.OnPortalStart / OnStairsCompleted] (1) the walk sleeps until the native completion
    //   callback; OnStairsCompleted looks the stairs up by id and returns when they are gone, so a Sim on stairs that are
    //   deleted or hidden (tomb stairs) never wakes: EA waits forever, stairwaitend ends NPC waits after 30 sim-minutes and
    //   keeps household ones. Fix: a 1 sim-minute check while the Sim waits ends the wait as HandleStairsCompleted(false)
    //   does when the stairs are gone or hidden, then EA's elevator failsafe (SetObjectToReset). (2) Camera.SetOnStairs(true)
    //   for the active Sim is undone only on OnPortalStart's normal returns; a reset during the walk leaves the camera in
    //   stair mode. Fix: undone when the walk leaves by an exception.
    //
    // Off = compare mode: counted ("would"), nothing changed. Check: StairNearCheck run | result | lot.
    public static partial class Fixes
    {
        const int kSnrAdjCases = 7760, kSnrAdjWould = 7761, kSnrAdjTried = 7762, kSnrAdjOk = 7763, kSnrAdjStill = 7764, kSnrAdjLockKept = 7765,
            kSnrAdjSimKept = 7766, kSnrAdjExempt = 7767, kSnrPassAsks = 7768, kSnrPassed = 7769, kSnrPassWould = 7770, kSnrPassExempt = 7771,
            kSnrGoneEnded = 7772, kSnrGoneWould = 7773, kSnrGoneExempt = 7774, kSnrCamOff = 7775, kSnrCamWould = 7776, kSnrErrors = 7777,
            kSnrLines = 7778, kSnrChecks = 7779;

        static readonly LineCapCore sSnrCap = new LineCapCore(20, 60000, 300);
        static bool sSnrBusy;
        static string sSnrLast = "", sSnrLastError = "", sSnrMissing = "";

        static void ApplyStairNear()
        {
            // StairDup82.cs's OnPortalStart hook carries stairreset; IsFullyBlocked is swapped here (base PortalComponent:
            // the straight stairs do not override it; Door's override calls the base and keeps EA's answer in our hook).
            if (!Patch(typeof(PortalComponent), "IsFullyBlocked", new Type[] { typeof(Sim) }, typeof(SnrBlockedHook), "BlockedHook", "BlockedOrig"))
                sSnrMissing = "PortalComponent.IsFullyBlocked";
            if (sSnrMissing.Length > 0) AppliedLog().Add("stairnear: not found: " + sSnrMissing);
        }

        static int SnrDecide(string sw, Sim sim, bool kind, bool speciesOk)
        {
            return StairNearCore.Decide(kind, speciesOk, sw == "stairreset" && IsPlayerSim(sim), ShortcutOn(sw), ShortcutOn(sw + "hh"));  // docs/1024: stairreset relocates, so it keeps the exemption
        }

        static void SnrLine(string text)
        {
            sSnrLast = text;
            if (sSnrCap.Take(System.Environment.TickCount)) { PatchCounters()[kSnrLines]++; DiagLine("stairnear: " + text); }
        }

        static void SnrError(Exception e)
        {
            int[] c = PatchCounters();
            c[kSnrErrors]++;
            sSnrLastError = "stairnear: error: " + e.GetType().Name + ": " + e.Message;
            if (c[kSnrErrors] <= 3) DiagLine(sSnrLastError);
        }

        // Every lane end of straight and spiral stairs on the lot, with its stairs.
        static List<GameObject> SnrStairsOn(Lot lot)
        {
            List<GameObject> r = new List<GameObject>();
            foreach (Stairs o in lot.GetObjects<Stairs>()) r.Add(o);
            foreach (StaircaseSpiral o in lot.GetObjects<StaircaseSpiral>()) r.Add(o);
            return r;
        }

        static void SnrLaneEnds(Lot lot, CASAgeGenderFlags ags, List<Vector3> pts, List<GameObject> owners)
        {
            foreach (GameObject o in SnrStairsOn(lot))
            {
                if (!(o is IStairs) || o.HasBeenDestroyed || !o.InWorld) continue;
                Stairs st = o as Stairs;
                if (st != null && st.IsHidden) continue;
                PortalComponent pc = o.PortalComponent;
                if (pc == null) continue;
                uint n = pc.GetNumLanes();
                for (uint i = 0; i < n && i < 8; i++)
                {
                    Slot[] ls = pc.GetSlotsForLaneIndex(i);
                    if (ls == null) continue;
                    foreach (Slot s in ls)
                    {
                        if (s == Slot.None) continue;
                        pts.Add(o.GetPositionOfSlot(s, ags, false));
                        owners.Add(o);
                    }
                }
            }
        }

        // Stair lane ends within reach of one of the points, on its level; first = the stairs of the first one.
        static int SnrEndsNear(Lot lot, CASAgeGenderFlags ags, List<Vector3> at, float reach, out GameObject first)
        {
            first = null;
            if (lot == null || lot.IsWorldLot || at.Count == 0) return 0;
            List<Vector3> ends = new List<Vector3>();
            List<GameObject> owners = new List<GameObject>();
            SnrLaneEnds(lot, ags, ends, owners);
            int n = 0;
            for (int i = 0; i < ends.Count; i++)
                foreach (Vector3 p in at)
                    if (StairNearCore.EndNear(BuFlat(ends[i], p), ends[i].y - p.y, reach)) { if (first == null) first = owners[i]; n++; break; }
            return n;
        }

        // ---- stairadj: after every Plan / Replan (RouteBackoff.cs) ----
        internal static RoutePlanResult SnrAfterPlan(ScriptCore.Route route, int kind, RoutePlanResult r)
        {
            if (sSnrBusy || kind > 1 || r.mType == RoutePlanResultType.Succeeded) return r;
            try
            {
                IScriptProxy f = route.Follower;
                Sim sim = f != null ? f.Target as Sim : null;
                if (sim == null || sim.HasBeenDestroyed || sim.SimDescription == null || !BuSimOk(sim)) return r;
                GameObject obj = route.DestObj as GameObject;
                if (obj == null || obj is Lot || obj is Terrain || !BuObjOk(obj)) return r;
                BuRec rec;
                if (!sBuRecs.TryGetValue(route.Handle, out rec) || rec.N == 0) rec = null;
                if (rec != null && !ReferenceEquals(obj, rec.D[rec.N - 1].mTargetObject)) return r;  // the list is of another plan of this route
                CASAgeGenderFlags ags = sim.SimDescription.AgeGenderSpecies;
                List<Vector3> at = new List<Vector3>();
                float reach = StairNearCore.kReach;
                if (rec != null)
                {
                    for (int i = 0; i < rec.N; i++)
                    {
                        SlotArrayDestination d = rec.D[i];
                        GameObject o = d != null ? d.mTargetObject as GameObject : null;
                        if (o == null || d.mSlotTargets == null) continue;
                        foreach (SlotArrayDestination.SlotTarget t in d.mSlotTargets)
                            if (t != null && t.mSlot != Slot.None && at.Count < 16) at.Add(o.GetPositionOfSlot(t.mSlot, ags, false));
                    }
                }
                else { at.Add(obj.Position); reach += StairNearCore.kRingExtra; }
                GameObject stairs;
                int near = SnrEndsNear(obj.LotCurrent, ags, at, reach, out stairs);
                if (near == 0) return r;
                bool already = route.GetOption(Route.RouteOption.IgnorePortalTunnelFootprintsAtDestination);
                bool portalLocked = r.mType == RoutePlanResultType.FailedBecauseDestinationPortalLocked;
                bool roomLocked = sim.RoomId != obj.RoomId && HhDoorLockedAgainst(sim, obj.LotCurrent, obj.RoomId);
                bool simBlk = r.mBlockerType == RouteBlockerType.Sim || (r.mBlockerObjectId != 0 && GameObject.GetObject(new ObjectGuid(r.mBlockerObjectId)) is Sim);
                int[] c = PatchCounters();
                string head = BuWho(sim) + " " + sim.FullName + " -> " + obj.GetType().Name + " 0x" + obj.ObjectId.Value.ToString("X")
                    + " (" + r.mType + ", blocker " + r.mBlockerType + "), " + stairs.GetType().Name + " 0x" + stairs.ObjectId.Value.ToString("X");
                if (portalLocked || roomLocked) { c[kSnrAdjLockKept]++; return r; }
                if (simBlk) { c[kSnrAdjSimKept]++; return r; }
                if (!StairNearCore.AdjCase(true, near, already, false, false, false)) return r;
                c[kSnrAdjCases]++;
                int dc = SnrDecide("stairadj", sim, true, sim.SimDescription.IsHuman);
                if (dc != StairNearCore.kGo)
                {
                    c[dc == StairNearCore.kWould ? kSnrAdjWould : kSnrAdjExempt]++;
                    SnrLine("adj: " + head + ": " + (dc == StairNearCore.kWould ? "would retry with the landing area ignored" : "out of scope"));
                    return r;
                }
                // "No destination" comes from the test of the slots, which does not read the option set below (the planner reads it only while it
                // searches the way): the second search gave the same answer every time, about 580 times in the logs.
                if (r.mType == RoutePlanResultType.FailedBecauseNoDestinationSpecified) { c[kSnrSaved]++; return r; }
                c[kSnrAdjTried]++;
                sSnrBusy = true;
                try
                {
                    route.SetOption(Route.RouteOption.IgnorePortalTunnelFootprintsAtDestination, true);
                    RoutePlanResult p2 = kind == 0 ? route.Plan() : route.Replan();
                    if (p2.Succeeded()) { c[kSnrAdjOk]++; SnrLine("adj: " + head + ": landing area ignored at the slot, plans (" + p2.mDistanceTotal.ToString("0.0") + " m)"); return p2; }
                    route.SetOption(Route.RouteOption.IgnorePortalTunnelFootprintsAtDestination, false);
                    c[kSnrAdjStill]++;
                    SnrLine("adj: " + head + ": still fails (" + p2.mType + ")");
                    return p2;
                }
                finally { sSnrBusy = false; }
            }
            catch (ResetException) { throw; }
            catch (Exception e) { SnrError(e); }
            return r;
        }

        // SnrAfterPlan as released in v0.3.7, kept unused: a Sim saved asleep in its second search lands here (docs/1021-old-hook-bodies.md). Frozen.
        internal static RoutePlanResult SnrAfterPlan_v037(ScriptCore.Route route, int kind, RoutePlanResult r)
        {
            if (sSnrBusy || kind > 1 || r.mType == RoutePlanResultType.Succeeded) return r;
            try
            {
                IScriptProxy f = route.Follower;
                Sim sim = f != null ? f.Target as Sim : null;
                if (sim == null || sim.HasBeenDestroyed || sim.SimDescription == null || !BuSimOk(sim)) return r;
                GameObject obj = route.DestObj as GameObject;
                if (obj == null || obj is Lot || obj is Terrain || !BuObjOk(obj)) return r;
                BuRec rec;
                if (!sBuRecs.TryGetValue(route.Handle, out rec) || rec.N == 0) rec = null;
                if (rec != null && !ReferenceEquals(obj, rec.D[rec.N - 1].mTargetObject)) return r;  // the list is of another plan of this route
                CASAgeGenderFlags ags = sim.SimDescription.AgeGenderSpecies;
                List<Vector3> at = new List<Vector3>();
                float reach = StairNearCore.kReach;
                if (rec != null)
                {
                    for (int i = 0; i < rec.N; i++)
                    {
                        SlotArrayDestination d = rec.D[i];
                        GameObject o = d != null ? d.mTargetObject as GameObject : null;
                        if (o == null || d.mSlotTargets == null) continue;
                        foreach (SlotArrayDestination.SlotTarget t in d.mSlotTargets)
                            if (t != null && t.mSlot != Slot.None && at.Count < 16) at.Add(o.GetPositionOfSlot(t.mSlot, ags, false));
                    }
                }
                else { at.Add(obj.Position); reach += StairNearCore.kRingExtra; }
                GameObject stairs;
                int near = SnrEndsNear(obj.LotCurrent, ags, at, reach, out stairs);
                if (near == 0) return r;
                bool already = route.GetOption(Route.RouteOption.IgnorePortalTunnelFootprintsAtDestination);
                bool portalLocked = r.mType == RoutePlanResultType.FailedBecauseDestinationPortalLocked;
                bool roomLocked = sim.RoomId != obj.RoomId && HhDoorLockedAgainst(sim, obj.LotCurrent, obj.RoomId);
                bool simBlk = r.mBlockerType == RouteBlockerType.Sim || (r.mBlockerObjectId != 0 && GameObject.GetObject(new ObjectGuid(r.mBlockerObjectId)) is Sim);
                int[] c = PatchCounters();
                string head = BuWho(sim) + " " + sim.FullName + " -> " + obj.GetType().Name + " 0x" + obj.ObjectId.Value.ToString("X")
                    + " (" + r.mType + ", blocker " + r.mBlockerType + "), " + stairs.GetType().Name + " 0x" + stairs.ObjectId.Value.ToString("X");
                if (portalLocked || roomLocked) { c[kSnrAdjLockKept]++; return r; }
                if (simBlk) { c[kSnrAdjSimKept]++; return r; }
                if (!StairNearCore.AdjCase(true, near, already, false, false, false)) return r;
                c[kSnrAdjCases]++;
                int dc = SnrDecide("stairadj", sim, true, sim.SimDescription.IsHuman);
                if (dc != StairNearCore.kGo)
                {
                    c[dc == StairNearCore.kWould ? kSnrAdjWould : kSnrAdjExempt]++;
                    SnrLine("adj: " + head + ": " + (dc == StairNearCore.kWould ? "would retry with the landing area ignored" : "out of scope"));
                    return r;
                }
                c[kSnrAdjTried]++;
                sSnrBusy = true;
                try
                {
                    route.SetOption(Route.RouteOption.IgnorePortalTunnelFootprintsAtDestination, true);
                    RoutePlanResult p2 = kind == 0 ? route.Plan() : route.Replan();
                    if (p2.Succeeded()) { c[kSnrAdjOk]++; SnrLine("adj: " + head + ": landing area ignored at the slot, plans (" + p2.mDistanceTotal.ToString("0.0") + " m)"); return p2; }
                    route.SetOption(Route.RouteOption.IgnorePortalTunnelFootprintsAtDestination, false);
                    c[kSnrAdjStill]++;
                    SnrLine("adj: " + head + ": still fails (" + p2.mType + ")");
                    return p2;
                }
                finally { sSnrBusy = false; }
            }
            catch (ResetException) { throw; }
            catch (Exception e) { SnrError(e); }
            return r;
        }

        // ---- stairobjpass: PortalComponent.IsFullyBlocked ----
        public abstract class SnrBlockedHook : PortalComponent
        {
            public bool BlockedHook(Sim sim)
            {
                bool b = BlockedOrig(sim);
                if (!b || sim == null) return b;
                try
                {
                    GameObject st = Owner as GameObject;
                    bool straight = st is Stairs && (object)this is Stairs.StairsPortalComponent;
                    bool spiral = st is StaircaseSpiral;  // same base IsFullyBlocked / lane-search fallback (sibling, docs/876 §3)
                    SimDescription sd = sim.SimDescription;
                    bool canUse = sd != null && sd.Age != CASAgeGenderFlags.Toddler && !sim.IsPuppy && !sim.IsKitten;  // OnPortalStart refuses these anyway
                    if (!StairNearCore.PassCase(true, straight || spiral, straight && ((Stairs)st).IsHidden, canUse)) return b;  // doors, ladders and the other portals: EA
                    int[] c = PatchCounters();
                    c[kSnrPassAsks]++;
                    int dc = SnrDecide("stairobjpass", sim, true, true);
                    string head = BuWho(sim) + " " + sim.FullName + ", " + st.GetType().Name + " 0x" + st.ObjectId.Value.ToString("X") + ": every lane end obstructed by an object";
                    if (dc != StairNearCore.kGo)
                    {
                        c[dc == StairNearCore.kWould ? kSnrPassWould : kSnrPassExempt]++;
                        SnrLine("objpass: " + head + (dc == StairNearCore.kWould ? ", would pass (EA fails the route here)" : ", out of scope"));
                        return b;
                    }
                    c[kSnrPassed]++;
                    SnrLine("objpass: " + head + ", passed: EA's fallback lane");
                    return false;
                }
                catch (ResetException) { throw; }
                catch (Exception e) { SnrError(e); }
                return b;
            }
            public bool BlockedOrig(Sim sim) { return true; }  // receives PortalComponent.IsFullyBlocked
        }

        // ---- stairreset: called by StairDup82.cs SwePortalHook ----
        // A repeating 1 sim-minute check while the Sim waits in OnPortalStart, removed when it returns. Armed only with
        // stairreset on (#955 review); a tick only reads whether the stairs still exist.
        static AlarmHandle SnrResetArm(Stairs.StairsPortalComponent pc, Sim s)
        {
            if (pc == null || s == null || !StairNearCore.ArmResetWatch(ShortcutOn("stairreset"))) return AlarmHandle.kInvalidHandle;
            int[] seen = new int[1];  // ticks in a row that saw the stairs gone or hidden
            try
            {
                return AlarmManager.Global.AddAlarmRepeating(1f, TimeUnit.Minutes, delegate { SnrResetTick(pc, s, seen); }, 1f, TimeUnit.Minutes,
                    "Ts3Fixes.StairReset", AlarmType.NeverPersisted, null);
            }
            catch (ResetException) { throw; }
            catch (Exception e) { SnrError(e); return AlarmHandle.kInvalidHandle; }
        }

        static void SnrResetTick(Stairs.StairsPortalComponent pc, Sim s, int[] seen)
        {
            try
            {
                if (s == null || s.HasBeenDestroyed) return;
                object entry = SweEntry(pc, s.ObjectId);
                if (entry == null) return;
                GameObject owner = pc.Owner as GameObject;
                Stairs st = owner as Stairs;
                bool gone = owner == null || owner.HasBeenDestroyed || !owner.InWorld;
                bool hidden = st != null && st.IsHidden;
                if (!StairNearCore.GoneEnd((bool)sSweSleeping.GetValue(entry), gone, hidden)) { seen[0] = 0; return; }
                if (++seen[0] < StairNearCore.GoneTicks(gone)) return;  // hidden stairs: the native walk may still finish and call back
                int[] c = PatchCounters();
                int dc = SnrDecide("stairreset", s, true, true);
                string head = BuWho(s) + " " + s.FullName + ": stair walk waits on stairs that are " + (gone ? "gone" : "hidden");
                if (dc != StairNearCore.kGo)
                {
                    if (dc == StairNearCore.kWould) c[kSnrGoneWould]++; else c[kSnrGoneExempt]++;
                    SnrLine("reset: " + head + (dc == StairNearCore.kWould ? ", would end the wait" : ", out of scope"));
                    return;
                }
                SweFinish(entry);
                c[kSnrGoneEnded]++;
                SnrLine("reset: " + head + ", wait ended, Sim reset (EA's elevator failsafe)");
                s.SetObjectToReset();
            }
            catch (ResetException) { throw; }
            catch (Exception e) { SnrError(e); }
        }

        static void SnrResetDisarm(AlarmHandle h)
        {
            if (h != AlarmHandle.kInvalidHandle) { try { AlarmManager.Global.RemoveAlarm(h); } catch (Exception) { } }
        }

        // The walk left OnPortalStart by an exception (a reset): turn off the camera's stair mode EA turned on.
        static void SnrCameraAfter(Sim s, bool wasActive, bool returnedNormally)
        {
            try
            {
                if (!StairNearCore.CameraOff(wasActive, returnedNormally)) return;
                int dc = SnrDecide("stairreset", s, true, true);
                if (dc != StairNearCore.kGo) { PatchCounters()[kSnrCamWould]++; return; }
                Camera.SetOnStairs(false);
                PatchCounters()[kSnrCamOff]++;
            }
            catch (ResetException) { throw; }
            catch (Exception e) { SnrError(e); }
        }

        static string SnrCounters()
        {
            return B582Counters("stairnear", kSnrAdjCases, new[] {
                "adj cases", "adj would", "adj tried", "adj planned", "adj still failed", "adj kept: locked", "adj kept: Sim blocker", "adj out of scope",
                "objpass asks", "objpass passed", "objpass would", "objpass out of scope",
                "reset: waits ended", "reset: would", "reset: out of scope", "camera stair mode off", "camera would",
                "errors", "lines", "checks" }, sSnrMissing) + (sSnrLast.Length > 0 ? "; last: " + sSnrLast : "") + (sSnrLastError.Length > 0 ? "; " + sSnrLastError : "");
        }

        // StairNearCheck run: the rules with controls. result: counters and the last line. lot: read-only scan of the active
        // lot (or the selected Sim's lot): per staircase and lane, each end's obstruction for the selected Sim (objects only,
        // as EA's stair test), the objects within 0.75 m of each end, and whether EA would fail every route at it
        // (IsFullyBlocked); then every object with a routing slot within 1.5 m of a lane end (stairadj candidates).
        public static object StairNearCheck(string what)
        {
            PatchCounters()[kSnrChecks]++;
            if (what == "result") return SnrCounters();
            if (what == "lot") return SnrLot();
            if (what != "run") return "stairnear <run|result|lot>";
            bool ok = StairNearCore.Decide(true, true, false, false, true) == StairNearCore.kWould
                && StairNearCore.Decide(true, true, true, true, true) == StairNearCore.kGo
                && StairNearCore.Decide(true, true, true, true, false) == StairNearCore.kExempt
                && StairNearCore.AdjCase(true, 1, false, false, false, false) && !StairNearCore.AdjCase(true, 1, false, true, false, false)
                && StairNearCore.PassCase(true, true, false, true) && !StairNearCore.PassCase(true, true, true, true)
                && StairNearCore.GoneEnd(true, true, false) && !StairNearCore.GoneEnd(true, false, false);
            return "stairnear rules " + (ok ? "PASS" : "FAIL") + "; switches stairadj " + ShortcutOn("stairadj") + "/" + ShortcutOn("stairadjhh")
                + ", stairobjpass " + ShortcutOn("stairobjpass") + "/" + ShortcutOn("stairobjpasshh")
                + ", stairreset " + ShortcutOn("stairreset") + "/" + ShortcutOn("stairresethh") + "; " + SnrCounters();
        }

        static string SnrLot()
        {
            Sim sim = PlumbBob.SelectedActor;
            Lot lot = LotManager.ActiveLot ?? (sim != null ? sim.LotCurrent : null);
            if (sim == null || lot == null || lot.IsWorldLot) return "stairnear lot: needs a selected Sim and an active lot";
            CASAgeGenderFlags ags = sim.SimDescription.AgeGenderSpecies;
            System.Text.StringBuilder sb = new System.Text.StringBuilder("stairnear lot 0x" + lot.LotId.ToString("X") + ":");
            int nStairs = 0, nBlocked = 0, nEndsObstructed = 0;
            List<Vector3> ends = new List<Vector3>();
            foreach (GameObject o in SnrStairsOn(lot))
            {
                if (o.HasBeenDestroyed || !o.InWorld || o.PortalComponent == null) continue;
                nStairs++;
                PortalComponent pc = o.PortalComponent;
                Stairs st = o as Stairs;
                bool fully = false;
                try  // EA's IsFullyBlocked without our hook: no lane unobstructed for the Sim (objects only)
                {
                    fully = true;
                    for (uint i = 0; i < pc.GetNumLanes() && fully; i++) if (pc.IsLaneUnobstructed(pc.GetSlotsForLaneIndex(i), sim, false, Route.RouteOption.None)) fully = false;
                }
                catch (Exception) { fully = false; }
                if (fully) nBlocked++;
                sb.Append(" | " + o.GetType().Name + " 0x" + o.ObjectId.Value.ToString("X") + (st != null && st.IsHidden ? " hidden" : "") + (fully ? " ALL LANES OBSTRUCTED (EA fails routes here)" : ""));
                uint n = pc.GetNumLanes();
                for (uint i = 0; i < n && i < 8; i++)
                {
                    Slot[] ls = pc.GetSlotsForLaneIndex(i);
                    if (ls == null) continue;
                    for (int k = 0; k < ls.Length; k++)
                    {
                        if (ls[k] == Slot.None) continue;
                        Vector3 p = o.GetPositionOfSlot(ls[k], ags, k == 1);
                        ends.Add(p);
                        bool obs = false;
                        try { obs = o.IsRoutingSlotObstructed(sim, ls[k], sim, false, Route.RouteOption.PlatformsNotBlocking, ags, k == 1); } catch (Exception) { }
                        if (obs) nEndsObstructed++;
                        string near = "";
                        foreach (GameObject q in Sims3.Gameplay.Queries.GetObjects<GameObject>(p, 0.75f))
                            if (q != null && q != o && !(q is Sim) && !(q is IStairs) && near.Length < 160) near += (near.Length > 0 ? "," : "") + q.GetType().Name;
                        sb.Append("; lane " + i + (k == 0 ? " start" : " end") + " " + BuAt(p) + (obs ? " OBSTRUCTED" : " free") + (near.Length > 0 ? " near: " + near : ""));
                    }
                }
            }
            int nSlotsNear = 0;
            string slotObjs = "";
            if (ends.Count > 0)
            {
                foreach (GameObject q in lot.GetObjects<GameObject>())
                {
                    if (q == null || q is Sim || q is IStairs || !q.InWorld || q.PortalComponent != null) continue;
                    Slot[] rs = null;
                    try { rs = q.GetRoutingSlots(); } catch (Exception) { }
                    if (rs == null) continue;
                    bool hit = false;
                    foreach (Slot s in rs)
                    {
                        Vector3 sp = q.GetPositionOfSlot(s, ags, false);
                        foreach (Vector3 e in ends) if (StairNearCore.EndNear(BuFlat(e, sp), e.y - sp.y, StairNearCore.kReach)) { hit = true; break; }
                        if (hit) break;
                    }
                    if (!hit) continue;
                    nSlotsNear++;
                    if (slotObjs.Length < 400) slotObjs += (slotObjs.Length > 0 ? "," : "") + q.GetType().Name + " 0x" + q.ObjectId.Value.ToString("X");
                }
            }
            return sb.Append(" || stairs " + nStairs + ", all lanes obstructed " + nBlocked + ", lane ends obstructed " + nEndsObstructed
                + ", objects with a routing slot within 1.5 m of a lane end " + nSlotsNear + (slotObjs.Length > 0 ? ": " + slotObjs : "")).ToString();
        }
    }
}
