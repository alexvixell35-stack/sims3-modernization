# rc1219 U1: queued take-out wait over the 60 s limit (branch `bugfix/rc1219-lotlimit-wait`)

State: built (ts3fixes only, no native change), selftest recloud green, queue dry-run green, NOT RUN in game. Base `merge/clouding-1216` (the base of every rc1219 lane).

## Symptom
`lot-limit: queued-take-out lot=0x0000000000000000 ms=193000..208278 limit-ms=60000 end=refused`, 5 jobs (sv-mbx-npchome, travelhome, bp-savematrix, sv-mbx-guid, mbx), build clouding-1215-steam167. The harness never-allowed check fails the job.

## Cause (code read, two parts)
1. [verified in code] `RcStep` measures the "in flight" retry from `sRcNpcT0` (CloudedRecloud.cs). `RcStep` returns before any work while `RecloudCore.StepRuns` is false (paused, save barrier, save in progress), so a job begun by the harness or the trigger and held across a pause or save already has `waited` over `kRetryMs` (60 s) at its first answer: refused at once, no retry. The held time was the whole ~190-208 s. [timing fit inferred: the values are not read from the run logs, the jobs ran on the Duet/other laptop]
2. [verified in code] The save-complete (ScStep) and ep-venue (EvrStep) hand-offs set `sRcJob` without setting `sRcNpcT0`, so a lot they handed was measured from an older job's start (Redemptor AW33 part 3, commit 51557dc698, cherry-picked here unchanged; not in clouding-1216 or the 1215 build). That explains two lines 1.1 s apart with one start.
- `lot=0x0`: the line printed `sRtPending`, the trigger's pending lot; 0 for every job the trigger did not start (harness op, hand-offs). AW33 `CloudedLimits.LimitLot` names the op's lot instead. Not an op without a lot id. [verified in code]

## Fix
- `RecloudCore.UnheldT0(t0, heldSinceUs, nowUs)`: the held time (pause / save) is added to the wait's start, at most `kHoldCreditUs` = 600 s per hold (a longer hold counts from there: long hard ceiling). `RcStep` notes `sRcHeldSince` when the step is held with a job, gives it back when the step runs again, clears it with no job.
- Everything else is the AW33 cherry-pick (RcHand, LimitLot). No new switch, no new counter (the 9379 limit counter is unchanged). No Sim behaviour changes: only when a refusal line is written and a retry ends; household / selected Sims are not touched.
- Overlap: `rc1219-recloud-census` (A2) edits other files; my change in CloudedRecloud.cs is the RcStep head and `sRcNpcT0` field line, 6 lines. AW33 touches CloudedBorn.cs, CloudedSaveAll.cs. Merge: if Redemptor's commit lands first, git drops the duplicate.

## Gate
- Selftest `tools/selftest/recloud` (RecloudTest.cs 5 checks, run.ts 1 wiring pin with mutation). Mutants in RecloudCore.cs (5 markers `U1 ...`): result in the commit message / gate-check record.
- Pre-mortem: (1) a hold credited twice: `sRcHeldSince` is cleared right after the credit. (2) a job that ends while held: cannot, it needs a run to end; `sRcJob == null` clears the marker. (3) pause without save, long: capped at 600 s, then the old limit applies. (4) clock `CbNowUs` backwards: `UnheldT0` returns t0 for held >= now.
- Static review: the retry loop still ends by `Over(waited)` (unheld 60 s); the 600 s cap bounds a hold; nothing else reads `sRcNpcT0` except the retry line and `CloudedRecloudUnit` (UnitUndo wait, also now unheld time: fine).

## Queue
`tools/harness/queues/rc1219-U1-lotlimit.json`: sv-mbx-npchome, bp-savematrix, sv-mbx-guid (the three failing jobs of clouding-1215-steam) on `ts3fixes.package.rc1219-lotlimit-1217`, native asi/ini of clouding-1216-steam167. Saves and pauses run inside them (save matrix, mbx saves). The harness NEVER_LOG fails any `lot-limit: queued-take-out` line. Correctness only, no timing. Not run.
Not done: a dedicated repro that pauses the game inside a take-out wait (needs a game run to author; `clouded-sliced-paused-sv` covers pause for page-in only).

## Status at stop (context cap)
- Done: code, selftest recloud green (284 checks, 80 inner mutations), run-mutants RecloudCore.cs 20 killed 0 survived (record ad295452dc), ts3fixes build `ts3fixes.package.rc1219-lotlimit-1217` sha256 00d3bb44...9051 registered in builds.json (also copied to game-copy), queue dry-run green for the new queue (the "V regex-cases" lines of other queues are older).
- Open: `node tools/selftest-all.ts --changed` (pid 49124, log `.claude/lw-st.log` in the main checkout) was still running (411 scripts, machine loaded by other lanes); then `gate-check.ts --branch bugfix/rc1219-lotlimit-wait --json`, then `--record-mutation mods/ts3fixes/src/RecloudCore.cs --killed 20`.
- Fix reaches: nothing yet, needs fold into the rc1219 integration build; queue rc1219-U1-lotlimit is pinned to the new package.

## Stopped 12-17 night
Head 840c4ae869 (committed, clean). Lenovo gaps closed: doc 1028 with pre-mortem + static review, fix-ledger row, builds.json row names the lane. Mutation: record ad295452dc (20/0) is for the earlier blob; rerun `node tools/harness/gate-check.ts --run-mutants mods/ts3fixes/src/RecloudCore.cs` if gate says no record. Full `node tools/selftest-all.ts` ran once (exit 1, FAIL rows not triaged; log was in the session scratchpad, may be lost). Next: one selftest-all (or confirm FAILs are not in files this lane touches), then `gate-check.ts --branch bugfix/rc1219-lotlimit-wait --base dev/integration/clouding-1216-main --json` (capture stderr and exit code), push dev, notes/gates on PASS.
