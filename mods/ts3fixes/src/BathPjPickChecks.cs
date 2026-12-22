using System;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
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
            bool rows = BppWouldSleep(true, false, 1) && !BppWouldSleep(false, false, 1) && !BppWouldSleep(true, true, 1) && !BppWouldSleep(true, false, 0);
            return "bathpjpick check (switch " + (ShortcutOn("bathpjpick") ? "on" : "off") + ", hooks " + (sBppReady ? "in" : "not in") + "): rows=" + rows
                + "; verdict: " + (rows ? "OK" : "UNEXPECTED");
        }

        // Forced repro bathpjpick-force (reflect_call Ts3Fixes.Fixes.BathPjPickForce):
        //   setup   picks an instantiated NPC (child or older human, not selectable, not the active household) at home, outside his bed
        //           time, whose interaction queue holds no next interaction: the state after a shower in the afternoon.
        //   trigger EA's own Sim.GetOutfitForClothingChange(GettingOutOfBath), the query every shower, tub and sink makes on the way
        //           out. A pure query: nothing spins. Its FindBestAction is a Generic search (no yield). Asked twice: with Energy 30 (a
        //           third of the bar gone: he must not get pyjamas in the afternoon) and with Energy -70 (Sleepy: he must).
        //   read    "bathpjpick force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG"; BROKEN = EA's full autonomy search ran for
        //           the outfit pick (would up), FIXED = it was skipped (fixed up) and only the sleepy answer is pyjamas.
        static Sim sBpfSim;
        static int[] sBpfBase, sBpfAfter;
        static OutfitCategories sBpfCat, sBpfTiredCat;
        static long sBpfTicks;

        // EA's query with this Energy; the old value is put back at once (nothing yields in between)
        static OutfitCategories BpfAsk(float energy)
        {
            float old = sBpfSim.Motives.GetValue(CommodityKind.Energy);
            OutfitCategories cat;
            sBpfSim.Motives.SetValue(CommodityKind.Energy, energy);
            try { sBpfSim.GetOutfitForClothingChange(Sim.ClothesChangeReason.GettingOutOfBath, out cat); }
            finally { sBpfSim.Motives.SetValue(CommodityKind.Energy, old); }
            return cat;
        }

        static bool BpfCanSleepTired(Sim s)
        {
            if (!s.Motives.HasMotive(CommodityKind.Energy)) return false;
            float old = s.Motives.GetValue(CommodityKind.Energy);
            s.Motives.SetValue(CommodityKind.Energy, -70f);
            try { return BppPredict(s); }
            finally { s.Motives.SetValue(CommodityKind.Energy, old); }
        }

        public static string BathPjPickForce(string op)
        {
            if (op == "setup")
            {
                sBpfSim = null; sBpfAfter = null;
                foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                {
                    if (s == null || s.HasBeenDestroyed || !s.InWorld || s.IsSelectable || s.SimDescription == null || !s.SimDescription.IsHuman
                        || !s.SimDescription.ChildOrAbove || (s.Household != null && s.Household == Household.ActiveHousehold) || s.Autonomy == null
                        || s.LotCurrent == null || s.InteractionQueue == null || s.InteractionQueue.GetNextInteraction() != null
                        || s.LotCurrent != s.LotHome || s.IsTimeForBed || s.Motives == null || !BpfCanSleepTired(s)) continue;
                    sBpfSim = s; break;
                }
                if (sBpfSim == null) return "bathpjpick force: no NPC at home with an empty next slot, a bed and no bed time";
                if (!sBppReady) return "bathpjpick force: hooks not in (package built with kBathPjPick False)";
                return "bathpjpick force setup: " + sBpfSim.FullName + " (nothing queued next, lot " + (sBpfSim.LotCurrent.IsResidentialLot ? "residential" : "other") + ")";
            }
            if (sBpfSim == null) return "bathpjpick force: run op setup first";
            if (op == "trigger")
            {
                sBpfBase = (int[])PatchCounters().Clone();
                long t0 = DateTime.UtcNow.Ticks;
                sBpfCat = BpfAsk(30f);
                sBpfTicks = DateTime.UtcNow.Ticks - t0;
                sBpfTiredCat = BpfAsk(-70f);
                sBpfAfter = (int[])PatchCounters().Clone();
                return "bathpjpick force trigger: GettingOutOfBath answered " + sBpfCat + " (Energy 30), " + sBpfTiredCat + " (Energy -70)";
            }
            if (op != "read") return "bathpjpick force: op setup|trigger|read";
            if (sBpfAfter == null) return "bathpjpick force: run op trigger before read";
            int would = sBpfAfter[kBppWould] - sBpfBase[kBppWould], fixd = sBpfAfter[kBppNpc] - sBpfBase[kBppNpc] + sBpfAfter[kBppHh] - sBpfBase[kBppHh],
                err = sBpfAfter[kBppErrors] - sBpfBase[kBppErrors];
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 ? "BROKEN" : fixd > 0 && would == 0 && sBpfCat != OutfitCategories.Sleepwear && sBpfTiredCat == OutfitCategories.Sleepwear ? "FIXED" : "NOBUG";
            string line = "bathpjpick force (switch " + (ShortcutOn("bathpjpick") ? "on" : "off") + "): " + sBpfSim.FullName + ", GettingOutOfBath answered "
                + sBpfCat + " (Energy 30) in " + (sBpfTicks / 10) + " us, " + sBpfTiredCat + " (Energy -70); autonomy search ran " + would + ", skipped " + fixd + ", errors " + err + "; verdict: " + verdict;
            DiagLine(line);
            return line;
        }
    }
}
