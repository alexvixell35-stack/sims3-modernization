namespace Ts3Fixes
{
    // musicboxreset harness check (docs/2411). Read-only: nothing in the world changes.
    public static partial class Fixes
    {
        // MusicBoxResetCheck run: after EA's MusicBox.DoReset, the users the reset cleared from the use list are taken off the
        //   lot's autonomous-disable count (never below 0).
        //   Rows: count 3 - 2 users = 1; 1 - 2 = 0 (floor); 0 users leaves the count.
        //   off BROKEN = count kept; on FIXED = taken off.
        //   live: lots whose count is above 0 while no music box on them is in use or playing (a leak EA never undoes).
        //   result  counters 12906-12908
        public static object MusicBoxResetCheck(string what)
        {
            int[] c = PatchCounters();
            string counters = "musicboxreset: entries taken off 12906=" + c[12906] + ", seen off 12907=" + c[12907] + ", errors 12908=" + c[12908];
            if (what == "result") return counters;
            if (what != "run") return "musicboxreset <run|result>";
            bool on = ShortcutOn("musicboxreset");
            bool rows = MbrAfter(3, 2) == 1 && MbrAfter(1, 2) == 0 && MbrAfter(2, 0) == 2;
            int leaked = 0, lots = 0;
            System.Collections.Generic.Dictionary<ulong, int> counts = sMbrCounts == null ? null : sMbrCounts.GetValue(null) as System.Collections.Generic.Dictionary<ulong, int>;
            if (counts != null)
            {
                System.Collections.Generic.Dictionary<ulong, bool> busy = new System.Collections.Generic.Dictionary<ulong, bool>();
                foreach (Sims3.Gameplay.Objects.Decorations.MusicBox b in Sims3.Gameplay.Queries.GetObjects<Sims3.Gameplay.Objects.Decorations.MusicBox>())
                    if (b != null && b.LotCurrent != null && (b.ActorsUsingMe.Count > 0 || b.IsPlaying)) busy[b.LotCurrent.LotId] = true;
                foreach (System.Collections.Generic.KeyValuePair<ulong, int> kv in counts)
                {
                    if (kv.Value == 0) continue;
                    lots++;
                    if (!busy.ContainsKey(kv.Key)) leaked++;
                }
            }
            string verdict = !rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN";
            return "musicboxreset check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; live: " + lots + " lots with a count, " + leaked
                + " of them with no music box in use or playing (leaked); verdict: " + verdict + "; " + counters;
        }
    }
}
