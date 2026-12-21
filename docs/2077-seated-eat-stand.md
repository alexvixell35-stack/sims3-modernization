# 2077. Raw food eaten on a sofa: stand up first (`seateatstand`)

2026-12-18. Built from code, not yet run in game. Switch `seateatstand` (tuning `kSeatEatStand`), default off.
Counters 9900-9903 (registry `fixes-9900`). Code: `mods/ts3fixes/src/SeatEatStand.cs`, rule `SeatEatStandCore.cs`.

Claim marks: **[verified]** = read in the decompiled game code; **[inferred]** = our reading, not checked in game.

## 1. The bug

- **Player report** (2026-12-17): a Sim ate a life fruit while sitting on a sofa; "after that his animation did a weird
  slide back on the couch".
- **What EA's eat does on a seat** [verified]: `Eat.RunInternal(true)` (an ingredient eaten from the inventory) takes the
  seated branch when `Posture.Satisfies(Sitting)`: `PickUpIngredientFromInventory` and `Ingredient.EatIngredientInHand`.
  Both use `Ingredient.GetEatIngredientSMC`, which sets the `EatIngredient` jazz parameters `standing`, `diningChair`
  (sitting and not an `IChairBarStool`) and `barStool` only. A sofa, loveseat or living chair (`SitData.SitStyle.Living`)
  therefore runs the dining-chair branch with the sofa's IK suffix.
- **Why it slides** [inferred, no jazz reader here]: the dining-chair eat is played in the upright dining pose; the
  sofa's own idle is the lounging living pose, so the Sim visibly slides back when the eat ends. EA has no living-seat
  eat animation for raw food (`EatHeldFood.GetPostureParam` has an `EatingPosture.living` for plated food, this machine
  has none).
- **Same shape** [verified]: `PlantableNonIngredient+Eat.RunInternal` (`GetEatNonIngredientSMC`, the same
  `EatIngredient` machine) and `PoisonedApple+PoisonedAppleEat.RunBodyForEat` (its own copy of the parameters). Every
  raw ingredient, plantable and the poisoned apple, not just life fruit.

## 2. The fix

In the seated inventory branch, when the seat is neither a dining chair nor a stool (`SeatEatStandCore.Seat`: a
`SittingPosture` whose `SitStyle` is `Living`, not an `IChairBarStool`), the hook takes EA's own non-inventory branch
of the same method: `ChildUtils.SetPosturePrecondition(this, Standing)` and
`InteractionQueue.PushAsContinuation(this, mustRun: false)`, then returns true. EA's posture transition stands the Sim
up, and the continuation runs EA's standing inventory eat (`CarrySystem.PickUpFromSimInventory`). No new animation data.

Left to EA: dining chairs and stools (their animation fits), a sitting posture that is not a `SittingPosture` (hot tub,
pool bar), a right hand that is not empty (EA returns false first), an eat that is not from the inventory (EA already
stands the Sim up there). Every Sim, household included: an EA bug fix with no teleport, fake or save change.
Counters: [9900] stood up, [9901] would stand (switch off), [9902] errors (EA's code ran), [9903] spare.

## 3. Checks

- Self-test `node tools/selftest/seateatstand/run.ts`: seat classes and the decision, with mutants.
- Repro `seateatstand-check`: hooks 3/3 and the switch read back (`Fixes.SeatEatStandCheck`). The live case needs a Sim
  seated on a sofa with a fruit in its inventory: Eat from the inventory, off = seated eat and the slide, on = the Sim
  stands, eats standing, [9900] +1.
- Forced repro `seateatstand-force`, queue `tools/harness/queues/force-pr1167-1221.json`. The agent step
  `seateatstand_force` seats the active Sim on a sofa of its lot with EA's Sit, puts one raw Apple in its inventory and
  queues EA's Eat on it. Off: would 9901 goes up. On: fixed 9900 goes up. Errors 9902 stay 0.
  `SeatEatStandCheck("result")` writes one line to ts3native.log; the counter dump names `seateatstand_would`,
  `seateatstand_fixed`, `seateatstand_errors`. Built from code, not yet run in game.
