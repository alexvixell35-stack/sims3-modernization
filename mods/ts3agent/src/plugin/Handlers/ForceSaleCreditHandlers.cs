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

        const int kScfqPrice = 10, kScfqOver = 25;
        static int[] sScfqBase, sScfqAfter;
        static string sScfqFacts, sScfqPriceFacts;
        static int sScfqToA, sScfqToB, sScfqRelicToA, sScfqRelicToB, sScfqPriceGot, sScfqPriceWant;
        static Sim sScfqA, sScfqB;

        static int[] ScfqCounters()
        {
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 49005) throw new McpException("ts3fixes counters missing or too short (need slot 49005)");
            return c;
        }

        static ListenerAction ScfqPaid(Event e)
        {
            GotPaidEvent p = e as GotPaidEvent;
            if (p != null && p.Amount == kScfqPrice)
            {
                if (ReferenceEquals(e.Actor, sScfqA)) sScfqToA++;
                else if (ReferenceEquals(e.Actor, sScfqB)) sScfqToB++;
            }
            return ListenerAction.Keep;
        }

        static readonly FieldInfo[] sScfqMoney = {
            typeof(RelicStatTracking).GetField("mMoneyEarnedSellingCollectableRelics", BindingFlags.Instance | BindingFlags.NonPublic),
            typeof(RelicStatTracking).GetField("mMoneyEarnedSellingTrashRelics", BindingFlags.Instance | BindingFlags.NonPublic) };
        static int ScfqJournal(Sim s) { return (int)sScfqMoney[0].GetValue(s.SimDescription.RelicStats) + (int)sScfqMoney[1].GetValue(s.SimDescription.RelicStats); }
        static int[] ScfqSave(Sim s) { return new int[] { (int)sScfqMoney[0].GetValue(s.SimDescription.RelicStats), (int)sScfqMoney[1].GetValue(s.SimDescription.RelicStats) }; }
        static void ScfqRestore(Sim s, int[] v) { for (int i = 0; i < 2; i++) sScfqMoney[i].SetValue(s.SimDescription.RelicStats, v[i]); }

        static Relic ScfqRelic()
        {
            foreach (KeyValuePair<uint, RelicCollectionData> kv in Relic.sCollectionToRelicDataMap)
                foreach (CollectableRelicData d in kv.Value.Relics)
                {
                    Relic r = Relic.CreateCollectableRelicOfType(d.CollectionType, 1, d);
                    if (r != null) return r;
                }
            return null;
        }

        static Ingredient ScfqApple()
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
                sScfqA = one; sScfqB = two; sScfqToA = 0; sScfqToB = 0;
                int[] c = ScfqCounters(), keepA = ScfqSave(one), keepB = ScfqSave(two);
                int funds = one.Household.FamilyFunds, sold = 0;
                List<GameObject> items = new List<GameObject>();
                EventListener el = EventTracker.AddListener(EventTypeId.kGotPaid, new ProcessEventDelegate(ScfqPaid));
                try
                {
                    GameObject gem = RockGemMetalBase.Make(RockGemMetal.Diamond, true) as GameObject;
                    GameObject bug = Insect.Create(InsectType.ButterflyMonarch);
                    if (gem != null) items.Add(gem);
                    if (bug != null) items.Add(bug);
                    items.Add(ScfqApple());
                    Relic relic = ScfqRelic();
                    int a0 = ScfqJournal(one), b0 = ScfqJournal(two);
                    sScfqBase = (int[])c.Clone();
                    foreach (GameObject o in items) { o.NotifySellBase(two, kScfqPrice); sold++; }  // the registers' call
                    if (relic != null) { items.Add(relic); relic.NotifySellBase(two, relic.Value); }
                    sScfqRelicToA = ScfqJournal(one) - a0; sScfqRelicToB = ScfqJournal(two) - b0;
                    Ingredient g1 = ScfqApple(), g2 = ScfqApple();
                    items.Add(g1); items.Add(g2);
                    if (!two.Inventory.TryToAdd(g1) || !two.Inventory.TryToAdd(g2)) throw new McpException("salecredit_force: the seller's inventory took no apple");
                    g1.SellBase(kScfqPrice); sold++;  // Grocery.GetValueAndSell's call
                    new SellableUIItem(g2, "Apple", kScfqPrice).SellItem(two); sold++;  // ShoppingRabbitHole.SellItems' call
                    sScfqPriceGot = 0; sScfqPriceWant = 0;
                    Relic own = ScfqRelic();
                    if (own != null)
                    {
                        items.Add(own);
                        a0 = ScfqJournal(one);
                        sScfqPriceWant = own.Value + kScfqOver;
                        own.NotifySellBase(one, own.Value + kScfqOver);
                        sScfqPriceGot = ScfqJournal(one) - a0;
                    }
                    sScfqAfter = (int[])c.Clone();
                }
                finally
                {
                    EventTracker.RemoveListener(el);
                    ScfqRestore(one, keepA); ScfqRestore(two, keepB);
                    one.Household.ModifyFamilyFunds(funds - one.Household.FamilyFunds);
                    foreach (GameObject o in items) if (o != null && !o.HasBeenDestroyed) o.Destroy();
                }
                sScfqFacts = sold + " sales of " + two.Name + " while " + one.Name + " is selected: " + sScfqToA + " credited to the selected Sim, " + sScfqToB
                    + " to the seller; relic journal +" + sScfqRelicToA + " selected, +" + sScfqRelicToB + " seller";
                sScfqPriceFacts = "relic sold for " + sScfqPriceWant + ", journal +" + sScfqPriceGot;
                Dictionary<string, object> r0 = Util.Obj();
                r0["line"] = "salecredit force trigger: " + sScfqFacts + "; " + sScfqPriceFacts;
                return r0;
            }
            if (op != "read") throw new McpException("salecredit_force: op trigger|read");
            if (sScfqAfter == null) throw new McpException("salecredit_force: run op trigger first");
            int[] d = new int[6];
            for (int i = 0; i < 6; i++) d[i] = sScfqAfter[49000 + i] - sScfqBase[49000 + i];
            bool? on = ModOn("salecredit"), pOn = ModOn("relicsaleprice");
            string v = d[2] > 0 ? "NOBUG" : on != true && sScfqToA > 0 && d[0] > 0 && d[1] == 0 ? "BROKEN" : on == true && sScfqToA == 0 && sScfqRelicToA == 0 && sScfqToB > 0 && d[1] > 0 ? "FIXED" : "NOBUG";
            string pv = d[5] > 0 || sScfqPriceWant == 0 ? "NOBUG" : pOn != true && sScfqPriceGot != sScfqPriceWant && d[3] > 0 ? "BROKEN" : pOn == true && sScfqPriceGot == sScfqPriceWant && d[4] > 0 ? "FIXED" : "NOBUG";
            Dictionary<string, object> res = Util.Obj();
            res["line"] = "salecredit force (switch " + (on == true ? "on" : "off") + "): " + sScfqFacts + "; deltas would 49000=" + d[0] + ", fixed 49001=" + d[1] + ", errors 49002=" + d[2] + "; verdict: " + v;
            res["price"] = "relicsaleprice force (switch " + (pOn == true ? "on" : "off") + "): " + sScfqPriceFacts + "; deltas would 49003=" + d[3] + ", fixed 49004=" + d[4] + ", errors 49005=" + d[5] + "; verdict: " + pv;
            sScfqAfter = null;
            return res;
        }
    }
}
