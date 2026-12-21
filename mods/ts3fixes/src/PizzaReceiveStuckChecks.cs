using Sims3.Gameplay.Services;

namespace Ts3Fixes
{
    // pizzareceivestuck harness check (docs/2528). Read-only: nothing in the world changes.
    public static partial class Fixes
    {
        // PizzaReceiveStuckCheck run: EA as is while the pizza is not delivered or a ReceivePizza is still active; restore EA's
        //   failure path while the worker holds the box; EA's success tail once it was handed over; EA's Leave when the box is gone.
        //   live: pizza delivery situations now, and how many are stuck (DeliveredPizza with no ReceivePizza active).
        //   result  counters 14120 would, 13350 fixed (restored), 13353 errors, 13351 handed, 13352 gone; also written to ts3native.log
        public static object PizzaReceiveStuckCheck(string what)
        {
            int[] c = PatchCounters();
            string counters = "pizzareceivestuck: would 14120=" + c[kPzsWould] + ", restored 13350=" + c[13350] + ", handed 13351=" + c[13351] + ", gone 13352=" + c[13352] + ", errors 13353=" + c[13353];
            if (what == "result")
            {
                string line = "pizzareceivestuck result (switch " + (ShortcutOn("pizzareceivestuck") ? "on" : "off") + "): would " + kPzsWould + "=" + c[kPzsWould]
                    + ", fixed " + kPzsRestored + "=" + c[kPzsRestored] + ", errors " + kPzsErrors + "=" + c[kPzsErrors] + ", handed " + kPzsHanded + "=" + c[kPzsHanded]
                    + ", gone " + kPzsGone + "=" + c[kPzsGone];
                DiagLine(line);
                return line;
            }
            if (what != "run") return "pizzareceivestuck <run|result>";
            bool on = ShortcutOn("pizzareceivestuck");
            bool rows = PzsAction(false, false, true, true) == 0 && PzsAction(true, true, true, true) == 0 && PzsAction(true, false, true, true) == 1
                && PzsAction(true, false, true, false) == 2 && PzsAction(true, false, false, false) == 3;
            int sits = 0, stuck = 0;
            foreach (Sims3.Gameplay.Autonomy.Situation s in Sims3.Gameplay.Autonomy.Situation.sAllSituations)
            {
                PizzaDeliverySituation p = s as PizzaDeliverySituation;
                if (p == null || p.Worker == null) continue;
                sits++;
                if (p.DeliveredPizza && !PzsReceiveActive(p.Worker)) stuck++;
            }
            string verdict = !rows ? "UNEXPECTED" : on ? "FIXED" : "BROKEN";
            return "pizzareceivestuck check (switch " + (on ? "on" : "off") + "): rows=" + rows + "; live: " + sits + " pizza deliveries, " + stuck
                + " delivered with no ReceivePizza active; verdict: " + verdict + "; " + counters;
        }
    }
}
