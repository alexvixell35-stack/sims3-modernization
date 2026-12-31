using System;
using System.Collections.Generic;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects.Beds;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // bunkmakebed / bunkmakebedhh (docs/723, default off). Upper bunk "Make Bed" can never route (player logs 1211c §2.3:
    // "BedMakeBed target BunkBedUpper" Plan fails NoPath, the goal at the upper bunk's height, the blocker BunkBedLower).
    //
    // [verified, decompiled] BedMakeBed.Route calls Actor.RouteToSlotList(Target, slots) with the slots of the unmade free
    // parts. Every other bed part route goes to the part's RouteTarget (Bed.cs:150, Sim.cs:38010, SimRoutingComponent
    // RouteToUnusedPart / PlanToUnusedPart). BunkBedUpperData.RouteTarget is the BunkBedContainer (BunkBedSetup), so EA's
    // own get-in walk to the upper bunk uses the container's RoutingSlot_0/1; Make Bed alone asks the upper bunk object
    // for its own RoutingSlot_0/1, which sit at its height. The upper bunk stays unmade, GetOutOfBed keeps pushing Make Bed
    // after every sleep and the definition's Test keeps passing for autonomy.
    // [verified, RSLT of the container in DeltaBuild0] the container's rig has exactly two routing slots, RoutingSlot_0 and
    // RoutingSlot_1 (the upper parts' slot names), at y 0 of their bones; the lower bunk routes on its own RoutingSlot_4/5.
    // [verified, JAZZ "BedMakeBed"] no IsUpperBunk branch: the same clips play for every bed. The Sim's clip binds the
    // "bed" actor to a slot, so whether the Sim stays on the floor during the make on the upper bunk is not known offline:
    // BunkMakeBedCheck "result" measures it (lifted / on its slot) and the repro bunkmakebed-force reads it.
    //
    // Fix: a swap of BedMakeBed.Route. When every unmade free part routes through one other object that is in the world,
    // the walk goes to that object's slots (the same list, the same part pick and SetContainedObject as EA's). Everything
    // else runs EA's Route. Scope: bunkmakebed = Sims the player does not control, bunkmakebedhh = household and selected
    // Sims, each stands alone; the hook goes in only when one of them is on at load. Off for a Sim = counted (would).
    // Counters 9520-9529. Check: BunkMakeBedCheck.
    public static partial class Fixes
    {
        const int kBkCases = 9520, kBkRouted = 9521, kBkWalkFailed = 9522, kBkTaken = 9523, kBkWould = 9524, kBkMixed = 9525, kBkErrors = 9526, kBkLifted = 9527;

        static bool sBkOn;
        static string sBkLast = "", sBkLastError = "";
        static ObjectGuid sBkSim = ObjectGuid.InvalidObjectGuid;  // the last Sim walked to a RouteTarget's slot
        static float sBkSlotY;

        static void ApplyBunkMakeBed()
        {
            if (!BunkMakeBedCore.Install(Instantiator.kBunkMakeBed, Instantiator.kBunkMakeBedHousehold)) return;
            sBkOn = Patch(typeof(BedMakeBed), "Route", Type.EmptyTypes, typeof(BkRouteHook), "RouteHook", "RouteOrig");
            if (!sBkOn) AppliedLog().Add("bunkmakebed: BedMakeBed.Route not patched");
        }

        sealed class BkCase { public Sim Sim; public Bed Bed; public GameObject To; public List<Slot> Slots; }

        // Null = EA's Route. Read-only.
        static BkCase BkBegin(Sim sim, Bed bed)
        {
            if (sim == null || bed == null || bed.PartComp == null || bed.PartComp.PartDataList == null) return null;
            List<Slot> slots = new List<Slot>();
            GameObject to = null;
            int free = 0, elsewhere = 0;
            bool same = true;
            foreach (BedData p in bed.PartComp.PartDataList.Values)
            {
                if (p == null || p.ContainedSim != null || p.BedMade) continue;
                free++;
                if (p.RoutingSlot != null) slots.AddRange(p.RoutingSlot);
                GameObject rt = p.RouteTarget;
                if (rt == null || rt == bed) continue;
                elsewhere++;
                if (to == null) to = rt;
                else if (to != rt) same = false;
            }
            bool live = to != null && !to.HasBeenDestroyed && to.InWorld && slots.Count > 0;
            int d = BunkMakeBedCore.Decide(free, elsewhere, same, live);
            if (d == BunkMakeBedCore.kNone) return null;
            int[] c = PatchCounters();
            c[kBkCases]++;
            string head = MbWho(sim) + " " + sim.FullName + " -> " + bed.GetType().Name + " at " + MbAt(bed.Position);
            if (d != BunkMakeBedCore.kGo) { c[kBkMixed]++; sBkLast = head + ": EA's walk (parts route through different objects or the target is gone)"; return null; }
            if (BlockedUseCore.Decide(true, IsPlayerSim(sim), ShortcutOn("bunkmakebed"), ShortcutOn("bunkmakebedhh")) != BlockedUseCore.kGo)
            {
                c[kBkWould]++;
                sBkLast = head + ": would walk to the " + to.GetType().Name + "'s slots (switch off for this Sim)";
                return null;
            }
            BkCase k = new BkCase();
            k.Sim = sim; k.Bed = bed; k.To = to; k.Slots = slots;
            sBkLast = head + ": walks to the " + to.GetType().Name + "'s slots";
            return k;
        }

        // EA's Route with the RouteTarget as the walk's object. Yields (the walk).
        static bool BkRoute(BkCase k)
        {
            int[] c = PatchCounters();
            int i;
            if (!k.Sim.RouteToSlotList(k.To, k.Slots.ToArray(), out i)) { c[kBkWalkFailed]++; sBkLast += "; the walk failed"; return false; }
            BedData part = i >= 0 && i < k.Slots.Count ? k.Bed.GetPartWithSlot(k.Slots[i]) : null;
            if (!BunkMakeBedCore.Take(part != null, part != null && part.InUse) || !k.Bed.SetContainedObject(part, k.Sim))
            {
                c[kBkTaken]++;
                sBkLast += "; the part was taken";
                k.Sim.AddExitReason(ExitReason.FailedToStart);
                return false;
            }
            c[kBkRouted]++;
            sBkSim = k.Sim.ObjectId;
            sBkSlotY = k.Sim.Position.y;
            sBkLast += "; in the " + part.Area + " part";
            return true;
        }

        // Same walk with the case in SaveHold (docs/1016 section 20): the sleeping frame keeps a token and game objects only. A token lost to a load: the walk is over, the Route ends false.
        static bool BkRouteT(long t)
        {
            Sim sim; GameObject to; Slot[] slots;
            if (!BkWalkArgs(t, out sim, out to, out slots)) return false;
            int i;
            bool ok = sim.RouteToSlotList(to, slots, out i);
            return BkWalked(t, ok, i);
        }

        static bool BkWalkArgs(long t, out Sim sim, out GameObject to, out Slot[] slots)
        {
            BkCase k = SaveHold.Get<BkCase>(t);
            sim = k == null ? null : k.Sim; to = k == null ? null : k.To; slots = k == null ? null : k.Slots.ToArray();
            return k != null;
        }

        static bool BkWalked(long t, bool ok, int i)
        {
            BkCase k = SaveHold.Get<BkCase>(t);
            if (k == null) return false;
            int[] c = PatchCounters();
            if (!ok) { c[kBkWalkFailed]++; sBkLast += "; the walk failed"; return false; }
            BedData part = i >= 0 && i < k.Slots.Count ? k.Bed.GetPartWithSlot(k.Slots[i]) : null;
            if (!BunkMakeBedCore.Take(part != null, part != null && part.InUse) || !k.Bed.SetContainedObject(part, k.Sim))
            {
                c[kBkTaken]++;
                sBkLast += "; the part was taken";
                k.Sim.AddExitReason(ExitReason.FailedToStart);
                return false;
            }
            c[kBkRouted]++;
            sBkSim = k.Sim.ObjectId;
            sBkSlotY = k.Sim.Position.y;
            sBkLast += "; in the " + part.Area + " part";
            return true;
        }

        // `this` is the game's BedMakeBed.
        public class BkRouteHook
        {
            public bool RouteHook()
            {
                long t = 0;
                try
                {
                    InteractionInstance ia = (object)this as InteractionInstance;
                    if (ia != null) t = SaveHold.Put(BkBegin(ia.InstanceActor as Sim, ia.Target as Bed));
                }
                catch (ResetException) { throw; }
                catch (Exception e)
                {
                    PatchCounters()[kBkErrors]++;
                    if (sBkLastError.Length == 0) DiagLine("bunkmakebed: error " + e.GetType().Name + ": " + e.Message + " (EA's walk; first of this session)");
                    sBkLastError = e.GetType().Name + ": " + e.Message;
                    t = 0;
                }
                if (t == 0) return RouteOrig();
                try { return BkRouteT(t); } finally { SaveHold.Drop(t); }
            }

            // RouteHook as released in v0.3.5, kept unused: a Sim saved asleep in it lands here by its IL checksum (SsRemap, docs/1021). Frozen: its code stays as released.
            public bool RouteHook_v035()
            {
                BkCase k = null;
                try
                {
                    InteractionInstance ia = (object)this as InteractionInstance;
                    if (ia != null) k = BkBegin(ia.InstanceActor as Sim, ia.Target as Bed);
                }
                catch (ResetException) { throw; }
                catch (Exception e)
                {
                    PatchCounters()[kBkErrors]++;
                    if (sBkLastError.Length == 0) DiagLine("bunkmakebed: error " + e.GetType().Name + ": " + e.Message + " (EA's walk; first of this session)");
                    sBkLastError = e.GetType().Name + ": " + e.Message;
                    k = null;
                }
                return k == null ? RouteOrig() : BkRoute(k);
            }

            public bool RouteOrig() { return false; }  // receives BedMakeBed.Route's original body
        }

        // ---- check ----

        // The last Sim walked to a RouteTarget's slot: its height over that slot now (read during the make clip).
        static string BkHeight()
        {
            Sim s = sBkSim.IsValid ? GameObject.GetObject<Sim>(sBkSim) : null;
            if (s == null || s.HasBeenDestroyed) return "no Sim walked to a RouteTarget's slot";
            float lift = s.Position.y - sBkSlotY;
            bool lifted = BunkMakeBedCore.Lifted(s.Position.y, sBkSlotY);
            if (lifted) PatchCounters()[kBkLifted]++;
            InteractionInstance cur = s.CurrentInteraction;
            return s.FullName + " " + (lifted ? "lifted" : "on its slot") + " (" + lift.ToString("0.00") + " m) during " + (cur != null ? cur.GetType().Name : "nothing");
        }

        static string BkCounters()
        {
            int[] c = PatchCounters();
            return "bunkmakebed (hook " + (sBkOn ? "in" : "not in") + "): Make Bed runs whose parts route through another object " + c[kBkCases] + "; on: walked to its slots and in the part " + c[kBkRouted]
                + ", walk failed " + c[kBkWalkFailed] + ", part taken " + c[kBkTaken] + "; off or exempt: would " + c[kBkWould] + "; EA's walk (mixed or gone) " + c[kBkMixed]
                + "; lifted reads " + c[kBkLifted] + "; errors " + c[kBkErrors] + (sBkLastError.Length > 0 ? " (last: " + sBkLastError + ")" : "")
                + "; height: " + BkHeight() + (sBkLast.Length > 0 ? "; last: " + sBkLast : "");
        }

        // BunkMakeBedCheck run: the rules with controls (read-only). result: the counters, the last line and the last Sim's
        // height over its slot. lot: the beds of the selected Sim's lot with a part that routes through another object.
        public static object BunkMakeBedCheck(string what)
        {
            if (what == "result") return BkCounters();
            if (what == "lot") return BkLot();
            if (what != "run") return "bunkmakebed <run|result|lot>";
            bool on = ShortcutOn("bunkmakebed"), hh = ShortcutOn("bunkmakebedhh");
            const int Go = BunkMakeBedCore.kGo, None = BunkMakeBedCore.kNone, Mixed = BunkMakeBedCore.kMixed;
            bool rule = BunkMakeBedCore.Decide(2, 2, true, true) == Go && BunkMakeBedCore.Decide(1, 1, true, true) == Go && BunkMakeBedCore.Take(true, false);
            bool fixedNow = rule && sBkOn && BlockedUseCore.Decide(true, false, on, hh) == BlockedUseCore.kGo;
            bool controls = BunkMakeBedCore.Decide(2, 0, true, true) == None && BunkMakeBedCore.Decide(0, 0, true, true) == None
                && BunkMakeBedCore.Decide(2, 1, true, true) == Mixed && BunkMakeBedCore.Decide(2, 2, false, true) == Mixed && BunkMakeBedCore.Decide(2, 2, true, false) == Mixed
                && !BunkMakeBedCore.Take(false, false) && !BunkMakeBedCore.Take(true, true) && !BunkMakeBedCore.Install(false, false)
                && BunkMakeBedCore.Lifted(1.2f, 0f) && !BunkMakeBedCore.Lifted(0.05f, 0f);
            return "bunkmakebed check (switch " + (on ? "on" : "off") + ", household " + (hh ? "on" : "off") + ", hook " + (sBkOn ? "in" : "not in") + "): the upper bunk is walked to through its RouteTarget=" + fixedNow
                + "; controls (own slots, nothing to make, mixed targets, gone target, taken part) ok=" + controls + "; verdict: " + GlVerdict(on, fixedNow, controls, true) + "; " + BkCounters();
        }

        static string BkLot()
        {
            Sim sim = PlumbBob.SelectedActor;
            if (sim == null || sim.LotCurrent == null) return "bunkmakebed lot: no selected Sim on a lot";
            string s = "";
            int shown = 0;
            foreach (Bed bed in sim.LotCurrent.GetObjects<Bed>())
            {
                if (bed.PartComp == null || bed.PartComp.PartDataList == null || shown >= 10) continue;
                string row = "";
                foreach (BedData p in bed.PartComp.PartDataList.Values)
                {
                    if (p == null || p.RouteTarget == null || p.RouteTarget == bed) continue;
                    Route r = sim.CreateRoute();
                    bool own = r != null && p.RoutingSlot != null && p.RoutingSlot.Length > 0 && r.PlanToSlot(bed, p.RoutingSlot).Succeeded();
                    r = sim.CreateRoute();
                    bool via = r != null && p.RoutingSlot != null && p.RoutingSlot.Length > 0 && r.PlanToSlot(p.RouteTarget, p.RoutingSlot).Succeeded();
                    string ys = p.RoutingSlot != null && p.RoutingSlot.Length > 0 ? ", slot y own " + bed.GetPositionOfSlot(p.RoutingSlot[0]).y.ToString("0.00") + " via " + p.RouteTarget.GetPositionOfSlot(p.RoutingSlot[0]).y.ToString("0.00") : "";
                    row += " " + p.Area + (p.BedMade ? " made" : " unmade") + (p.ContainedSim != null ? " taken" : "") + " via " + p.RouteTarget.GetType().Name + " plan own=" + own + " via=" + via + ys + ";";
                }
                if (row.Length == 0) continue;
                shown++;
                s += " | " + bed.GetType().Name + " at " + MbAt(bed.Position) + ":" + row;
            }
            return "bunkmakebed lot: " + sim.FullName + ", beds whose parts route through another object " + shown + s;
        }
    }
}
