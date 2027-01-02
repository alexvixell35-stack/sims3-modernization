# 12800. Animals nobody sees: orders that never end, and walks that take all day (2027-01-02)

Status (first game run 2 January 2027, multi-29i, Sunset Valley): `petlonghomeall` PASSED, off and on. `needclock` is NOT proven: its off arm showed nothing (SETUP), its on arm never ran. Fix and check were repaired after the run. In the second run (multi-29m, the same day) `needclock-force` did not start, in neither arm, because of a fault in its entry in `repros.json`; that is repaired. `petlonghomeall-force` was not part of that run. Source `mods/ts3fixes/src/NeedClock.cs`, check `NeedClockChecks.cs`. No tuning file changes. Mutation run: skipped.

| Switch | Default | Counters |
|---|---|---|
| `needclock` | on | 126240-126242: asked after the time was over (off) / orders ended (on) / errors |
| `petlonghomeall` | on | 126245-126249: would (off) / animals placed (on) / errors / refused / strays faded |

126243 and 126244 are spare.

## needclock: a bug of the game

- A gallop, a drink, a meal of hay and a nap have a `CommodityStage`. It is done when the need is full, and `CommodityStage.IsComplete` reads the need itself.
- Needs are updated by `Autonomy.Update`. In full detail `SimUpdate` calls it. In low detail only `Autonomy.RunAutonomy` does, and that runs between two orders. During an order the need stands still, so the answer stays no.
- Who asks for the end: `GallopAround.UpdateStages` (alarm, once a minute), and `InteractionInstance.UpdateLoop` (from `DoLoop`) for the trough (`WaterTrough.DrinkWater`), the pond (`Terrain.DrinkFromPondHelper`), both drinks at the water jump (`WaterJump`), hay (`HayPile`), `HorseNap`, and the sleep of cats in `PetBed` and `SleepAndNapOnObject`. All of them go through `CommodityStage.IsComplete`, so there is one hook.
- For a gallop `TotalTime` is wrong as well. It counts only the 5 an hour that the order adds itself (`kHorseExerciseIncreasePerHour` in the game's tuning file; the 200 in the code is never used): 30 hours from -50. What fills the need is `Motive.UpdateMotiveWithDecay`: 2 more at each update of a galloping horse (`kHorseExerciseIncreaseGalloping`), at most one update a minute. Together 125 an hour, 72 minutes from -50. The first version of the fix went by `TotalTime` and would have let the gallop run on for a day. The drinks, hay and naps have their real rate in the order's own data (22 to 250 an hour), so `TotalTime` is right there.
- Dogs need nothing: their sleep has a `SleepStage`, which goes by the time.
- `DoLoop` has an end of its own for Sims in low detail: 420 minutes in the day, 120 at night. The gallop has none. In the logs one gallop took 22.6 hours, and `npcstallend` cut drinks and naps after 3 hours.
- Grazing in a meadow (`HorseGraze`) is a timed loop of 10 minutes. It ends by itself and needs nothing.

The stage works out at its start how long it takes (`TotalTime`). For a gallop `NclMinutes` takes the real pace instead, read from the same two tuning values, and at least the game's 20 minutes. When that time is over, the animal is in low detail and the order is autonomous, the answer is yes and the order ends as a success. The need is set to full, so that the stage and EA's own question agree. This does not last: before the next decision `Autonomy.RunAutonomy` calls `Update`, and in low detail that sets a need with a day curve to the curve's value (`Motive.AutoSatisfyMotive`). Left out: the played family, orders of the player, animals with a rider or carried, orders that do not fill their need (the time is endless). The mounted drink at the water jump is covered only without a rider.

## petlonghomeall: wider shortcut of our own

`petlonghome` (docs/656 §8.2) places an unseen pet on the way home, and wild horses on the way to a lot. Raccoons, deer and visiting horses walk for hours. `PlaBefore` asks the same question for

- raccoons and deer in `GoToLot` and `GoToCommunityLot`,
- an owned animal without company and outside any group in `VisitLot` to a house that is not the played family's.

Limits: animal, lot and way in out of sight, more than `kPetLongHomeMeters` (150 m) away, a safe place on the lot, not held, led or ridden, no order of the player to it, no played Sim with an order on it (`ScPlayerBusy`), one placing per animal in 6 hours. Everything is asked again after the search for a place. The last metres are walked. Houseboats, apartments, resorts and diving lots are left out.

A stray without a home walks to some lot only to fade out there. `virtualhome` ends that walk at its start when nobody sees the animal. The watchdog's pass now asks again on the way (`PlaStray`), with the same end. A stray that a played Sim has an order on is left alone. It needs the switch `watchdog`.

The old bodies of `VisitLotHook`, `GoToLotHook` and `GoToCommunityLotHook` are kept as `RunHook_v037` (docs/1021).

## Checks

- `needclock-force`: an unseen horse on open land, exercise 25, the game's own gallop. Off: still at it after 75 minutes, at least 120 m done and 20 m of them in the last 15 minutes, need not full, BROKEN. On: ended by the fix after about 36 minutes with the need full, FIXED. Neither has been seen in the game yet.
  - First run, off arm: the gallop at a house was over after 1 minute, exercise still -50, SETUP. Why is not proven: the check did not write down the exit reason, and the log has no line about it. Two causes fit the code.
    - A failed way (more likely). A gallop goes on only while the game finds the next way of 60 m in legs of 10 to 20 m. `GameObject.ValidRoamingPathPoint` refuses a leg that ends on another lot than the horse stands on, or in water; the game then turns the direction round and, if that fails too, gives up. A house lot has little room for that.
    - A stress moodlet (starving, dehydrated, tired, exhausted). `GallopAround` asks `HorseHasStressBuffs` before each way and then ends without an exit reason. The horse was new, so this is less likely.
  - Second run (multi-29m): not started. `repro.ts` refuses an entry with a key it does not read, and the sample answers (`regexCases`) stood on two steps and not on the entry. They are moved. `fixes-require.ts` and `fix-repro-check.ts` both passed with the fault in it: `fixes-require.ts` reads `regexCases` only on the entry. `ignoredKeys` in `repro-loop.ts` finds it without the game; `queue.ts` asks it too, also with `--dry-run`, but this run did not go through `queue.ts`.
  - Now: the check looks for the widest unseen fields of the town (land between the lots, at least 60 m free in eight directions, 300 m from the played Sim). It sets the horse down within 15 m and asks the game's own search for a way three times. A field where that fails, or where the horse is in view or in high detail, is skipped: 40 are looked at. Hunger, thirst and energy are filled. At most 8 gallops are tried; one whose way ran out, that somebody saw or that hardly moved shows nothing and the next field is taken.
  - The active lot can be the land between the lots, and then every horse there counts as seen. The check turns the camera to the played house first and answers SETUP with that reason if it does not help.
  - The answer names for each try: way found, minutes, metres, exit reason (read once more after the end), the need as a number, stress moodlets before and after, when the fix is due, and how often the fix acted. It also counts the skipped fields by reason.
  - Time: no new gallop starts after 240 sim-minutes, so an arm takes at most about 325. In multi-29i the clock went from 802.9 to 840.0 in 42 seconds, about 0.9 sim-minutes a second, so that is about 6 minutes. The repro gives up after 900 seconds for each arm.
  - When a step of either check fails, the switch goes back on and the test Sims are taken out of the town. If the step is still at work when the repro gives up (a stopped clock), they are taken out when it ends; until then `petlonghomeall-force` in the same game gets the answer "running" and gives up after 300 seconds. This cleanup has not run in the game yet.
- `petlonghomeall-force`: a raccoon gets the game's own `GoToLot` to a far house; the horse's visit is asked directly (simulated, a real visit needs someone at home). Off: both not there after 8 minutes, BROKEN. On: both there, FIXED. Run of 2 January 2027: the goal was 750 m away; off BROKEN, on FIXED (there at once), and nothing was placed that must not be. Both arms, never placed: a horse with company, a horse and a raccoon a played Sim has an order on, a raccoon sent by the player, a horse a second time within 6 hours. A stray cat is asked the watchdog's question directly (simulated): with an order of a played Sim on it, it stays; without, off: stays, on: gone. Not tested: a group, the watchdog's own pass over a stray, carried or ridden animals.

## Not covered

- `needclock-force` tries only the gallop. Drink, hay, nap and the sleep of cats go through the same hook but have no run of their own.
- A horse with the trait EquineZen fills the need faster in a seen gallop (times 1.3). `NclMinutes` leaves that out, so its unseen gallop is a little longer.
- The animal may take the same order again at its next decision, when the day curve of the need is low at that hour. Which needs of animals have a curve was not checked.
- The older `petlonghome` (pets on the way home, wild horses) does not ask for orders of played Sims on the animal.
- Raccoons, deer and visiting horses that are seen at the start and out of sight later: they are asked only at the start.
- The chain that sends every wild horse to the same mailbox.
- A rider and a horse who stand without an order.

To watch: how often the same animal repeats an order that `needclock` ended; a raccoon that arrives at once may visit more lots a day and so empty more bins.
