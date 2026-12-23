# 12270: a given-up sneak-out, the sneaking walk, a child at curfew with a parent at work, a parent waiting for the police car

**Status:** built 2026-12-23 from code, NOT RUN in game. Source `mods/ts3fixes/src/TeenNight.cs`, checks `TeenNightChecks.cs`,
repros `ForceTeenNightHandlers.cs`. No tuning value changes, no numbers of our own. Counters are would / fixed / errors.

| Switch | Default | Slots | What it does |
|---|---|---|---|
| `sneakcaughtlate` | on | 115733 / 115734 / 115735 | a teen who gave up sneaking out is not caught hours later at home |
| `sneakwalkstuck` | on | 115736 / 115737 / 115738 | the sneaking walk ends when the household is switched, and is asked for once per sneak-out |
| `curfewparentwork` | on | 115739 / 115740 / 115741 | at curfew a child goes home instead of to the building where a parent works |
| `policeparentwait` | on | 115742 / 115743 / 115744 | the parent stops waiting when the police visit ends without the car |

115745-115762 are spare.

## sneakcaughtlate

- Cause: `Punishment.SneakOut` starts a watch (`mSneakOutBroadcaster`) that catches the teen when an adult of the household comes within 7 m
  (shipped: no end, also through walls). `PunishmentPostRun` ends the sneaking walk when the order ends, but not the watch.
- When: a grounded teen is sent off the lot, no adult is near, and the player cancels or the way fails while the teen is still at home. Hours
  later an adult comes by: the "tried sneaking out" notice, and what the teen does then is cancelled (homework, dinner).
- Fix: when an order ends, no other order of the teen runs any more, he is on the home lot and never got out (no Snuck Out moodlet), the watch
  is disposed, as EA's own `Cleanup` does. An immediate or inner order that ends while the way out still runs leaves the watch alone.
- Being caught on the way out, and on coming home, stays as it is.
- `sneakoutlistener` (docs/571 section 2) handles the left-over listener of the same case, #1405 the listeners after a load.

## sneakwalkstuck

- Cause: walk styles are counted (`SimRoutingComponent`). `SneakOut` asks for the sneaking walk; only `StopSimSneaking` takes it back, once, while
  `mIsSneaking` is set.
- (a) Household switch while a teen sneaks off: the Sim is no longer selectable, EA calls `Punishment.Cleanup` and drops the record. `Cleanup` takes nothing back,
  and the end of the order finds no record. (b) A second order with a goal off the lot starts inside the first: two requests, one taken back. Which orders of the
  menu do (b) was not looked up.
- Fix: before `Cleanup` and before a second `SneakOut`, EA's own `StopSimSneaking` runs when the record says that the Sim is sneaking.
- A Sim who already sneaks for good in an old save is not cured: the count doesn't say who asked.

## curfewparentwork

- Cause: `Sim.EnforceChildCurfew` runs for every child who is out from 22 to 6 (shipped). It takes the nearest adult of the household who is nearer than home, without
  asking what he does, and gives the child an order it can't cancel.
- **What happens at the building (read in the code, not seen in game):**
  - The order (`Sim.FollowParent`) is one walk to within 25 m (shipped) of the adult. It never enters a building.
  - A Sim in a building stands at the building's own position (`RabbitHole.PositionToHideSimInRabbitHole`), so the child ends up outside, in front of it.
  - Within 25 m the curfew rule gives no further order. The child stays outside until the shift ends.
  - The police don't come: `Police.CurfewCheck` looks at teens only.
  - Only when the walk fails does EA send the child home.
- So the child is stranded, and the switch is on.
- Fix: when EA's order goes to an adult whose current order is a shift in a building (`WorkInRabbitHole`, on the way there or inside), the order is cancelled. The
  child gets EA's rule again without such adults and without those who are at home: another adult who is out and nearer than home, else EA's own order home.
  A child who is already walking to a parent when that parent leaves for work turns round too (EA's order then sends it home).
- A child with an order of the player's in its queue is treated as EA does today.
- Left alone: a child who is already within 25 m of the building (EA gives no order then); a parent who is in a building for another reason (class, film), or whose
  job does not use `WorkInRabbitHole`.

## policeparentwait

- Cause: `PoliceSituation.BringTeensHome` gives a parent the order `Wait`, without an end. `OnTeenOutOfCar` ends it. When there is no place to put the teen at home, EA's branch
  cancels `Wait` for the teens, who have none, and goes to `Leave`. A visit that is broken off doesn't end it either.
- The player sees a parent who stands idle until his order is cancelled by hand.
- Fix: when a police visit goes to `Leave` or is cleaned up, a `Wait` of an adult at the teens' home or of their household is cancelled with EA's own call. In the normal end
  EA has already done so; a `Wait` that is ending is left alone.
- #1115 (docs/2040) replaces `LectureSim.Init` and `RoundUpTeens.Init`; none of its exits touches the parent's `Wait`. #1308 (`burglarstuck`) also hooks
  `PoliceSituation.CleanUp`; both run EA's body and don't touch each other's Sims.

## Not built: `tutorballoonqueue`

`tutorballoonalarm` (docs/587, on by default, in main) already starts the balloons with the tutoring and not when the order is queued.

## Saves

- `sneakcaughtlate` and `sneakwalkstuck` leave less in a save: a watch that is over, a walk request that nobody takes back. Whether the game saves both was not tested.
- `curfewparentwork` and `policeparentwait` add nothing of our own: only EA's orders are given or cancelled.
- By the call graph (swap-stack-audit) all six replaced methods can reach a place where the game may pause a script. If a save falls into
  such a moment, our hook is on the saved stack; `SavedStacks.cs` maps it back. That is why the load without the mod below is needed.
- Save test, before a merge, NOT RUN: `teennight-save` (queue `teennight-save-1223`, agent step `teennight_save`), with the switches on. One grounded teen has given up her
  way out at home, a second one sneaks out with EA's own order to a community lot, a child is on the way home at curfew; count, save, load, the same count. Then: the
  second teen leaves the lot and does not sneak outside, the child arrives, and an adult passes the first teen: her order goes on. After the load the count may also find
  the second teen out already, then without the walk. "NOT THROUGH" = one of them did not get there in time, no verdict on the walk.
- By hand, not a repro: load that save without the mod; it loads and the teen can be ordered. The repro has no part with the switches off.

## simler90

His core replaces `Punishment.IsSimGoingToSchoolOrWorkOrTraveling` and `ShouldApplySnuckOutMoodlet` (docs/data/mod-method-diff.csv). None of the methods hooked
here is in his table, so everything works beside it.

## Repros (none has run in game)

| Repro | What it does |
|---|---|
| `sneakcaughtlate-force` | A grounded test teen is ordered to another lot, the way fails at once, she gets another order and an adult comes by. |
| `sneakwalkstuck-force` | Sneaking starts, then the two calls EA makes at a household switch; then two orders inside one another. |
| `curfewparentwork-force` | An adult's order that counts as a shift stands in for a job; EA's curfew rule runs for a child 30 m or more away. |
| `policeparentwait-force` | EA's `BringTeensHome` with an NPC as policeman, then `Leave` at once. |

Expected: off `verdict: BROKEN`, on `verdict: FIXED`, errors 0. The household switch itself, a real night shift and a home without a land connection are not part of
the repros. The Sims are new members of the household and are taken away afterwards; don't save after a run.
