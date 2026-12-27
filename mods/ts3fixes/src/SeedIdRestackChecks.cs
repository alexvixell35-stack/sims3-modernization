using System.Collections.Generic;
using Sims3.Gameplay;
using Sims3.Gameplay.Actors;

namespace Ts3Fixes
{
    // seedidrestack harness check (docs/2174). Read-only: nothing in the world changes.
    public static partial class Fixes
    {
        // SeedIdRestackCheck run: plan rows (a stack that holds together is left; mixed + off = would; mixed + an item in
        //   use = left alone; mixed + on = restack) and a live count of mixed seed stacks in Sims' inventories right now
        //   (state left by an earlier Identify Seeds; the hook repairs a Sim's stacks at its next Identify).
        //   result  one line "seedidrestack result (switch on|off): would 28784=, fixed 28785=, items 28786=, errors 28787=,
        //           in use 28788=" (also to ts3native.log for the queue's logRequire)
        public static object SeedIdRestackCheck(string what)
        {
            int[] c = PatchCounters();
            bool on = ShortcutOn("seedidrestack");
            string counters = "would 28784=" + c[28784] + ", fixed 28785=" + c[28785] + ", items 28786=" + c[28786] + ", errors 28787=" + c[28787]
                + ", in use 28788=" + c[28788];
            if (what == "result")
            {
                string line = "seedidrestack result (switch " + (on ? "on" : "off") + "): " + counters;
                DiagLine(line);
                return line;
            }
            if (what != "run") return "seedidrestack <run|result>";
            bool rows = SirPlan(false, false, true) == 0 && SirPlan(false, true, false) == 0 && SirPlan(true, false, false) == 1
                && SirPlan(true, true, false) == 1 && SirPlan(true, true, true) == 2 && SirPlan(true, false, true) == 3
                && !SirMixed(null) && !SirMixed(new InventoryStack());
            int sims = 0, mixed = 0;
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
            {
                if (s == null || s.HasBeenDestroyed || s.Inventory == null || s.Inventory.InventoryItems == null) continue;
                sims++;
                foreach (KeyValuePair<uint, InventoryStack> e in s.Inventory.InventoryItems) if (SirMixed(e.Value)) mixed++;
            }
            string verdict = !rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN";
            return "seedidrestack check (switch " + (on ? "on" : "off") + ", hook " + (sSirIdentify != null ? "target found" : "target MISSING") + "): rows=" + rows
                + "; live: " + sims + " Sims, " + mixed + " mixed seed stacks; verdict: " + verdict + "; " + counters;
        }
    }
}
