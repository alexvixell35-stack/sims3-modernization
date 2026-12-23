using System;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.EventSystem;
using Sims3.Gameplay.ObjectComponents;
using Sims3.Gameplay.Objects.Alchemy;
using Sims3.Gameplay.Objects.FoodObjects;
using Sims3.Gameplay.Objects.Insect;
using Sims3.Gameplay.Objects.Spawners;
using Sims3.Gameplay.Skills;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // salecredit, relicsaleprice (tuning kSaleCredit, kRelicSalePrice, both ON by default, restore EA intent; docs/5900).
    //
    // [verified, decompiled GameObject.NotifySellBase(Sim seller, int value)] EA passes the seller, then calls SoldFor(value),
    // which has no seller. The SoldFor overrides of Insect, RockGemMetalBase, AlchemyCandle, AlchemyPotion, Ingredient (the
    // GotPaidEvent of the "earn N simoleons" wishes and opportunities) and Relic (the journal's money earned) use
    // Sim.ActiveActor instead. The three consignment registers and the store produce stand pass the consigning Sim, so a sale
    // of one household member is credited to whichever member is selected at the time of the daily alarm.
    // [verified, GameObject.SellBase(int)] The other two sale paths know the seller and never pass it: SellableUIItem.SellItem(Sim)
    // (every "sell" shopping dialog) and Grocery.GetValueAndSell (the rabbit hole's sell all, items still in the seller's
    // inventory). There NotifySellBase(int) names Sim.ActiveActor, so the Gardening sale count, the diving collectible money and
    // the sold event go to the wrong Sim too when the player has selected another Sim meanwhile.
    // Fix: SellItem's Sim, or the Sim whose inventory holds the item, is the seller of a SellBase sale; the seller is kept for
    // the length of NotifySellBase and the SoldFor overrides credit it. The money (SellBase's household funds) is unchanged.
    // When the seller is the active Sim, or no seller is known (Build/Buy, the hand tool), EA's bodies run.
    //
    // relicsaleprice: [verified, RelicStatTracking.RelicSold] adds relic.Value to the journal, not the price SoldFor was given
    // (the relic store pays its own price per item). The difference is added to the same total.
    //
    // Counters: salecredit [49000] would (switch off, a sale credited to another Sim), [49001] fixed, [49002] errors;
    // relicsaleprice [49003] would, [49004] fixed, [49005] errors. Check: SaleCreditCheck below.
    public static partial class Fixes
    {
        const int kSlcWould = 49000, kSlcFixed = 49001, kSlcErrors = 49002, kRspqWould = 49003, kRspqFixed = 49004, kRspqErrors = 49005;
        static Sim sSlcPending;  // the seller of the SellBase sale that runs now (null: none known)
        static Sim sSlcSeller;   // the seller of the NotifySellBase that runs now
        static readonly FieldInfo sRspqCollectable = typeof(RelicStatTracking).GetField("mMoneyEarnedSellingCollectableRelics", BindingFlags.Instance | BindingFlags.NonPublic);
        static readonly FieldInfo sRspqTrash = typeof(RelicStatTracking).GetField("mMoneyEarnedSellingTrashRelics", BindingFlags.Instance | BindingFlags.NonPublic);

        static void ApplySaleCredit()
        {
            bool credit = ShortcutOn("salecredit"), price = ShortcutOn("relicsaleprice");
            Type[] i = { typeof(int) };
            if (credit)
            {
                Patch(typeof(SellableUIItem), "SellItem", new Type[] { typeof(Sim) }, typeof(SlcItemHook), "ItemHook", "ItemOrig");
                Patch(typeof(GameObject), "SellBase", i, typeof(SlcSellHook), "SellHook", "SellOrig");
                Patch(typeof(GameObject), "NotifySellBase", new Type[] { typeof(Sim), typeof(int) }, typeof(SlcNotifyHook), "NotifyHook", "NotifyOrig");
                Patch(typeof(Insect), "SoldFor", i, typeof(SlcInsectHook), "InsectHook", "InsectOrig");
                Patch(typeof(RockGemMetalBase), "SoldFor", i, typeof(SlcRockHook), "RockHook", "RockOrig");
                Patch(typeof(AlchemyCandle), "SoldFor", i, typeof(SlcCandleHook), "CandleHook", "CandleOrig");
                Patch(typeof(AlchemyPotion), "SoldFor", i, typeof(SlcPotionHook), "PotionHook", "PotionOrig");
                Patch(typeof(Ingredient), "SoldFor", i, typeof(SlcIngredientHook), "IngredientHook", "IngredientOrig");
            }
            if (credit || price) Patch(typeof(Relic), "SoldFor", i, typeof(SlcRelicHook), "RelicHook", "RelicOrig");
        }

        // Pure (also used by the check): who is the seller of this NotifySellBase? named: EA's argument; pending: the seller the
        // sale path knew but did not pass on. EA's argument stands unless it is only the active Sim put in for want of a seller.
        internal static T SlcReal<T>(T named, T active, T pending) where T : class
        {
            return pending != null && ReferenceEquals(named, active) ? pending : named;
        }

        // Pure: the item types whose SoldFor credits Sim.ActiveActor.
        internal static bool SlcActiveCredit(object o)
        {
            Ingredient g = o as Ingredient;
            if (g != null) return g.IsFresh && !(o is Sims3.Gameplay.Objects.Fishing.Fish);  // a fish credits its angler
            return o is RockGemMetalBase || o is Insect || o is AlchemyPotion || o is AlchemyCandle || o is Relic;
        }

        static bool SlcUsable(Sim s) { return s != null && !s.HasBeenDestroyed && s.SimDescription != null && s.Household != null; }

        // The seller a SoldFor override must credit in place of the active Sim; null: EA's body is right.
        static Sim SlcOther()
        {
            Sim s = sSlcSeller;
            return s != null && !ReferenceEquals(s, Sim.ActiveActor) && ShortcutOn("salecredit") ? s : null;
        }

        static bool SlcPaid(int value, GotPaidEvent.PayType type)
        {
            Sim s = SlcOther();
            if (s == null) return false;
            EventTracker.SendEvent(new GotPaidEvent(s, value, type));  // EA's event, for the seller
            return true;
        }

        // GameObject.SoldFor(int), EA's base body: a potion or relic never has a SculptureComponent, a mod's could.
        static void SlcBaseSold(GameObject go, int value)
        {
            SculptureComponent sc = go.SculptureComponent;
            SimDescription artist = sc != null ? sc.Artist : null;
            SculptingSkill k = artist != null ? artist.SkillManager.GetElement(SkillNames.Sculpting) as SculptingSkill : null;
            if (k == null) return;
            k.SculptureSold(value, go);
            k.UpdateXpForEarningMoney(value);
        }

        public class SlcItemHook
        {
            public void ItemHook(Sim sim)
            {
                sSlcPending = SlcUsable(sim) ? sim : null;
                try { ItemOrig(sim); }
                finally { sSlcPending = null; }
            }
            public void ItemOrig(Sim sim) { }  // receives SellableUIItem.SellItem's body
        }

        public class SlcSellHook
        {
            public void SellHook(int value)
            {
                try
                {
                    ItemComponent ic = ((GameObject)(object)this).ItemComp;
                    Sim holder = ic != null && ic.InventoryParent != null ? ic.InventoryParent.Owner as Sim : null;
                    if (SlcUsable(holder)) sSlcPending = holder;
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kSlcErrors]++; }
                try { SellOrig(value); }
                finally { sSlcPending = null; }
            }
            public void SellOrig(int value) { }  // receives GameObject.SellBase(int)'s body
        }

        public class SlcNotifyHook
        {
            public void NotifyHook(Sim seller, int value)
            {
                Sim real = seller, known = sSlcPending;
                sSlcPending = null;  // used once: nothing yields between the sale path and here, later listeners can
                try
                {
                    Sim active = Sim.ActiveActor;
                    real = SlcReal(seller, active, known);
                    bool wrong = !ReferenceEquals(real, seller) || real != null && !ReferenceEquals(real, active) && SlcActiveCredit(this);
                    if (wrong)
                    {
                        bool on = ShortcutOn("salecredit");
                        PatchCounters()[on ? kSlcFixed : kSlcWould]++;
                        if (!on) real = seller;  // switch flipped off after load: EA's credit
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { PatchCounters()[kSlcErrors]++; real = seller; }
                sSlcSeller = real;
                try { NotifyOrig(real, value); }
                finally { sSlcSeller = null; }
            }
            public void NotifyOrig(Sim seller, int value) { }  // receives GameObject.NotifySellBase(Sim, int)'s body
        }

        public class SlcInsectHook
        {
            public void InsectHook(int value) { if (!SlcPaid(value, GotPaidEvent.PayType.kSoldInsect)) InsectOrig(value); }
            public void InsectOrig(int value) { }  // receives Insect.SoldFor's body
        }

        public class SlcRockHook
        {
            public void RockHook(int value) { if (!SlcPaid(value, GotPaidEvent.PayType.kSoldRockGem)) RockOrig(value); }
            public void RockOrig(int value) { }  // receives RockGemMetalBase.SoldFor's body
        }

        public class SlcCandleHook
        {
            public void CandleHook(int value) { if (!SlcPaid(value, GotPaidEvent.PayType.kSoldAlchemyItem)) CandleOrig(value); }
            public void CandleOrig(int value) { }  // receives AlchemyCandle.SoldFor's body
        }

        public class SlcIngredientHook
        {
            public void IngredientHook(int value)
            {
                Ingredient g = (Ingredient)(object)this;
                if (!g.IsFresh || !SlcPaid(value, GotPaidEvent.PayType.kSoldIngredient)) IngredientOrig(value);
            }
            public void IngredientOrig(int value) { }  // receives Ingredient.SoldFor's body
        }

        public class SlcPotionHook
        {
            public void PotionHook(int value)
            {
                Sim s = SlcOther();
                if (s == null) { PotionOrig(value); return; }
                AlchemyPotion p = (AlchemyPotion)(object)this;
                // EA's AlchemyPotion.SoldFor: the brewer's skill, then the pay event, for the seller.
                SlcBaseSold(p, value);
                SimDescription maker = p.CreatorSim;
                SpellcraftSkill k = maker != null ? maker.SkillManager.GetElement(SkillNames.Spellcraft) as SpellcraftSkill : null;
                if (k != null)
                {
                    k.OnPotionSold(value);
                    k.UpdateXpForEarningMoney(value);
                }
                EventTracker.SendEvent(new GotPaidEvent(s, value, GotPaidEvent.PayType.kSoldAlchemyItem));
            }
            public void PotionOrig(int value) { }  // receives AlchemyPotion.SoldFor's body
        }

        public class SlcRelicHook
        {
            public void RelicHook(int value)
            {
                Relic r = (Relic)(object)this;
                Sim s = SlcOther();
                if (s == null) RelicOrig(value);
                else
                {
                    SlcBaseSold(r, value);
                    s.SimDescription.RelicStats.RelicSold(r);
                }
                RspqPrice(s ?? Sim.ActiveActor, r, value);
            }
            public void RelicOrig(int value) { }  // receives Relic.SoldFor's body
        }

        // relicsaleprice: EA's RelicSold just added relic.Value; add the rest of the price that was paid.
        static void RspqPrice(Sim s, Relic r, int value)
        {
            try
            {
                if (s == null || s.SimDescription == null || s.SimDescription.RelicStats == null) return;
                int rest = value - r.Value;
                if (rest == 0) return;
                if (!ShortcutOn("relicsaleprice")) { PatchCounters()[kRspqWould]++; return; }
                FieldInfo f = r is Sims3.Gameplay.Interfaces.ICollectableRelic ? sRspqCollectable : sRspqTrash;
                if (f == null) { PatchCounters()[kRspqErrors]++; return; }
                RelicStatTracking t = s.SimDescription.RelicStats;
                f.SetValue(t, (int)f.GetValue(t) + rest);
                PatchCounters()[kRspqFixed]++;
            }
            catch (ResetException) { throw; }
            catch (Exception) { PatchCounters()[kRspqErrors]++; }
        }

        // SaleCreditCheck run|result (read-only): the seller rule's rows, the swaps that went in, the counters. result: one line
        // per switch, also logged.
        public static object SaleCreditCheck(string what)
        {
            int[] c = PatchCounters();
            if (what == "result")
            {
                string a = "salecredit result (switch " + (ShortcutOn("salecredit") ? "on" : "off") + "): would " + kSlcWould + "=" + c[kSlcWould]
                    + ", fixed " + kSlcFixed + "=" + c[kSlcFixed] + ", errors " + kSlcErrors + "=" + c[kSlcErrors];
                string b = "relicsaleprice result (switch " + (ShortcutOn("relicsaleprice") ? "on" : "off") + "): would " + kRspqWould + "=" + c[kRspqWould]
                    + ", fixed " + kRspqFixed + "=" + c[kRspqFixed] + ", errors " + kRspqErrors + "=" + c[kRspqErrors];
                DiagLine(a);
                DiagLine(b);
                return a + "; " + b;
            }
            if (what != "run") return "salecredit <run|result>";
            bool rows = SlcReal("A", "A", null) == "A"      // no seller known: EA's active Sim
                && SlcReal("A", "A", "B") == "B"            // SellBase named the active Sim, the sale path knew B
                && SlcReal("B", "A", "C") == "B"            // a register named its consigner: that stands
                && SlcReal<string>(null, null, "B") == "B"  // no active Sim
                && SlcReal<string>(null, "A", "B") == null;
            int swaps = EpSwapCount(typeof(SlcItemHook)) + EpSwapCount(typeof(SlcSellHook)) + EpSwapCount(typeof(SlcNotifyHook)) + EpSwapCount(typeof(SlcInsectHook))
                + EpSwapCount(typeof(SlcRockHook)) + EpSwapCount(typeof(SlcCandleHook)) + EpSwapCount(typeof(SlcPotionHook)) + EpSwapCount(typeof(SlcIngredientHook)) + EpSwapCount(typeof(SlcRelicHook));
            bool fields = sRspqCollectable != null && sRspqTrash != null;
            return "salecredit check: rows=" + rows + "; swaps=" + swaps + "/9; relic fields=" + fields + "; verdict: " + (rows && fields && swaps == 9 ? "OK" : "UNEXPECTED");
        }
    }
}
