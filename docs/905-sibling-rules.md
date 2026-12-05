# 905. Sibling rules for the five fix shapes (docs/901 B5)

2026-12-04. Static only: no game run, nothing built from the hits. Brief B5 of docs/901 §6 (design §4.5): for each of the
five recurring fix shapes of docs/901 §1.1, one semgrep rule written from the EA methods three proven switches patch, run
over the decompiled gameplay assemblies, patched methods dropped, ranked, top 20 checked by hand.

Marks: [verified] = read in the ilspycmd decompile (Sims3GameplaySystems / Sims3GameplayObjects, `game-copy/decompiled`)
in this session; [inferred] = concluded from that code, not seen in game.

## 1. Tools

- `tools/static/sibling-rules.semgrep.yml`: the five rules. Each lists its three seeds (`<switch> <EA type>.<method>`) in
  its metadata. The rules name EA types and members only and hold no EA code.
- `tools/static/sibling-scan.ts`: runs the rules, maps each hit to its enclosing EA type and method, drops the seeds, every
  method ts3fixes already patches (1,169, from `Patch(...)` calls through `swap-stack-audit.ts sourcePatches`) and `DEBUG_`
  cheat interactions, checks seed recall, and ranks the rest. Writes `sibling-hits.tsv` and `sibling-queue.txt` (scan-queue
  format plus a `sibling-of:<switches>` column) to `game-copy/analysis/sibling-scan` or `--out`. `--self-check` checks the
  parser and the patched set, and seed recall when the decompile is there (about 20 s).
  `tools/hook-sites.ts` lists native exe addresses only and names no script method, so it cannot drop a script hit. The
  patched set comes from the managed side instead (as `compat-scan.ts` does).
- Rank: rule weight (3 for the turn-queue, cleanup and re-pick rules, 2 for the pick and world-scan rules) x (1, +2 when
  `hot`, +1 for each other rule on the same method). Ties are taken round robin over the rules. `hot` is B1's mark:
  `--leadq <lead-queue.ts>` loads the log leads (fixes-on, default and player logs, hitches) and runs its `joinStatic`. A
  hit is hot when its class or method is a name in a lead.
- semgrep's C# parser gives up on large parts of 45 files (`PartialParsing`; `Sim.cs` alone lost 46k of its 64k lines). The
  scan runs those files again in chunks of whole members of about 300 lines, each wrapped in a dummy class. That cuts the
  unparsed lines from 77,762 to 2,527 of about 1.5 M. Files over 1 MB need `--max-target-bytes 0`, which the scan sets.
  Without these two steps, the burnt-tile seed in `Sim.cs` is not seen at all.

## 2. Rules and seeds

| Rule | Shape (docs/901 §1.1) | What it matches | Seeds (switch: EA method) |
|---|---|---|---|
| `sib-turn-queue-head` | EA never ends X | a turn queue's `Peek()` compared with a Sim (Actor, s, sim, ...SimDescriptionId), or a blind `Dequeue();` on a line of Sims (`...Line`, `ExitQueue`, `SimQueue`, `PlayerQueue`, `SliderQueue`) | rinkexit: `SkatingRink.CanSimExitNow`; junglegymexitqueue: `JungleGymLookOutTower.RouteOutOfJungleGym`; statueline: `BoxOfDanger+DoTrick.Cleanup` |
| `sib-repick-no-fail-memo` | re-plans a route that cannot succeed | `while (true)` that picks again with `Get/Find(Closest/Nearest/Best)*`, or that pick pushed as a continuation, or the first valid item of a list pushed; nothing records a failed target (no `.Add(target)` in the loop, no ignore-list parameter) | mopunreachable: `Terrain+Mopping.Run`; subroutefail: `SimQueue.TryReplacementInteraction`; burnttilefloor: `Sim+MopFloor.Run` (the caller of the patched `GetMoppableLocations`) |
| `sib-cleanup-skips-base` | a dead object or Sim is still held | `public override void Cleanup()` that never calls `base.Cleanup()`. `InteractionInstance.Cleanup` [verified] runs `RemoveFromLine`, `EndCommodityUpdates`, `StandardExit` (the use list) when the interaction is still in StandardEntry, the extra in-use objects, and `CleanupWalkStyleRequests`, so all of these are skipped when the interaction ends early (reset, exception, cancel) | floorswitchuselist: `FloorSwitch+StandOn.Cleanup`; chestuselist: `TreasureChest+OpenWithAnimation.Cleanup`; rubbleuselist: `RubblePile+Clear.Cleanup` |
| `sib-world-scan-in-test` | whole-world scan where a lot or a list would do | `Queries.GetObjects<T>()` with no argument, or `foreach` over `LotManager.AllLots*`, inside `Test*`, `Has*`, `Can*`, `Is*Available*` or `Get(Nearest/Closest)*` | hovertraintest: `Sim+NPCUseHoverTrain+Definition.Test`; newcartest: `SocialTest.TestHasNewCar`; nearestlotlazy: `LotManager.GetNearestLot` |
| `sib-pick-free-no-claim` | two Sims want one thing | an arg-min by distance (`if (d < best) { best = d; ... }`), or `GetClosestObject<T>(..., skipObjectsInUse: false, ...)`, inside a `Get/Find/Pick/Choose(Closest/Nearest/Best)*` picker that takes no claim itself (no `AddToUseList` / `Reserve` / `SetReserved` / `Claim`); lot loops and geometry helpers (Point, Corner, Boundary, Color) are left out | mopclaim: `Terrain+PuddleInteraction.GetClosestPuddle`; seatclash: `EatingSurfaceImpl.GetClosestFreeSlotPair`; sinkfree: `ServingContainer+ServingContainer_CleanUp.GetBestObjectToWashDishes` |

Seeds come from `docs/registry.md`: rows marked "proven in game" (off BROKEN / on FIXED), or default ON after a forced
repro (rinkexit, burnttilefloor, nearestlotlazy, seatclash, sinkfree, mopclaim).

## 3. Results [measured, 2026-12-04, upstream main `e3fff133`]

- **Recall: 15/15 seeds.** Every rule matches all three of its seed methods (`sibling-scan.ts` prints `seed ok` per seed
  and exits 1 on a miss; `--self-check` asserts it).
- **Hits:** 107 raw, 55 after dedupe per method and dropping the patched methods. By rule (raw / kept): turn-queue 20 / 7,
  cleanup 20 / 15, re-pick 8 / 5, pick-free 43 / 27, world-scan 16 / 1 (the world scans left are almost all patched
  already). 8 kept hits are hot.
- **Precision on the top 20 (checked by hand in the decompile):** 13/20 are real instances of their shape (65%), and 11/20
  are new leads (55%). The other two real ones are already handled by our code without a `Patch` on that method
  (horseshoesolo's pass, and petpuddletile downstream). By rule: cleanup 7/8, turn-queue 3/5 (2 new), re-pick 2/4 (1 new),
  pick-free 1/3.
- False positives: two queue peeks where EA already drops stale heads (`CatJungleGym.TurnQueuePeek`,
  `SlippySlide.SliderQueuePeek`), a Cleanup with nothing for the base to release (`BeCalledOver`), two single pushes that
  never repeat (`DaycareChildArriveSituation.OnGreeted`, `PortfolioActiveCareer.TryPushTakePhoto`), and two picks where a
  shared target is harmless (`Bookshelf.FindClosestBookshelf`: many Sims can shelve books on one bookshelf;
  `LeafPile+Rake.FindClosestPile`: leaves merge into one pile).
- Found by the way, a different shape: `SlippySlide.SliderQueuePeek` loops `Peek()` / `Dequeue()` with no `Count` test. If
  every queued Sim is stale, the queue ends up empty and `Peek()` throws `InvalidOperationException` [inferred]. The
  CatJungleGym copy tests `Count > 0`.

## 4. Confirmed leads, ranked (sibling-of = the proven switch whose fix shape they repeat)

All [verified] in the decompile as code paths. What a player would see is [inferred] from the seed's proven defect. Each
needs a forced repro before any build (docs/901 §3).

| # | EA method | Shape, what is held or repeated | Sibling of | hot |
|---|---|---|---|---|
| 1 | `MobileRadioStation+ConductInterview.Cleanup` | Cleanup skips base. Run routes with `RouteToSlotAndCheckInUse` (puts the Sim on the use list) and uses `StandardExit(removeFromUseList: false)` and `BeginCommodityUpdates`; an early end leaves the Sim on the station's use list and its commodity updates running | floorswitchuselist, chestuselist, rubbleuselist | yes |
| 2 | `SlippySlide+Slide.Run` | blind `mSliderQueue.Dequeue()` after the slide. The head was checked (`SliderQueuePeek() == Actor`) before a route and the animations; if the head changed meanwhile, another Sim's turn is dropped. `SliderQueuePeek` drops heads not on the slide's ReferenceList, and the sliding Sim may not be on it yet while routing [inferred] | statueline (wrong dequeues) | yes |
| 3 | `PlayCatchObject+PlayCatchPlayer2.Cleanup` | Cleanup skips base after `StandardEntry`: the use list and commodity updates are left on an early end | floorswitchuselist, chestuselist, rubbleuselist | yes |
| 4 | `MobileRadioStation+ReportEvents.Cleanup` | as 3 (`StandardEntry` then `StandardExit` in Run only) | floorswitchuselist, chestuselist, rubbleuselist | yes |
| 5 | `SleepingBag+Sleep.Cleanup` | as 1 (`RouteToSlotAndCheckInUse` + `StandardEntry`): a Sim reset while asleep leaves the bag in use, and autonomy skips a bag that is `InUse` | floorswitchuselist, chestuselist, rubbleuselist | yes |
| 6 | `LeafPile+Rake.GetClosestLeafPuddle` | closest leaf tile on the room and level, no claim: two rakers pick the same tile, as two moppers pick the same puddle | mopclaim | yes |
| 7 | `OccultImaginaryFriend+AcceptOfferToTurnReal.Cleanup` | Cleanup skips base: the `RequestWalkStyle(Run)` taken in Run stays requested on an early end (base `CleanupWalkStyleRequests` is skipped) | floorswitchuselist (base Cleanup skipped) | |
| 8 | `Terrain+AbsorbPuddle.Run` | the same loop as `Terrain+Mopping.Run`: `GetClosestPuddle`, act, repeat, with no memory of a puddle it cannot reach (plant Sims absorbing puddles) | mopunreachable | |
| 9 | `Hamper+DropClothes.Cleanup` | as 3 | floorswitchuselist, chestuselist, rubbleuselist | |
| 10 | `HopscotchCourt+TakeTurn.Run` (and `+WaitToHop.WaitLoop`) | `mPlayerQueue.Peek() != Actor` with no stale-head drop, and `TakeTurn.Cleanup` never takes the Sim out of `mPlayerQueue`: a child reset mid-turn blocks every later player. The same defect horseshoesolo (2) fixes on `HorseshoeCourt` | horseshoesolo, junglegymexitqueue | |
| 11 | `BuffNotSoHealthyGlow+Faint.Cleanup` | as 3 | floorswitchuselist, chestuselist, rubbleuselist | |

Real, but already ours: `HorseshoeCourt+TakeTurn.Run` (horseshoesolo's pass in `HorseshoeSolo.cs`; no `Patch`, so the
patched set does not list it) and `Sim+PetPuddleInteraction.Run` (petpuddletile skips the unreachable puddle in the
`DrinkPuddle` / `PlayInPuddle` it pushes).

Not checked, ranked below the top 20, strong by name: `PicnicTable.GetClosestFreeSlotPair` (the seatclash method on picnic
tables), `PartComponent.GetClosestEmptyPart`, `Dryer.FindClosestAvailibleDryer`, `Clothesline.FindClosestAvailibleClothesline`,
`TV.FindClosestAvailableTvToSim`, the other 10 cleanup hits (`MobileRadioStation+RunAdvertisements`, `ImaginaryDoll+TurnLive`,
`FishTank+Watch`, `Boat+WaterskiDriverSki`, ...). The full list is in `sibling-hits.tsv`.

## 5. Use and next

- One fix surface covers most of the cleanup leads: run EA's base `InteractionInstance.Cleanup` steps (or only
  `StandardExit` plus the use-list removal, as the three seeds do) after the override, for the listed types. That is one
  shared hook with a type list, not one switch per object (docs/901 holistic rule). Lead 10 follows horseshoesolo's queue
  pass, and lead 8 is one more type for mopunreachable's run hook.
- `sibling-queue.txt` holds all 55 kept hits in the scan-queue format with `sibling-of:`. The runs folder keeps a copy as
  `<runs>/sibling-scan/sibling-queue.txt`. `night-scan.sh` rebuilds `scan-queue.txt` on every run, so the hits are not
  appended there; `lead-queue.ts` can read the second file once B1 v2 lands.
- Rule tuning left open: the pick-free rule is the noisiest (1 in 3 real). It needs a "target is single-use" test (a use
  list, slot or reservation on the picked type) that semgrep cannot express inside one method.
