using System.Collections;

namespace Ts3Fixes
{
    // maidinappropriatereg harness check (docs/2510). Read-only.
    public static partial class Fixes
    {
        // MaidInappropriateRegCheck run: rows for the cache-drop rule; live: the sizes of Maid's two action lists (EA without
        //   the fix: at most 1 alone (Computer chat) and 2 not alone (brush teeth, fridge snack), fewer until those types are
        //   touched; with it: nap and bubble bath added alone, lick clean added not alone).
        //   result  one line (also written to ts3native.log): would 14250, fixed 13241 (list dropped), errors 13242, registered 13240
        public static object MaidInappropriateRegCheck(string what)
        {
            int[] c = PatchCounters();
            string counters = "maidinappropriatereg: registered 13240=" + c[13240] + ", list dropped 13241=" + c[13241] + ", errors 13242=" + c[13242];
            if (what == "result")
            {
                string line = "maidinappropriatereg result (switch " + (ShortcutOn("maidinappropriatereg") ? "on" : "off") + "): would 14250=" + c[14250]
                    + ", fixed 13241=" + c[13241] + ", errors 13242=" + c[13242] + ", registered 13240=" + c[13240];
                DiagLine(line);
                return line;
            }
            if (what != "run") return "maidinappropriatereg <run|result>";
            bool on = ShortcutOn("maidinappropriatereg");
            bool rows = MirDrop(true, false, false) && !MirDrop(false, true, false) && MirDrop(false, true, true)
                && MirDrop(true, false, true) && !MirDrop(true, true, true) && !MirDrop(false, false, true);
            int types = 0;
            foreach (System.Type t in MirTypes()) if (t != null) types++;
            ICollection alone = sMirAlone != null ? sMirAlone.GetValue(null) as ICollection : null;
            ICollection notAlone = sMirNotAlone != null ? sMirNotAlone.GetValue(null) as ICollection : null;
            int a = alone != null ? alone.Count : -1, n = notAlone != null ? notAlone.Count : -1;
            string verdict = !rows || types != 3 ? "UNEXPECTED" : a >= 3 && n >= 3 ? "FIXED" : on ? "PARTIAL" : "BROKEN";
            return "maidinappropriatereg check (switch " + (on ? "on" : "off") + "): rows=" + rows + ", types found " + types + "/3; live: "
                + a + " alone actions, " + n + " not-alone actions; verdict: " + verdict + "; " + counters;
        }
    }
}
