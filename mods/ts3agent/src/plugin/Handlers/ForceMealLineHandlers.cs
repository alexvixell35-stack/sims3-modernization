using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.ActorSystems;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Objects;
using Sims3.Gameplay.Objects.CookingObjects;
using Sims3.Gameplay.Objects.FoodObjects;
using Sims3.Gameplay.Objects.Register;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.SimIFace.BuildBuy;

namespace Ts3Agent
{
    // Forced repros for docs/12268 (one agent step per switch; ops setup|trigger|read|undo, buyorder also second|third|look; read prints
    // "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" with the counter deltas since trigger). Test Sims are NPCs.
    // mealeighth: a finished meal of eight; one NPC holds the head of its line, seven more get EA's own Grab a Serving as a player's order.
    // buyorder: three NPCs buy from a fourth one by one with EA's own BuyWithRegister.Run. Only the shopping window is left out.
    public static partial class Handlers
    {
        static void RegisterForceMealLine()
        {
            Dispatcher.Register("mealeighth_force", delegate (Args a) { return FmlqRun(a, 0); });
            Dispatcher.Register("buyorder_force", delegate (Args a) { return FmlqRun(a, 1); });
        }

        // EA's sale with a register that needs no role: the test's register is used, nothing is bought, the seller stays where he is.
        public class FmlqSale : ShoppingRegister.BuyWithRegister
        {
            [DoesntRequireTuning]
            public class Definition : DefinitionBase<FmlqSale>
            {
                protected override bool Test(Sim a, Sim target, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback) { return a != target; }
                protected override string GetInteractionName(Sim a, Sim target, InteractionObjectPair interaction) { return "Test sale"; }
            }
            public static readonly InteractionDefinition Singleton = new Definition();
            protected override bool TryGetRegister(Sim tender) { mRegister = sFmlqRegister; return mRegister != null; }
            protected override bool RouteMerchantToRegister() { return true; }
            public override void PostAnimation() { sFmlqServed.Add(Actor); }
        }

        static readonly string[] kFmlqSwitch = { "mealeighth", "buyorder" };
        static readonly int[] kFmlqWould = { 115673, 115676 };
        const BindingFlags kFmlqAll = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        static int[] sFmlqBase;
        static bool sFmlqSet;
        static string sFmlqLook;  // buyorder: the order of the waiting sales, e.g. "3,2"
        static ShoppingRegister sFmlqRegister;
        static ServingContainerGroup sFmlqMeal;
        static readonly List<Sim> sFmlqSims = new List<Sim>(), sFmlqServed = new List<Sim>();
        static readonly List<InteractionInstance> sFmlqOrders = new List<InteractionInstance>();

        static object FmlqRun(Args a, int part)
        {
            RequireLive();
            string sw = kFmlqSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { FmlqUndo(); sFmlqSet = true; FmlqSetup(part); r["sims"] = sFmlqSims.Count; return r; }
            if (op == "undo") { r["undone"] = sFmlqSet; FmlqUndo(); return r; }
            if (!sFmlqSet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 115678) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger")
            {
                sFmlqBase = (int[])c.Clone(); sFmlqLook = null; sFmlqServed.Clear();
                if (part == 0) FmlqCall(); else FmlqOrder(1);
                return r;
            }
            if (part == 1 && op == "second") { FmlqOrder(2); return r; }
            if (part == 1 && op == "third") { FmlqOrder(3); return r; }
            if (part == 1 && op == "look") { sFmlqLook = FmlqWaiting(); r["waiting"] = sFmlqLook; return r; }
            if (op != "read") throw new McpException(sw + "_force: op setup|trigger|read|undo");
            if (sFmlqBase == null) throw new McpException(sw + "_force: run op trigger before read");
            bool bad;
            string line = part == 0 ? FmlqLine(out bad) : FmlqSales(out bad);
            int ws = kFmlqWould[part];
            int would = c[ws] - sFmlqBase[ws], fixd = c[ws + 1] - sFmlqBase[ws + 1], err = c[ws + 2] - sFmlqBase[ws + 2];
            bool? on = ModOn(sw);
            string verdict = err > 0 ? "NOBUG" : would > 0 && fixd == 0 && bad ? "BROKEN" : fixd > 0 && would == 0 && !bad ? "FIXED" : "NOBUG";
            r["line"] = sw + " force (switch " + (on == true ? "on" : "off") + "): " + line + "; would " + would + ", fixed " + fixd + ", errors " + err + "; verdict: " + verdict;
            r["would"] = would; r["fixed"] = fixd; r["errors"] = err;
            return r;
        }

        // N adult NPCs, not at work, brought to the first of them (out of doors when there is one).
        static void FmlqGather(int n)
        {
            List<Sim> all = new List<Sim>();
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
            {
                if (s == null || s.HasBeenDestroyed || !s.InWorld || !s.IsHuman || s.IsSelectable || !s.SimDescription.YoungAdultOrAbove || s.Service != null || s.SimDescription.HasActiveRole
                    || s.SimDescription.IsVampire || s.SimDescription.IsPregnant || s.IsSleeping || s.Parent != null || s.LotCurrent == null || s.LotCurrent.IsWorldLot || s.Conversation != null || s.InteractionQueue == null) continue;
                if (s.IsOutside && s.LotCurrent.IsCommunityLot) all.Insert(0, s); else all.Add(s);
            }
            if (all.Count < n) throw new McpException("setup: only " + all.Count + " free adult NPCs are in the world, " + n + " needed");
            Vector3 pos = all[0].Position;
            for (int i = 0; i < n; i++)
            {
                Sim s = all[i];
                s.InteractionQueue.CancelAllInteractions();
                sFmlqSims.Add(s);
                if (i == 0) continue;
                World.FindGoodLocationParams at = new World.FindGoodLocationParams(pos);
                Vector3 p, fwd;
                if (!GlobalFunctions.FindGoodLocation(s, at, out p, out fwd)) throw new McpException("setup: no room for " + n + " Sims at one place");
                s.SetPosition(p);
                s.SetForward(fwd);
            }
        }

        static void FmlqSetup(int part)
        {
            FmlqGather(part == 0 ? 8 : 4);
            World.FindGoodLocationParams at = new World.FindGoodLocationParams(sFmlqSims[0].Position);
            if (part == 0)
            {
                foreach (Recipe c in Recipe.Recipes)
                    if (c != null && !string.IsNullOrEmpty(c.GroupServingContainer) && c.SingleServingContainer != "PlateChild" && !Recipe.Snacks.Contains(c))
                    {
                        sFmlqMeal = c.CreateFinishedFood(Recipe.MealQuantity.Group, Quality.Nice) as ServingContainerGroup;
                        if (sFmlqMeal != null) break;
                    }
                if (sFmlqMeal == null) throw new McpException("setup: no recipe made a group meal");
                if (!GlobalFunctions.PlaceAtGoodLocation(sFmlqMeal, at, false)) throw new McpException("setup: no room for the meal");
                sFmlqMeal.BeingUsedAsServingContainer = true;
                if (sFmlqMeal.NumServingsLeft != 8) throw new McpException("setup: the meal has " + sFmlqMeal.NumServingsLeft + " servings, not 8 (another tuning?)");
                return;
            }
            foreach (BuildBuyProduct p in Catalog())
            {
                if ((p.ObjectInstanceName ?? "").ToLowerInvariant().IndexOf("register") < 0) continue;
                GameObject o = null;
                try { o = GlobalFunctions.CreateObjectOutOfWorld(p.ProductResourceKey) as GameObject; } catch (Exception) { }
                if (o == null) continue;
                sFmlqRegister = o as ShoppingRegister;
                if (sFmlqRegister != null) break;
                o.Destroy();
            }
            if (sFmlqRegister == null) throw new McpException("setup: no ShoppingRegister in the catalogue (pack missing?)");
            // the four stand close together: when there is no room between them, another place on the lot, and the four go there
            bool room = GlobalFunctions.PlaceAtGoodLocation(sFmlqRegister, at, false);
            Lot lot = sFmlqSims[0].LotCurrent;
            for (int i = 0; i < 20 && !room; i++) room = GlobalFunctions.PlaceAtGoodLocation(sFmlqRegister, new World.FindGoodLocationParams(lot.GetRandomPosition(true, true)), false);
            if (!room) throw new McpException("setup: no room for the register on the lot of the seller (20 places tried)");
            foreach (Sim s in sFmlqSims)
                if (!GlobalFunctions.PlaceAtGoodLocation(s, new World.FindGoodLocationParams(sFmlqRegister.Position), false)) throw new McpException("setup: no room for the four at the register");
        }

        // ---- mealeighth --------------------------------------------------------------------------------------------------------

        static void FmlqCall()
        {
            // the first Sim holds the head of the line, as while he takes his plate
            FieldInfo fq = typeof(SimQueue).GetField("mQueue", kFmlqAll);
            Type rec = typeof(SimQueue).GetNestedType("QueueRecord", kFmlqAll);
            IList q = fq == null ? null : fq.GetValue(sFmlqMeal.SimLine) as IList;
            ConstructorInfo ctor = rec == null ? null : rec.GetConstructor(new Type[] { typeof(Sim), typeof(float), typeof(SimQueue.WaitBehavior) });
            if (q == null || ctor == null) throw new McpException("setup: SimQueue.mQueue / QueueRecord not found");
            q.Add(ctor.Invoke(new object[] { sFmlqSims[0], SimClock.ElapsedTime(TimeUnit.Minutes) + 120f, SimQueue.WaitBehavior.BasicWaiting }));
            for (int i = 1; i < 8; i++)
            {
                InteractionInstance o = ServingContainerGroup.ServingContainerGroup_GrabAServing.Singleton.CreateInstance(sFmlqMeal, sFmlqSims[i],
                    new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
                sFmlqOrders.Add(o);
                if (!sFmlqSims[i].InteractionQueue.AddNext(o)) throw new McpException("setup: Sim " + (i + 1) + " does not take the order");
            }
        }

        static string FmlqLine(out bool bad)
        {
            List<Sim> line = sFmlqMeal.SimLine.SimsInQueue;
            int waiting = 0, away = 0;
            for (int i = 1; i < 8; i++) { if (line != null && line.Contains(sFmlqSims[i])) waiting++; else away++; }
            if (line == null || !line.Contains(sFmlqSims[0])) throw new McpException("setup: the head of the line is gone");
            if (sFmlqMeal.NumServingsLeft != 8) throw new McpException("setup: somebody has taken a plate past the line (servingshare " + (ModOn("servingshare") == true ? "is on: it lets them" : "is off") + ")");
            if (waiting < 6) throw new McpException("setup: only " + waiting + " of 7 Sims wait in the line (not arrived yet, or no way to the place)");
            bad = away > 0;
            return "8 servings, 1 Sim at the platter, 7 ordered: " + waiting + " wait in the line, " + away + " sent away";
        }

        // ---- buyorder ----------------------------------------------------------------------------------------------------------

        static void FmlqOrder(int n)
        {
            Sim buyer = sFmlqSims[n], seller = sFmlqSims[0];
            if (sFmlqOrders.Count != n - 1) throw new McpException("buyorder_force: orders out of turn");
            if (n > 1 && FmlqHalf(sFmlqOrders[n - 2]) < 0) throw new McpException("setup: the sale of customer " + (n - 1) + " is not with the seller");
            InteractionInstance o = FmlqSale.Singleton.CreateInstance(seller, buyer, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
            sFmlqOrders.Add(o);
            if (!buyer.InteractionQueue.AddNext(o)) throw new McpException("setup: customer " + n + " does not take the order");
        }

        static int FmlqHalf(InteractionInstance master)
        {
            int i = 0;
            foreach (InteractionInstance e in sFmlqSims[0].InteractionQueue.InteractionList)
            {
                if (e is FmlqSale && e.LinkedInteractionInstance == master) return i;
                i++;
            }
            return -1;
        }

        static string FmlqWaiting()
        {
            if (sFmlqOrders.Count != 3) throw new McpException("buyorder_force: run second and third first");
            int first = FmlqHalf(sFmlqOrders[0]), second = FmlqHalf(sFmlqOrders[1]), third = FmlqHalf(sFmlqOrders[2]);
            if (second < 0 || third < 0) throw new McpException("setup: the sales of customers 2 and 3 are not both with the seller");
            if (first < 0 || first > second || first > third) throw new McpException("setup: customer 1 is not the one being served");
            return second < third ? "2,3" : "3,2";
        }

        static string FmlqSales(out bool bad)
        {
            if (sFmlqLook == null) throw new McpException("buyorder_force: run op look before read");
            bad = sFmlqLook == "3,2";
            string done = "";
            foreach (Sim s in sFmlqServed) done += (done.Length > 0 ? "," : "") + sFmlqSims.IndexOf(s);
            return "customer 1 is served, behind him wait " + sFmlqLook + " (sales made so far: " + (done.Length > 0 ? done : "none") + ")";
        }

        static void FmlqUndo()
        {
            foreach (Sim s in sFmlqSims) if (s != null && !s.HasBeenDestroyed && s.InteractionQueue != null) s.InteractionQueue.CancelAllInteractions();
            if (sFmlqMeal != null && !sFmlqMeal.HasBeenDestroyed) { sFmlqMeal.SimLine.DoReset(); sFmlqMeal.Destroy(); }
            if (sFmlqRegister != null && !sFmlqRegister.HasBeenDestroyed) sFmlqRegister.Destroy();
            sFmlqMeal = null; sFmlqRegister = null;
            sFmlqSims.Clear(); sFmlqServed.Clear(); sFmlqOrders.Clear();
            sFmlqSet = false; sFmlqBase = null; sFmlqLook = null;
        }
    }
}
