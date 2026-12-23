# 2093. Situation steps that exit without returning (`adoptexit`)

2026-12-18. Built from code, not yet run in game. Switch `adoptexit` (tuning `kAdoptExit`), default off.
Counters 9981-9984 (registry `fixes-9970`). Code: `mods/ts3fixes/src/AdoptExit.cs`, rule `AdoptExitCore.cs`.

Claim marks: **[verified]** = read in the decompiled game code; **[inferred]** = our reading, not checked in game.

## 1. The bugs

### Adoption worker and a fire [verified]

`SocialWorkerAdoptionSituation+RouteToLot.OnRoute` runs when the adoption worker arrives. If the lot has a fire, the
worker says so ("FireOnLot"), is sent to drive away (`OnRouteAway` -> `WaitToRoute`, so she comes back later) and the
step calls `Exit()`. There is no `return`, so the step goes on:
- With an adult on the lot, it starts `InstantiateNewKid` (the adoption picker) on the situation it just left, during
  the fire.
- Otherwise it shows "no adult on the lot" and sends her to drive away a second time.

The same branch in `SocialWorkerPetAdoptionSituation` has the `return`.

### Protest police with no organizer [verified]

`ImprovedProtestSituation+ProtestOutcomeBrokenUpByPolice.Init` calls `Exit()` when `parent.OrganizerAsSim()` is null (the
organizer's Sim is gone). It then calls `sim.ShowTNSIfSelectable(...)` on that null Sim, which is a
NullReferenceException and a script error.

### Sibling scan

A scan of every decompiled `Exit();` followed by more code in the same method found 86 sites. Most end a callback.
- Certain and fixed here: the two above.
- `PizzaDeliverySituation+RouteToLot.OnDrove` (a null pizza box after `CreateObjectOutOfWorld("FoodPizza")`) is certain
  too, but reachable only with a missing game resource, so it is left as EA wrote it.
- Not certain, so not touched: field trip, film set, autograph and vaccination `Init` with a null `Lot` (the code that
  follows may tolerate it), `SneakOntoLotSituation`, `GenericPrivacySituation` and `DaycareWorkdaySituation`.

## 2. The fix

- When the condition of EA's exit branch holds, EA's branch runs as EA wrote it, then the step returns:
  - adoption: the notice, EA's drive-away with EA's own `OnRouteAway` callback, `Exit()`;
  - protest: `FinishedProtestCleanup()`, `OutcomeFinished()`, `Exit()`, the calls of EA's own ending in `OnCopFailedToArrive` (changed
    2026-12-22: a bare `Exit()` left the jig, the signs and the pulse alarm on the lot). The same ending when no police Sim is
    free, where EA's step returns and the protest stays, with its signs and its pulse, until 4:00 in the morning: every day at that hour
    (`kScheduleHour`, shipped value 4) `ScheduleTodaysprotest` ends every protest whose time was up. A vacation world has no
    such clean-up. [verified]
- Every other case runs EA's code unchanged.
- Every Sim (EA bug fix: a step EA already ended does not run on).
- Rule and self-check: `AdoptExitCore`, `tools/selftest/adoptexit`.
- Counters: [9981] adoption fire visits stopped, [9982] would stop (switch off), [9983] protest police steps stopped,
  [9984] errors.

## 3. Test

1. Repro `adoptexit-check` (any world) arms the switch and reads the hooks and counters back.
2. Live adoption case:
   1. Phone to adopt with an adult at home.
   2. Start a fire on the lot (`FireManager.AddFire` on a stove) just before the worker's arrival.
   3. Must, switch off: the adoption picker opens after the fire notice (`would` +1).
   4. Must, switch on: she drives away and comes back later (`adoptstopped` +1).
3. Protest case: a University protest broken up by police after the organizer's Sim was deleted. Must: the script
   error happens only with the switch off.

## 4. Beside a gameplay core mod

A widely used gameplay core mod (simler90's Gameplay Core Mod) replaces `ProtestOutcomeBrokenUpByPolice.Init` and ends both
cases itself. The protest half acts on EA's body only (`BodyOwner.cs`, docs/11900); on any other body the installed method runs
untouched. That also explains the load of 2026-12-21: the off arm saw no exception because the mod's body ran, not because an
organizer was there. The repro needs a load without the mod. `RouteToLot.OnRoute` (the adoption half) is not changed by the mod.
