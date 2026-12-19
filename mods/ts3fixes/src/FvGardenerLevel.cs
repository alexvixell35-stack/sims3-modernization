using System;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Careers;
using Sims3.Store.Objects;

namespace Ts3Fixes
{
    // fvgardenerlevel (tuning kFvGardenerLevel, default off; docs/2187). EA bug fix, every Sim.
    //
    // FVShoppingRegister.SellConsignedItems [verified, decompiled]: when items sell, a self-employed Gardener gets
    // FruitVeggieStand.kSelfEmployedGardnerPurchaseBonus[level]. EA copies the career level into a local and clamps it to 9
    // (the array has 10 entries), then indexes with the unclamped career level. A level-10 Gardener (Highest_Level 10 in
    // SkillBasedCareers) throws IndexOutOfRangeException after the sold items were already taken off the consignment list:
    // no money is paid, the sold items are never destroyed, and the sale TNS has already shown the money.
    // Fix: for the length of EA's own SellConsignedItems, the bonus array is a copy with an 11th entry equal to entry 9,
    // so every level reads the entry EA's clamp picks (FvGardenerLevelCore). EA's array is put back afterwards; any other
    // array length is left to EA. Swaps only when the switch is on at load; switch off at run time: EA's own body only.
    // Counters: [11550] sales run with the padded array for a level-10+ Gardener (EA would throw), [11551] would (switch
    // off, same case), [11552] errors (EA's body ran unchanged). Check: FvGardenerLevelCheck; self-check
    // tools/selftest/fvgardenerlevel.
    public static partial class Fixes
    {
        static void ApplyFvGardenerLevel()
        {
            if (!Instantiator.kFvGardenerLevel) return;
            Patch(typeof(FVShoppingRegister), "SellConsignedItems", typeof(FgLevelHook), "SellHook", "SellOrig");
        }

        // Harness check (repro fvgardenerlevel-check): the array the fixed sale reads, against EA's live tuning.
        public static object FvGardenerLevelCheck(string what)
        {
            int[] c = PatchCounters();
            string counters = "fvgardenerlevel: padded 11550=" + c[11550] + ", would 11551=" + c[11551] + ", errors 11552=" + c[11552];
            if (what == "result") return counters;
            if (what != "run") return "fvgardenerlevel <run|result>";
            bool on = ShortcutOn("fvgardenerlevel");
            float[] ea = FruitVeggieStand.kSelfEmployedGardnerPurchaseBonus;
            float[] read = on ? (FvGardenerLevelCore.Padded(ea) ?? ea) : ea;
            bool ok = read != null && read.Length > 10;
            return "fvgardenerlevel check (switch " + (on ? "on" : "off") + "): EA array " + (ea == null ? "null" : ea.Length + " entries")
                + ", level 10 reads " + (ok ? read[10].ToString() : "past the end (EA throws)") + "; verdict: " + (ok ? "FIXED" : "BROKEN") + "; " + counters;
        }

        // A Gardener at a level past EA's clamp: the case where EA's index runs off the array.
        static bool FgPastClamp(SimDescription sd)
        {
            Sims3.Gameplay.Actors.Sim sim = sd != null ? sd.CreatedSim : null;
            SkillBasedCareer career = sim != null ? sim.OccupationAsSkillBasedCareer : null;
            return career != null && career.Guid == OccupationNames.Gardener && career.Level > FvGardenerLevelCore.kClampLevel;
        }

        public class FgLevelHook
        {
            public void SellHook(bool fromDailyAlarm, SimDescription simDescription)
            {
                float[] ea = null, padded = null;
                try
                {
                    if (!fromDailyAlarm && FgPastClamp(simDescription))
                    {
                        if (!ShortcutOn("fvgardenerlevel")) PatchCounters()[11551]++;
                        else
                        {
                            ea = FruitVeggieStand.kSelfEmployedGardnerPurchaseBonus;
                            padded = FvGardenerLevelCore.Padded(ea);
                            if (padded != null) { FruitVeggieStand.kSelfEmployedGardnerPurchaseBonus = padded; PatchCounters()[11550]++; }
                        }
                    }
                }
                catch (Exception) { PatchCounters()[11552]++; padded = null; }
                try { SellOrig(fromDailyAlarm, simDescription); }
                finally
                {
                    if (padded != null && FruitVeggieStand.kSelfEmployedGardnerPurchaseBonus == padded) FruitVeggieStand.kSelfEmployedGardnerPurchaseBonus = ea;
                }
            }
            public void SellOrig(bool fromDailyAlarm, SimDescription simDescription) { } // receives FVShoppingRegister.SellConsignedItems's original body
        }
    }
}
