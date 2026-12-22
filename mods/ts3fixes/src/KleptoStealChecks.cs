using System.Collections.Generic;

namespace Ts3Fixes
{
    // kleptonpcswipe / kleptostealpick harness check (docs/3202). Read-only.
    public static partial class Fixes
    {
        // KleptoStealCheck run: EA's per-product rule (cap, catalog, stealable; no cap when cap < 0) and the draw: 1000 draws
        //   over 10 items, each a full draw-until-empty, visit every item exactly once per pass (a permutation).
        //   result  one line "kleptosteal result (switches a, b): npc would 32824=, refused 32825=, errors 32826=, drawn 32827=,
        //           pick would 32828=, pick errors 32829=" (also to ts3native.log)
        public static object KleptoStealCheck(string what)
        {
            int[] c = PatchCounters();
            string sw = "(switches " + (ShortcutOn("kleptonpcswipe") ? "on" : "off") + ", " + (ShortcutOn("kleptostealpick") ? "on" : "off") + ")";
            string counts = "npc would 32824=" + c[kKnWould] + ", refused 32825=" + c[kKnRefused] + ", errors 32826=" + c[kKnErrors] + ", drawn 32827=" + c[kKpDrawn]
                + ", pick would 32828=" + c[kKpWould] + ", pick errors 32829=" + c[kKpErrors];
            if (what == "result") { string line = "kleptosteal result " + sw + ": " + counts; DiagLine(line); return line; }
            if (what != "run") return "kleptosteal <run|result>";
            bool rows = KpStealable(10f, true, true, 20f) && !KpStealable(30f, true, true, 20f) && KpStealable(30f, true, true, -1f)
                && !KpStealable(10f, false, true, 20f) && !KpStealable(10f, true, false, 20f) && KpStealable(20f, true, true, 20f);
            System.Random rnd = new System.Random(7);
            bool perm = true;
            for (int t = 0; t < 1000 && perm; t++)
            {
                List<int> l = new List<int>(); for (int i = 0; i < 10; i++) l.Add(i);
                bool[] seen = new bool[10];
                for (int live = l.Count; live > 0; live--)
                {
                    int v = l[KpDraw(l, live, rnd.Next(live))];
                    if (seen[v]) { perm = false; break; }
                    seen[v] = true;
                }
                foreach (bool b in seen) perm &= b;
            }
            return "kleptosteal check " + sw + ": rows=" + rows + ", permutation=" + perm + "; verdict: " + (rows && perm ? "OK" : "UNEXPECTED") + "; " + counts;
        }
    }
}
