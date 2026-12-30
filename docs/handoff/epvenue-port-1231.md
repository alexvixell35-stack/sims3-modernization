# epvenue-port-1231

Branch `bugfix/epvenue-port-1231`, base `0b0fabfad7` (merge/clouding-final-1231). Hand-port from `bugfix/epvenue-second-newgame-1228` (not merged). Code and selftests only: no build registered, no queue, no gate, no game run.

## Changed
- Second new game on one world (confirmed by reading: `sCbMarkPending = n == 0 && ...`, `sEvrKept` filled only by `CbMark`): the venues EA places are collected at placement (`EpUnmarked`).
- `native begin -7` while a page-in flies now answers `... (page-in busy) (retry)`. Already clouded, set full and every other code stay final.
- Unlike the 1228 design, no job waits: the ep-venue lot goes back into its queue, is not tried while a page-in flies, hard maximum 600 s (`kPageInMaxMs`). No `sRcPageInSeen`, no `RcStep` change.
- Save, trip, Edit Town, family switch during the wait: no job is held (`sRcJob == null`), so nothing they test sees it. World quit drops the queue (as before). Read in code, not run.
- Save-complete and the trigger already treat `(retry)` as "ask again" (60 s window, trigger cooldown). Harness, second-pass and stone owners: not checked.
- Houseboat unit (`CloudedRecloudUnit.cs:177`): the port's -7 has no " in flight", so `UnitKeepsHalf` is false, the houseboat lot pages back in at once and the answer ends `(undone)`. No 600 s half-out unit. The unit is not re-asked by the answer itself.

## A game test must prove
1. New game, quit to menu, second new game in the same world without restarting: log `ep-venue unmarked new game targets=`, then each venue `out`.
2. A -7 during a page-in: the lot is handed again and ends `out`, no `stays in`.
3. A save during that wait goes straight through.

The 1228 branch has a repro and two queues (`epvenue-second-newgame-1228-ea*.json`); not ported. They expect the `ep-venue recloud done queued=` line and the `job=` suffix, which this branch does not log, and the old wait design: adapt before use.

## Merge with homewake-port-1231
Its `CloudedRecloud.cs` hunk is near line 1830, ours one line near 1994: no conflict expected (not trial-merged).

## Checked 2026-12-31: other re-cloud owners and a page-in -7 (read in code, no change)
- Stone (`CloudedCore.StoneRecloudRetryUs`): "(retry)" is transient, asked again after 30 s, then 60 s, 8 tries.
- Save-complete (`CloudedSaveAll.cs:167`) and trigger (`CloudedRecloudTrigger.cs:694`): retried. Houseboat unit: pages back in, `(undone)`.
- Second pass (`CloudedSecondMark.cs:216-221`) and home go-home re-cloud (`UnloadDesim.cs:469-472`): final for that ask. The lot stays loaded, not lost: the in-play trigger (`cloudedrecloudauto`, homes `cloudedrecloudhomes`, both tunable default on) takes any loaded lot once it is far, unseen and idle. No fix.

## Game test (written, NOT RUN)
- Repro `clouded-epvenue-second-newgame-sv`, queue `epvenue-second-newgame-1231-ea.json`. DO NOT RUN BEFORE THE REPIN: pinned to clfinal1231d-ea169, which lacks this fix.
- Proves: game 2 in the same process queues venues at placement; Central Park goes out; a save with it out and one (test-added) entry waiting goes through; the entry is answered; after a reload without page files Central Park has all its objects.
- Audit fixes (2026-12-31): game 1 holds `sEvrDue` so it leaves no park page; game 2 reads that the fix queued the park, then queues it alone. A festival refusal of the park (window, kick or notice pending, active job) reads HOLLOW; any other refusal, household included, stays FAIL.
- A FAIL exit leaves the `Repro-EpVenue2ng1231*` saves: `delete_scratch` is a step only, `cleanup` sends agent commands.
- Does not prove: the -7 retry (report-only line, not forced), that every venue clouds, or a save during a real page-in wait.
