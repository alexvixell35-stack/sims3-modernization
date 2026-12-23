using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Objects.Decorations;
using Sims3.Gameplay.Objects.Environment;
using Sims3.Gameplay.Objects.TombObjects;
using Sims3.Gameplay.Objects.Toys;

namespace Ts3Fixes
{
    // containergiveback harness check (docs/2185). Read-only: nothing in the world changes.
    public static partial class Fixes
    {
        // ContainerGiveBackCheck run: the decision rows (which container kinds give back what; only in buy mode, on an owned
        //   lot, with a family inventory and items), and live: covered containers on the active household's home lot and
        //   the items a buy-mode sell would give back now.
        //   result  one line "containergiveback result (switch on|off): would 28824=, fixed 28825=, items 28826=, errors 28827="
        //           (also to ts3native.log for the queue's logRequire)
        public static object ContainerGiveBackCheck(string what)
        {
            int[] c = PatchCounters();
            bool on = ShortcutOn("containergiveback");
            string counters = "would 28824=" + c[kCgbWould] + ", fixed 28825=" + c[kCgbFixed] + ", items 28826=" + c[kCgbItems] + ", errors 28827=" + c[kCgbErrors];
            if (what == "result")
            {
                string line = "containergiveback result (switch " + (on ? "on" : "off") + "): " + counters;
                DiagLine(line);
                return line;
            }
            if (what != "run") return "containergiveback <run|result>";
            bool rows = CgbWhat(true, false, false, false, false, false, false) == kCgbAll && CgbWhat(true, true, false, false, false, false, false) == kCgbNone
                && CgbWhat(false, false, true, false, false, false, false) == kCgbAll && CgbWhat(false, false, true, true, false, false, false) == kCgbNone
                && CgbWhat(false, false, false, false, true, false, false) == kCgbAll && CgbWhat(false, false, false, false, false, true, false) == kCgbCrafted
                && CgbWhat(false, false, false, false, false, false, false) == kCgbNone
                && CgbWhat(false, false, false, false, false, false, true) == kCgbAll
                && CgbApplies(true, true, true, kCgbAll, 1) && !CgbApplies(false, true, true, kCgbAll, 1) && !CgbApplies(true, false, true, kCgbAll, 1)
                && !CgbApplies(true, true, false, kCgbAll, 1) && !CgbApplies(true, true, true, kCgbNone, 1) && !CgbApplies(true, true, true, kCgbCrafted, 0);
            int containers = 0, items = 0;
            Household h = Household.ActiveHousehold;
            if (h != null && h.LotHome != null)
                foreach (GameObject o in h.LotHome.GetObjects<GameObject>())
                {
                    if (o == null || o.HasBeenDestroyed || o.Inventory == null) continue;
                    if (!(o is TreasureChest) && !(o is NectarRack) && !(o is InsectTerrariumDisplayCabinet) && !(o is ToyBox) && !(o is Sandbox)) continue;
                    int w = CgbWhatFor(o);
                    if (w == kCgbNone) continue;
                    containers++;
                    items += CgbItemCount(o.Inventory, w);
                }
            string verdict = !rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN";
            return "containergiveback check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; live: " + containers + " covered containers on the home lot, "
                + items + " stored items a buy-mode sell would give back; verdict: " + verdict + "; " + counters;
        }
    }
}
