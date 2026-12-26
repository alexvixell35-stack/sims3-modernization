using System;
using System.Collections.Generic;
using System.Reflection;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Autonomy;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Core;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Services;
using Sims3.SimIFace;

namespace Ts3Agent
{
    // pizzareceivestuck_force (repro pizzareceivestuck-force, docs/2528): test set-up only.
    //   {op: "request"}: EA's PizzaDelivery.MakeServiceRequest for the active household's home lot (a phone order), unless
    //     a delivery is already there.
    //   {op: "status"}: ready = that lot's PizzaDeliverySituation is in its Waiting state with the worker on the lot, the box
    //     in his hand and no Sim with a ReceivePizza aimed at him. EA pushes that interaction on a household Sim when the bell
    //     rings (PizzaDelivery_RouteToFrontDoor.Run, FindSimForPizza), also with autonomy off; such a Sim is reset here (the
    //     reset of the receiving Sim that docs/2528 is about), so the poll until ready is part of the set-up.
    //   {op: "run"}: in one call: what EA's ReceivePizza.Run does before its walk to the door (DeliveredPizza = true, "Receive
    //     Pizza" removed from the worker), EA's private Waiting.TimeToLeave once (the ServiceLength alarm's callback; the fix's
    //     hook when on), and the line: the delivery's state and flag after the alarm, counter deltas.
    //   {op: "undo"}: EA's failure-path state back (flag clear, "Receive Pizza" on the worker).
    public static partial class Handlers
    {
        delegate void PzfVoidFn();

        static void RegisterForcePizzaReceiveStuck() { Dispatcher.Register("pizzareceivestuck_force", ForcePizzaReceiveStuck); }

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

        // Sims with a ReceivePizza aimed at the worker, running or queued (what the fix's PzsReceiveActive looks for)
        static List<Sim> PzfReceivers(Sim worker)
        {
            List<Sim> found = new List<Sim>();
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
            {
                if (s == null || s.HasBeenDestroyed || s.InteractionQueue == null) continue;
                foreach (InteractionInstance ii in s.InteractionQueue.InteractionList)
                    if (ii is PizzaDeliverySituation.ReceivePizza && ii.Target == worker) { found.Add(s); break; }
            }
            return found;
        }

        static object ForcePizzaReceiveStuck(Args a)
        {
            RequireLive();
            string op = a.Str("op", "status");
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
                List<Sim> receivers = p == null ? new List<Sim>() : PzfReceivers(p.Worker);
                foreach (Sim s in receivers) s.SetObjectToReset();
                r["receivers_reset"] = receivers.Count;
                r["ready"] = p != null && p.Child is PizzaDeliverySituation.Waiting && p.Worker.LotCurrent == lot && receivers.Count == 0
                    && p.PizzaBox != null && p.Worker.GetObjectInRightHand() == p.PizzaBox;
                r["state"] = p == null || p.Child == null ? "none" : p.Child.GetType().Name;
                return r;
            }
            if (op == "undo")
            {
                // off arm: give the delivery back its "Receive Pizza" and the flag EA's failure path sets, so the on arm can start over
                if (p != null && p.DeliveredPizza) { p.Worker.AddInteraction(PizzaDeliverySituation.ReceivePizza.Singleton, true); p.DeliveredPizza = false; }
                r["state"] = p == null || p.Child == null ? "none" : p.Child.GetType().Name;
                return r;
            }
            if (op != "run") throw new McpException("pizzareceivestuck_force: op must be request, status, run or undo");
            PizzaDeliverySituation.Waiting w = p == null ? null : p.Child as PizzaDeliverySituation.Waiting;
            if (w == null) throw new McpException("pizzareceivestuck_force run: no pizza delivery waiting on the home lot");
            if (p.PizzaBox == null || p.Worker.GetObjectInRightHand() != p.PizzaBox) throw new McpException("pizzareceivestuck_force run: the pizza guy does not hold the box");
            if (PzfReceivers(p.Worker).Count > 0) throw new McpException("pizzareceivestuck_force run: a Sim still has Receive Pizza queued (poll status until ready first)");
            int[] c = AppDomain.CurrentDomain.GetData("ts3fixes.counters") as int[];
            if (c == null || c.Length <= 14120) throw new McpException("pizzareceivestuck_force run: ts3fixes counters missing or too short");
            MethodInfo m = typeof(PizzaDeliverySituation.Waiting).GetMethod("TimeToLeave", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            if (m == null) throw new McpException("pizzareceivestuck_force run: Waiting.TimeToLeave not found");
            PzfVoidFn timeToLeave = (PzfVoidFn)Delegate.CreateDelegate(typeof(PzfVoidFn), w, m);  // bind-ok: private concrete method; MethodInfo.Invoke on the swapped body throws TargetException
            int[] before = new int[kPzfSlots.Length];
            for (int i = 0; i < kPzfSlots.Length; i++) before[i] = c[kPzfSlots[i]];
            p.DeliveredPizza = true;
            p.Worker.RemoveInteractionByType(PizzaDeliverySituation.ReceivePizza.Singleton);
            timeToLeave();
            string state = p.SituationExited ? "exited" : p.Child == null ? "none" : p.Child.GetType().Name;
            bool delivered = p.DeliveredPizza;
            string deltas = "";
            for (int i = 0; i < kPzfSlots.Length; i++)
            {
                int d = c[kPzfSlots[i]] - before[i];
                r[kPzfNames[i]] = d;
                deltas += ", " + kPzfNames[i] + " +" + d;
            }
            string verdict = state == "Waiting" && delivered ? "BROKEN" : !delivered ? "FIXED" : "NOBUG";
            r["line"] = "pizzareceivestuck force (switch " + (ModOn("pizzareceivestuck") == true ? "on" : "off") + "): after TimeToLeave the delivery is " + state + ", delivered flag "
                + (delivered ? "set" : "clear") + deltas + "; verdict: " + verdict;
            return r;
        }
    }
}
