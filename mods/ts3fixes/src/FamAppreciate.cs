using System;
using System.Collections.Generic;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Objects.FoodObjects;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // famappreciate (tuning kFamAppreciate, default OFF by user decision: performance, economy unchanged; docs/5104). The daily
    // value change skips the family inventory.
    //
    // [verified, decompiled GameObject.AppreciationDepreciationCallback] the global midnight alarm (InitAppreciationDepreciation)
    // updates, for the active household only: every object on the home lot (AppreciateDepreciateDailyUpdate) and each Sim's own
    // inventory (Inventory.AppreciateDepreciateInventoryItems). The only object that passes the update on to its own inventory
    // is NectarRack (its override calls AppreciateDepreciateInventoryItems). The family inventory is never visited, so
    // paintings, sculptures, nectar, relics, gems and alchemy items change value in a Sim's pocket but stay frozen in the
    // family inventory.
    // With the switch on: after EA's pass, the active household's family inventory gets the same EA call, under EA's own
    // conditions (active Sim with a home lot). Per-item rules and tuning are EA's (Ingredient, MinorPet, Terrarium keep their
    // empty overrides). Bookshelves, toy boxes, display cases and other object inventories stay as EA left them.
    //
    // Counters: [44240] daily passes that updated the family inventory, [44241] would (switch on in the tuning, off at run
    // time: EA's pass skipped it), [44242] errors, [44243] family-inventory items updated.
    // Check: FamAppreciateCheck (run | result | force).
    public static partial class Fixes
    {
        const int kFapFixed = 44240, kFapWould = 44241, kFapErrors = 44242, kFapItems = 44243;

        static void ApplyFamAppreciate()
        {
            if (!ShortcutOn("famappreciate")) return;
            Patch(typeof(GameObject), "AppreciationDepreciationCallback", null, typeof(FapHook), "CbHook", "CbOrig");
        }

        // Pure: does the daily pass reach the family inventory? EA: no.
        internal static bool FapReaches(bool on, bool hasActive, bool hasHome) { return on && hasActive && hasHome; }

        // The family-inventory part, after EA's pass. Returns the items updated (-1: EA's own conditions not met).
        static int FapFamily(bool on, int[] c)
        {
            Sim a = Sim.ActiveActor;
            bool ok = a != null && a.LotHome != null && a.Household != null && a.Household.SharedFamilyInventory != null && a.Household.SharedFamilyInventory.Inventory != null;
            if (!ok) return -1;
            if (!FapReaches(on, true, true)) { c[kFapWould]++; return 0; }
            Inventory inv = a.Household.SharedFamilyInventory.Inventory;
            int n = inv.AmountIn<GameObject>();
            inv.AppreciateDepreciateInventoryItems();
            c[kFapFixed]++;
            c[kFapItems] += n;
            return n;
        }

        public class FapHook
        {
            public static void CbHook()
            {
                CbOrig();
                int[] c = PatchCounters();
                try { FapFamily(ShortcutOn("famappreciate"), c); }
                catch (ResetException) { throw; }
                catch (Exception) { c[kFapErrors]++; }
            }
            public static void CbOrig() { } // GameObject.AppreciationDepreciationCallback
        }

        // FamAppreciateCheck run     pure rows
        //                    force   the family-inventory part of one daily pass (not EA's whole pass, so the lot is not
        //                            depreciated an extra day): off = skipped as EA does, on = EA's AppreciateDepreciateInventoryItems
        //                            on the active household's family inventory; the value of one item that changes with the
        //                            base rule is read before and after.
        //                            "famappreciate force (switch on|off): ...; verdict: BROKEN|FIXED|NOBUG"
        //                    result  "famappreciate result (switch on|off): would 44241=<n>, fixed 44240=<n>, items 44243=<n>, errors 44242=<n>"
        public static object FamAppreciateCheck(string what)
        {
            int[] c = PatchCounters();
            bool on = ShortcutOn("famappreciate");
            string sw = "(switch " + (on ? "on" : "off") + ")";
            if (what == "result")
            {
                string line = "famappreciate result " + sw + ": would 44241=" + c[kFapWould] + ", fixed 44240=" + c[kFapFixed] + ", items 44243=" + c[kFapItems]
                    + ", errors 44242=" + c[kFapErrors];
                DiagLine(line);
                return line;
            }
            if (what == "run")
            {
                bool rows = !FapReaches(false, true, true) && FapReaches(true, true, true) && !FapReaches(true, false, true) && !FapReaches(true, true, false);
                return "famappreciate check " + sw + ": rows=" + rows + "; verdict: " + (rows ? "OK" : "UNEXPECTED");
            }
            if (what != "force") return "famappreciate <run|result|force>";
            Sim a = Sim.ActiveActor;
            if (a == null || a.LotHome == null || a.Household == null) return "famappreciate force " + sw + ": no active Sim with a home lot; verdict: NOBUG";
            GameObject probe = null;
            foreach (GameObject g in a.Household.SharedFamilyInventory.Inventory.FindAll<GameObject>(false))
                if (g != null && !(g is Ingredient) && !(g is MinorPet) && g.Cost > 0) { probe = g; break; }
            int v0 = probe != null ? probe.Value : 0;
            int f0 = c[kFapFixed], w0 = c[kFapWould], e0 = c[kFapErrors];
            int n = -1;
            try { n = FapFamily(on, c); }
            catch (ResetException) { throw; }
            catch (Exception) { c[kFapErrors]++; }
            int fixd = c[kFapFixed] - f0, would = c[kFapWould] - w0, err = c[kFapErrors] - e0;
            string verdict = err > 0 || n < 0 ? "NOBUG" : on ? (fixd > 0 && would == 0 ? "FIXED" : "NOBUG") : (would > 0 && fixd == 0 ? "BROKEN" : "NOBUG");
            string line2 = "famappreciate force " + sw + ": " + a.Household.Name + " family inventory, " + n + " items updated, probe "
                + (probe != null ? probe.GetType().Name + " value " + v0 + " -> " + probe.Value : "none") + "; would +" + would + ", fixed +" + fixd + ", errors +" + err + "; verdict: " + verdict;
            DiagLine(line2);
            return line2;
        }
    }
}
