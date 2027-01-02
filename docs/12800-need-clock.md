# 12800. Animals nobody sees: orders that never end, and walks that take all day (2027-01-02)

Status: built from code, not yet run in game. Source `mods/ts3fixes/src/NeedClock.cs`, check `NeedClockChecks.cs`. No tuning file changes. Mutation run: skipped.

| Switch | Default | Counters |
|---|---|---|
| `needclock` | on | 126240-126242: asked after the time was over (off) / orders ended (on) / errors |
| `petlonghomeall` | on | 126245-126249: would (off) / animals placed (on) / errors / refused / strays faded |

126243 and 126244 are spare.

## needclock: a bug of the game

- A gallop, a drink, a meal of hay and a nap have a `CommodityStage`. It is done when the need is full, and `CommodityStage.IsComplete` reads the need itself.
- Needs are updated by `Autonomy.Update`. In full detail `SimUpdate` calls it. In low detail only `Autonomy.RunAutonomy` does, and that runs between two orders. During an order the need stands still, so the answer stays no.
- Who asks for the end: `GallopAround.UpdateStages` (alarm, once a minute), and `InteractionInstance.UpdateLoop` (from `DoLoop`) for the trough (`WaterTrough.DrinkWater`), the pond (`Terrain.DrinkFromPondHelper`), both drinks at the water jump (`WaterJump`), hay (`HayPile`), `HorseNap`, and the sleep of cats in `PetBed` and `SleepAndNapOnObject`. All of them go through `CommodityStage.IsComplete`, so there is one hook.
- Dogs need nothing: their sleep has a `SleepStage`, which goes by the time.
- `DoLoop` has an end of its own for Sims in low detail: 420 minutes in the day, 120 at night. The gallop has none. In the logs one gallop took 22.6 hours, and `npcstallend` cut drinks and naps after 3 hours.
- Grazing in a meadow (`HorseGraze`) is a timed loop of 10 minutes. It ends by itself and needs nothing.

The stage works out at its start how long it takes (`TotalTime`). When that time is over, the animal is in low detail and the order is autonomous, the answer is yes and the order ends as a success. The need is set to full, so that the stage and EA's own question agree. This does not last: before the next decision `Autonomy.RunAutonomy` calls `Update`, and in low detail that sets a need with a day curve to the curve's value (`Motive.AutoSatisfyMotive`). Left out: the played family, orders of the player, animals with a rider or carried, orders that do not fill their need (the time is endless). The mounted drink at the water jump is covered only without a rider.

## petlonghomeall: wider shortcut of our own

`petlonghome` (docs/656 §8.2) places an unseen pet on the way home, and wild horses on the way to a lot. Raccoons, deer and visiting horses walk for hours. `PlaBefore` asks the same question for

- raccoons and deer in `GoToLot` and `GoToCommunityLot`,
- an owned animal without company and outside any group in `VisitLot` to a house that is not the played family's.

Limits: animal, lot and way in out of sight, more than `kPetLongHomeMeters` (150 m) away, a safe place on the lot, not held, led or ridden, no order of the player to it, no played Sim with an order on it (`ScPlayerBusy`), one placing per animal in 6 hours. Everything is asked again after the search for a place. The last metres are walked. Houseboats, apartments, resorts and diving lots are left out.

A stray without a home walks to some lot only to fade out there. `virtualhome` ends that walk at its start when nobody sees the animal. The watchdog's pass now asks again on the way (`PlaStray`), with the same end. A stray that a played Sim has an order on is left alone. It needs the switch `watchdog`.

The old bodies of `VisitLotHook`, `GoToLotHook` and `GoToCommunityLotHook` are kept as `RunHook_v037` (docs/1021).

## Checks

- `needclock-force`: an unseen horse, exercise -50, the game's own gallop. Off: still at it after 75 minutes, BROKEN. On: over after about 45 minutes with the need full, FIXED.
- `petlonghomeall-force`: a raccoon gets the game's own `GoToLot` to a far house; the horse's visit is asked directly (simulated, a real visit needs someone at home). Off: both not there after 8 minutes, BROKEN. On: both there, FIXED. Both arms, never placed: a horse with company, a horse and a raccoon a played Sim has an order on, a raccoon sent by the player, a horse a second time within 6 hours. A stray cat is asked the watchdog's question directly (simulated): with an order of a played Sim on it, it stays; without, off: stays, on: gone. Not tested: a group, the watchdog's own pass over a stray, carried or ridden animals.

## Not covered

- The animal may take the same order again at its next decision, when the day curve of the need is low at that hour. Which needs of animals have a curve was not checked.
- The older `petlonghome` (pets on the way home, wild horses) does not ask for orders of played Sims on the animal.
- Raccoons, deer and visiting horses that are seen at the start and out of sight later: they are asked only at the start.
- The chain that sends every wild horse to the same mailbox.
- A rider and a horse who stand without an order.

To watch: how often the same animal repeats an order that `needclock` ended; a raccoon that arrives at once may visit more lots a day and so empty more bins.
