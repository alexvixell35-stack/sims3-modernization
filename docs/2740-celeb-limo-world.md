# 2740. celeblimoworld: a celebrity household Sim gets a limo where EA allows no cars

2026-12-22. Code-read fix, built, offline checks pass, NOT RUN in game. Switch `celeblimoworld`, default ON (EA intent).
Counters 29900-29903. Forced repro `celeblimoworld-force`, queue `tools/harness/queues/force-celeblimoworld-1222.json`.

## 1. The bug [verified, decompiled]

`Sim.GetVehicle(Lot, bool)` picks a vehicle in this order: the vehicle the running interaction selected, a vehicle the
Sim owns and can use (skipped for a household Sim that carries something), then a hired one.

- Player path (not `IsNPC`): `Vehicle.CreateTaxi()` when `CelebrityLevel < kMinCelebrityLevelForLimo`, otherwise
  `CarNpcManager.CreateNpcCarWithDriver(Limo)`. The same choice is repeated once when the first result is null or destroyed.
- `Vehicle.CreateTaxi()` is the only call on that path that asks `Vehicle.WorldHasSpecialCarRules`: in China and at
  University it builds a taxi bicycle, in Egypt and France a taxi scooter. The limo branch never asks.
- NPC path (`GetNpcVehicle`): the world rule is tested before the celebrity test, and
  `Car.IsPermittedForNPCUseInCurrentWorld` is false in those four worlds.
- Shipped tuning: `kMinCelebrityLevelForLimo` = 4 (code default 3).

Effect: a household Sim with 4 or 5 celebrity stars, on vacation or at University, rides a limo with a driver in a world
where every other Sim, NPC celebrities included, is on a bicycle or scooter.

## 2. The fix

`CelebLimoWorld.cs`. While `Sim.GetVehicle` runs for a non-NPC Sim in a world with special car rules:

1. A `CreateNpcCarWithDriver(Limo)` request made from inside it is answered with null. No car and no driver Sim are built.
2. When GetVehicle then has nothing to return, the result is `Vehicle.CreateTaxi()`: the call EA makes below limo level.

Left to EA: the interaction's vehicle, an owned vehicle, the child bicycle, every other world, every NPC, every other
caller of `CreateNpcCarWithDriver`. No tuning value is read or changed. No routing, lock or player order is involved.

Hooks: `CarNpcManager.CreateNpcCarWithDriver` (new, `LmwLimoHook`); the GetVehicle side rides `VlGetVehicleHook`
(VehicleLeaks.cs), which is always installed.

Default ON: it restores the rule EA applies to everyone else in these worlds (EA-intent rule 2026-12-21; cars and taxis
are the user's top priority, 2026-12-22).

## 3. Counters

| Slot | Meaning |
|---|---|
| 29900 | limos replaced by the world's taxi (fixed) |
| 29901 | limos given in a special-rules world with the switch off (would) |
| 29902 | errors |
| 29903 | GetVehicle calls of non-NPC Sims in a special-rules world (seen) |

29904-29909 spare. The slots were written by hand under the registry lock: the contributor counter range is full.

## 4. Proof

Forced repro `celeblimoworld-force` (agent step `celeblimo_force`): a real trip to France, then EA's own
`sim.GetVehicle(lot, false)` for the active Sim with its celebrity level field raised to the limo level for that one call.

- Switch off: a car comes back, `would` 29901 goes up, verdict BROKEN.
- Switch on: the taxi scooter comes back, `fixed` 29900 goes up, verdict FIXED.
- Errors 29902 must stay 0.

The step refuses a Sim that carries something or has its own vehicle there, because EA picks that first.
Harness check: `Ts3Fixes.Fixes.CelebLimoWorldCheck("run" | "result")`.

## 5. Siblings checked

- `PassportPickupSituation`, `PassportReturnHomeSituation`, `PassportPickupReturnedSimSituation`,
  `PassportHostSimSituation`, `DancerServiceSituation`: they build limos without the world test, but they run in the
  home world only. No change.
- `MovingWorldUtil`, `OccultFrankenstein`: they use `Vehicle.CreateTaxi()`, which has the world test.
- `HoverScooterTaxi` / `AdultHoverScooterTaxi` (lead A4, hover taxi scooters never created): not built. No script or
  tuning names a catalog instance for them, so the object to create cannot be verified from code.

## 6. Larger worlds

No world-size assumption: one flag and one counter per GetVehicle call.
