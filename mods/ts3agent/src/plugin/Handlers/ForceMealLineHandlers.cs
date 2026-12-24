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
using Sims3.Gameplay.Interfaces;
using Sims3.Gameplay.Objects;
using Sims3.Gameplay.Objects.CookingObjects;
using Sims3.Gameplay.Objects.FoodObjects;
using Sims3.Gameplay.Objects.Register;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;

namespace Ts3Agent
{
    // Forced repros for docs/12268 (one agent step per switch; ops trigger|read|undo; read prints
    // "<switch> force (switch off|on): ...; verdict: BROKEN|FIXED|NOBUG" with the counter deltas since trigger). Both are SIMULATED in op trigger, one command: nobody walks, gets an order or eats.
    // mealeighth: a finished meal of eight, out of the world; six, seven and eight Sims are written into its line, and one NPC asks EA's WaitForTurn
    //   for a place each time. EA refuses at the door with ObjectInUse alone; a Sim who got a place and may not wait leaves with TimedOut too.
    // buyorder: the sales of three NPCs go into the queue of a fourth the way EA's BuyWithRegister.Run puts them there.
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
        static string sFmlqLook;  // buyorder: the order of the waiting sales, e.g. "3,2"
        static bool[] sFmlqIn;    // mealeighth: did the 7th, 8th and 9th Sim get into the line?

        static object FmlqRun(Args a, int part)
        {
            RequireLive();
            string sw = kFmlqSwitch[part], op = a.Str("op", "read");
            Dictionary<string, object> r = Util.Obj();
            if (op == "undo") { r["undone"] = sFmlqBase != null; sFmlqBase = null; sFmlqLook = null; sFmlqIn = null; return r; }
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 115678) throw new McpException("ts3fixes counters missing or too short (ts3fixes not loaded, or an older package)");
            if (op == "trigger")
            {
                sFmlqBase = (int[])c.Clone(); sFmlqLook = null; sFmlqIn = null;
                if (part == 0) FmlqAsk(); else FmlqBuy();
                return r;
            }
            if (op != "read") throw new McpException(sw + "_force: op trigger|read|undo");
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

        // ---- mealeighth --------------------------------------------------------------------------------------------------------

        static ServingContainerGroup FmlqMeal()
        {
            foreach (Recipe c in Recipe.Recipes)
                if (c != null && !string.IsNullOrEmpty(c.GroupServingContainer) && c.SingleServingContainer != "PlateChild" && !Recipe.Snacks.Contains(c))
                {
                    IFoodContainer f = c.CreateFinishedFood(Recipe.MealQuantity.Group, Quality.Nice);
                    ServingContainerGroup g = f as ServingContainerGroup;
                    if (g != null && g.NumServingsLeft == 8 && g.SimLine != null) return g;
                    if (f is GameObject) ((GameObject)f).Destroy();
                }
            throw new McpException("setup: no recipe made a group meal of eight");
        }

        static void FmlqAsk()
        {
            FieldInfo line = typeof(SimQueue).GetField("mQueue", kFmlqAll), why = typeof(Sim).GetField("mExitReason", kFmlqAll), told = typeof(Sim).GetField("OnExitReasonsAdded", kFmlqAll);
            Type rec = typeof(SimQueue).GetNestedType("QueueRecord", kFmlqAll);
            ConstructorInfo ctor = rec == null ? null : rec.GetConstructor(new Type[] { typeof(Sim), typeof(float), typeof(SimQueue.WaitBehavior) });
            FieldInfo walks = rec == null ? null : rec.GetField("IsRouting", kFmlqAll);
            if (line == null || why == null || told == null || ctor == null || walks == null) throw new McpException("setup: EA's line fields not found");
            Sim asks = null;
            List<Sim> others = new List<Sim>();  // only names in the line; nothing is done to them
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
            {
                if (s == null || s.HasBeenDestroyed || s.SimDescription == null) continue;
                if (asks == null && s.InWorld && s.IsHuman && !s.IsSelectable && s.SimDescription.YoungAdultOrAbove) asks = s;
                else if (others.Count < 8) others.Add(s);
            }
            if (asks == null || others.Count < 8) throw new McpException("setup: no adult NPC and eight more Sims in the world");
            Dictionary<string, bool> sw = AppDomain.CurrentDomain.GetData("ts3fixes.switches") as Dictionary<string, bool>;
            if (sw == null) { sw = new Dictionary<string, bool>(); AppDomain.CurrentDomain.SetData("ts3fixes.switches", sw); }
            bool share, had = sw.TryGetValue("servingshare", out share);
            object ownWhy = why.GetValue(asks), ownTold = told.GetValue(asks);
            ServingContainerGroup meal = null;
            bool[] got = new bool[3];
            try
            {
                sw["servingshare"] = false; Util.SwitchesChanged();  // it lets Sims past the line
                told.SetValue(asks, null);  // the reasons belong to the test, not to what the Sim is doing
                meal = FmlqMeal();
                IList q = (IList)line.GetValue(meal.SimLine);
                InteractionInstance order = ServingContainerGroup.ServingContainerGroup_GrabAServing.Singleton.CreateInstance(meal, asks,
                    new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
                for (int n = 0; n < 3; n++)
                {
                    q.Clear();
                    for (int i = 0; i < 6 + n; i++)
                    {
                        object o = ctor.Invoke(new object[] { others[i], SimClock.ElapsedTime(TimeUnit.Minutes) + 120f, SimQueue.WaitBehavior.BasicWaiting });
                        walks.SetValue(o, true);  // still on his way: EA sends nobody behind him yet
                        q.Add(o);
                    }
                    why.SetValue(asks, ExitReason.None);
                    bool turn = meal.SimLine.WaitForTurn(order, meal, SimQueue.WaitBehavior.NeverWait | SimQueue.WaitBehavior.DontPlayRouteFail, ExitReason.Default, 0f);
                    ExitReason e = (ExitReason)why.GetValue(asks);
                    if (turn || (e & ExitReason.ObjectInUse) == 0) throw new McpException("setup: with " + (6 + n) + " in the line EA's answer was " + turn + ", " + e);
                    got[n] = (e & ExitReason.TimedOut) != 0;
                }
                sFmlqIn = got;
            }
            finally
            {
                why.SetValue(asks, ownWhy);
                told.SetValue(asks, ownTold);
                if (had) sw["servingshare"] = share; else sw.Remove("servingshare");
                Util.SwitchesChanged();
                if (meal != null)
                {
                    ((IList)line.GetValue(meal.SimLine)).Clear();
                    meal.Destroy();
                }
            }
        }

        static string FmlqLine(out bool bad)
        {
            if (sFmlqIn == null) throw new McpException("mealeighth_force: the trigger did not come through");
            if (!sFmlqIn[0] || sFmlqIn[2]) throw new McpException("control: the seventh Sim must get in and the ninth must not (" + sFmlqIn[0] + ", " + sFmlqIn[2] + ")");
            bad = !sFmlqIn[1];
            return "8 servings: the seventh Sim gets into the line, the eighth " + (bad ? "is refused" : "gets in") + ", the ninth is refused";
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
            for (int n = 0; n < 4; n++) { own[n] = sims[n].InteractionQueue; test[n] = new InteractionQueue(sims[n]); GC.SuppressFinalize(test[n]); }  // EA's finalizer would end what is left in it on the Sim himself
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
    }
}
