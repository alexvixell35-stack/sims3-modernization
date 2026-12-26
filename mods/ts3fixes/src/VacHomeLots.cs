using System;
using System.Collections.Generic;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.RealEstate;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // vachomelots (tuning kVacHomeLots, ON by default, same result with less work; docs/5902 section 2).
    //
    // [verified, decompiled RealEstateManager.GetPurchaseableLots] For each vacation lot for sale EA calls IsVacationLotOwned,
    // which builds a new list of the household's vacation homes in this world. The phone's and the computer's "buy vacation
    // home" Test runs the whole loop on every pie menu in a vacation or future world (TravelUtil.PurchaseLocationHomeInteractionTest).
    // Fix: EA's loop and tests, with the owned homes read once. Same lots, same order.
    //
    // Counters: [49023] would (switch off: owned lists EA built past the first), [49024] fixed (lists saved), [49025] errors
    // (EA's body ran).
    public static partial class Fixes
    {
        const int kVhlWould = 49023, kVhlFixed = 49024, kVhlErrors = 49025;

        static void ApplyVacHomeLots()
        {
            if (!ShortcutOn("vachomelots")) return;
            Patch(typeof(RealEstateManager), "GetPurchaseableLots", new Type[0], typeof(VhlHook), "LotsHook", "LotsOrig");
        }

        static bool VhlForSale(Lot lot)  // EA's tests, in EA's order
        {
            return !lot.IsWorldLot && lot.LotType == LotType.Residential && lot.Household == null && lot.ResidentialLotSubType == ResidentialLotSubType.kEP1_PlayerOwnable;
        }

        static List<Lot> VhlLots()
        {
            List<Lot> r = new List<Lot>();
            foreach (Lot lot in LotManager.AllLots) r.Add(lot);
            return r;
        }

        public class VhlHook
        {
            public static List<Lot> LotsHook()
            {
                int[] c = PatchCounters();
                try
                {
                    List<Lot> r = new List<Lot>();
                    List<PropertyData> owned = null;
                    int asked = 0;
                    List<Lot> lots = VhlLots();  // a copy and index loops: a hook may not hold an enumerator across a game call
                    for (int i = 0; i < lots.Count; i++)
                    {
                        Lot lot = lots[i];
                        if (!VhlForSale(lot)) continue;
                        if (asked++ == 0)
                        {
                            Household hh = Household.ActiveHousehold;
                            if (hh != null) owned = hh.RealEstateManager.GetAllVacationHomesInWorld(GameUtils.GetCurrentWorld());
                        }
                        bool mine = false;
                        if (owned != null) for (int k = 0; k < owned.Count; k++) if (owned[k].LotId == lot.LotId) { mine = true; break; }
                        if (!mine) r.Add(lot);
                    }
                    int saved = owned != null && asked > 1 ? asked - 1 : 0;
                    if (ShortcutOn("vachomelots")) { c[kVhlFixed] += saved; return r; }
                    c[kVhlWould] += saved;  // switch flipped off after load
                }
                catch (ResetException) { throw; }
                catch (Exception) { c[kVhlErrors]++; }
                return LotsOrig();
            }
            public static List<Lot> LotsOrig() { return null; }  // receives GetPurchaseableLots' body
        }

        // VacHomeLotsCheck run|result (read-only). result: one line, also logged.
        public static object VacHomeLotsCheck(string what)
        {
            int[] c = PatchCounters();
            if (what == "result")
            {
                string line = "vachomelots result (switch " + (ShortcutOn("vachomelots") ? "on" : "off") + "): would " + kVhlWould + "=" + c[kVhlWould]
                    + ", fixed " + kVhlFixed + "=" + c[kVhlFixed] + ", errors " + kVhlErrors + "=" + c[kVhlErrors];
                DiagLine(line);
                return line;
            }
            if (what != "run") return "vachomelots <run|result>";
            int swaps = EpSwapCount(typeof(VhlHook));
            return "vachomelots check: swaps=" + swaps + "/1; verdict: " + (swaps == 1 ? "OK" : "UNEXPECTED");
        }
    }
}
