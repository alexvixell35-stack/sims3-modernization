using System;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.Interactions;
using Sims3.Gameplay.Services;
using Sims3.SimIFace;

namespace Ts3Fixes
{
    // pizzareceivestuck (tuning kPizzaReceiveStuck, ON by default, restores EA intent; docs/2528). The pizza guy leaves when
    // the Sim receiving the pizza was reset mid-hand-over.
    //
    // [verified, decompiled PizzaDeliverySituation] ReceivePizza.Run sets DeliveredPizza = true and removes "Receive Pizza"
    // from the worker before BeginSocialInteraction routes the household Sim to the door. Only the false return of
    // BeginSocialInteraction undoes that (AddInteraction, DeliveredPizza = false); ReceivePizza has no Cleanup, so a reset or
    // abort of the receiving Sim (stuck-Sim reset, route-fail reset, a mod reset) leaves the flag set and the interaction
    // gone. Waiting.TimeToLeave then re-arms its AlwaysPersisted alarm every ServiceLength forever because DeliveredPizza is
    // true: the pizza guy stands at the door for good, nobody can take the pizza, nobody is charged, and the busy service
    // blocks any new pizza order. A reset after the hand-over animation (during the optional route back into the lot) also
    // skips EA's charge and HangAroundBeforeLeaving.
    // Fix: at Waiting.TimeToLeave, when DeliveredPizza is true and no Sim has a ReceivePizza aimed at the worker running or
    // queued: if the worker still holds the pizza box, run EA's own failure-path restore (AddInteraction, DeliveredPizza =
    // false) and EA's TimeToLeave then takes its normal Leave path (pizza left on the floor, charged); if the box was handed
    // over, run EA's success tail (NPCLeavingMessage, ChargeForService, HangAroundBeforeLeaving); if the box is gone, EA's
    // Leave state (drive away). Nothing else changes; a hand-over in progress is never touched.
    //
    // Counters: [13350] restored (box still with the worker), [13351] handed over: charged and left, [13352] box gone: left,
    // [13353] errors, [14120] would: switch off at runtime, a delivered pizza with no ReceivePizza active at TimeToLeave and
    // EA's re-arm ran (the same read-only test as the on path; it runs only when DeliveredPizza is set at the alarm).
    // Check: PizzaReceiveStuckChecks.cs.
    public static partial class Fixes
    {
        const int kPzsRestored = 13350, kPzsHanded = 13351, kPzsGone = 13352, kPzsErrors = 13353, kPzsWould = 14120;

        static void ApplyPizzaReceiveStuck()
        {
            if (!ShortcutOn("pizzareceivestuck")) return;
            bool ok = Patch(typeof(PizzaDeliverySituation.Waiting), "TimeToLeave", null, typeof(PzsHook), "TimeToLeaveHook", "TimeToLeaveOrig");
            AppliedLog().Add("tuned: kPizzaReceiveStuck on: PizzaDeliverySituation.Waiting.TimeToLeave " + (ok ? "patched" : "MISSING"));
        }

        // Pure (also used by the check): 0 = EA as is, 1 = restore EA's failure path, 2 = EA's success tail, 3 = EA's Leave.
        internal static int PzsAction(bool delivered, bool receiveActive, bool boxAlive, bool workerHoldsBox)
        {
            if (!delivered || receiveActive) return 0;
            if (!boxAlive) return 3;
            return workerHoldsBox ? 1 : 2;
        }

        static bool PzsReceiveActive(Sim worker)
        {
            Type t = PizzaDeliverySituation.ReceivePizza.Singleton.GetType();
            foreach (Sim s in Sims3.Gameplay.Queries.GetObjects<Sim>())
            {
                if (s == null || s.HasBeenDestroyed || s.InteractionQueue == null) continue;
                foreach (InteractionInstance ii in s.InteractionQueue.InteractionList)
                    if (ii != null && ii.InteractionDefinition != null && ii.InteractionDefinition.GetType() == t && ii.Target == worker) return true;
            }
            return false;
        }

        public class PzsHook
        {
            public void TimeToLeaveHook()
            {
                int[] c = PatchCounters();
                try
                {
                    PizzaDeliverySituation p = ((PizzaDeliverySituation.Waiting)(object)this).Parent;
                    Sim w = p != null ? p.Worker : null;
                    if (p != null && w != null && p.DeliveredPizza)
                    {
                        bool alive = p.PizzaBox != null && !p.PizzaBox.HasBeenDestroyed;
                        int act = PzsAction(true, PzsReceiveActive(w), alive, alive && w.GetObjectInRightHand() == p.PizzaBox);
                        if (act != 0 && !ShortcutOn("pizzareceivestuck")) c[kPzsWould]++;  // EA's TimeToLeave below re-arms
                        else if (act == 1)
                        {
                            w.AddInteraction(PizzaDeliverySituation.ReceivePizza.Singleton, true);
                            p.DeliveredPizza = false;
                            c[kPzsRestored]++;  // EA's TimeToLeave below now takes its Leave path
                        }
                        else if (act == 2)
                        {
                            c[kPzsHanded]++;
                            p.NPCLeavingMessage(LeavingReason.NPCJobDone);
                            p.ChargeForService(delegate(Sim a, float x) { p.SetState(new PizzaDeliverySituation.HangAroundBeforeLeaving(p)); });
                            return;
                        }
                        else if (act == 3)
                        {
                            c[kPzsGone]++;
                            p.SetState(new PizzaDeliverySituation.Leave(p));
                            return;
                        }
                    }
                }
                catch (ResetException) { throw; }
                catch (Exception) { c[kPzsErrors]++; }
                TimeToLeaveOrig();
            }
            public void TimeToLeaveOrig() { } // the original
        }
    }
}
