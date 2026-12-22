using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Objects.Vehicles;

namespace Ts3Fixes
{
    // boatdriverhandoff harness check (docs/2644). Read-only: nothing in the world changes.
    public static partial class Fixes
    {
        // BoatDriverHandoffCheck run: BdhAble / BdhCase rows, plus live: multi-seat boats with no driver and a driver-in-the-water
        //   claim (the state the ocean exit acts on) and their seated passengers.
        //   result  one line "boatdriverhandoff result (switch on|off): would 29152=, fixed 29150=, none 29151=, failed 29154=,
        //           orders 29155=, errors 29153=, dives 29156=" (also to ts3native.log for the queue's logRequire)
        public static object BoatDriverHandoffCheck(string what)
        {
            int[] c = PatchCounters();
            bool on = ShortcutOn("boatdriverhandoff");
            string counters = "would 29152=" + c[kBdhWould] + ", fixed 29150=" + c[kBdhFixed] + ", none 29151=" + c[kBdhNone]
                + ", failed 29154=" + c[kBdhFailed] + ", orders 29155=" + c[kBdhOrders] + ", errors 29153=" + c[kBdhErrors] + ", dives 29156=" + c[kBdhBack];
            if (what == "result")
            {
                string line = "boatdriverhandoff result (switch " + (on ? "on" : "off") + "): " + counters;
                DiagLine(line);
                return line;
            }
            if (what != "run") return "boatdriverhandoff <run|result>";
            bool rows = BdhAble(true, true, true, true, false, false) && !BdhAble(true, true, true, true, false, true)
                && !BdhAble(false, true, true, true, false, false) && !BdhAble(true, false, true, true, false, false)
                && !BdhAble(true, true, false, true, false, false) && !BdhAble(true, true, true, false, false, false)
                && !BdhAble(true, true, true, true, true, false)
                && BdhCase(true, true, true, true, false, 1) && !BdhCase(false, true, true, true, false, 1) && !BdhCase(true, false, true, true, false, 1)
                && !BdhCase(true, true, false, true, false, 1) && !BdhCase(true, true, true, false, false, 1) && !BdhCase(true, true, true, true, true, 1)
                && !BdhCase(true, true, true, true, false, 0);
            int boats = 0, claimed = 0, seated = 0;
            foreach (BoatMultipleOccupancy b in Sims3.Gameplay.Queries.GetObjects<BoatMultipleOccupancy>())
            {
                if (b == null || b.HasBeenDestroyed) continue;
                boats++;
                if (b.Driver != null || b.DriverInTheWaterSimId == 0) continue;
                claimed++;
                seated += b.Passengers.Length;
            }
            return "boatdriverhandoff check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; live: " + boats + " multi-seat boats, " + claimed
                + " driverless with a driver in the water, " + seated + " passengers in those; verdict: " + (rows ? "OK" : "UNEXPECTED") + "; " + counters;
        }
    }
}
