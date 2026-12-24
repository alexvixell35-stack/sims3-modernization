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

namespace Ts3Agent
{
    // Forced repros for docs/12268 (one agent step per switch; ops setup|trigger|read|undo, buyorder without setup; read prints
    // "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" with the counter deltas since trigger). Test Sims are NPCs.
    // mealeighth: a finished meal of eight; one NPC holds the head of its line, seven more get EA's own Grab a Serving as a player's order.
    // buyorder: SIMULATED, one command: the sales of three NPCs go into the queue of a fourth the way EA's BuyWithRegister.Run puts them there.
    public static partial class Handlers
    {
        static void RegisterForceMealLine()
        {
            Dispatcher.Register("mealeighth_force", delegate (Args a) { return FmlqRun(a, 0); });
            Dispatcher.Register("buyorder_force", delegate (Args a) { return FmlqRun(a, 1); });
        }

        // EA's sale for any two Sims. It is never run; the test asks for its steps one by one.
        public class FmlqSale : ShoppingRegister.BuyWithRegister
        {
            [DoesntRequireTuning]
            public class Definition : DefinitionBase<FmlqSale>
            {
                protected override bool Test(Sim a, Sim target, bool isAutonomous, ref GreyedOutTooltipCallback greyedOutTooltipCallback) { return a != target; }
                protected override string GetInteractionName(Sim a, Sim target, InteractionObjectPair interaction) { return "Test sale"; }
            }
            public static readonly InteractionDefinition Singleton = new Definition();
            public override void PostAnimation() { }

            // EA's next step after the sale is in the seller's queue. Without a register its body stops at once, so nobody walks.
            public void WayToRegister()
            {
                mRegister = null;
                try { RouteCustomerToRegister(); }
                catch (NullReferenceException) { }
            }
        }

        static readonly string[] kFmlqSwitch = { "mealeighth", "buyorder" };
        static readonly int[] kFmlqWould = { 115673, 115676 };
        const BindingFlags kFmlqAll = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        static int[] sFmlqBase;
        static bool sFmlqSet;
        static string sFmlqLook;  // buyorder: the order of the waiting sales, e.g. "3,2"
        static ServingContainerGroup sFmlqMeal;
        static readonly List<Sim> sFmlqSims = new List<Sim>();
        static readonly List<InteractionInstance> sFmlqOrders = new List<InteractionInstance>();

        static object FmlqRun(Args a, int part)
        {
            RequireLive();
            string sw = kFmlqSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "setup") { FmlqUndo(); sFmlqSet = true; if (part == 0) FmlqSetup(); r["sims"] = sFmlqSims.Count; return r; }
            if (op == "undo") { r["undone"] = sFmlqSet; FmlqUndo(); return r; }
            if (part == 0 && !sFmlqSet) throw new McpException(sw + "_force: run op setup first");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 115678) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger")
            {
                sFmlqBase = (int[])c.Clone(); sFmlqLook = null;
                if (part == 0) FmlqCall(); else FmlqBuy();
                return r;
            }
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

        static void FmlqSetup()
        {
            FmlqGather(8);
            World.FindGoodLocationParams at = new World.FindGoodLocationParams(sFmlqSims[0].Position);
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

        // Seller and customers get empty queues of the test's own for this one command, so it does not matter where they are or what they do.
        static void FmlqBuy()
        {
            List<Sim> sims = new List<Sim>();  // the seller, then customers 1 to 3
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
                if (sims.Count < 4 && s != null && !s.HasBeenDestroyed && s.InWorld && s.IsHuman && !s.IsSelectable && s.SimDescription != null && s.SimDescription.YoungAdultOrAbove && s.InteractionQueue != null) sims.Add(s);
            if (sims.Count < 4) throw new McpException("setup: only " + sims.Count + " adult NPCs are in the world, 4 needed");
            FieldInfo queue = typeof(Sim).GetField("mInteractionQueue", kFmlqAll), list = typeof(InteractionQueue).GetField("mInteractionList", kFmlqAll), busy = typeof(InteractionQueue).GetField("mIsHeadInteractionLocked", kFmlqAll);
            if (queue == null || list == null || busy == null) throw new McpException("setup: EA's queue fields not found");
            InteractionQueue[] own = new InteractionQueue[4], test = new InteractionQueue[4];
            for (int n = 0; n < 4; n++) { own[n] = sims[n].InteractionQueue; test[n] = new InteractionQueue(sims[n]); }
            FmlqSale[] half = new FmlqSale[4];
            try
            {
                for (int n = 0; n < 4; n++) queue.SetValue(sims[n], test[n]);
                for (int n = 1; n < 4; n++)
                {
                    FmlqSale order = (FmlqSale)FmlqSale.Singleton.CreateInstance(sims[0], sims[n], new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
                    ((List<InteractionInstance>)list.GetValue(test[n])).Add(order);  // the customer is busy with it
                    // as in BuyWithRegister.Run
                    half[n] = (FmlqSale)order.InteractionDefinition.CreateInstance(sims[n], sims[0], new InteractionPriority(InteractionPriorityLevel.CriticalNPCBehavior), false, true);
                    half[n].IsMaster = false;
                    half[n].LinkedInteractionInstance = order;
                    if (!test[0].AddNext(half[n])) throw new McpException("setup: the seller does not take the sale of customer " + n);
                    if (n == 1) busy.SetValue(test[0], true);  // customer 1 is being served
                    else order.WayToRegister();
                }
                List<InteractionInstance> q = new List<InteractionInstance>(test[0].InteractionList);
                if (q.Count != 3 || q[0] != half[1]) throw new McpException("setup: the seller's queue is not customer 1 and two more (" + q.Count + " entries)");
                sFmlqLook = q[1] == half[2] ? "2,3" : "3,2";
            }
            finally
            {
                for (int n = 1; n < 4; n++) if (half[n] != null) test[0].RemoveInteractionByRef(half[n]);
                for (int n = 0; n < 4; n++) queue.SetValue(sims[n], own[n]);
            }
        }

        static string FmlqSales(out bool bad)
        {
            if (sFmlqLook == null) throw new McpException("buyorder_force: the trigger did not come through");
            bad = sFmlqLook == "3,2";
            return "customer 1 is served, behind him wait " + sFmlqLook;
        }

        static void FmlqUndo()
        {
            foreach (Sim s in sFmlqSims) if (s != null && !s.HasBeenDestroyed && s.InteractionQueue != null) s.InteractionQueue.CancelAllInteractions();
            if (sFmlqMeal != null && !sFmlqMeal.HasBeenDestroyed) { sFmlqMeal.SimLine.DoReset(); sFmlqMeal.Destroy(); }
            sFmlqMeal = null;
            sFmlqSims.Clear(); sFmlqOrders.Clear();
            sFmlqSet = false; sFmlqBase = null; sFmlqLook = null;
        }
    }
}
