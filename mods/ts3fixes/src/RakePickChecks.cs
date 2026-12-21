using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Objects.Environment;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // rakepick harness check (docs/2503). Read-only: nothing in the world changes.
    public static partial class Fixes
    {
        // RakePickCheck run: the autonomous AutonomousRake test refuses only when Run's own tile is not one the pushed Rake
        //   can use. Rows: refuse when on and unusable; usable, player order or switch off -> EA. Reason rows: refused trait /
        //   no tile / world lot / pool / EA's CanLocationBeRakedBySim says no / usable.
        //   live: Sims on lots with leaves now, and how many of them EA's test would pass for while Run has no usable tile.
        //   result  one line "rakepick result (switch on|off, rakepickhh on|off): would 14040=, would hh 14041=, fixed 13210=, fixed hh 13211=, errors 13212=" (also to ts3native.log)
        public static object RakePickCheck(string what)
        {
            int[] c = PatchCounters();
            string counters = "rakepick: refused npc 13210=" + c[13210] + ", refused hh 13211=" + c[13211] + ", errors 13212=" + c[13212];
            if (what == "result")
            {
                string line = "rakepick result (switch " + (ShortcutOn("rakepick") ? "on" : "off") + ", rakepickhh " + (ShortcutOn("rakepickhh") ? "on" : "off")
                    + "): would 14040=" + c[14040] + ", would hh 14041=" + c[14041] + ", fixed 13210=" + c[13210] + ", fixed hh 13211=" + c[13211]
                    + ", errors 13212=" + c[13212];
                DiagLine(line);
                return line;
            }
            if (what != "run") return "rakepick <run|result>";
            bool on = ShortcutOn("rakepick"), hh = ShortcutOn("rakepickhh");
            bool rows = RkpRefuse(true, false, true) && !RkpRefuse(true, true, true) && !RkpRefuse(false, false, true) && !RkpRefuse(true, false, false)
                && RkpWhy(true, false, false, true, true) == 5 && RkpWhy(false, false, false, false, false) == 1 && RkpWhy(true, true, false, false, false) == 2
                && RkpWhy(true, false, true, false, false) == 3 && RkpWhy(true, false, false, false, false) == 4 && RkpWhy(true, false, false, true, false) == 0;
            int withLeaves = 0, unusable = 0;
            if (sRkpCanRake != null)
            {
                foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                {
                    if (s == null || s.HasBeenDestroyed || s.LotCurrent == null || s.LotCurrent.IsWorldLot) continue;
                    if (World.GetLeavesTiles(s.LotCurrent.LotId, LotLocation.Invalid).Length == 0) continue;
                    withLeaves++;
                    if (RkpRunTile(s) != 0) unusable++;
                }
            }
            string verdict = !rows ? "UNEXPECTED" : sRkpDef == null || sRkpCanRake == null ? "NOT FOUND" : on ? "FIXED" : "BROKEN";
            return "rakepick check (switch " + (on ? "on" : "off") + ", hh " + (hh ? "on" : "off") + "): rows=" + rows + "; live: " + withLeaves
                + " Sims on lots with leaves, " + unusable + " with no usable tile for Run; verdict: " + verdict + "; " + counters;
        }
    }
}
