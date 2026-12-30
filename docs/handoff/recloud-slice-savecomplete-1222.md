# H1: slice the save-complete re-cloud walk (handoff 2026-12-22)

Branch `bugfix/recloud-slice-savecomplete-1222` off `6fe0d30315`, worktree `.claude/worktrees/recloud-slice-1222`.
State: built and selftested, NOT RUN in game (sections below; the analysis as first written follows them). Audit: dev `128d1c6d3`, docs/1056 H1.
Paths below are under `mods/ts3fixes/src/`.

## Built 2026-12-22 (supersedes "State" above; "To do" 1-6 done)
- Switch `kCloudedSliceSaveComplete` (on); walk retry limit 3 for stale / frozen-timeout / save-cancel; queued lots carried over a second save; counters 9661-9664 on the `savecomplete-status` and final lines.
- Builds `ts3fixes.package.recloudslice-1222` (on) and `recloudsliceoff-1222` (baseline), lineage `recloudslice`; refs-resolve-check 0 unresolved. Staged in main game-copy, with copies of the cfold1222d asi / ini (sha match builds.json).
- Queue `tools/harness/queues/recloud-slice-savecomplete-1222.json`: dry-run 0 fail (2 WARN per job: joined log formats), test-audit clean. Not armed.
- `game-copy` junction created in this worktree (remove only via worktree-clean).

## Left
- docs write-up (static review, pre-mortem), `docs/index.md` line, fix-ledger row, PLAN.md, registry rows 9661-9664 from "reserved" to final meaning.
- `selftest-all.ts` incremental, TIMING suites, gate-check: not run.
- Watch on the on arm: the repro waits 1800 s for `queued=0`; `ClearArea` may make a first attempt stale (inferred), eating one retry.

## Facts (verified by reading the source)
- `CloudedRecloud.cs:1492` slices the walk only when `CloudedCore.RecloudSlicedWalk(stepped, RtOurs(id), Cb2Feeding(id))` (`CloudedCore.cs:456`).
- `stepped` is true only for a frozen sliced op (`CloudedFrozenPageOut.cs:345-353`, `kCloudedFrozenPageOut`, default on). If `FpoBegin` fails, the walk stays one call.
- Unsliced stepped op: each `RcStep` makes a new `RcWalk` (`:2810`), so pre-decide and facts each walk (2 per attempt). `sw` gives one walk for both.
- Stale refusal exists already: `RcStale` before the facts (`:1566`) and at the commit (next to `RtNpcHold`), both "(retry)". `SaveAllCore.After` retries 60 s from the first try, then the lot stays live.
- The commit `RtNpcHold` then applies to save-complete too. `ClearArea` in the facts step can change `RcGen`, so the first attempt on a lot with NPCs may end stale and pass on retry (inferred).

## To do
1. Switch `kCloudedSliceSaveComplete`, default True (clouding feature switch): `Instantiator.cs` near :844, `tools/setup/build-fixes.ts` near :431.
2. `RecloudSlicedWalk(stepped, trigger, feed, saveComplete)` => `stepped && (trigger || feed || saveComplete)`. Caller passes `Instantiator.kCloudedSliceSaveComplete && id == sScRunning && id != 0`. Update `tools/selftest/householdexempt/HhTest.cs:180-183` and grep its `run.ts` text pins.
3. `ScAfterSave` calls `sScQueue.Clear()`: a second save during a now much longer re-cloud drops the pending lots (they stay live). With the switch on, carry `sScQueue` + `sScRunning` into the new queue (no duplicates). Pure helper in `SaveAllCore` so `tools/selftest/savecomplete` can test and mutate it.
4. Cost counter, both switch arms: time `RcStep()` in `CloudedBorn.cs` (~:2763, beside `RtJobCost`) while `sScRunning != 0 && sRcJob == "recloud:0x..."`. Max step us, total us, steps. Reserve 3 slots: `node tools/registry.ts reserve fixes 3 --by recloud-slice-1222 --what "save-complete re-cloud step cost"`. Reset per save; add to the `savecomplete-status` line and the final DiagLine.
5. Selftests and mutants: `tools/selftest/savecomplete` (shape pins, carry helper), `householdexempt` (predicate).
6. Queue: base on `tools/harness/queues/archive/clouded-savecomplete-1205.json` (repro `clouded-savecomplete-sv`, ~24 lots out). Smoke job first, then switch off and on arms: compare max step, total us, `reclouded=`/`refused=`, stale count. Find how a queue turns a tunable off (grep `tuningPinMiss` in `queue.ts`; likely a second fixes package variant). Current fold pins: `*.cfold1222d-steam167` / `ts3agent.package.cfold1222e-steam167`. Repro waits may need raising: a sliced walk takes 10-25 s wall per lot (audit, measured on trigger/feed). Run `test-audit.ts`, dry-run. Do not arm or start.
7. Build package, register `ts3fixes.package.recloudslice-1222` in builds.json, docs + index line + fix-ledger row, PLAN.md.

## Risks
- Freeze cap `kCapUs` = 30 s wall (`CloudedFrozenPageOutCore.cs:16`). A 10-25 s sliced walk, or a pause mid-walk, can end in `frozen-timeout`: not retried, lot stays live. Read `reclouded=` in the on arm; if low, make that cancel a retry for save-complete.
- The lot is frozen (NPC interactions refused, alarms held) for the whole walk, as for the trigger today.

## Deferred
All selftests and TIMING suites (nothing to test yet; a timing gate runs in the fold worktree).

## Rule review fixes 2026-12-22 (on top of 4d7de36176)
Done:
- Finding 1 (confirmed by reading): a "(retry)" refusal past 60 s is now a counted retry like a walk failure (`SaveAllCore.Counted`), 3 per lot, each with a new 60 s window (`sScFirst.Remove`), so the in-job wait in `RcStep` restarts too. Switch off: unchanged. `walk-retries=` counts both.
- Finding 4 (confirmed by reading: `sFpoUs` never moved on pause): `RcStep` gives held time back to the freeze cap while F waits, only with the switch on.
- Finding 5 (confirmed; also: a second save with no lot out returned early or kept a stale `lots=`): `lots=` = queued + running lots when a save carries lots over, so `reclouded+refused <= lots`.
- Queue: ABBA (a, b, b2, a2 after smoke).
- Test cases and 3 mutants in `tools/selftest/savecomplete`: compiles, **suite NOT run** (the task allowed only `recloud`).

Done after the review fixes: builds `ts3fixes.package.recloudslice-1222b` (on) and `recloudsliceoff-1222b` (off), queue repinned and dry-run (0 fail); suites `savecomplete` (14/14 mutants) and `recloud` (200/200, 45 wiring) pass; PLAN.md, fix ledger, registry rows.

## Static review (diff 6fe0d30315..head, against docs/1056 H1 as summarised above)
- The switch reaches only the save-complete job (`id == sScRunning`); trigger and feed slicing are unchanged. Switch off: walk, retry rule and freeze cap as before (the step cost counters and the carried `lots=` count differ only in logging).
- No new teleport, fake or save write: the job is the same re-cloud job, so its household, selected-Sim and unknown-scope refusals apply unchanged.
- Retries are bounded: 3 counted per lot, each a 60 s window; `sScTries`, `sScDue`, `sScFirst` are cleared per save and hold at most one entry per queued lot.
- The commit-time NPC hold now covers save-complete too.

## Pre-mortem
- On arm clouds fewer lots than off: freeze cap `kCapUs` 30 s against a 10-25 s walk. Read `reclouded=`, `refused=`, `walk-retries=`.
- Every first attempt on a lot with NPCs goes stale (`ClearArea` bumps `RcGen`, inferred): same counters; each such lot costs one retry.
- The repro's 1800 s wait for `queued=0` is too short for the sliced walk plus retries: smoke job shows it before the ABBA.
- A lot stays frozen (NPC interactions refused, alarms held) longer than players accept: `recloud-ms` against the off arm; switch off.
- A second save during the longer re-cloud: queued and running lots carry over (selftest only, no game repro).

## Left
- Game run: smoke then ABBA (not armed). Gate-check, `selftest-all` incremental and TIMING suites not run (fold gate held the machine).
- A counted retry's first attempt may log "lot-limit: queued-take-out ... refused" although the lot is tried again (inferred).
- docs/1056 is not on this branch (dev `128d1c6d3`).
