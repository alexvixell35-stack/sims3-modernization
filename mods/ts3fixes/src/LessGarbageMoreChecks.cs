using System;
using System.Collections.Generic;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Socializing;

namespace Ts3Fixes
{
    // Harness check of LessGarbageMore.cs (docs/12587): force = the sleepy check for every Sim in town with no moodlet, and for one Sim with each of the 11 moodlets put
    // in for the moment of the question; every conversation mood looked up with EA's comparer and with ours; the bytes a call of both. result = the counters.
    public static partial class Fixes
    {
        public static object LessgarbagemoreCheck(string what)
        {
            string line;
            try { line = what == "result" ? LmResult() : what == "force" ? LmForce() : "lessgarbagemore <force|result>"; }
            catch (Exception ex) { line = "lessgarbagemore " + what + " failed: " + ex.GetType().Name + " " + ex.Message; }
            finally { sLmAsEa = false; LmTables(); }
            DiagLine(line);
            return line;
        }
        static string LmResult()
        {
            int[] c = PatchCounters(); int s = kLmSlot;
            return "lessgarbagemore result (switch " + (ShortcutOn("lessgarbagemore") ? "on" : "off") + "): would " + s + "=" + c[s] + ", sleepy " + (s + 1) + "=" + c[s + 1] + ", errors " + (s + 5) + "=" + c[s + 5]
                + ", tables " + c[s + 2] + ", doors " + c[s + 3] + ", idles " + c[s + 4] + ", makeover waits: walks " + c[kOwcWalks] + ", without a walk " + c[kOwcCached];
        }
        // EA has no lowest and highest value for some moods and throws for them
        static float LmSpan(CommodityTypes t)
        {
            try { return CommodityData.GetMin(t) + 1000f * CommodityData.GetMax(t); } catch (KeyNotFoundException) { return float.MinValue; }
        }
        static string LmForce()
        {
            bool on = ShortcutOn("lessgarbagemore");
            Sim one = null;
            int sims = 0, awake = 0, yes = 0, moods = 0, looked = 0;
            foreach (Sim s in new List<Sim>(LotManager.Actors))
            {
                if (s == null || s.HasBeenDestroyed || s.BuffManager == null) continue;
                sims++;
                if (one == null && s.SimDescription.IsHuman) one = s;
                sLmAsEa = true; bool ea = s.HasBuffsToPreventSleepiness(); sLmAsEa = false;
                if (ea != s.HasBuffsToPreventSleepiness()) awake++;
            }
            if (one == null) return "lessgarbagemore force (switch " + (on ? "on" : "off") + "): no Sim; verdict: NO STAGE";
            foreach (BuffNames b in sLmAwake)
            {
                if (one.BuffManager.HasElement(b) || !one.BuffManager.AddElement(b, Origin.None)) continue;
                sLmAsEa = true; bool ea = one.HasBuffsToPreventSleepiness(); sLmAsEa = false;
                if (ea) yes++;
                if (ea != one.HasBuffsToPreventSleepiness()) awake++;
                one.BuffManager.RemoveElement(b);
            }
            Array all = Enum.GetValues(typeof(CommodityTypes));
            List<CommodityData> d = new List<CommodityData>(); List<float> lo = new List<float>();
            sLmAsEa = true; LmTables();
            foreach (CommodityTypes t in all) { CommodityData x = CommodityData.Get(t); d.Add(x); lo.Add(x == null ? 0f : LmSpan(t)); if (x != null) looked++; }
            CommodityTypes probe = d.Count > 0 ? (CommodityTypes)all.GetValue(d.FindIndex(delegate(CommodityData x) { return x != null; })) : CommodityTypes.Neutral;
            long eaMood = LgBytes(delegate { CommodityData.Get(probe); }, 400), eaAwake = LgBytes(delegate { one.HasBuffsToPreventSleepiness(); }, 400);
            sLmAsEa = false; LmTables();
            int k = 0;
            foreach (CommodityTypes t in all) { CommodityData x = CommodityData.Get(t); if (!ReferenceEquals(x, d[k]) || (x != null && LmSpan(t) != lo[k])) moods++; k++; }
            long mood = LgBytes(delegate { CommodityData.Get(probe); }, 400), sleepy = LgBytes(delegate { one.HasBuffsToPreventSleepiness(); }, 400);
            return "lessgarbagemore force (switch " + (on ? "on" : "off") + "): Sims " + sims + ", moodlets that keep awake " + yes + ", moods " + looked + ", differ: awake " + awake + " moods " + moods
                + "; bytes a call, EA/now: sleepy " + eaAwake + "/" + sleepy + ", mood " + eaMood + "/" + mood
                + "; verdict: " + (sims < 5 || yes < 5 || looked < 3 ? "NO STAGE" : awake + moods > 0 ? "WRONG" : sleepy < eaAwake && mood < eaMood ? "FIXED" : "BROKEN");
        }
    }
}
