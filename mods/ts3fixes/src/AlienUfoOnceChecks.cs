using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Objects.Vehicles;

namespace Ts3Fixes
{
    // alienufoonce harness check (docs/2661). Read-only: nothing in the world changes.
    public static partial class Fixes
    {
        // AlienUfoOnceCheck run     the rules; live: alien NPCs holding more than one UFO right now
        //                   result  counters; also written to ts3native.log
        public static object AlienUfoOnceCheck(string what)
        {
            int[] c = PatchCounters();
            bool on = ShortcutOn("alienufoonce");
            if (what == "result")
            {
                string line = "alienufoonce result (switch " + (on ? "on" : "off") + "): would " + kAuoWould + "=" + c[kAuoWould] + ", fixed " + kAuoSkipped + "=" + c[kAuoSkipped]
                    + ", errors " + kAuoErrors + "=" + c[kAuoErrors] + ", broom " + kAuoBroom + "=" + c[kAuoBroom] + ", broom would " + kAuoBroomWould + "=" + c[kAuoBroomWould]
                    + ", swept " + kAuoSwept + "=" + c[kAuoSwept];
                DiagLine(line);
                return line;
            }
            if (what != "run") return "alienufoonce <run|result>";
            bool rows = AuoSkip(true, 1) && AuoSkip(true, 3) && !AuoSkip(true, 0) && !AuoSkip(false, 1)
                && AuoSweepOne(1, 0, true, false) && !AuoSweepOne(0, 0, true, false) && !AuoSweepOne(1, 0, false, false) && !AuoSweepOne(1, 0, true, true);
            int aliens = 0, extra = 0;
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
            {
                if (s == null || s.HasBeenDestroyed || s.SimDescription == null || s.Inventory == null || !s.SimDescription.IsAlien || IsPlayerSim(s)) continue;
                aliens++;
                int n = s.Inventory.AmountIn<CarUFO>();
                if (n > 1) extra += n - 1;
            }
            return "alienufoonce check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; live: " + aliens + " alien NPCs, " + extra + " extra UFOs; verdict: "
                + (!rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN") + "; would " + c[kAuoWould] + ", skipped " + c[kAuoSkipped] + ", broom " + c[kAuoBroom] + ", errors " + c[kAuoErrors];
        }
    }
}
