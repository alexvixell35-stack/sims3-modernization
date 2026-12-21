using Sims3.Gameplay.Objects.Vehicles;

namespace Ts3Fixes
{
    // npccarownerlot harness check (docs/2527). Read-only: nothing in the world changes.
    public static partial class Fixes
    {
        // NpcCarOwnerLotCheck run: the park rule (NPC driver, vehicle left in the world, owner lot not home) and the load rule
        //   (generated car, community space, not in use, owner lot not home: repair when its home has an NPC household, else
        //   kept); live: NPC-generated cars in community spaces whose owner lot is not their LotHome (the leak), right now.
        //   result  counters 14110 would, 13340 fixed (car park), 13344 errors, 13341-13343; also written to ts3native.log
        public static object NpcCarOwnerLotCheck(string what)
        {
            int[] c = PatchCounters();
            string counters = "npccarownerlot: would 14110=" + c[kNcoWould] + ", car park 13340=" + c[13340] + ", bike park 13341=" + c[13341] + ", repaired 13342=" + c[13342]
                + ", stranded 13343=" + c[13343] + ", errors 13344=" + c[13344];
            if (what == "result")
            {
                string line = "npccarownerlot result (switch " + (ShortcutOn("npccarownerlot") ? "on" : "off") + "): would " + kNcoWould + "=" + c[kNcoWould]
                    + ", fixed " + kNcoCar + "=" + c[kNcoCar] + ", errors " + kNcoErrors + "=" + c[kNcoErrors] + ", bike " + kNcoBike + "=" + c[kNcoBike]
                    + ", repaired " + kNcoRepaired + "=" + c[kNcoRepaired] + ", stranded " + kNcoStranded + "=" + c[kNcoStranded];
                DiagLine(line);
                return line;
            }
            if (what != "run") return "npccarownerlot <run|result>";
            bool on = ShortcutOn("npccarownerlot");
            bool rows = NcoShouldSet(true, true, false, false, false) && !NcoShouldSet(true, false, false, false, false)
                && !NcoShouldSet(true, true, true, false, false) && !NcoShouldSet(false, true, false, false, false) && !NcoShouldSet(true, true, false, false, true)
                && NcoLoadAction(true, true, false, false, true) == 1 && NcoLoadAction(true, true, false, false, false) == 2
                && NcoLoadAction(false, true, false, false, true) == 0 && NcoLoadAction(true, false, false, false, true) == 0
                && NcoLoadAction(true, true, true, false, true) == 0 && NcoLoadAction(true, true, false, true, true) == 0;
            int parked = 0, leaked = 0;
            foreach (ParkingSpace ps in Sims3.Gameplay.Queries.GetObjects<ParkingSpace>())
            {
                CarOwnable car = ps != null ? ps.GetParkedVehicle() as CarOwnable : null;
                if (car == null || car.HasBeenDestroyed || !car.GeneratedOwnableForNpc || ps.LotCurrent == null || !ps.LotCurrent.IsCommunityLot) continue;
                parked++;
                if (car.GetOwnerLot() != car.LotHome) leaked++;
            }
            string verdict = !rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN";
            return "npccarownerlot check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; live: " + parked + " NPC cars in community spaces, "
                + leaked + " owned by another lot than their home; verdict: " + verdict + "; " + counters;
        }
    }
}
