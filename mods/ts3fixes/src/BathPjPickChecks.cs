using System;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.SimIFace.CAS;

namespace Ts3Fixes
{
    // bathpjpick harness check and forced repro (docs/4201).
    public static partial class Fixes
    {
        // BathPjPickCheck run: pure rows of the sleep predictor; result: one counter line (also to ts3native.log).
        //   "bathpjpick result (switch on|off): would 38813=, fixed 38810=, fixed hh 38811=, errors 38812=, pyjamas 38814="
        public static object BathPjPickCheck(string what)
        {
            int[] c = PatchCounters();
            if (what == "result")
            {
                string line = "bathpjpick result (switch " + (ShortcutOn("bathpjpick") ? "on" : "off") + "): would 38813=" + c[kBppWould]
                    + ", fixed 38810=" + c[kBppNpc] + ", fixed hh 38811=" + c[kBppHh] + ", errors 38812=" + c[kBppErrors] + ", pyjamas 38814=" + c[kBppSleep];
                DiagLine(line);
                return line;
            }
            if (what != "run") return "bathpjpick <run|result>";
            bool rows = BppWouldSleep(true, true, 50f, -60f, true) && BppWouldSleep(false, true, -60f, -60f, true) && BppWouldSleep(false, true, -90f, -60f, true)
                && !BppWouldSleep(false, true, -59f, -60f, true) && !BppWouldSleep(true, true, -90f, -60f, false) && !BppWouldSleep(false, false, 0f, -60f, true);
            return "bathpjpick check (switch " + (ShortcutOn("bathpjpick") ? "on" : "off") + ", hooks " + (sBppReady ? "in" : "not in") + "): rows=" + rows
                + "; verdict: " + (rows ? "OK" : "UNEXPECTED");
        }

        // Forced repro bathpjpick-force (reflect_call Ts3Fixes.Fixes.BathPjPickForce):
        //   setup   picks an instantiated NPC (child or older human, not selectable, not the active household) whose interaction
        //           queue holds no next interaction, the state after a shower with nothing queued.
        //   trigger EA's own Sim.GetOutfitForClothingChange(GettingOutOfBath), the query every shower, tub and sink makes on the way
        //           out. A pure query: nothing spins. Its FindBestAction is a Generic search (no yield). Counters around this one call.
        //   read    "bathpjpick force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG"; BROKEN = EA's full autonomy search ran for
        //           the outfit pick (would up), FIXED = it was skipped (fixed up).
        static Sim sBpfSim;
        static int[] sBpfBase, sBpfAfter;
        static OutfitCategories sBpfCat;
        static long sBpfTicks;

        public static string BathPjPickForce(string op)
        {
            if (op == "setup")
            {
                sBpfSim = null; sBpfAfter = null;
                foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                {
                    if (s == null || s.HasBeenDestroyed || !s.InWorld || s.IsSelectable || s.SimDescription == null || !s.SimDescription.IsHuman
                        || !s.SimDescription.ChildOrAbove || (s.Household != null && s.Household == Household.ActiveHousehold) || s.Autonomy == null
                        || s.LotCurrent == null || s.InteractionQueue == null || s.InteractionQueue.GetNextInteraction() != null) continue;
                    sBpfSim = s; break;
                }
                if (sBpfSim == null) return "bathpjpick force: no instantiated NPC Sim with an empty next slot";
                if (!sBppReady) return "bathpjpick force: hooks not in (package built with kBathPjPick False)";
                return "bathpjpick force setup: " + sBpfSim.FullName + " (nothing queued next, lot " + (sBpfSim.LotCurrent.IsResidentialLot ? "residential" : "other") + ")";
            }
            if (sBpfSim == null) return "bathpjpick force: run op setup first";
            if (op == "trigger")
            {
                sBpfBase = (int[])PatchCounters().Clone();
                long t0 = DateTime.UtcNow.Ticks;
                OutfitCategories cat;
                sBpfSim.GetOutfitForClothingChange(Sim.ClothesChangeReason.GettingOutOfBath, out cat);
                sBpfTicks = DateTime.UtcNow.Ticks - t0;
                sBpfAfter = (int[])PatchCounters().Clone();
                sBpfCat = cat;
                return "bathpjpick force trigger: GettingOutOfBath answered " + cat;
            }
            if (op != "read") return "bathpjpick force: op setup|trigger|read";
            if (sBpfAfter == null) return "bathpjpick force: run op trigger before read";
            int would = sBpfAfter[kBppWould] - sBpfBase[kBppWould], fixd = sBpfAfter[kBppNpc] - sBpfBase[kBppNpc] + sBpfAfter[kBppHh] - sBpfBase[kBppHh],
                err = sBpfAfter[kBppErrors] - sBpfBase[kBppErrors];
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 ? "BROKEN" : fixd > 0 && would == 0 ? "FIXED" : "NOBUG";
            string line = "bathpjpick force (switch " + (ShortcutOn("bathpjpick") ? "on" : "off") + "): " + sBpfSim.FullName + ", GettingOutOfBath answered "
                + sBpfCat + " in " + (sBpfTicks / 10) + " us; autonomy search ran " + would + ", skipped " + fixd + ", errors " + err + "; verdict: " + verdict;
            DiagLine(line);
            return line;
        }
    }
}
