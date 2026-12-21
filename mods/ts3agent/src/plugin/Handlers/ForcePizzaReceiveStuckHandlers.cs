using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Services;
using Sims3.SimIFace;

namespace Ts3Agent
{
    // pizzareceivestuck_force (repro pizzareceivestuck-force, docs/2528): test set-up only.
    //   {op: "request"}: EA's PizzaDelivery.MakeServiceRequest for the active household's home lot (a phone order), unless
    //     a delivery is already there.
    //   {op: "status"}: ready = that lot's PizzaDeliverySituation is in its Waiting state with the worker on the lot.
    //   {op: "setup"}: what EA's ReceivePizza.Run does before its walk to the door (DeliveredPizza = true, "Receive Pizza"
    //     removed from the worker), with the receiving Sim then reset before the hand-over (no ReceivePizza runs); counters noted.
    //   {op: "trigger"}: EA's private Waiting.TimeToLeave once (the ServiceLength alarm's callback; the fix's hook when on).
    //   {op: "read"}: the line: the delivery's state and flag after the alarm, counter deltas.
    public static partial class Handlers
    {
        delegate void PzfVoidFn();

        static void RegisterForcePizzaReceiveStuck() { Dispatcher.Register("pizzareceivestuck_force", ForcePizzaReceiveStuck); }

        static int[] sPzfBase;
        static string sPzfState = "";
        static bool sPzfRan, sPzfDelivered;
        static readonly int[] kPzfSlots = { 14120, 13350, 13353 };
        static readonly string[] kPzfNames = { "would", "fixed", "errors" };

        static PizzaDeliverySituation PzfSituation(Lot lot)
        {
            foreach (Situation s in new List<Situation>(Situation.sAllSituations))
            {
                PizzaDeliverySituation p = s as PizzaDeliverySituation;
                if (p != null && !p.SituationExited && p.Lot == lot && p.Worker != null) return p;
            }
            return null;
        }

        static object ForcePizzaReceiveStuck(Args a)
        {
            RequireLive();
            string op = a.Str("op", "read");
            Household hh = Household.ActiveHousehold;
            Lot lot = hh == null ? null : hh.LotHome;
            if (lot == null) throw new McpException("pizzareceivestuck_force: the active household has no home lot");
            Dictionary<string, object> r = Util.Obj();
            PizzaDeliverySituation p = PzfSituation(lot);
            if (op == "request")
            {
                if (p == null)
                {
                    if (PizzaDelivery.Instance == null) throw new McpException("pizzareceivestuck_force request: no PizzaDelivery service");
                    Sim req = Util.ActiveSim();
                    PizzaDelivery.Instance.MakeServiceRequest(lot, true, req == null ? ObjectGuid.InvalidObjectGuid : req.ObjectId, true);
                }
                r["requested"] = p == null;
                return r;
            }
            if (op == "status")
            {
                r["ready"] = p != null && p.Child is PizzaDeliverySituation.Waiting && p.Worker.LotCurrent == lot;
                r["state"] = p == null || p.Child == null ? "none" : p.Child.GetType().Name;
                return r;
            }
            if (op == "setup")
            {
                if (p == null || !(p.Child is PizzaDeliverySituation.Waiting)) throw new McpException("pizzareceivestuck_force setup: no pizza delivery waiting on " + lot.Name);
                if (p.PizzaBox == null || p.Worker.GetObjectInRightHand() != p.PizzaBox) throw new McpException("pizzareceivestuck_force setup: the pizza guy does not hold the box");
                p.DeliveredPizza = true;
                p.Worker.RemoveInteractionByType(PizzaDeliverySituation.ReceivePizza.Singleton);
                int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
                if (c == null || c.Length <= 14120) throw new McpException("pizzareceivestuck_force setup: ts3fixes counters missing or too short");
                sPzfBase = new int[kPzfSlots.Length];
                for (int i = 0; i < kPzfSlots.Length; i++) sPzfBase[i] = c[kPzfSlots[i]];
                sPzfRan = false;
                return r;
            }
            if (op == "trigger")
            {
                if (sPzfBase == null || p == null) throw new McpException("pizzareceivestuck_force trigger: no setup or no delivery");
                PizzaDeliverySituation.Waiting w = p.Child as PizzaDeliverySituation.Waiting;
                if (w == null) throw new McpException("pizzareceivestuck_force trigger: the delivery is not waiting");
                MethodInfo m = typeof(PizzaDeliverySituation.Waiting).GetMethod("TimeToLeave", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                if (m == null) throw new McpException("pizzareceivestuck_force trigger: Waiting.TimeToLeave not found");
                ((PzfVoidFn)Delegate.CreateDelegate(typeof(PzfVoidFn), w, m))();  // bind-ok: private concrete method; MethodInfo.Invoke on the swapped body throws TargetException
                sPzfState = p.SituationExited ? "exited" : p.Child == null ? "none" : p.Child.GetType().Name;
                sPzfDelivered = p.DeliveredPizza;
                sPzfRan = true;
                r["state"] = sPzfState;
                return r;
            }
            if (op == "undo")
            {
                // off arm: give the delivery back its "Receive Pizza" and the flag EA's failure path sets, so the on arm can start over
                if (p != null && p.DeliveredPizza) { p.Worker.AddInteraction(PizzaDeliverySituation.ReceivePizza.Singleton, true); p.DeliveredPizza = false; }
                r["state"] = p == null || p.Child == null ? "none" : p.Child.GetType().Name;
                return r;
            }
            if (op != "read") throw new McpException("pizzareceivestuck_force: op must be request, status, setup, trigger, undo or read");
            if (!sPzfRan || sPzfBase == null) throw new McpException("pizzareceivestuck_force read: no trigger since setup");
            bool? on = ModOn("pizzareceivestuck");
            int[] cc = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            string deltas = "";
            for (int i = 0; i < kPzfSlots.Length; i++)
            {
                int d = cc[kPzfSlots[i]] - sPzfBase[i];
                r[kPzfNames[i]] = d;
                deltas += ", " + kPzfNames[i] + " +" + d;
            }
            bool stuck = sPzfState == "Waiting" && sPzfDelivered;
            string verdict = stuck ? "BROKEN" : !sPzfDelivered ? "FIXED" : "NOBUG";
            r["line"] = "pizzareceivestuck force (switch " + (on == true ? "on" : "off") + "): after TimeToLeave the delivery is " + sPzfState + ", delivered flag "
                + (sPzfDelivered ? "set" : "clear") + deltas + "; verdict: " + verdict;
            return r;
        }
    }
}
