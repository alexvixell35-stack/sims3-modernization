using System;
using System.Collections.Generic;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Careers;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // Harness check of PlayedJobs.cs (docs/12621). Real: EA's job start and its search for coworkers and a boss.
    // SIMULATED: every other family of the town is marked as played by the test, and unmarked after it.
    public static partial class Fixes
    {
        static string PljJob(SimDescription d)
        {
            Occupation o = d.CareerManager == null ? null : d.CareerManager.Occupation;
            Career c = o as Career;
            return o == null ? "none" : o.Guid + "/" + (c != null && c.CareerLoc != null && c.CareerLoc.Owner != null ? c.CareerLoc.Owner.ObjectId.Value : 0);
        }

        static string PljRun()
        {
            SimDescription me = null;
            foreach (SimDescription d in Household.ActiveHousehold.SimDescriptions)
                if (d.IsHuman && d.YoungAdult || d.IsHuman && d.Adult) { me = d; break; }
            if (me == null) return "no adult in the family; verdict: SETUP";
            List<ulong> marked = new List<ulong>();
            Dictionary<SimDescription, string> before = new Dictionary<SimDescription, string>();
            foreach (Household h in Household.sHouseholdList)
            {
                if (h.IsSpecialHousehold || h.IsActive) continue;
                if (!sPlayed.ContainsKey(h.HouseholdId)) { sPlayed[h.HouseholdId] = true; marked.Add(h.HouseholdId); }
                foreach (SimDescription d in h.SimDescriptions) if (d.IsHuman && d.YoungAdultOrAbove) before[d] = PljJob(d);
            }
            int jobs = 0, mates = 0, hired = 0, moved = 0;
            try
            {
                List<Career> all = Career.ValidRabbitHoleCareers(false);
                // the on arm takes the careers from the other end: the off arm has filled the workplaces of the first ones
                all = new List<Career>(all);
                if (ShortcutOn("playedjobs")) all.Reverse();
                for (int i = 0; i < all.Count && jobs < 4; i++)
                {
                    if (all[i].Locations.Count == 0) continue;
                    AcquireOccupationParameters p = new AcquireOccupationParameters(all[i].Locations[0], false, false);
                    p.ForceAutomaticChange = true;
                    if (!me.AcquireOccupation(p)) continue;
                    jobs++;
                    if (me.Occupation != null && me.Occupation.Coworkers != null) mates += me.Occupation.Coworkers.Count;
                }
                foreach (KeyValuePair<SimDescription, string> k in before)
                {
                    string now = PljJob(k.Key);
                    if (now == k.Value) continue;
                    if (k.Value == "none") hired++; else moved++;
                }
            }
            finally { for (int i = 0; i < marked.Count; i++) sPlayed.Remove(marked[i]); }
            bool any = hired + moved > 0;
            DiagLine("playedjobs numbers: jobs " + jobs + ", coworkers " + mates + ", hired " + hired + ", moved " + moved + ", families " + marked.Count + ", asked " + PatchCounters()[kPljWould]);
            return "the Sim starts jobs: " + (jobs == 4) + ", has coworkers: " + (mates > 0) + ", Sims of other played families hired or moved: " + any
                + "; verdict: " + (jobs != 4 || marked.Count < 5 ? "SETUP" : mates == 0 || PatchCounters()[kPljWould] == 0 ? "WRONG" : any ? "BROKEN" : "FIXED");
        }

        public static object PlayedJobsCheck(string what)
        {
            string line = "playedjobs " + what + " (switch " + (ShortcutOn("playedjobs") ? "on" : "off") + "): ";
            try
            {
                int[] c = PatchCounters();
                if (what == "result") line += "would " + kPljWould + "=" + (c[kPljWould] > 0 ? 1 : 0) + ", done " + (kPljWould + 1) + "=" + (c[kPljWould + 1] > 0 ? 1 : 0) + ", errors " + (kPljWould + 2) + "=" + c[kPljWould + 2];
                else
                {
                    for (int i = 0; i < 3; i++) c[kPljWould + i] = 0;
                    line += PljRun();
                }
            }
            catch (Exception ex) { line += "failed: " + ex.GetType().Name + " " + ex.Message; }
            DiagLine(line);
            return line;
        }
    }
}
