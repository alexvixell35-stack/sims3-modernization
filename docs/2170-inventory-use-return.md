# 2170. Objects taken out of the inventory for an interaction come back after a reset (invusereturn, 2026-12-22)

Status: built from code, NOT RUN in game. Switch `invusereturn` (tuning `kInvUseReturn`), default ON because it fixes an
EA bug (lost objects). Source `mods/ts3fixes/src/InvUseReturn.cs`, check `Fixes.InvUseReturnCheck run|result`
(`InvUseReturnChecks.cs`).

## The bug

Shape: an EA method takes an object out of the actor's inventory, then yields (a clip or a route), and adds it back only
at its own normal end. The interaction has no `Cleanup` that puts it back. A Sim reset or a script error at the yield
unwinds past the add, and the object is left in no inventory.

| EA method | What it does | What a reset (or early exit) leaves |
|---|---|---|
| `Gem+CutWithMachine.RunFromInventory` [verified, decompiled] | `TryToRemove` of every gem in `mGemsToCut`, `AnimateSim("Enter")`, `AnimateSim("Exit")`, then `TryToAdd` per gem. `Cleanup` only clears the in-use marks and destroys the prop. | All selected gems ("cut all" is a full stack) out of the inventory and out of the world. They stay in the save as orphans. |
| `MagicFateBall+QuestionBase.RunFromInventory` [verified, decompiled] | `TryToRemove(Target)`; `if (PickResponse() == null) return false;`; `AnimateSim(...)`; `TryToAdd(Target)`. No `Cleanup`. | The ball is lost on a reset in the clip, and also on the plain early return when the question has no answer row. |
| `FireCrackersBase.PutDownFireworks` [verified, decompiled] | `TryToRemove(this)`, `FadeOut`, `RouteToObjectRadius`, swipe clip, `AddToWorld`. EA adds it back only when the route fails. | A reset in the route or the clip: out of the inventory, not yet in the world. |
| `BrainEnhancingMachine.PlaceInWorld` [verified, decompiled] | `RemoveByForce(this)`, `AddToWorld`, `SetOpacity(0)`, `DoRoute`, swipe clip, `FadeIn`. EA adds it back (`TryToAdd`, `RemoveFromWorld`, opacity 1) only when the route fails. | A reset in the route or the clip: an invisible machine standing in the world, gone from the inventory. |

No player log shows the case yet (a grep of the run logs for these frames found nothing); the bug is proven from the code.

## Fix

Each of the four methods gets a method swap with an original stub (the usual ts3fixes hook), installed only when the
switch is on at load. Before EA's body runs, the hook notes which of the objects the method is about to take are in the
actor's inventory (the gem list of the interaction's definition or the target; the firecracker; the machine). After EA's
body:

- **EA returned true:** nothing. The success path is EA's alone.
- **EA threw or returned false:** every noted object that is now valid, in no inventory, not parented and not in the
  world goes back into the actor's inventory with EA's own `Inventory.TryToAdd`, at opacity 1 (what EA's own failure paths
  do). The exception is rethrown, so the reset runs as before; the return value is EA's.
- **`PlaceInWorld` only, after a throw:** the machine EA left standing in the world goes back the way EA's failed-route
  branch does it: `TryToAdd`, then `RemoveFromWorld`, opacity 1. A `false` return there is EA's own handling and is left
  alone.

An object that is destroyed, parented (in a hand or a slot), already in an inventory, or (except for `PlaceInWorld`) in
the world is never touched. If the inventory refuses the object it stays as EA left it (counter 28776).

- Scope: all Sims, household included. Nothing here is a teleport, a fake or a skip; it keeps a player's own objects.
- No player order is blocked or changed: the hooks act only after EA's method has already failed.
- Fate ball used from the world (`Run` calls `RunFromInventory` after adding the ball to the inventory): after a reset the
  ball is in the Sim's inventory instead of lost. On the no-answer early return, `Run`'s own put-back then finds the ball
  in the inventory and returns it to its place, as EA wrote it.
- A runtime switch-off keeps the hooks in place; they then only count (28768) and leave EA's result.
- Unbounded worlds: per-call work on the interaction's own objects; nothing tied to world size.
- Other mods: simler90's core mod (reference copy) does not patch any of the four methods.

## Counters

| Slot | Meaning |
|------|---------|
| 28768 | would: a call that left objects lost, seen with the runtime switch off |
| 28769 | calls put right |
| 28770 | errors |
| 28771-28774 | calls put right per site: gem cut / fate ball / firecrackers / brain machine |
| 28775 | objects put back |
| 28776 | objects the inventory refused (left as EA left them) |

28777-28783 are spare. The contributor counter ranges in docs/registry.md have no free block, so this block was taken by
hand above every reservation and every origin branch (written to the shared reservation file under the registry lock).

## The rest of the remove-then-yield scan

The scan (inventory remove, then a yielding call, in one method; 91 methods in the 1.67 scripts) was triaged for this fix.
Only the four methods above are proven to lose the object.

- Cleanup or a `finally` restores [verified, read]: PoliceStation `GoToJail`, MeteorMagnet, Megaphone (3), HackySack (2),
  FirePit, AlchemyStation, ScientificSample (2), PetStone, CrystalFlower, StuffedAnimal (3), Tablet (4), PlayCatchObject,
  MinorPet, EscapeDust, VRGoggles, SnakeCharmingBasket, MysteriousDeviceDoor, KeystonePanel, PadTieNode, MoodModifier,
  BandInstrumentSituation, MagicWand practice (`ForceAdd` in Cleanup), AlchemyPotion throw, the research-station
  experiment (`OnRemoveTargetOnTray` from Cleanup).
- The object is used up or handed over by design (food, potions, bait, coupons, ingredients, buried or given objects,
  the freed genie's lamp): Potion (2), Deodorant, Morsel, EatRaw, Kelp, MermadicKelp, CandyBar, StinkJuicePotion,
  FragmentedObject, RockGemMetalBase (2), HaveFishMounted, FishHere, DaySpa, GrimReaperSituation, SculptingStation,
  NectarMaker, WashingMachine, ServingContainer, BonFire, Fridge leftovers (2), FishBowlBase, Sandbox, FutureTrashPile,
  LemonadeStand, SaunaClassic, SlotMachine, PetToyCrate, GenieLamp (2), dog present (`Sim.cs`), SingerCareer,
  RespondToEmergency, LearnToDrive (`TryToMove` puts back).
- The object is placed in the world and stays visible there, so it is not lost: Drums, KeyBoard, LaserHarp,
  BassGuitar, laptop on a jig (`Sim.cs`), PoolLounger, WindSurfboard, SurfArea, MagicBroomArena, HoloDisc (2),
  Newspaper (carried), Violin (Store), OccultMermaid, OccultImaginaryFriend (`ForceAdd`).
- Not confirmed, left as a lead [inferred]: `AcademicBusinessPlanner` use from the inventory places the planner in the
  world at opacity 0 before the wait in line and the route; its Cleanup does not restore opacity. Whether a reset there
  leaves it invisible was not traced end to end, so it is not hooked.

## Proof status

Forced repro `invusereturn-force`, queue `tools/harness/queues/force-invusereturn-1222.json`. The agent step
`invusereturn_force` puts a fate ball in the active Sim's inventory, builds EA's own ask interaction, names a question
row that does not exist and calls EA's `RunFromInventory`: the non-reset loss path, which runs without a yield. Off must
show the ball in no inventory and `would` 28768 counting up; on must show the ball back in the inventory and `fixed`
28769 / `ball` 28772 counting up; errors 28770 at 0. `InvUseReturnCheck result` logs the counter line. The three
reset-only sites (gem cut, firecrackers, brain machine) run the same helper and are covered by this case; a reset in the
middle of a clip is not forced one by one. The repro is built but not yet run in game.
