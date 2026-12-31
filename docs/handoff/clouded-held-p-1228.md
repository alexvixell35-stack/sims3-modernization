# Handoff: clouded other Sims, package P: riders and carriers (2026-12-28)

Branch `feature/clouded-held-p-1228` from `502b24256` (package M). Compiles on 1.67 and 1.69. Not run in the game, not gated, not registered, not pushed.
Everything is off: `kCloudedOtherSims` is False, and `rider`, `carrier`, `vehicle` stay in `kCloudedOtherSimsHold`.

## Files
New `CloudedOtherSimsPairs.cs`, `CloudedOtherSimsPairsCore.cs`, `tools/selftest/othersims-pairs/` (`node tools/selftest/othersims-pairs/run.ts --mutate`).
Changed: `CloudedOtherSims.cs`, `CloudedOtherSimsCore.cs`, `CloudedOtherSimsMover.cs`, `CloudedOtherSimsTied.cs`, `Instantiator.cs`,
`tools/setup/build-fixes.ts` (new tunable `kCloudedOtherSimsRideMin` 120), `tools/selftest/othersims-mover/run.ts` (one expected text: `OsRideHold` takes the lot).

## Rules
| Pair | Answer |
|---|---|
| Rider | hold `riding` for 120 sim-minutes on this lot, then `act=push`: `RidingPosture.PushRiderToDismount()` |
| Carried child | `act=push` at once: `AddNext` of its posture's `GetStandingTransition()`, which is EA's `PushPutDownOnParent`; that queues `PutDownChild` on the carrier |
| Carried pet | hold `carried pet` (`PutDownPet.Run` not read) |
| Driver, passenger | hold `driver, in vehicle`, `passenger, in vehicle`, `getting into a vehicle` |
| Either Sim household, selected or unknown | hold `pair with the household`, nobody is touched |

- `kPush` is a hold for the lot: nobody leaves while a pair exists. Once apart, each Sim is asked under its own type in a later round.
- A push starts only if both are unseen, the pair is on the lot, EA's own dismount or put-down is not queued, and the round saw no household Sim on the lot.
- Limit: `kCloudedOtherSimsLeaveMin` (30). Still together: one line `act=failed why=timeout, still together, the lot stays loaded`,
  next push 60 sim-minutes later. A refused or throwing push waits 60 too. Another lot restarts the 120, not the pause.
- NO reset: `Sim.DoReset` can place a Sim on its home lot while that lot is not loaded (S:297282-297340). M's `kReset` proposal is dropped.
- Held-back lines now read `held back: <type>, <what the type's rule says>`. The type's rule is asked (read-only) for held types too.

## EA code [verified, IL 1.69 unless marked]
`PushRiderToDismount` S:1383626 is public, takes the standing transition, `AddNext`, no wait (also in 1.67, S:2304644). `BeingCarriedPosture.GetStandingTransition`
S:2733134 creates `PushPutDownOnParent` with child as actor and target; its `Run` waits in the child's own frame, 30 sim-minutes at most.
[inferred] The interactions run to their end on a far, unseen lot; the time limit covers the case that they do not.

## Open
- Game proof: `othersims-rider`, `othersims-carry` (repros and queue not written). Then take `rider`, `carrier` off the hold list.
- `AddNext` does not cancel the running interaction: a long one can use up the 30 sim-minutes.
- A carried baby may have no place to be put down: then the push times out and the lot stays loaded.
- A vehicle that never leaves is not logged as stuck; only the hold line is written.
- `selftest-all.ts` (`CSC`) and `selftest-pure.txt` rows, docs/51, PLAN.md, index, registration, gate: at the fold, with M and S.
