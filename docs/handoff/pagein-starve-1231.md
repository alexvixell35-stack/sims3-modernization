# pagein-starve-1231: sliced page-in checks starved (release blocker)

Branch `bugfix/pagein-starve-1231` from 7c9ec8fd22. Built and tested offline, NOT RUN in game, not folded, build not registered.

## Cause
`CbRunChecks` walked `sCbChecks` newest first and stopped after `kMaxMs` (8 ms) a frame, so older checks got no pass while newer ones stayed queued [verified in code; that this is what held the nine lots of the 04:17 run is inferred].

## Fix
Each visit stamps the check (`CbCheck.Turn`); `CloudedSlicedCore.WalkOrder` takes the longest not walked first, ties newest first. No cursor to keep valid across adds, removals, exceptions or a world quit. A walk that reaches every check keeps the old order; `SpiRevealAtUnpause` resets the stamp so revealed lots go first in the same order; the save drain stays unlimited. No switch. Test op `sliced-pagein` `waits`: passes and age per loading lot.

## Second cause: the data-object wait (fixed, built and tested offline, NOT RUN in game)
- A page-in waits, after its replay, for the lot's `WorldBuilderDataObject` (and dropped arch twins) to leave. The replay destroys the data objects it sees (`CloudedReplay.cs`, end of `CbWorldBuilderReplay`); one still live after that leaves only by `CbWbdLateKill` (docs/370 §93) at `kWbdMaxPasses`, or by EA's `StartupComplete` at the next load [verified, code and docs/370 §41.6, §93].
- Run `release-resortstaff-rerun5-1230`: 18 `wbd-late` lines, all `destroyed=1 kept=0 basis=origin passes=600`; 15 `pagein` lines `passes=541`, so the object was gone one visit after the kill [verified, log]. Why one is left after the replay (likely its script started after the replay) [inferred].
- 600 is only a generous bound: 2x the check cap (120) was not enough, so it was raised to 10x; the object never left in the session [verified, docs/370 §41.6].
- Fix: `CloudedSlicedCore.WbdKillDue`: origin known, kill at the first visit after the replay, the same call the save drain already makes whatever the passes (`CbSaveDrain`, §168). Origin unknown, pre-start lot before the world start, household lot (inside `CbWbdLateKill`), re-cloud row and pre-existing objects: unchanged. The ceiling stays.
- One visit about 10 ms: inferred only. `checks-wbd` 973 calls, 18.5 s, 22.7 checks queued (19 ms a call, budget 8 ms); the run has no per-check line. A visit does one or two `lot.GetObjects` queries and, with dropped twins, a `List<ObjectGuid>.Contains` per object. Not changed: with the wait gone a lot needs a handful of visits, not 600.

## Expected wait and what is left
20 lots, the run's mix (13 of 23 finishes were `judge-late`, i.e. also held 60 visits by `CheckHoldUnbound`) [inferred from the log mix, 1 to 2 visits a frame, 20 to 30 fps]:
- before: about 7900 visits, 2 to 7 minutes;
- now: about 750 visits, 12 to 40 s; lots with no unbound object are done in about 3 visits each (a few seconds).
The remaining wait is the unbound hold (rc1219 C2 guard, 60 visits). Proposal, not built: count it in frames since the page-in, not visits (same as before when one lot loads); risk: a slow start-up is judged short, only `CbEnsureLate` catches it.

## Pre-mortem
- A check that joins during the walk waits one frame (before: newest first, it was walked next frame too).
- A check that throws is stamped first and goes to the back, so it cannot block the others.
- Parked and replaying checks are not stamped; a parked one is stamped 0 again at reveal.
- Passes of a new lot are now as slow as an old lot's while many wait: a lot near the camera can show later than before. The wait is shared, not shorter.
- Per frame: one `long[]`, one array and one sort of the queued checks (tens).
- Nothing is shown or saved before its check is done: `CbFinish` and the save drain are unchanged.

## Repro plan (game, later)
About 10 page-ins in a resort world (world-builder data lots), game running: note the first begun lot; poll `sliced-pagein waits`. Pass: passes of every loading lot rise between two polls, and the first begun is `activated` within a bound. Set the bound from the first run (by the calculation above, about 10 x 600 / k frames); no tighter bound until proposal 1 or 2 is in. No queue written yet.
- Data-object kill now early: a second data object that appears later is killed on its next visit; one that appears after the check finished was already missed before. A runtime reader of a left-over data object would lose it up to 600 visits earlier; EA has none after its world start [inferred].

## Only a game run can prove
Times for many lots; that a reload after a save shows no diff on the early-killed lots; that no second data object settles after a finish (`wbd-wait` / round-trip rows).

Note: the fix changed `CbRunChecks`; `cloudedcensus`, `bornensure`, `cloudedlotjournal`, package build passed (build needs `TS3_REF_DIR` = the main checkout's `game-copy/assemblies` in this worktree; package sha256 f44e1c74df22c16f..., not registered).
