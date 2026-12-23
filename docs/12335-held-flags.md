# 12335: objects that stay busy for ever after an order was broken off

2026-12-23. Decompiled, built, **not run in game**. Branch `fix/stuckflags1223`, code `mods/ts3fixes/src/HeldFlags.cs`, checks `HeldFlagsChecks.cs`.
Four switches, all ON by default (EA bug fixes). Counters are would / fixed / errors.

| Switch | Counters | What the player sees | Cause |
|---|---|---|---|
| `doorbellstuck` | 117431-117433 | nobody can walk through a (front) door any more, also after a load | `Door.ChangeDoorbellSound.Run` sets `Door.IsUpgrading` and clears it as its last line; `DoorPortalComponent` blocks the door while it is set; the flag is saved |
| `icecreamstuck` | 117434-117436 | the Store ice cream maker is "in use" for ever | `mIceCreamBeingMade` is cleared only by the timer of the batch. A reset deletes the timer. **Cancel (or an empty name) in the window for a new flavor's name** never starts one: no reset is needed |
| `slothackstuck` | 117437-117439 | the changed odds of a Store slot machine stay for good, hack and sabotage are never offered again | both flags are cleared only by timers of the type `DeleteOnReset`; the class has no `DoReset` |
| `partyhostdied` | 117440-117442 | after a load the guests stay when the host dies | `HouseParty` signs up for the event in its constructor only; EA's list of listeners starts empty at each load. `WeddingCeremony` and `ParentsLeavingTownSituation` sign up again in `PostLoad` |

## Is the object reset together with the Sim?

| Case | Object reset? |
|---|---|
| Sim reset by the game, by the player's cheat, by a script error | yes: `Sim.DoReset` adds the target of the current order when the Sim is in its use list |
| Object reset alone | yes, and its users are reset with it |
| Sim deleted (`Sim.Destroy`) | **no**: only the order's `Cleanup` runs |
| Sim leaves early for a trip (`IsEarlyDepartureSim`) | **no**: `DoReset` returns at once |
| Sim dies | the order gets an exit reason and ends normally |

So `Door.DoReset` would miss two cases. The order's own `Cleanup` runs in all of them, so the door is freed there.

## Fix

A flag is cleared only when nothing that owns it is left: no Sim runs that order on that object (waiting orders don't count), and its timer is gone.

- **Door:** hook on `ChangeDoorbellSound.Cleanup`. No method of `Door` is hooked: every walk calls those. Only `IsUpgrading` is written, no lock.
- **Ice cream maker:** hook on its own `InUse`. When the flag is set without order and timer for 5 Sim minutes, the fields go back to idle, as at the end of EA's callback but without a batch. A timer of ours looks again 6 minutes after the first look, also when nobody asks. Cancel in the naming window ends the same way: no order, no timer, flag set; the churning sound that EA started stops too.
- **Slot machine:** hooks on the tests of play, hack and sabotage. EA's own `HackedCallback` / `SabotagedCallback` ends the hack; the flag is cleared even when the saved effect can't be stopped any more.
- **Party:** the saved listener goes back into EA's list. `PoolParty` has a second one of its own; it is covered too. A listener that is in the list already is not added again, and EA's own `CleanUp` takes it out when the party ends.
- **Existing saves:** one Sim minute after each load all four are checked by the same rule. A saved order that is running is recognised, because the queues are back by then.

**Our numbers, not EA's:** 1 Sim minute after the load, 5 and 6 Sim minutes for the ice cream maker (a timer that is due runs a moment later); a first look older than 12 (2 x 6) is forgotten and the wait starts again.

**Parallel autonomy:** `InUse` and the slot machine's tests may be asked by its worker thread; there the hooks only run EA's code and write nothing (`OnWorker()`).

## Downsides

- The ice cream maker is free about 6 Sim minutes after somebody (autonomy, the player's menu) first asks whether it is in use, not at once; until then it churns on after a Cancel. The batch is lost, as before.
- After a reset the effect of a hack on the slot machine stays until somebody wants to use the machine, or until the next load.
- `doorbellstuck`: an order that EA suspends skips `Cleanup`; then the load repairs the door. `partyhostdied`: a host who died unnoticed before the save was made is not made up for.

## Looked at, not built

- **Produce stand (`fvtendstuck`):** the premise is wrong. `FruitVeggieStand`, the only class made from `FVShoppingRegister`, has a `DoReset` that clears all three ids. What is left: a seller or customer who is *deleted* in the middle keeps his id there. Same for `LemonadeStand`.
- `IsUpgrading` exists only on `Door`; no other upgradable object has a flag of that kind.
- Roulette, poker and blackjack have the slot machine's fault; `roulettehackreset` (docs/587) covers them.

## Proof

Repros `doorbellstuck-force`, `icecreamstuck-force`, `slothackstuck-force`, `partyhostdied-force` (queue `stuckflags-1223`) and `doorbellstuck-saveload` (queue `doorbellstuck-saveload-1223`). They set the state that EA's order leaves, by hand:

- door: the order is put into a Sim's queue as running and ended as EA's queue ends it; no walk, no animation;
- Store objects: one in the world, else EA's class on a base game object; the reset is EA's own;
- party: the listener is taken out of EA's list and the event of the death is sent; nobody dies, no load;
- Cancel in the naming window: second part of `icecreamstuck-force`. It sets the state Cancel leaves; the window itself is never opened.

Not covered: the click on Cancel itself, a deleted Sim, trips, a save made while the order runs.
