using System;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.CAS;

namespace Ts3Fixes
{
    // outfitofflotstale harness check and forced repro (docs/4200).
    public static partial class Fixes
    {
        // OutfitOffLotStaleCheck run: pure rows of the staleness rule; result: one counter line (also to ts3native.log).
        //   "outfitofflotstale result (switch on|off): would 38803=, fixed 38800=, fixed hh 38801=, errors 38802=, visit 38804="
        public static object OutfitOffLotStaleCheck(string what)
        {
            int[] c = PatchCounters();
            if (what == "result")
            {
                string line = "outfitofflotstale result (switch " + (ShortcutOn("outfitofflotstale") ? "on" : "off") + "): would 38803=" + c[kOlsWould]
                    + ", fixed 38800=" + c[kOlsNpc] + ", fixed hh 38801=" + c[kOlsHh] + ", errors 38802=" + c[kOlsErrors] + ", visit 38804=" + c[kOlsVisit];
                DiagLine(line);
                return line;
            }
            if (what != "run") return "outfitofflotstale <run|result>";
            OutfitCategories v;
            float w = kOlsWindowMinutes;
            bool rows = !OlsStale(0f, w, w) && OlsStale(0f, w + 1f, w)
                && OlsSeen(true, 10f, OutfitCategories.Career, OutfitCategories.Career, 500f, w, out v) == 10f            // same value keeps its time
                && OlsSeen(true, 10f, OutfitCategories.None, OutfitCategories.Career, 60f, w, out v) == 10f               // stamped setter
                && OlsSeen(true, 10f, OutfitCategories.None, OutfitCategories.Career, 500f, w, out v) == 500f             // old stamp: first seen now
                && OlsSeen(false, 0f, OutfitCategories.None, OutfitCategories.Formalwear, 77f, w, out v) == 77f && v == OutfitCategories.Formalwear
                && OlsSeen(true, 10f, OutfitCategories.Career, OutfitCategories.Formalwear, 90f, w, out v) == 90f;        // another value: first seen now
            return "outfitofflotstale check (switch " + (ShortcutOn("outfitofflotstale") ? "on" : "off") + ", hook " + (sOlsReady ? "in" : "not in")
                + ", window " + w + " min): rows=" + rows + "; tracked " + sOls.Count + "; verdict: " + (!rows ? "UNEXPECTED" : "OK");
        }

        // Forced repro outfitofflotstale-force (reflect_call Ts3Fixes.Fixes.OutfitOffLotStaleForce):
        //   setup   picks an instantiated NPC (child or older human, not selectable, not the active household), stores Career in its
        //           OutfitCategoryToUseForRoutingOffLot the way EA's seated-Sim setters do, and dates it 3 windows back (a trip that
        //           never walked off a lot, e.g. a carpool teleport 6 sim-hours ago). The Sim's outfit is not changed.
        //   trigger EA's own reader: Sim.GetOutfitForClothingChange(GoingOffLot), the query CheckForClothingChangesBeforeRouting makes
        //           when the Sim walks off its lot. A pure query: nothing spins. Counters are taken around this one call.
        //   read    "outfitofflotstale force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG"; BROKEN = the stale value reached EA's
        //           branch (would up), FIXED = the stale value was cleared before EA's branch read it (fixed up, answer not from it).
        static Sim sOlfSim;
        static int[] sOlfBase, sOlfAfter;
        static OutfitCategories sOlfCat = OutfitCategories.None, sOlfLeft = OutfitCategories.None;

        public static string OutfitOffLotStaleForce(string op)
        {
            if (op == "setup")
            {
                sOlfSim = null; sOlfAfter = null;
                foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                {
                    if (s == null || s.HasBeenDestroyed || !s.InWorld || s.IsSelectable || s.SimDescription == null || !s.SimDescription.IsHuman
                        || !s.SimDescription.ChildOrAbove || (s.Household != null && s.Household == Household.ActiveHousehold) || s.LotCurrent == null) continue;
                    sOlfSim = s; break;
                }
                if (sOlfSim == null) return "outfitofflotstale force: no instantiated NPC Sim";
                if (!sOlsReady) return "outfitofflotstale force: hook not in (package built with kOutfitOffLotStale False)";
                sOlfSim.OutfitCategoryToUseForRoutingOffLot = OutfitCategories.Career;
                OlsRec r = new OlsRec();
                r.T = SimClock.ElapsedTime(TimeUnit.Minutes) - 3f * kOlsWindowMinutes; r.V = OutfitCategories.Career;
                sOls[sOlfSim.ObjectId.Value] = r;
                return "outfitofflotstale force setup: " + sOlfSim.FullName + " holds a Career off-lot value " + (3f * kOlsWindowMinutes) + " sim-minutes old";
            }
            if (sOlfSim == null) return "outfitofflotstale force: run op setup first";
            if (op == "trigger")
            {
                sOlfBase = (int[])PatchCounters().Clone();
                OutfitCategories cat;
                sOlfSim.GetOutfitForClothingChange(Sim.ClothesChangeReason.GoingOffLot, out cat);
                sOlfAfter = (int[])PatchCounters().Clone();
                sOlfCat = cat;
                sOlfLeft = sOlfSim.OutfitCategoryToUseForRoutingOffLot;
                sOlfSim.OutfitCategoryToUseForRoutingOffLot = OutfitCategories.None;  // leave the Sim as it was
                return "outfitofflotstale force trigger: GoingOffLot answered " + cat;
            }
            if (op != "read") return "outfitofflotstale force: op setup|trigger|read";
            if (sOlfAfter == null) return "outfitofflotstale force: run op trigger before read";
            int would = sOlfAfter[kOlsWould] - sOlfBase[kOlsWould], fixd = sOlfAfter[kOlsNpc] - sOlfBase[kOlsNpc] + sOlfAfter[kOlsHh] - sOlfBase[kOlsHh],
                err = sOlfAfter[kOlsErrors] - sOlfBase[kOlsErrors];
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 ? "BROKEN"
                : fixd > 0 && would == 0 && sOlfLeft == OutfitCategories.None ? "FIXED" : "NOBUG";
            string line = "outfitofflotstale force (switch " + (ShortcutOn("outfitofflotstale") ? "on" : "off") + "): " + sOlfSim.FullName
                + ", stale Career value; GoingOffLot answered " + sOlfCat + "; stale used " + would + ", cleared " + fixd + ", errors " + err + "; verdict: " + verdict;
            DiagLine(line);
            return line;
        }
    }
}
