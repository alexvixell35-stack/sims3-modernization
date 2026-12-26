using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;

namespace Ts3Fixes
{
    // petloverdraw / culturedraw harness check (docs/2907). Read-only: nothing in the world changes.
    public static partial class Fixes
    {
        // TraitCommodityRowsCheck run: decision rows of TcrAction and, per row, the dictionary master's commodity, whether EA's motive
        //   tuning exists and how many instantiated Sims hold the trait without its motive.
        //   result-pet / result-culture  one line "<switch> result (switch on|off): would N=, fixed N=, sims N=, errors N="
        //           (also to ts3native.log for the queue's logRequire)
        public static object TraitCommodityRowsCheck(string what)
        {
            int[] c = PatchCounters();
            if (what == "result-pet" || what == "result-culture")
            {
                bool pet = what == "result-pet";
                string sw = pet ? "petloverdraw" : "culturedraw";
                int b = pet ? kTcrPetRows : kTcrCulRows;
                string line = sw + " result (switch " + (ShortcutOn(sw) ? "on" : "off") + "): would " + (b + 2) + "=" + c[b + 2] + ", fixed " + b + "=" + c[b]
                    + ", sims " + (b + 1) + "=" + c[b + 1] + ", errors " + (b + 3) + "=" + c[b + 3];
                DiagLine(line);
                return line;
            }
            if (what != "run") return "traitcommodityrows <run|result-pet|result-culture>";
            CommodityKind k = CommodityKind.TraitCatPerson;
            bool rows = TcrAction(true, true, CommodityKind.None, k, false) == 1 && TcrAction(true, false, CommodityKind.None, k, false) == 0
                && TcrAction(true, true, k, k, true) == 0 && TcrAction(false, true, k, k, true) == -1 && TcrAction(false, true, k, k, false) == 0
                && TcrAction(false, true, CommodityKind.None, k, false) == 2;
            string live = "";
            foreach (TcrRow r in kTcrRows)
            {
                Trait m = TcrMaster(r.Trait);
                int missing = 0;
                foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                {
                    if (s == null || s.HasBeenDestroyed || s.TraitManager == null || s.Motives == null) continue;
                    if (s.TraitManager.HasElement(r.Trait) && !s.Motives.HasMotive(r.Kind)) missing++;
                }
                live += (live.Length > 0 ? "; " : "") + r.Trait + ": master " + (m == null ? "absent" : m.Commodity.ToString())
                    + ", tuning " + (MotiveTuning.GetTuning(r.Kind) != null) + ", Sims without the motive " + missing;
            }
            return "traitcommodityrows check (petloverdraw " + (ShortcutOn("petloverdraw") ? "on" : "off") + ", culturedraw " + (ShortcutOn("culturedraw") ? "on" : "off")
                + "): rows=" + rows + "; " + live;
        }
    }
}
