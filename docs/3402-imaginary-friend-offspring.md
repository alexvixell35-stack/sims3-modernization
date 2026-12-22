# 3402. Imaginary friend offspring opportunity never completes (ifoffspring)

2026-12-22. Built from the decompiled code and the EA data dump, not run in game yet. Switch `ifoffspring` (tuning `kIfOffspring`), default ON. Counters 34020-34022 (block 34020-34029). Code: `mods/ts3fixes/src/IfOffspring.cs`.

## 1. Cause [verified]

- EA data: the Generations opportunity `EP4_Occult_CreateImaginaryFriendOffspring` has `CompletionEvent = kCreatedImaginaryFriendOffspring` and no timeout. It is offered to a Sim who `QualifiesForImaginaryFriendOffspring` (a real imaginary friend with a valid partner).
- Code: the id exists only in `EventTypeId`. A real imaginary friend makes a baby with a partner through the hospital's Create Baby With (`OccultImaginaryFriend.CanSimGetRomanticWithSim` gates the partner list). `CreateBabyWith.MakeBaby` sends only `kNewBaby`, `kNewOffspring`, `kParentAdded` and `kChildBornOrAdopted`.
- The completion listener has no target: `GetCompletionEventTarget` returns null for this id. `ProcessCompletionEventDelegate` checks only that the actor holds the opportunity.

Effect: once accepted, the opportunity never completes and stays in its slot until the player cancels it.

## 2. Fix

A swap of `MakeBaby`, installed only when the switch is on at load. EA's body runs first. Then, when either parent is a real imaginary friend (`TryGetOccultFromSim` and `IsReal`), the hook sends `kCreatedImaginaryFriendOffspring` once for each instantiated parent, with the parent as actor. No data or tuning change. The data's science-lab target only says where the opportunity points the player; the event itself has no target filter.

## 3. Counters

| Slot | Meaning |
|---|---|
| 34020 | would: a baby with a real imaginary friend parent, runtime switch off |
| 34021 | births with the event sent |
| 34022 | errors |

## 4. Repro

`ifoffspring-force` (queue `force-ifoffspring-1222`), agent step `ifoffspring_force`. The step runs the after-birth step (`Fixes.IfoSend`) for two live Sims, with the imaginary-friend test forced true and its own listener on the id. No baby is made.

- Off arm: the event is not seen, `verdict: BROKEN`.
- On arm: the event is seen twice, `verdict: FIXED`.

Not covered by the repro: a real imaginary friend and the opportunity itself. That needs a Generations save with a real imaginary friend.

## 5. Overlap

No other switch swaps `MakeBaby`. NRaas and simler90 were not checked.
