using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Objects.Door;
using Sims3.Gameplay.Objects.Elevator;
using Sims3.Gameplay.Objects.Island;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // Harness check of CheapFirst.cs (docs/12581): the same answers as EA's own methods, and the time of both. No Sim is placed, moved or changed.
    public static partial class Fixes
    {
        public static object CheapfirstCheck(string what)
        {
            string line;
            try { line = what == "force" ? CfForce() : what == "result" ? CfResult() : "cheapfirst <force|result>"; }
            catch (Exception ex) { line = "cheapfirst " + what + " failed: " + ex.GetType().Name + " " + ex.Message + " " + ex.StackTrace; }
            DiagLine(line);
            return line;
        }

        static string CfResult()
        {
            int[] c = PatchCounters();
            int s = kCfSlot;
            return "cheapfirst result (switch " + (ShortcutOn("traitpairkeep") ? "on" : "off") + "): doorpublicfirst would " + c[s] + " fixed " + c[s + 1] + " errors " + c[s + 2] + " remembered " + c[s + 3] + " plans " + c[s + 4] + " lifts yes " + c[s + 13] + " no " + c[s + 14] + " plans " + c[s + 15]
                + ", traitpairkeep would " + c[s + 5] + " fixed " + c[s + 6] + " errors " + c[s + 7] + " kept " + c[s + 8] + ", islandonce would " + c[s + 9] + " fixed " + c[s + 10] + " errors " + c[s + 11] + " counts " + c[s + 12];
        }

        // EA's loop over the door's sides: the first spot that is reachable and public; the answers come from the hook when ea is false
        static int CfPick(Sim sel, Lot home, List<Vector3> spots, bool ea, ref int plans)
        {
            for (int i = 0; i < spots.Count; i++)
            {
                bool ok;
                if (ea) { plans++; sCfAsEa = true; try { ok = sel.IsPointInLotSafelyRoutable(home, spots[i]); } finally { sCfAsEa = false; } }
                else ok = sel.IsPointInLotSafelyRoutable(home, spots[i]);
                if (!ok) continue;
                LotLocation at = LotLocation.Invalid;
                World.GetLotLocation(spots[i], ref at);
                if (home.LotLocationIsPublicResidential(at)) return i;
            }
            return -1;
        }

        static int sCfLiftDiffer;
        static bool sCfLiftLess;

        // up to 12 residents without a door of their own: EA's loop over the elevators, each spot found once, asked EA's way and then twice through the hook
        static string CfLiftForce(Sim sel, StopWatch w, List<SimDescription> all, bool on)
        {
            int[] c = PatchCounters();
            int n = 0, spots = 0, found = 0, eaPlans = 0, none = 0, yes0 = c[kCfSlot + 13], no0 = c[kCfSlot + 14], plan0 = c[kCfSlot + 15];
            long eaUs = 0, ourUs = 0;
            sCfLiftDiffer = 0;
            List<ulong> lots = new List<ulong>();
            sCfSpots.Clear();
            foreach (SimDescription d in all)
            {
                if (n >= 12) break;
                Lot home = d == null || d.Household == null ? null : d.VirtualLotHome;
                if (home == null || home.GetAssociatedNPCDoor(d) != null) continue;
                List<Vector3> at = new List<Vector3>();
                foreach (ElevatorDoors e in home.GetObjects<ElevatorDoors>())
                {
                    if (e.Level == home.CurrentLotDisplayLevel || !home.IsRoomPublic(e.GetRoomIdOfSlot(Slot.RoutingSlot_0))) continue;
                    Vector3 pos = e.GetPositionOfSlot(Slot.RoutingSlot_0), fwd = Vector3.Invalid;
                    World.FindGoodLocationParams f = new World.FindGoodLocationParams(pos);
                    f.BooleanConstraints |= FindGoodLocationBooleans.Routable | FindGoodLocationBooleans.PreferEmptyTiles | FindGoodLocationBooleans.StayInRoom;
                    if (Sims3.Gameplay.GlobalFunctions.FindGoodLocation(sel, f, out pos, out fwd)) at.Add(pos);
                }
                if (at.Count == 0) continue;
                n++;
                spots += at.Count;
                if (!lots.Contains(home.LotId)) lots.Add(home.LotId);
                SimDescription prev = RsEnter(d);
                try
                {
                    CfPlaceStart(d, home);
                    long t0 = (long)w.GetElapsedTime();
                    int a = CfFirst(sel, home, at, true, ref eaPlans);
                    long t1 = (long)w.GetElapsedTime();
                    int b1 = CfFirst(sel, home, at, false, ref none), b2 = CfFirst(sel, home, at, false, ref none);
                    eaUs += 2 * (t1 - t0);
                    ourUs += (long)w.GetElapsedTime() - t1;
                    if (a >= 0) found++;
                    if (a != b1 || a != b2) sCfLiftDiffer++;
                }
                finally { RsLeave(prev); }
            }
            int plans = c[kCfSlot + 15] - plan0;
            sCfLiftLess = plans < 2 * eaPlans && ourUs < eaUs;
            return "lifts: residents " + n + " on " + lots.Count + " lots, spots " + spots + ", found " + found + ", differ " + sCfLiftDiffer + ", twice each: EA plans " + 2 * eaPlans + " " + eaUs + " us, with the hook plans " + (on ? plans : 2 * eaPlans)
                + ", remembered yes " + (c[kCfSlot + 13] - yes0) + " no " + (c[kCfSlot + 14] - no0) + " " + ourUs + " us";
        }
        static int CfFirst(Sim sel, Lot home, List<Vector3> at, bool ea, ref int plans)
        {
            for (int i = 0; i < at.Count; i++)
            {
                bool ok;
                if (ea) { plans++; sCfAsEa = true; try { ok = sel.IsPointInLotSafelyRoutable(home, at[i]); } finally { sCfAsEa = false; } }
                else ok = sel.IsPointInLotSafelyRoutable(home, at[i]);
                if (ok) return i;
            }
            return -1;
        }

        static float CfMiddle(StopWatch w, TraitNames[] ids, int kind)
        {
            List<float> l = new List<float>();
            int n = 0;
            for (int turn = 0; turn < 15; turn++)
            {
                long t = (long)w.GetElapsedTime();
                for (int k = 0; k < 1000; k++)
                {
                    int i = (turn * 1000 + k) * 7;
                    TraitNames a = ids[i % ids.Length], b = ids[(i / ids.Length * 3 + k) % ids.Length];
                    if (kind == 0) { if (CfTraitHook.PairOrig(a, b)) n++; }
                    else if (kind == 1) { if (TraitManager.DoTraitsConflict(a, b)) n++; }
                    else if (kind == 2) { if (ShortcutOn("traitpairkeep")) n++; }
                    else if (kind == 3) { if (SwOn(kSwCfPair)) n++; }
                    else if (OnSimThread()) n++;
                }
                l.Add(((long)w.GetElapsedTime() - t) / 1000f);
            }
            l.Sort();
            return l[7];
        }

        static string CfForce()
        {
            Sim sel = PlumbBob.SelectedActor;
            if (sel == null) return "cheapfirst force: no selected Sim";
            bool on = ShortcutOn("traitpairkeep");
            StopWatch w = StopWatch.Create(StopWatch.TickStyles.Microseconds);
            w.Start();
            int[] c = PatchCounters();
            // doors: up to 12 residents, each placed twice
            int doors = 0, differ = 0, eaPlans = 0, none = 0, found = 0, skip0 = c[kCfSlot + 1], kept0 = c[kCfSlot + 3], plan0 = c[kCfSlot + 4];
            long eaUs = 0, ourUs = 0;
            List<SimDescription> all = Household.EveryHumanSimDescription();
            int tenants = 0, noDoor = 0, hidden = 0, inner = 0, sides = 0;
            foreach (SimDescription d in all)
            {
                if (doors >= 12) break;
                if (d == null || d.Household == null || d.VirtualLotHome == null) continue;
                tenants++;
                if (d.VirtualLotHome.GetAssociatedNPCDoor(d) == null) { noDoor++; continue; }
                List<Vector3> spots = CfDoorSpots(d.VirtualLotHome, d);
                if (spots.Count == 0) { hidden++; continue; }
                foreach (Vector3 v3 in spots) { sides++; LotLocation ll = LotLocation.Invalid; World.GetLotLocation(v3, ref ll); if (!d.VirtualLotHome.LotLocationIsPublicResidential(ll)) inner++; }
                doors++;
                SimDescription prev = RsEnter(d);
                try
                {
                    CfPlaceStart(d, d.VirtualLotHome);
                    long t0 = (long)w.GetElapsedTime();
                    int a = CfPick(sel, d.VirtualLotHome, spots, true, ref eaPlans);
                    long t1 = (long)w.GetElapsedTime();
                    int b1 = CfPick(sel, d.VirtualLotHome, spots, false, ref none), b2 = CfPick(sel, d.VirtualLotHome, spots, false, ref none);
                    eaUs += 2 * (t1 - t0);
                    ourUs += (long)w.GetElapsedTime() - t1;
                    if (a >= 0) found++;
                    if (a != b1 || a != b2) differ++;
                }
                finally { RsLeave(prev); }
            }
            int skipped = c[kCfSlot + 1] - skip0, kept = c[kCfSlot + 3] - kept0, plans = c[kCfSlot + 4] - plan0;
            // traits: every trait against every third one
            Array av = Enum.GetValues(typeof(TraitNames));
            TraitNames[] ids = new TraitNames[av.Length];
            for (int i = 0; i < ids.Length; i++) ids[i] = (TraitNames)av.GetValue(i);
            int pairs = 0, wrong = 0, yes = 0;
            for (int i = 0; i < ids.Length; i++) for (int j = i % 3; j < ids.Length; j += 3)
            {
                bool ea = CfTraitHook.PairOrig(ids[i], ids[j]);
                if (ea) yes++;
                if (ea != TraitManager.DoTraitsConflict(ids[i], ids[j])) wrong++;
                pairs++;
            }
            // the time: 15 turns of 1000 pairs each way, the middle one (a collection falls into single turns); the parts of the hook the same way
            float eaPair = CfMiddle(w, ids, 0), herePair = CfMiddle(w, ids, 1), nameUs = CfMiddle(w, ids, 2), slotUs = CfMiddle(w, ids, 3), threadUs = CfMiddle(w, ids, 4);
            // islands: every lot
            int lots = 0, isles = 0, off = 0;
            long t5 = (long)w.GetElapsedTime();
            foreach (Lot l in LotManager.AllLots) { if (CfIslandHook.MarkerOrig(l)) isles++; lots++; }
            long t6 = (long)w.GetElapsedTime();
            foreach (Lot l in LotManager.AllLots) if (UnchartedIslandMarker.DoesLotHaveUnchartedIslandMarker(l)) off++;
            long t7 = (long)w.GetElapsedTime();
            bool same = sCfLiftDiffer == 0 && differ == 0 && wrong == 0 && isles == off;
            bool less = sCfLiftLess && herePair < eaPair && t7 - t6 < t6 - t5;
            string dv = doors == 0 ? "NO STAGE" : skipped + kept > 0 && plans < 2 * eaPlans ? "LESS" : "SAME";
            string v = yes == 0 ? "NO STAGE" : !same ? "WRONG" : on ? (less ? "FIXED" : "NO GAIN") : "BROKEN";
            return "cheapfirst force (switch " + (on ? "on" : "off") + "): " + CfLiftForce(sel, w, all, on) + "; tenants " + tenants + ", no door " + noDoor + ", hidden " + hidden + ", sides " + sides + " not public " + inner + "; doors " + doors + ", spot found " + found + ", differ " + differ + ", twice each: EA plans " + 2 * eaPlans + " " + eaUs + " us, with the hook plans " + plans + ", inner sides skipped " + skipped
                + ", remembered " + kept + " " + ourUs + " us (" + dv + "); trait pairs " + pairs + ", conflicts " + yes + ", differ " + wrong + ", ns a pair: EA " + (eaPair * 1000f).ToString("F0") + ", hook " + (herePair * 1000f).ToString("F0") + "; ns: switch by name " + (nameUs * 1000f).ToString("F0") + ", by slot " + (slotUs * 1000f).ToString("F0") + ", thread " + (threadUs * 1000f).ToString("F0") + "; lots " + lots + ", islands " + isles + "/" + off
                + ", EA " + (t6 - t5) + " us, hook " + (t7 - t6) + " us; verdict: " + v;
        }
    }
}
