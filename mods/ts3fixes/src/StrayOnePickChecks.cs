using System;
using System.Collections.Generic;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // Harness check of StrayOnePick.cs (docs/12583): force = simler90's own check for every lot, then 30 passes as the helper walks them: each pass must
    // give one lot out of those that pass (switch off: all of them); the time of both. No pet is sent anywhere. result = the counters.
    public static partial class Fixes
    {
        public static object StrayonepickCheck(string what)
        {
            string line;
            try { line = what == "result" ? SoResult() : what == "force" ? SoForce() : "strayonepick <force|result>"; }
            catch (Exception ex) { line = "strayonepick " + what + " failed: " + ex.GetType().Name + " " + ex.Message; }
            DiagLine(line);
            return line;
        }
        static string SoResult()
        {
            int[] c = PatchCounters(); int s = kSoSlot;
            return "strayonepick result (switch " + (ShortcutOn("strayonepick") ? "on" : "off") + "): would " + s + "=" + c[s] + ", fixed " + (s + 1) + "=" + c[s + 1] + ", errors " + (s + 2) + "=" + c[s + 2]
                + ", lots checked " + c[s + 3] + ", answered without a check " + c[s + 4] + ", no lot fits " + c[s + 5];
        }
        static string SoForce()
        {
            bool on = ShortcutOn("strayonepick");
            string head = "strayonepick force (switch " + (on ? "on" : "off") + "): ";
            if (sSoCheck == null) return head + "no simler90 core; verdict: NO STAGE";
            SoCheckFn ask = (SoCheckFn)Bind(typeof(SoCheckFn), null, sSoCheck);
            StopWatch w = StopWatch.Create(StopWatch.TickStyles.Microseconds);
            w.Start();
            Lot home = Household.ActiveHouseholdLot;
            List<Lot> fit = new List<Lot>();
            int lots = 0;
            foreach (Lot l in LotManager.AllLotsWithoutCommonExceptions) { lots++; if (SoCheckHook.CheckOrig(l) && l != home) fit.Add(l); }
            float ea = w.GetElapsedTimeFloat();
            int passes = on ? 30 : 2, one = 0, all = 0, wrong = 0;
            List<Lot> seen = new List<Lot>();
            List<float> t = new List<float>();
            for (int k = 0; k < passes; k++)
            {
                w.Restart();
                List<Lot> got = new List<Lot>();
                foreach (Lot l in LotManager.AllLotsWithoutCommonExceptions) if (ask(l) && l != home) got.Add(l);
                t.Add(w.GetElapsedTimeFloat());
                foreach (Lot l in got) { if (!fit.Contains(l)) wrong++; else if (!seen.Contains(l)) seen.Add(l); }
                if (got.Count == 1) one++;
                if (got.Count == fit.Count) all++;
            }
            w.Stop(); w.Dispose();
            t.Sort();
            sSoFirst = null;
            string v = fit.Count < 5 ? "NO STAGE" : wrong > 0 ? "WRONG" : one == passes && seen.Count >= 5 ? "FIXED" : all == passes ? "BROKEN" : "WRONG";
            return head + "lots " + lots + ", fit " + fit.Count + ", passes " + passes + ", one lot " + one + ", all lots " + all + ", not fitting " + wrong + ", different lots " + seen.Count
                + "; us a pass: simler90 " + ea.ToString("F0") + ", here " + t[t.Count / 2].ToString("F0") + "; verdict: " + v;
        }
        delegate bool SoCheckFn(Lot lot);
    }
}
