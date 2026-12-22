using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Careers;
using Sims3.Gameplay.EventSystem;
using Sims3.Gameplay.Objects.FoodObjects;
using Sims3.Gameplay.Objects.Insect;
using Sims3.Gameplay.Objects.Spawners;
using Sims3.Gameplay.Skills;

namespace Ts3Agent
{
    // salecredit_force (docs/5900 forced repro): {op: "trigger"|"read"}.
    //   trigger: EA's own sale calls for a seller B who is not the selected Sim A (a household member, else an NPC):
    //            the register call NotifySellBase(B, 10) for a gem, an insect, a fresh ingredient and a relic, then an ingredient
    //            in B's inventory sold by SellBase(10) (the grocery's sell all) and one sold by SellableUIItem.SellItem(B) (the
    //            sell dialog). A listener notes who each GotPaidEvent names. Then a relic of A sold 25 above its value.
    //            The journal fields and the household funds are put back, the items destroyed.
    //   read:    "salecredit force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" and the same for relicsaleprice.
    public static partial class Handlers
    {
        static void RegisterForceSaleCredit() { Dispatcher.Register("salecredit_force", ForceSaleCredit); }

        const int kScfPrice = 10, kScfOver = 25;
        static int[] sScfBase, sScfAfter;
        static string sScfFacts, sScfPriceFacts;
        static int sScfToA, sScfToB, sScfRelicToA, sScfRelicToB, sScfPriceGot, sScfPriceWant;
        static Sim sScfA, sScfB;

        static int[] ScfCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 49005) throw new McpException("ts3fixes counters missing or too short (need slot 49005)");
            return c;
        }

        static ListenerAction ScfPaid(Event e)
        {
            GotPaidEvent p = e as GotPaidEvent;
            if (p != null && p.Amount == kScfPrice)
            {
                if (ReferenceEquals(e.Actor, sScfA)) sScfToA++;
                else if (ReferenceEquals(e.Actor, sScfB)) sScfToB++;
            }
            return ListenerAction.Keep;
        }

        static readonly FieldInfo[] sScfMoney = {
            typeof(RelicStatTracking).GetField("mMoneyEarnedSellingCollectableRelics", BindingFlags.Instance | BindingFlags.NonPublic),
            typeof(RelicStatTracking).GetField("mMoneyEarnedSellingTrashRelics", BindingFlags.Instance | BindingFlags.NonPublic) };
        static int ScfJournal(Sim s) { return (int)sScfMoney[0].GetValue(s.SimDescription.RelicStats) + (int)sScfMoney[1].GetValue(s.SimDescription.RelicStats); }
        static int[] ScfSave(Sim s) { return new int[] { (int)sScfMoney[0].GetValue(s.SimDescription.RelicStats), (int)sScfMoney[1].GetValue(s.SimDescription.RelicStats) }; }
        static void ScfRestore(Sim s, int[] v) { for (int i = 0; i < 2; i++) sScfMoney[i].SetValue(s.SimDescription.RelicStats, v[i]); }

        static Relic ScfRelic()
        {
            foreach (KeyValuePair<uint, RelicCollectionData> kv in Relic.sCollectionToRelicDataMap)
                foreach (CollectableRelicData d in kv.Value.Relics)
                {
                    Relic r = Relic.CreateCollectableRelicOfType(d.CollectionType, 1, d);
                    if (r != null) return r;
                }
            return null;
        }

        static Ingredient ScfApple()
        {
            IngredientData d;
            if (!IngredientData.NameToDataMap.TryGetValue("Apple", out d)) throw new McpException("salecredit_force: no Apple ingredient data");
            Ingredient g = Ingredient.Create(d);
            if (g != null) g.IsFresh = true;  // as a harvested one
            return g;
        }

        static object ForceSaleCredit(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            if (op == "trigger")
            {
                Sim one = Sim.ActiveActor, two = null;
                if (one == null || one.Household == null) throw new McpException("salecredit_force: no selected Sim");
                foreach (Sim s in one.Household.Sims) if (s != one && s.SimDescription.TeenOrAbove) { two = s; break; }
                if (two == null)
                    foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                        if (s != one && s.IsHuman && s.SimDescription.TeenOrAbove && s.Household != null && s.Inventory != null) { two = s; break; }
                if (two == null) throw new McpException("salecredit_force: no second Sim");
                sScfA = one; sScfB = two; sScfToA = 0; sScfToB = 0;
                int[] c = ScfCounters(), keepA = ScfSave(one), keepB = ScfSave(two);
                int funds = one.Household.FamilyFunds, sold = 0;
                List<GameObject> items = new List<GameObject>();
                EventListener el = EventTracker.AddListener(EventTypeId.kGotPaid, new ProcessEventDelegate(ScfPaid));
                try
                {
                    GameObject gem = RockGemMetalBase.Make(RockGemMetal.Diamond, true) as GameObject;
                    GameObject bug = Insect.Create(InsectType.ButterflyMonarch);
                    if (gem != null) items.Add(gem);
                    if (bug != null) items.Add(bug);
                    items.Add(ScfApple());
                    Relic relic = ScfRelic();
                    int a0 = ScfJournal(one), b0 = ScfJournal(two);
                    sScfBase = (int[])c.Clone();
                    foreach (GameObject o in items) { o.NotifySellBase(two, kScfPrice); sold++; }  // the registers' call
                    if (relic != null) { items.Add(relic); relic.NotifySellBase(two, relic.Value); }
                    sScfRelicToA = ScfJournal(one) - a0; sScfRelicToB = ScfJournal(two) - b0;
                    Ingredient g1 = ScfApple(), g2 = ScfApple();
                    items.Add(g1); items.Add(g2);
                    if (!two.Inventory.TryToAdd(g1) || !two.Inventory.TryToAdd(g2)) throw new McpException("salecredit_force: the seller's inventory took no apple");
                    g1.SellBase(kScfPrice); sold++;  // Grocery.GetValueAndSell's call
                    new SellableUIItem(g2, "Apple", kScfPrice).SellItem(two); sold++;  // ShoppingRabbitHole.SellItems' call
                    sScfPriceGot = 0; sScfPriceWant = 0;
                    Relic own = ScfRelic();
                    if (own != null)
                    {
                        items.Add(own);
                        a0 = ScfJournal(one);
                        sScfPriceWant = own.Value + kScfOver;
                        own.NotifySellBase(one, own.Value + kScfOver);
                        sScfPriceGot = ScfJournal(one) - a0;
                    }
                    sScfAfter = (int[])c.Clone();
                }
                finally
                {
                    EventTracker.RemoveListener(el);
                    ScfRestore(one, keepA); ScfRestore(two, keepB);
                    one.Household.ModifyFamilyFunds(funds - one.Household.FamilyFunds);
                    foreach (GameObject o in items) if (o != null && !o.HasBeenDestroyed) o.Destroy();
                }
                sScfFacts = sold + " sales of " + two.Name + " while " + one.Name + " is selected: " + sScfToA + " credited to the selected Sim, " + sScfToB
                    + " to the seller; relic journal +" + sScfRelicToA + " selected, +" + sScfRelicToB + " seller";
                sScfPriceFacts = "relic sold for " + sScfPriceWant + ", journal +" + sScfPriceGot;
                Dictionary<string, object> r0 = Util.Obj();
                r0["line"] = "salecredit force trigger: " + sScfFacts + "; " + sScfPriceFacts;
                return r0;
            }
            if (op != "read") throw new McpException("salecredit_force: op trigger|read");
            if (sScfAfter == null) throw new McpException("salecredit_force: run op trigger first");
            int[] d = new int[6];
            for (int i = 0; i < 6; i++) d[i] = sScfAfter[49000 + i] - sScfBase[49000 + i];
            bool? on = ModOn("salecredit"), pOn = ModOn("relicsaleprice");
            string v = d[2] > 0 ? "NOBUG" : on != true && sScfToA > 0 && d[0] > 0 && d[1] == 0 ? "BROKEN" : on == true && sScfToA == 0 && sScfRelicToA == 0 && sScfToB > 0 && d[1] > 0 ? "FIXED" : "NOBUG";
            string pv = d[5] > 0 || sScfPriceWant == 0 ? "NOBUG" : pOn != true && sScfPriceGot != sScfPriceWant && d[3] > 0 ? "BROKEN" : pOn == true && sScfPriceGot == sScfPriceWant && d[4] > 0 ? "FIXED" : "NOBUG";
            Dictionary<string, object> res = Util.Obj();
            res["line"] = "salecredit force (switch " + (on == true ? "on" : "off") + "): " + sScfFacts + "; deltas would 49000=" + d[0] + ", fixed 49001=" + d[1] + ", errors 49002=" + d[2] + "; verdict: " + v;
            res["price"] = "relicsaleprice force (switch " + (pOn == true ? "on" : "off") + "): " + sScfPriceFacts + "; deltas would 49003=" + d[3] + ", fixed 49004=" + d[4] + ", errors 49005=" + d[5] + "; verdict: " + pv;
            sScfAfter = null;
            return res;
        }
    }
}
