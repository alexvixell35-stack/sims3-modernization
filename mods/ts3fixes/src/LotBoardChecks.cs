using System;
using System.Collections.Generic;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using AutonomyT = Sims3.Gameplay.Autonomy.Autonomy;

namespace Ts3Fixes
{
    // Harness check of LotBoard.cs (docs/12577): force = the list against EA's score for up to 12 Sims and every lot, and the time of both; result = the counters.
    public static partial class Fixes
    {
        public static object LotboardCheck(string what)
        {
            string line = what == "result" ? LbResult() : what == "force" ? LbForce() : "lotboard <force|result>";
            DiagLine(line);
            return line;
        }

        static string LbResult()
        {
            int[] c = PatchCounters();
            return "lotboard result (switch " + (ShortcutOn("lotboard") ? "on" : "off") + "): would " + kLbSlot + "=" + c[kLbSlot] + ", fixed " + (kLbSlot + 1) + "=" + c[kLbSlot + 1] + ", errors " + (kLbSlot + 2) + "=" + c[kLbSlot + 2]
                + ", compared " + c[kLbSlot + 3] + ", differed " + c[kLbSlot + 4] + ", list old " + c[kLbSlot + 5] + ", lots looked at " + c[kLbSlot + 6] + ", entries made " + c[kLbSlot + 7] + ", venues " + c[kLbSlot + 8] + ", homes " + c[kLbSlot + 9] + (sLbOff ? ", STOPPED" : "");
        }

        // nothing is chosen or queued: only EA's score and test functions and the list are asked
        static string LbForce()
        {
            bool on = ShortcutOn("lotboard");
            List<Lot> lots = new List<Lot>();
            foreach (Lot l in LotManager.AllLots) if (!l.IsWorldLot) lots.Add(l);
            List<Sim> sims = new List<Sim>();
            foreach (Sim s in LotManager.Actors)
                if (sims.Count < 12 && s != null && s.SimDescription != null && s.IsHuman && s.SimDescription.TeenOrAbove && s.Autonomy != null) sims.Add(s);
            int homes = 0, venues = 0, fullHomes = 0, fullVenues = 0, wrong = 0, passed = 0, zero = 0, asked = 0, wanted = 0, missed = 0, far = 0;
            float hour = SimClock.HoursPassedOfDay;
            sLbBoard.Clear();
            List<Lot> full = new List<Lot>();
            foreach (Lot l in lots)
            {
                bool f = LbOf(l).Full;
                if (l.IsResidentialLot) { homes++; if (f) fullHomes++; } else { venues++; if (f) fullVenues++; }
                if (f) full.Add(l);
                for (int h = 1; h < 24; h += 3)  // the whole day: some lots want a visitor at some hour
                {
                    bool fh = LbFull(l, h), any = false;
                    for (int i = 0; i < sims.Count && i < 8; i++)
                    {
                        float w = l.HowMuchItWantsSimToCome(sims[i], h);
                        asked++;
                        if (w <= 0f) zero++; else any = true;
                        if (fh && w > 0f) wrong++;
                    }
                    if (any) wanted++;
                    if (!fh && !any) missed++;
                }
            }
            StopWatch sw = StopWatch.Create(StopWatch.TickStyles.Microseconds);
            sw.Start();
            int ads = 0;
            foreach (Sim s in sims) if (!s.Autonomy.IsRunningLocalAutonomy) far++;  // local autonomy scores an offer another way and never uses the list
            sw.Restart();
            foreach (Sim s in sims) if (!s.Autonomy.IsRunningLocalAutonomy) foreach (Lot l in full) foreach (object o in l.MetaAds)
            {
                InteractionObjectPair p = o as InteractionObjectPair;
                if (p != null && p.Tradeoff != null) { ads++; if (s.Autonomy.CalculateScore(p, AutonomySearchType.Generic, InteractionFlags.Autonomous) > 0f) passed++; }
            }
            int n = Math.Max(1, sims.Count * full.Count);
            float ea = sw.GetElapsedTimeFloat() / Math.Max(1, far * full.Count);
            sLbBoard.Clear();
            sw.Restart();
            foreach (Lot l in lots) LbOf(l);
            float make = sw.GetElapsedTimeFloat() / Math.Max(1, lots.Count);
            sw.Restart();
            foreach (Sim s in sims) foreach (Lot l in full) LbOf(l);
            float ask = sw.GetElapsedTimeFloat() / n;
            sw.Dispose();
            bool right = sims.Count > 3 && full.Count > 0 && far > 0 && wanted > 0 && wrong == 0 && passed == 0 && !sLbOff;
            return "lotboard force (switch " + (on ? "on" : "off") + "): hour " + hour.ToString("0.0") + ", " + sims.Count + " Sims, homes full " + fullHomes + "/" + homes + ", venues full " + fullVenues + "/" + venues + ", scores " + asked + " of them 0 " + zero + ", lot-hours wanted " + wanted + ", not full yet unwanted " + missed + ", Sims searching the town " + far
                + ", full but wanted " + wrong + ", offers on full lots " + ads + " that pass " + passed + "; us a full lot: game " + ea.ToString("0.0") + ", list " + ask.ToString("0.0") + ", an entry " + make.ToString("0.0")
                + "; verdict: " + (!right ? "NOBUG" : on ? "FIXED" : "BROKEN");
        }
    }
}
