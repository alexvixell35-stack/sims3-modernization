using System;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.SimIFace.CAS;

namespace Ts3Fixes
{
    // transformbakeonce harness check and forced repro (docs/4203).
    public static partial class Fixes
    {
        // TransformBakeOnceCheck run: pure rows of the skip rule; result: one counter line (also to ts3native.log).
        //   "transformbakeonce result (switch on|off): would 38823=, fixed 38820=, fixed hh 38821=, errors 38822="
        public static object TransformBakeOnceCheck(string what)
        {
            int[] c = PatchCounters();
            if (what == "result")
            {
                string line = "transformbakeonce result (switch " + (ShortcutOn("transformbakeonce") ? "on" : "off") + "): would 38823=" + c[kTboWould]
                    + ", fixed 38820=" + c[kTboNpc] + ", fixed hh 38821=" + c[kTboHh] + ", errors 38822=" + c[kTboErrors];
                DiagLine(line);
                return line;
            }
            if (what != "run") return "transformbakeonce <run|result>";
            bool rows = TboSkip(true, true, true, true) && !TboSkip(false, true, true, true) && !TboSkip(true, false, true, true)
                && !TboSkip(true, true, false, true) && !TboSkip(true, true, true, false);
            return "transformbakeonce check (switch " + (ShortcutOn("transformbakeonce") ? "on" : "off") + ", hooks " + (sTboReady ? "in" : "not in")
                + ", marked " + sTboSpin.Count + "): rows=" + rows + "; verdict: " + (rows ? "OK" : "UNEXPECTED");
        }

        // Forced repro transformbakeonce-force (reflect_call Ts3Fixes.Fixes.TransformBakeOnceForce):
        //   setup   picks an instantiated NPC (child or older human, not selectable, not the active household) and gives it EA's
        //           Greenified transformation buff (BuffManager.AddElement), so BuffManager.TransformBuffInst is set.
        //   trigger the category pick of a spin by reason, as Sim.SwitchToOutfitWithSpin(reason) makes it: the Sim is marked as inside
        //           that spin (the same mark the overload's hook sets) and EA's own Sim.GetCategoryAndIndexToUse(Force, Everyday)
        //           runs; it bakes the transform outfit in EA. Synchronous (no spin, no animation); counters around this one call.
        //   read    "transformbakeonce force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG"; BROKEN = the extra bake ran (would up),
        //           FIXED = skipped (fixed up).
        //   undo    removes the buff setup added.
        static Sim sTbfSim;
        static bool sTbfAdded;
        static int[] sTbfBase, sTbfAfter;

        public static string TransformBakeOnceForce(string op)
        {
            if (op == "undo")
            {
                bool had = sTbfAdded;
                if (sTbfAdded && sTbfSim != null && !sTbfSim.HasBeenDestroyed && sTbfSim.BuffManager != null) sTbfSim.BuffManager.RemoveElement(BuffNames.Greenified);
                sTbfAdded = false;
                return "transformbakeonce force undo: " + (had ? "buff removed" : "nothing to remove");
            }
            if (op == "setup")
            {
                TransformBakeOnceForce("undo");
                sTbfSim = null; sTbfAfter = null;
                if (!sTboReady) return "transformbakeonce force: hooks not in (package built with kTransformBakeOnce False)";
                foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                {
                    if (s == null || s.HasBeenDestroyed || !s.InWorld || s.IsSelectable || s.SimDescription == null || !s.SimDescription.IsHuman
                        || !s.SimDescription.ChildOrAbove || (s.Household != null && s.Household == Household.ActiveHousehold) || s.BuffManager == null
                        || s.SimDescription.GetOutfitCount(OutfitCategories.Everyday) <= 0) continue;
                    sTbfSim = s; break;
                }
                if (sTbfSim == null) return "transformbakeonce force: no instantiated NPC Sim";
                if (sTbfSim.BuffManager.TransformBuffInst == null) { sTbfSim.BuffManager.AddElement(BuffNames.Greenified, Origin.None); sTbfAdded = true; }
                return "transformbakeonce force setup: " + sTbfSim.FullName + " transformed " + (sTbfSim.BuffManager.TransformBuffInst != null ? "yes" : "no")
                    + (sTbfAdded ? " (Greenified added)" : "");
            }
            if (sTbfSim == null) return "transformbakeonce force: run op setup first";
            if (op == "trigger")
            {
                sTbfBase = (int[])PatchCounters().Clone();
                OutfitCategories cat = OutfitCategories.Everyday;
                int index;
                TboEnter(sTbfSim);
                try { sTbfSim.GetCategoryAndIndexToUse(Sim.ClothesChangeReason.Force, ref cat, out index); }
                finally { TboLeave(sTbfSim); }
                sTbfAfter = (int[])PatchCounters().Clone();
                return "transformbakeonce force trigger: category pick " + cat + " " + index;
            }
            if (op != "read") return "transformbakeonce force: op setup|trigger|read|undo";
            if (sTbfAfter == null) return "transformbakeonce force: run op trigger before read";
            int would = sTbfAfter[kTboWould] - sTbfBase[kTboWould], fixd = sTbfAfter[kTboNpc] - sTbfBase[kTboNpc] + sTbfAfter[kTboHh] - sTbfBase[kTboHh],
                err = sTbfAfter[kTboErrors] - sTbfBase[kTboErrors];
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 ? "BROKEN" : fixd > 0 && would == 0 ? "FIXED" : "NOBUG";
            string line = "transformbakeonce force (switch " + (ShortcutOn("transformbakeonce") ? "on" : "off") + "): " + sTbfSim.FullName
                + ", category pick inside a spin by reason; extra bakes ran " + would + ", skipped " + fixd + ", errors " + err + "; verdict: " + verdict;
            DiagLine(line);
            return line;
        }
    }
}
