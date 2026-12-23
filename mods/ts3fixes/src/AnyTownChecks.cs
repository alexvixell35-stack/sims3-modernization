using Sims3.Gameplay.ActiveCareer.ActiveCareers;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.Core;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // Harness checks of AnyTown.cs (docs/12141). Read-only.
    public static partial class Fixes
    {
        // <Name>Check run: the pure rows; result: one line "<switch> result (switch on|off): would N=, fixed N=, errors N="
        // (also to ts3native.log for the queue's logRequire)
        public static object SimfestwishtownCheck(string what) { return AtwCheck("simfestwishtown", what, kAtwFest); }
        public static object WishplaceexistsCheck(string what) { return AtwCheck("wishplaceexists", what, kAtwPlace); }
        public static object PetgnomedowntownCheck(string what) { return AtwCheck("petgnomedowntown", what, kAtwGnome); }

        // would / fixed / errors are three slots in a row
        static object AtwCheck(string sw, string what, int would)
        {
            int[] c = PatchCounters();
            bool on = ShortcutOn(sw);
            if (what == "result")
            {
                string line = sw + " result (switch " + (on ? "on" : "off") + "): would " + would + "=" + c[would] + ", fixed " + (would + 1) + "=" + c[would + 1]
                    + ", errors " + (would + 2) + "=" + c[would + 2];
                DiagLine(line);
                return line;
            }
            if (what != "run") return sw + " <run|result>";
            bool rows = AtwFestLot(JobId.GigPark, Lot.MetaAutonomyType.SmallPark) && !AtwFestLot(JobId.GigBistro, Lot.MetaAutonomyType.SmallPark) && AtwFestLot(JobId.GigBistro, Lot.MetaAutonomyType.Bistro) && AtwPlaceWish(171552916) && !AtwPlaceWish(3212111164) && AtwGnomeTown(WorldType.Downtown) && !AtwGnomeTown(WorldType.Base);
            return sw + " check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; verdict: " + (!rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN");
        }
    }
}
