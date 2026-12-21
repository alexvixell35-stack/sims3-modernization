using System;
using System.Collections.Generic;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.Situations;

namespace Ts3Fixes
{
    // tunecctor harness check (docs/2601). Read-only: nothing in the world changes.
    public static partial class Fixes
    {
        // TuneCctorCheck run: the pure builders (EA's .cctor shapes) and, live, whether each derived static now holds the
        //   loaded k-field values: NpcParty.kPartyTimes[0][0] (code 16, shipped 12), BotArenaCareer.mTraitChipValues
        //   [ArtisticAlgorithms] (code 10, shipped 65), IdleManager.sDistressIdleFrequency (code 90/75/60, shipped 90/60/45).
        //   result  counters 13710-13713, 14330 (would) and the load line, also written to ts3native.log
        //   rerun   test only: the world-load pass again (the forced repro, after tunecctor_force setup staled a target)
        public static object TuneCctorCheck(string what)
        {
            int[] c = PatchCounters();
            bool on = ShortcutOn("tunecctor");
            string counters = "would 14330=" + c[14330] + ", fixed 13710=" + c[13710] + ", changed 13711=" + c[13711] + ", kept 13712=" + c[13712] + ", errors 13713=" + c[13713] + "; last: " + sTccLast;
            if (what == "result")
            {
                string line = "tunecctor result (switch " + (on ? "on" : "off") + "): " + counters;
                DiagLine(line);
                return line;
            }
            if (what == "rerun")
            {
                // Test only (tunecctor_force): the world-load pass once more, as at load (switch read now).
                sTccDone = false;
                TccWorldLoad(null, EventArgs.Empty);
                return "tunecctor rerun (switch " + (on ? "on" : "off") + "): " + sTccLast;
            }
            if (what != "run") return "tunecctor <run|result|rerun>";
            float[][] good = new float[7][];
            for (int i = 0; i < 7; i++) good[i] = new float[3] { 12f, 13.5f, 15f };
            float[][] bad = (float[][])good.Clone(); bad[3] = new float[2] { 1f, 2f };
            bool rows = TccWeek(good) != null && TccWeek(bad) == null && TccWeek(null) == null
                && TccChips(new TraitChipName[] { TraitChipName.Sentience }, new int[] { 151 })[TraitChipName.Sentience] == 151
                && TccChips(new TraitChipName[] { TraitChipName.Sentience }, new int[] { 1, 2 }).Count == 0
                && TccSameWeek(good, TccWeek(good)) && !TccSameArr(new float[] { 1f }, new float[] { 2f });
            float[][] times = TccGet(typeof(NpcParty), "kPartyTimes") as float[][];
            float[] sunday = TccGet(typeof(NpcParty), "kPartyTimesSunday") as float[];
            bool party = times != null && sunday != null && TccSameArr(times[0], sunday);
            Dictionary<TraitChipName, int> chips = TccGet(typeof(BotArenaCareer), "mTraitChipValues") as Dictionary<TraitChipName, int>;
            int art; string chip = chips != null && chips.TryGetValue(TraitChipName.ArtisticAlgorithms, out art) ? art.ToString() : "none";
            float[] idle = TccGet(typeof(IdleManager), "sDistressIdleFrequency") as float[];
            string idles = idle == null ? "none" : string.Join("/", Array.ConvertAll(idle, delegate (float f) { return f.ToString(); }));
            string verdict = !rows ? "UNEXPECTED" : !on ? "BROKEN" : party ? "FIXED" : "PENDING (world not loaded yet)";
            return "tunecctor check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; live: party Sunday " + (times != null && times[0] != null && times[0].Length > 0 ? times[0][0].ToString() : "none")
                + " (k-field " + (sunday != null && sunday.Length > 0 ? sunday[0].ToString() : "none") + "), chip ArtisticAlgorithms " + chip + ", distress idles " + idles
                + "; verdict: " + verdict + "; " + counters;
        }
    }
}
