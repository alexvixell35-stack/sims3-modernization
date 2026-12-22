using System;
using System.Collections.Generic;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Skills;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // nectarcredit (tuning kNectarCredit, ON by default, a logic improvement over an EA shortcut; docs/4814). A sold nectar
    // bottle counts for its maker's Nectar Maker career, as an invention counts for its inventor, instead of for every
    // nectar maker in the seller's household.
    //
    // [verified, decompiled GameObject.NotifySellBase(Sim, int)] For an INectarBottle EA calls the seller's
    // NectarSkill.SellNectarBottle (sale stats), then loops seller.Household.Sims and calls
    // NectarSkill.UpdateXpForEarningMoney(value) for each one with the skill. Skill.UpdateXpForEarningMoney feeds the Sim's
    // skill-based career (UpdateXpForEarningMoneyFromSkill: money earned and career XP). So each household nectar maker gets
    // the full sale, a bottle the household bought counts too, and the maker of a bottle sold by someone else gets nothing.
    // The branch is a copy of the gardening branch above it (harvestables have no grower); the sibling branches use the maker:
    // inventions -> Inventor, sculptures (SoldFor) -> the sculptor, paintings and photos -> Artist. NectarBottle keeps its
    // maker (INectarBottle.Creator).
    // Fix: for a bottle with a valid Creator, only the Creator's NectarSkill gets UpdateXpForEarningMoney (the invention rule);
    // a bottle with no valid Creator keeps EA's household loop. EA's body runs for every sale; while it runs for such a bottle, its
    // credit calls to a NectarSkill are held back, and the maker gets the one credit after it. So nothing here copies EA's method,
    // and other hooks on it (salecredit, #1632, changes the seller) work inside or around this one, whichever is installed first.
    //
    // Counters: [42540] would: switch off, a bottle sale whose credited Sims differ from its maker (and the pure probe, off),
    // [42541] fixed: sales credited to the maker (and the pure probe, on), [42542] errors.
    // Check: NectarCreditChecks.cs.
    public static partial class Fixes
    {
        const int kNbcWould = 42540, kNbcFixed = 42541, kNbcErrors = 42542;
        static SimDescription sNbcMaker;  // the maker of the bottle whose sale runs now: EA's household credits are held back
        static bool sNbcReady;            // both hooks are in

        static void ApplyNectarCredit()
        {
            if (!ShortcutOn("nectarcredit")) return;
            bool a = Patch(typeof(GameObject), "NotifySellBase", new Type[] { typeof(Sim), typeof(int) }, typeof(NbcHook), "SellHook", "SellOrig");
            if (a) a = Patch(typeof(Skill), "UpdateXpForEarningMoney", new Type[] { typeof(int) }, typeof(NbcXpHook), "XpHook", "XpOrig");
            sNbcReady = a;
            AppliedLog().Add("tuned: kNectarCredit on: GameObject.NotifySellBase(Sim, int), Skill.UpdateXpForEarningMoney " + (a ? "patched" : "MISSING"));
        }

        // Pure (live hook, probe): who gets the sale's career credit. EA: every household Sim with the skill. Fixed: the maker,
        // if it has the skill; EA's set when there is no valid maker.
        internal static List<SimDescription> NbcCredited(List<SimDescription> household, SimDescription maker, Predicate<SimDescription> hasSkill, bool fix)
        {
            List<SimDescription> r = new List<SimDescription>();
            if (fix && maker != null)
            {
                if (hasSkill(maker)) r.Add(maker);
                return r;
            }
            foreach (SimDescription sd in household) if (sd != null && hasSkill(sd)) r.Add(sd);
            return r;
        }

        static bool NbcSame(List<SimDescription> a, List<SimDescription> b)
        {
            if (a.Count != b.Count) return false;
            foreach (SimDescription x in a) if (!b.Contains(x)) return false;
            return true;
        }

        static bool NbcHasSkill(SimDescription sd) { return sd != null && sd.SkillManager != null && sd.SkillManager.GetSkill<NectarSkill>(SkillNames.Nectar) != null; }

        static SimDescription NbcMaker(INectarBottle nb)
        {
            SimDescription m = nb == null ? null : nb.Creator;
            return m != null && m.IsValid && m.SkillManager != null ? m : null;
        }

        public class NbcHook
        {
            public void SellHook(Sim seller, int value)
            {
                GameObject go = (GameObject)(object)this;
                INectarBottle nb = go as INectarBottle;
                if (nb == null) { SellOrig(seller, value); return; }
                int[] c = PatchCounters();
                SimDescription maker = null;
                List<SimDescription> hh = new List<SimDescription>();
                try
                {
                    maker = NbcMaker(nb);
                    if (seller != null && seller.Household != null) foreach (Sim s in seller.Household.Sims) hh.Add(s.SimDescription);
                }
                catch (ResetException) { throw; }
                catch (Exception) { c[kNbcErrors]++; maker = null; }
                if (!ShortcutOn("nectarcredit") || maker == null || !sNbcReady)
                {
                    try { if (maker != null && !NbcSame(NbcCredited(hh, maker, NbcHasSkill, false), NbcCredited(hh, maker, NbcHasSkill, true))) c[kNbcWould]++; }
                    catch (ResetException) { throw; }
                    catch (Exception) { c[kNbcErrors]++; }
                    SellOrig(seller, value);
                    return;
                }
                bool sale = seller != null && seller.Household != null && go.CanBeSold();  // EA credits nobody else than SoldFor's own then
                SimDescription outer = sNbcMaker;
                sNbcMaker = maker;
                try { SellOrig(seller, value); }
                finally { sNbcMaker = outer; }
                if (!sale) return;
                NectarSkill mk = maker.SkillManager.GetSkill<NectarSkill>(SkillNames.Nectar);
                if (mk != null) mk.UpdateXpForEarningMoney(value);
                if (!NbcSame(NbcCredited(hh, maker, NbcHasSkill, false), NbcCredited(hh, maker, NbcHasSkill, true))) c[kNbcFixed]++;
            }
            public void SellOrig(Sim seller, int value) { } // the original
        }

        public class NbcXpHook
        {
            public void XpHook(int simoleons)
            {
                if (sNbcMaker != null && (object)this is NectarSkill) return;  // EA's loop over the household; the maker is credited after it
                XpOrig(simoleons);
            }
            public void XpOrig(int simoleons) { } // the original
        }
    }
}
