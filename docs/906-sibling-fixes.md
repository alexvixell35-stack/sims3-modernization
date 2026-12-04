# 906: sibling fixes of the docs/905 leads (forced repros)

2026-12-04. Branch `post/sibfix-1204`. Source: the 11 confirmed leads of docs/905 §4 (branch `post/sibling-1204`).
Every lead got a forced repro in game first (ts3agent `reflect_call` into `Ts3Fixes.Fixes.SibFixCheck`, repro
`sibfix-force`, runs s1350-s1352, all on the s612 baseline Bin pair, restored after each run). Only a lead whose repro
showed the bug got a fix. Result: **1 fix (`turnrealwalk`), 10 leads not reproduced.**

## 1. Method

- 4-Sim household on a vacant lot (Ada, Ben young adults; Cal, Dee children), autonomy off, objects bought free
  (sleeping bag, mobile radio station, catch toy, hamper, hopscotch court, slippy slide), Ada made a plant Sim.
- `cleanup`: for each Cleanup lead, EA's own interaction instance in the state it has at an early end (after
  `StandardEntry`, or with the walk style requested), then EA's `Cleanup`, then a real reset of the actor
  (`SetObjectToReset`), then the state again. This is the state a reset during `Run` leaves.
- Real cuts: EA's interaction pushed and run, the actor reset while it runs (`reportcut`, `sleepcut`, `hopcut`,
  `slidecut`), then the object and queue state read back.
- Off/on: every block runs with the switch off, then on (driver `sibfix-drive.sh`, `ARMSW=offon`).

## 2. Reproduced: lead 7, `OccultImaginaryFriend+AcceptOfferToTurnReal.Cleanup` -> `turnrealwalk`

[verified, decompiled] `Run` requests the Run walk style (`RequestWalkStyle`, the interaction's helper) for the route
to the jig and releases it after `DoRoute`. The `Cleanup` override never calls `base.Cleanup`, whose
`CleanupWalkStyleRequests` releases what the helper still holds. A reset runs only `Cleanup` (`InteractionQueue.OnReset`);
`Sim.DoReset` / `SimRoutingComponent.OnReset` leave the Sim's walk-style requests alone.

[verified, s1351 + s1352] after EA's Cleanup and after the reset: "run walk style STILL REQUESTED" (switch off, both
runs); with the switch on: "walk style released".

Fix (`SibFix.cs`, `SfCuTurnReal`): after EA's `Cleanup`, if the helper still holds a request, EA's private
`CleanupWalkStyleRequests` (the base step EA skipped). A normal end has already released it, so the hook does nothing
there. Every Sim, household too: nothing else changes and the Sim only stops running where EA meant it to stop, so no
`hh` variant. Same family as floorswitchuselist / chestuselist / rubbleuselist (base Cleanup skipped).

| run | arm | after the reset | counters (5602 released / 5603 left off / 5604 errors) |
|---|---|---|---|
| s1351 (build b, switch then named `sibuselist`, same code) | off | STILL REQUESTED | 0 / 1 / 0 |
| s1351 | on | released | 1 / (1) / 0 |
| s1352 (build c, `turnrealwalk`) | off | STILL REQUESTED | 0 / 1 / 0 |
| s1352 | on | released | 1 / (1) / 0 |

Proof status: forced-state repro, off/on in game, errors 0. No natural in-game case was seen (a reset during the short
run to the jig is rare). The final build only drops the code of the dropped switches; the `turnrealwalk` path is
unchanged from build c.

## 3. Not reproduced (skipped)

| lead | site | evidence |
|---|---|---|
| 1 | `MobileRadioStation+ConductInterview.Cleanup` | [verified, decompiled] Run uses `StandardEntry(addToUseList: false)` and `RouteToSlotAndCheckInUse` only checks `InUse`, so EA never puts the interviewer on the use list; the STILL ON in the forced `cleanup` step comes from the step adding it by hand. Nothing leaks |
| 2 | `SlippySlide+Slide.Run` blind `Dequeue` | s1350: Ada reset during the slide, queue empty after: the slide is reset with its user (`Sim.DoReset` adds `CurrentInteraction.Target` to the reset when the actor is on its use list; `SlippySlide.DoReset` clears `mSliderQueue`). Static: the head cannot change between the check and the `Dequeue` (no other dequeue path), and the empty `Peek` is unreachable |
| 3 | `PlayCatchObject+PlayCatchPlayer2.Cleanup` | the toy is held (parented) by a Sim: the reset of the parent chain resets it (s1351 real-reset arm: off the list) [inferred for the natural case] |
| 4 | `MobileRadioStation+ReportEvents.Cleanup` | real cut s1351, both arms: Ben reset while reporting, then "station in use False, Ben off its use list, use count 0; another Report order would start". The station is reset with Ben (same `Sim.DoReset` rule). The STILL ON in the forced `cleanup` step comes from that step's instance not being the Sim's current interaction, so the station is not reset with the Sim [inferred] |
| 5 | `SleepingBag+Sleep.Cleanup` | s1350 real cut: Ben reset asleep, bag off the list, a new autonomous Sleep test passes: the bag is reset with the sleeper (parented and current target) |
| 6 | `LeafPile+Rake.GetClosestLeafPuddle` | s1352 off: two rakers side by side both get the same tile from EA's picker (12,1 and 9,0), yet all 3 leaf tiles were raked in 3 rake loops with 0 loops on an empty area (two rounds); s1351 off: 1 empty loop of 3 with two different tiles. No wasted or stuck rake tied to the shared pick, so no fix. A claim fix built for it (`sibleafclaim`) stopped EA's Rake from queuing at all in s1351/s1352 on, so it was dropped |
| 8 | `Terrain+AbsorbPuddle.Run` | s1351: the plant Sim ordered onto a puddle another Sim stands on absorbed the reachable ones and went idle (off: 3 made, 1 left); with a skip fix on, the fix never skipped (0) and rain grew the puddles (3 -> 5), so no off/on difference can be shown. Dropped as not reproduced |
| 9 | `Hamper+DropClothes.Cleanup` | as 4: the hamper is the current target and is reset with the Sim; only the forced step shows STILL ON |
| 10 | `HopscotchCourt+TakeTurn.Run` / `WaitToHop.WaitLoop` | s1350: Dee reset during TakeTurn, court queue empty after (`HopscotchCourt.DoReset` -> `ResetGame`), the next player could start |
| 11 | `BuffNotSoHealthyGlow+Faint.Cleanup` | the target is the Sim itself: its own reset clears its use list (s1350/s1351/s1352 `after`: off the list) |

General finding [verified, decompiled + s1350-s1352]: a "Cleanup skips base" lead on an object only leaks the use list
if a reset of the Sim does not also reset the object. `Sim.DoReset` adds `CurrentInteraction.Target` to the reset set
when the Sim is on its use list, and parented objects reset with the Sim, so for the head interaction the leak does not
happen. Walk styles live on the Sim and are not reset, which is why lead 7 is the one that reproduced.

## 4. Counters (docs/registry.md)

5600-5699 reserved for sibfix; used: [5602] walk styles released, [5603] left requested with the switch off,
[5604] errors, [5650] repro errors (SibFixCheck). The rest are spare.
