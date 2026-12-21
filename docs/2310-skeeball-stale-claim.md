# 2310: skee-ball machine stays claimed after an early end of Play (skeeballlock)

Status: built from code, default ON since 2026-12-21, **not yet run in game**. Switches `skeeballlock` (non-household Sims) and `skeeballlockhh` (household, selected and unknown-scope Sims), tunings `kSkeeBallLock` / `kSkeeBallLockHousehold`. Counters 12600-12603 (block 12600-12639 reserved by hand, `kCounterSlots` 12640). Found by the angles-C sweep of 2026-12-21 (claim-then-partial-release shape).

## 1. EA code [verified, decompiled]

`SkeeBall+PlaySkeeBall.Run`:

1. returns false when `Target.SimPlayingSkeeBall != null`;
2. sets `Target.SimPlayingSkeeBall = Actor` (the claim);
3. not enough funds: clears the claim, returns false;
4. `Target.SimLine.WaitForTurn(...)` fails: **returns false with the claim kept**;
5. the walk to the jig fails: clears the claim, returns false;
6. `StandardEntry`, `PreLoop` (adds `PlayerToTableMap[Actor] = Target` with `Dictionary.Add`, sets `mCurrentPlayerInteraction`, adds the two watch interactions), the game loop;
7. normal end: removes the watch interactions, the map entry, `mCurrentPlayerInteraction` and the claim.

`PlaySkeeBall.Definition.Test` returns `target.SimPlayingSkeeBall == null`, so a kept claim refuses the machine to every Sim. `PlaySkeeBall` has no `Cleanup` override. Only `SkeeBall.DoReset` clears the claim and the static map. During steps 2-5 the Sim is not on the machine's use list (no `StandardEntry` yet), so `Sim.DoReset` does not reset the machine; a Sim reset or an exception there keeps the claim. An exception after step 6 keeps the static map entry too, and that Sim's next game throws in `PreLoop` (`Dictionary.Add` with an existing key). `mSimPlayingSkeeBall` is a saved field of the machine.

EA's evident intent: steps 3 and 5 release the claim on their early returns; step 4 is the only early return that does not.

## 2. Fix

`PlaySkeeBall.Run` is wrapped (try/finally, no exception caught). When Run ends by any path and the machine still names this Sim, EA's own normal-path release runs: the map entry (only when it points at this machine), `mCurrentPlayerInteraction` (only when it is this interaction), the claim, and the two watch interactions. A claim held by another Sim, or already released, is left alone. The claim is saved object data and the Sim may be a household Sim, so household, selected and unknown-scope Sims need `skeeballlockhh`; with only `skeeballlock` on they are counted (12602) and left to EA.

Counters: 12600 released (NPC), 12601 released (household), 12602 household left to EA, 12603 errors. Check `SkeeBallLockCheck run|result` (decision rows with controls, off BROKEN / on FIXED, live count of claimed machines). Exempt from a forced repro in `fix-repro-check` (needs a failed WaitForTurn or a Sim reset during the walk to the jig).

## 3. Siblings

Shape rule `claim-then-partial-release` (ea-shapes, branch `tools/ea-shapes-1221c`): a method sets `X.F = Actor` and has several early `return false` where at least one releases `X.F = null` and another does not. Over all decompiled gameplay code: 2 hits. `SkeeBall+PlaySkeeBall.Run` (fixed here); `KissingBooth+AttendToKissingBooth.Run` (the unreleased return follows `GetSimCurrentlyAttendingBooth() != null`, which cannot be true for a selectable actor that is not yet in the booth posture, so the claim is not kept; only the footprint toggle stays disabled for an NPC; lead, not fixed).

**Default ON (2026-12-21).** `skeeballlock`, `skeeballlockhh` now default to ON (`kSkeeBallLock`, `kSkeeBallLockHousehold` True in the tuning XML and in `Instantiator.cs`): each restores EA's own intended behaviour (EA's own release, guard or answer path), so it ships on for every Sim. Set the tuning to False to turn it off.
