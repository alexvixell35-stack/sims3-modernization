using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Objects.Door;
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
            return "cheapfirst result (switch " + (ShortcutOn("traitpairkeep") ? "on" : "off") + "): doorpublicfirst would " + c[s] + " fixed " + c[s + 1] + " errors " + c[s + 2] + " remembered " + c[s + 3] + " plans " + c[s + 4]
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
            List<ulong> seen = new List<ulong>();
            foreach (SimDescription d in all)
            {
                if (doors >= 12) break;
                if (d == null || d.Household == null || d.VirtualLotHome == null || seen.Contains(d.Household.HouseholdId)) continue;
                List<Vector3> spots = CfDoorSpots(d.VirtualLotHome, d);
                if (spots.Count == 0) continue;
                seen.Add(d.Household.HouseholdId);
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
            Array ids = Enum.GetValues(typeof(TraitNames));
            int pairs = 0, wrong = 0, yes = 0;
            long t2 = (long)w.GetElapsedTime();
            for (int i = 0; i < ids.Length; i++) for (int j = i % 3; j < ids.Length; j += 3) { if (CfTraitHook.PairOrig((TraitNames)ids.GetValue(i), (TraitNames)ids.GetValue(j))) yes++; pairs++; }
            long t3 = (long)w.GetElapsedTime();
            int yes2 = 0;
            for (int i = 0; i < ids.Length; i++) for (int j = i % 3; j < ids.Length; j += 3) if (TraitManager.DoTraitsConflict((TraitNames)ids.GetValue(i), (TraitNames)ids.GetValue(j))) yes2++;
            long t4 = (long)w.GetElapsedTime();
            for (int i = 0; i < ids.Length; i++) for (int j = i % 3; j < ids.Length; j += 3)
                if (CfTraitHook.PairOrig((TraitNames)ids.GetValue(i), (TraitNames)ids.GetValue(j)) != TraitManager.DoTraitsConflict((TraitNames)ids.GetValue(i), (TraitNames)ids.GetValue(j))) wrong++;
            // islands: every lot
            int lots = 0, isles = 0, off = 0;
            long t5 = (long)w.GetElapsedTime();
            foreach (Lot l in LotManager.AllLots) { if (CfIslandHook.MarkerOrig(l)) isles++; lots++; }
            long t6 = (long)w.GetElapsedTime();
            foreach (Lot l in LotManager.AllLots) if (UnchartedIslandMarker.DoesLotHaveUnchartedIslandMarker(l)) off++;
            long t7 = (long)w.GetElapsedTime();
            bool same = differ == 0 && wrong == 0 && yes == yes2 && isles == off;
            bool less = skipped + kept > 0 && plans * 2 < eaPlans * 2;
            string v = doors == 0 || yes == 0 ? "NO STAGE" : !same ? "WRONG" : on ? (less ? "FIXED" : "NO GAIN") : (skipped + kept == 0 ? "BROKEN" : "MIXED");
            return "cheapfirst force (switch " + (on ? "on" : "off") + "): doors " + doors + ", spot found " + found + ", differ " + differ + ", twice each: EA plans " + 2 * eaPlans + " " + eaUs + " us, with the hook plans " + plans + ", inner sides skipped " + skipped
                + ", remembered " + kept + " " + ourUs + " us; trait pairs " + pairs + ", conflicts " + yes + ", differ " + wrong + ", EA " + (t3 - t2) + " us, hook " + (t4 - t3) + " us; lots " + lots + ", islands " + isles + "/" + off
                + ", EA " + (t6 - t5) + " us, hook " + (t7 - t6) + " us; verdict: " + v;
        }
    }
}
