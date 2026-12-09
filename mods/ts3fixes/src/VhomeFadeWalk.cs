using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.ObjectComponents;
using Sims3.Gameplay.Objects.Vehicles;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // docs/783 vhomefadewalk (tuning kVhomeFadeWalk, default off) and the vhomenodest lines (logging only, routefaillog).
    // [verified, decompiled Sim.GoToVirtualHome.GoToVirtualHomeInternal.Run] A townie with a virtual home (apartment
    // resident, service or role Sim) going home routes with RouteInsideShell (shell lots) or RouteToLot (Lot.PlanToLot ->
    // Route.PlanToLotCore, one LotDestination). When that route fails, EA's only fallback is the next line:
    // FadeOut(yield, destroyObject), so a Sim the player is looking at vanishes where it stands. A user log (12-09) has 14
    // such plans, 11 of them for Sims on screen, all FailedBecauseNoDestinationSpecified in 0 ms (the planner had no
    // destination point left for the lot; why is not in that log: the vhomenodest line below records the lot's facts).
    // Fix: when EA's route of that run fails for a Sim someone may see (UfWhy), the Sim first walks (an ordinary route, no
    // teleport) to the road spot EA's own off-screen search gives (World.FindPlaceOnRoadOffScreen, 200 m, as EA's service
    // code), then EA's fade runs as before. Unseen Sims, household and selectable Sims, and runs where the Sim already
    // stands on the lot are left to EA. Nothing else in Run changes (the public-area reaction, NPC door, elevators).
    // Hooks (installed only when the switch is on at load, ApplyTuned): RoutingComponent.RouteToLot and
    // ShellWithDoor.RouteInsideShell answer as EA; the walk runs only inside a GoToVirtualHomeInternal run of the same task
    // and Sim (context set by RouteFixes.cs VirtualHomeHook).
    // Counters: [8500] walked off before the fade (on), [8501] would walk (off, package built on), [8502] unseen, EA's fade,
    // [8503] no road spot or the walk failed (EA's fade), [8504] errors, [8505] vhomenodest plans seen, [8506] lines written,
    // [8507] probe lines naming the placed NPC (RhEntry627.cs), [8508] resident spot outcome lines (ResidentSpawnSlot.cs),
    // [8509] spare.
    public static partial class Fixes
    {
        static bool sVfwPatched;
        static bool sVfwForceFail;  // repro only (VhomeFadeWalkForce "fail"): EA's route of the test Sim's run answers false unplanned
        static readonly Dictionary<ulong, KeyValuePair<Sim, Lot>> sVfwCtx = new Dictionary<ulong, KeyValuePair<Sim, Lot>>();

        static void ApplyVhomeFadeWalk()
        {
            if (!ShortcutOn("vhomefadewalk")) { AppliedLog().Add("vhomefadewalk: off at load, not patched"); return; }
            Patch(typeof(RoutingComponent), "RouteToLot", new Type[] { typeof(ulong) }, typeof(VfwLotHook), "LotHook", "LotOrig");
            Patch(typeof(ShellWithDoor), "RouteInsideShell", new Type[] { typeof(Sim) }, typeof(VfwShellHook), "ShellHook", "ShellOrig");
            sVfwPatched = true;
        }

        // From VirtualHomeHook around EA's Run: this task's run, its Sim and target. EA's fade never returns (the Sim is
        // destroyed while its task sleeps), so an entry can outlive its run: capped, and dead Sims are never acted on.
        internal static bool VfwEnter(Sim sim, Lot target)
        {
            if (!sVfwPatched || sim == null) return false;
            if (sVfwCtx.Count >= 64) sVfwCtx.Clear();
            sVfwCtx[Simulator.CurrentTask.Value] = new KeyValuePair<Sim, Lot>(sim, target);
            return true;
        }
        internal static void VfwLeave(bool entered) { if (entered) sVfwCtx.Remove(Simulator.CurrentTask.Value); }

        static bool VfwCtx(Sim sim, out Lot target)
        {
            target = null;
            KeyValuePair<Sim, Lot> e;
            if (sim == null || !sVfwCtx.TryGetValue(Simulator.CurrentTask.Value, out e) || e.Key != sim) return false;
            target = e.Value;
            return true;
        }

        static bool VfwForced(Sim sim) { Lot t; return sVfwForceFail && sim != null && sim == sVfwTest && VfwCtx(sim, out t); }

        static void VfwAfterFail(Sim sim)
        {
            Lot target;
            if (!VfwCtx(sim, out target)) return;
            int[] c = PatchCounters();
            try
            {
                if (sim.HasBeenDestroyed) return;
                bool household = sim.IsInActiveHousehold || sim.IsSelectable || IsPlayerSim(sim);
                int v = VhomeFadeWalkCore.Decide(ShortcutOn("vhomefadewalk"), true, household, sim.LotCurrent != target, UfWhy(sim) != 0);
                if (v == VhomeFadeWalkCore.kExempt) return;
                if (v == VhomeFadeWalkCore.kUnseen) { c[8502]++; return; }
                if (v == VhomeFadeWalkCore.kWould) { c[8501]++; VfwLog(sim, target, "would walk off first (switch off), EA fades it here"); return; }
                Vector3[] pos;
                Quaternion[] rot;
                Vector3 start = sim.Position;
                if (!World.FindPlaceOnRoadOffScreen(null, start, FindPlaceOnRoadOption.FootpathOrSidewalk, VhomeFadeWalkCore.kMaxM, out pos, out rot)
                    || pos == null || pos.Length == 0 || !VhomeFadeWalkCore.GoalOk((pos[0] - start).Length()))
                {
                    c[8503]++; VfwLog(sim, target, "no off-screen road spot, EA fades it here"); return;
                }
                Route r = sim.CreateRoute();
                r.DoRouteFail = false;
                r.PlanToPointRadius(pos[0], 2f);
                bool walked = r.PlanResult.Succeeded() && sim.DoRoute(r);
                c[walked ? 8500 : 8503]++;
                VfwLog(sim, target, (walked ? "walked off " : "walk off failed after ") + (sim.Position - start).Length().ToString("0") + " m toward an off-screen road spot, then EA's fade");
            }
            catch (ResetException) { throw; }
            catch (Exception) { c[8504]++; }
        }

        static int sVfwMinute, sVfwInMinute;
        static void VfwLog(Sim sim, Lot target, string what)
        {
            int minute = System.Environment.TickCount / 60000;
            if (minute != sVfwMinute) { sVfwMinute = minute; sVfwInMinute = 0; }
            if (sVfwInMinute++ >= 10) return;
            PatchCounters()[8506]++;
            DiagLine("vhomefadewalk: " + sim.FullName + " 0x" + sim.SimDescription.SimDescriptionId.ToString("X") + ", home " + VfwLotFacts(target) + ": " + what);
        }

        // vhomenodest (logging only, routefaillog; from RouteFailLog.RflPlan for every failed plan): a plan with no
        // destination for a Sim (or the boat it drives) whose current interaction is GoToVirtualHomeInternal or VisitLot.
        // Says which lot gave none and what it has, so the next log names the cause. VisitLot's are mostly EA's mailbox
        // route on a lot with a callbox and no mailbox (Lot.RouteToMailbox returns an unplanned route that VisitLot still
        // runs; it then plans to the lot): harmless, 0 ms, no fade.
        static void VfwNoDest(IScriptProxy f, RoutePlanResult res)
        {
            if (res.mType != RoutePlanResultType.FailedBecauseNoDestinationSpecified || f == null) return;
            int[] c = PatchCounters();
            try
            {
                Boat boat = f.Target as Boat;
                Sim sim = boat != null ? boat.Driver : f.Target as Sim;
                if (sim == null || sim.SimDescription == null) return;
                InteractionInstance ia = sim.CurrentInteraction;
                string kind = ia is Sim.GoToVirtualHome.GoToVirtualHomeInternal ? "GoToVirtualHomeInternal" : ia is VisitLot ? "VisitLot" : null;
                if (kind == null) return;
                c[8505]++;
                if (!ShortcutOn("routefaillog")) return;
                int minute = System.Environment.TickCount / 60000;
                if (minute != sVfwMinute) { sVfwMinute = minute; sVfwInMinute = 0; }
                if (sVfwInMinute++ >= 10) return;
                c[8506]++;
                Lot at = sim.LotCurrent;
                DiagLine("vhomenodest: " + sim.FullName + " 0x" + sim.SimDescription.SimDescriptionId.ToString("X") + ", " + kind
                    + (boat != null ? " driving " + boat.GetType().Name : "") + ", to " + VfwLotFacts(ia.Target as Lot)
                    + ", virtual home " + VfwLotFacts(sim.SimDescription.VirtualLotHome) + ", from lot 0x" + (at != null ? at.LotId.ToString("X") : "0")
                    + " level " + sim.Level + " at " + V(sim.Position) + ", " + (UfWhy(sim) != 0 ? "seen" : "unseen"));
            }
            catch (Exception) { c[8504]++; }
        }

        static string VfwLotFacts(Lot lot)
        {
            if (lot == null) return "none";
            if (lot.IsWorldLot) return "world lot";
            BuildableShell[] shells = lot.BuildableShells;
            Vector3[] entry = lot.LotEntryPnts;
            return "lot 0x" + lot.LotId.ToString("X") + " (" + (lot.IsResidentialLot ? "residential" : "community")
                + ", shells " + (shells != null ? shells.Length : 0) + (shells != null && shells.Length > 0 ? " main door " + (shells[0].MainEntranceDoor != null ? "yes" : "no") : "")
                + ", entry points " + (entry != null ? entry.Length : 0) + ", mailbox " + (lot.FindMailbox() != null ? "yes" : "no")
                + ", callbox " + (lot.FindCallbox() != null ? "yes" : "no") + ", virtual slots " + (lot.HasVirtualResidentialSlots ? "yes" : "no") + ")";
        }

        public class VfwLotHook
        {
            public bool LotHook(ulong lotId)
            {
                Sim sim = sVfwCtx.Count > 0 ? ((RoutingComponent)(object)this).Owner as Sim : null;
                bool ok = sim != null && VfwForced(sim) ? false : LotOrig(lotId);
                if (!ok && sim != null) VfwAfterFail(sim);
                return ok;
            }
            public bool LotOrig(ulong lotId) { return false; } // receives RoutingComponent.RouteToLot(ulong)'s original header
        }

        public class VfwShellHook
        {
            public bool ShellHook(Sim actor)
            {
                bool ok = sVfwCtx.Count > 0 && VfwForced(actor) ? false : ShellOrig(actor);
                if (!ok && sVfwCtx.Count > 0) VfwAfterFail(actor);
                return ok;
            }
            public bool ShellOrig(Sim actor) { return false; } // receives ShellWithDoor.RouteInsideShell's original header
        }

        // ---- repro helper (tools/harness/repros.json vhomefadewalk-force) ----
        // setup: a townie (not household, no virtual home, adult human, not in the world) is put next to the selected Sim
        // (EA's SimDescription.Instantiate(Vector3); test set-up, not gameplay) and given a virtual home: the nearest other
        // lot without shells (its own mVirtualLotHome, saved for restore). fail on|off: EA's route of the test Sim's run
        // answers false without planning (the user log's failure; only that Sim, only inside its GoToVirtualHomeInternal).
        // go: EA's GoToVirtualHomeInternal is queued (Target = that lot). state: is the Sim still there, how far it moved,
        // seen or not, counters. restore: old virtual home back, a Sim still there removed.
        static Sim sVfwTest;
        static SimDescription sVfwDesc;
        static Lot sVfwPrevHome;
        static Vector3 sVfwStart;
        static readonly FieldInfo sVfwHomeField = typeof(SimDescription).GetField("mVirtualLotHome", kInstAll);

        public static object VhomeFadeWalkForce(string what)
        {
            int[] c = PatchCounters();
            string counters = "vhomefadewalk: walked 8500=" + c[8500] + ", would 8501=" + c[8501] + ", unseen 8502=" + c[8502] + ", no spot or walk failed 8503=" + c[8503]
                + ", errors 8504=" + c[8504] + ", nodest plans 8505=" + c[8505] + ", lines 8506=" + c[8506] + "; patched " + sVfwPatched + ", switch " + ShortcutOn("vhomefadewalk");
            try
            {
                switch (what)
                {
                    case "result": return counters;
                    case "fail on": sVfwForceFail = true; return "forced route failure on; " + counters;
                    case "fail off": sVfwForceFail = false; return "forced route failure off; " + counters;
                    case "setup": return VfwSetup() + "; " + counters;
                    case "go":
                        {
                            if (sVfwTest == null || sVfwTest.HasBeenDestroyed || sVfwDesc == null) return "error: no test Sim (setup first)";
                            Lot home = sVfwDesc.VirtualLotHome;
                            sVfwStart = sVfwTest.Position;
                            InteractionInstance ia = Sim.GoToVirtualHome.GoToVirtualHomeInternal.Singleton.CreateInstance(home, sVfwTest,
                                new InteractionPriority(InteractionPriorityLevel.High), false, true);
                            bool queued = sVfwTest.InteractionQueue.AddNext(ia);
                            return "go: queued=" + queued + " " + sVfwTest.FullName + " to " + VfwLotFacts(home) + ", seen=" + (UfWhy(sVfwTest) != 0) + "; " + counters;
                        }
                    case "state":
                        {
                            bool gone = sVfwTest == null || sVfwTest.HasBeenDestroyed;
                            return "state: gone=" + gone + (gone ? "" : ", moved " + (sVfwTest.Position - sVfwStart).Length().ToString("0.0") + " m, seen=" + (UfWhy(sVfwTest) != 0)
                                + ", interaction " + (sVfwTest.CurrentInteraction != null ? sVfwTest.CurrentInteraction.GetType().Name : "none")) + "; " + counters;
                        }
                    case "restore":
                        {
                            sVfwForceFail = false;
                            if (sVfwDesc != null && sVfwHomeField != null) sVfwHomeField.SetValue(sVfwDesc, sVfwPrevHome);
                            if (sVfwTest != null && !sVfwTest.HasBeenDestroyed) sVfwTest.Destroy();
                            sVfwTest = null; sVfwDesc = null; sVfwPrevHome = null;
                            return "restored; " + counters;
                        }
                }
                return "VhomeFadeWalkForce <setup|fail on|fail off|go|state|restore|result>";
            }
            catch (Exception e) { c[8504]++; return "error: " + e.GetType().Name + " " + e.Message; }
        }

        static string VfwSetup()
        {
            Sim sel = PlumbBob.SelectedActor;
            if (sel == null || sVfwHomeField == null) return "error: no selected Sim or mVirtualLotHome not found";
            Lot pick = null;
            float best = float.MaxValue;
            foreach (Lot l in LotManager.Lots)
            {
                if (l == null || l.IsWorldLot || l == sel.LotCurrent || (l.BuildableShells != null && l.BuildableShells.Length > 0)) continue;
                float d = (l.Position - sel.Position).Length();
                if (d < best) { best = d; pick = l; }
            }
            if (pick == null) return "error: no other lot without shells";
            foreach (SimDescription d in SimDescription.GetSimDescriptionsInWorld())
            {
                if (d == null || d.CreatedSim != null || d.Household == null || d.Household == Household.ActiveHousehold || d.Household.IsTouristHousehold
                    || d.Household.IsAlienHousehold || d.Household.VirtualLotHome != null || d.VirtualLotHome != null || !d.IsHuman || !d.YoungAdultOrAdult) continue;
                Vector3 at = sel.Position + sel.ForwardVector * 3f;
                Sim s = d.Instantiate(at);
                if (s == null) continue;
                sVfwTest = s; sVfwDesc = d; sVfwPrevHome = (Lot)sVfwHomeField.GetValue(d);
                sVfwHomeField.SetValue(d, pick);
                sVfwStart = s.Position;
                return "setup: " + s.FullName + " at " + V(s.Position) + " (" + (s.Position - sel.Position).Length().ToString("0.0") + " m from " + sel.FullName
                    + "), virtual home " + VfwLotFacts(pick) + " " + best.ToString("0") + " m away";
            }
            return "error: no townie to place";
        }
    }
}
