# 2528: the pizza guy leaves when the receiving Sim was reset (`pizzareceivestuck`)

2026-12-21. Built from decompiled code. NOT RUN in game. Switch `pizzareceivestuck` (tuning `kPizzaReceiveStuck`), default ON because it restores EA's intended behavior. Counters 13350-13353 (13354-13359 spare). Code: `mods/ts3fixes/src/PizzaReceiveStuck.cs`, check `PizzaReceiveStuckChecks.cs`. Corrects docs/604's "not a bug" note on this flag.

## Cause

- [verified, decompiled `PizzaDeliverySituation.ReceivePizza.Run`] Run sets `DeliveredPizza = true` and removes "Receive Pizza" from the worker, then calls `BeginSocialInteraction`, which routes the household Sim to the pizza guy.
- Only a `false` return of `BeginSocialInteraction` undoes that (`Target.AddInteraction(Singleton)`, `DeliveredPizza = false`). `ReceivePizza` has no `Cleanup`.
- A reset or abort of the receiving Sim while it routes or animates (EA's stuck-Sim reset, a route-fail reset, a mod reset) throws out of Run: the flag stays true and the interaction stays removed.
- [verified, `Waiting.TimeToLeave`] While `DeliveredPizza` is true, the alarm re-arms itself every `ServiceLength` (1 h) as `AlwaysPersisted`, so it survives saves. It never takes the `Leave` path.
- A reset after the hand-over animation (during the optional route back into the lot) also skips EA's `ChargeForService` and `HangAroundBeforeLeaving`.

Effect: the pizza guy stands at the door for good. Nobody can take the pizza, nobody is charged, and the busy service blocks any new pizza order. [inferred] EA meant the failure restore to cover any Run that did not finish.

## Fix

At `Waiting.TimeToLeave`, when `DeliveredPizza` is true and no Sim has a `ReceivePizza` aimed at the worker running or queued (so a hand-over in progress is never touched):
- the worker still holds the pizza box: EA's own failure-path restore (`AddInteraction(ReceivePizza)`, `DeliveredPizza = false`), then EA's `TimeToLeave` runs and takes its normal `Leave` path (pizza left on the floor, charged);
- the box was handed over: EA's success tail (`NPCLeavingMessage`, `ChargeForService`, then `HangAroundBeforeLeaving`);
- the box is gone: EA's `Leave` state (drive away).

No EA tuning value changes. No walk teleport: the worker leaves through EA's own `DriveAwayInServiceCar`. The hook goes in only when the switch is on at load.

## Proof status

Forced repro `pizzareceivestuck-force`, queue `tools/harness/queues/force-pizzareceivestuck-1221.json` (Baseline-SV-Spring).
Not yet proven in game. The runs of 22 to 26 December showed EA's stuck state in the off arm but counted no would: when the
bell rings EA pushes Receive Pizza on a household Sim (`PizzaDelivery_RouteToFrontDoor.Run`, also with autonomy off), and with
that queued the fix rightly leaves the delivery alone. Since 2026-12-26 the set-up resets that Sim first. The agent step `pizzareceivestuck_force` orders EA's pizza, waits for the
pizza guy at the door, makes the state a reset receiver leaves and runs EA's `TimeToLeave` once per arm. Off: he keeps
waiting with the flag set, counter 14120 (would) +1. On: the flag is clear and he leaves, 13350 (fixed) +1, 13353 (errors)
stays 0. `PizzaReceiveStuckCheck("result")` logs the counter line.
Twin (not built): push ReceivePizza on a household Sim and `ResetAndCancel` it mid-route.

## Overlap

`serviceleave` (docs/564 §1) re-arms other service alarms and does not touch this one (AlwaysPersisted). None in NRaas or simler90 found.
