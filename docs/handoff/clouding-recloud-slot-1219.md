# Re-cloud job slot: handoff (2026-12-19)

Branch `bugfix/clouding-recloud-slot-1219`, base `dev/merge/rc1219d-prep-1219` @1990709c5. State: **selftests pass, gate waits for the save matrix run, not run in game.**

## Status after the sixth agent (read this first)

- On 0aad4a43f: focused selftests all exit 0; cloudinggates mutants 173/173 and 24/24; selftest-all 155 PASS, 0 FAIL, 0 TIMEOUT, 0 SKIP (incremental, 62 timing checks deferred).
- Gate on 0aad4a43f: exit 2, two FAILs. The fix-ledger row is now added. **Remaining blocker: save matrix.** The gate was not rerun.
- New queue `tools/harness/queues/save-matrix-recloud-slot-1219-ea.json`, 6 jobs, about 3 to 3.5 h (estimate): full matrix on SV and BP, save-complete re-cloud, save in a drop, travel in a drop, save while the EP venue lot waits.

**Pins:** filled on `test/clouding-combined-1219` with set `clouding-combined-1219-ea169`, version line added. Run it from there (`clouding-combined-1219.md`).

Dry run (seventh agent): a scratch copy with the rc1219d-fold-1219-ea169 pins exits 0, all 6 jobs OK. The `wait-progress` violations were 4 waits in `clouded-savecomplete-sv` (steps 1, 12, 16, 23) and 4 in `clouded-save-during-pageout-sv` (steps 1, 7, 15, 17); each now has `until.progress` or `sameMaxS`, the audit is unchanged. rc1219d does not contain this fix: those pins are for the dry run only.

**Save while the EP venue lot waits:** new repro `clouded-epvenue-save-pending-sv`, job `sv-save-epvenue-pending-slot` (about 20 min, estimate, NOT RUN). It pauses once 6272 rises, and is HOLLOW unless 6273 and 6274 are unchanged before and after the paused save, no drop is open and the lot is loaded. It then needs objects of the lot in the saved file, 6273 >= 1 after the save, and after a reload without our page files a live count per object name not lower than before. Limits:

- HOLLOW is possible if the venue lot goes out faster than the 1 s poll can pause the game.
- Not proven: that the answer counters are read while paused. If the job ended right before the pause and the queue step does not run while paused, only the loaded-lot check catches it (an "out" is caught, a refusal is not).
- Objects EA removes on the lot between the count and the reload would show as a loss: compare the names before blaming the fix.
- The slot-loss case itself stays with `clouded-epvenue-recloud-slot-sv` on `test/clouding-combined-1219`.

### Save path review (read in code, not run)

No way found for this change to alter, drop, duplicate or skip lot data in a save. SbPass, RecloudSavePageIn, ScPageInAll and SgRetry decide from the state of the lots and never read an answer; ScStep only runs the re-cloud queue after the write. A held, lost or late answer leaves the lot loaded or makes it wait. Both queues still hand nothing during a save.

Side effects, none on saved data:

1. A save that cancels a frozen drop answers `REFUSED frozen lot cancelled`, which has no `(retry)`: that queue gives the lot up, so it stays loaded. The venue lot can stay in for this reason. Same rule as before.
2. Found by reading code, older than this branch, not fixed here: a second save clears `sScQueue` but not `sScRunning`. Lots still waiting from the first save and not paged in by the second can stay loaded; the running lot can be counted or queued twice.
3. World quit leaves no answer; the save-complete line then ends in an empty reason.

### Merge with dev/redemptor/clouding-1217-tests (@6ac7d0666, git merge-tree)

- The selftests cloudinggates, cloudedalarmcarry and recloudtrigger merge without conflict and equal ours: nothing to add, no duplicate checks.
- Real conflicts in the code these tests anchor on: CloudedBorn, CloudedRecloud, CloudedRecloudTrigger, CloudedSaveAll (also CheckLiveMap, CloudedSliced, Fixes, NpcStallEnd, RecloudCore, UnseenFallback, ts3native.cpp, repros.json, docs and others).
- Its 39e73993b (R10, bound on a queued job that never starts) sets `sRcJob` / `sRcJobAnswer` directly. Keep our `RcHand` / `RcBegin` and put `sRcQueuedOp = null` inside both. Its end answer `sRcJobAnswer = r` must become `RcAnswer(op, r)`; otherwise the owner sees no answer: save-complete refuses the lot and the venue queue counts it as lost. Rerun recloud, recloudtrigger and the cloudinggates mutants after it.

## Status after the fifth agent

- `cloudinggates/run.ts`: the three stale `ep after` rows now match the new code (same intent), and the five new CloudedReentryCore mutants are rows in the table. `--quick` passed; the normal run's result is in the summary file below.
- Background chain, results in `C:/ts3wt/_selftest-logs/`: `rs2-summary.txt` (exit code per focused test and cloudinggates), `rs2-<name>.log`. Only if all are 0: `rs2-selftest-all.log`, then `rs2-gate.log`; `rs2-chain.txt` says how far it got. An entry that is missing there has no result.
- Counter read-back needs **no new build** (this corrects the fourth agent's note). The agent command `reflect_get` reads any slot by index: `Ts3Fixes.Fixes.sCountersCache[<slot>]`; windowreach steps in repros.json already do this for 8237. `patches` shows only named counters, and there is no log line for these slots. 6272 and 9580 are in the ts3fixes source of this branch; the kit that runs must contain it. [read in code, not run in game]
- Repro check for `clouded-epvenue-recloud-slot-sv`, to add in the combine step. The marks go after the `load_world` step and before `picker_play`, the checks after `set_speed` normal, in this order:

```json
{"cmd":"value_mark","args":{"name":"handed","agent":{"cmd":"reflect_get","args":{"path":"Ts3Fixes.Fixes.sCountersCache[6272]"}}}},
{"cmd":"value_mark","args":{"name":"kept","agent":{"cmd":"reflect_get","args":{"path":"Ts3Fixes.Fixes.sCountersCache[9580]"}}}},
{"cmd":"value_mark","args":{"name":"out","agent":{"cmd":"reflect_get","args":{"path":"Ts3Fixes.Fixes.sCountersCache[6273]"}}}},

{"cmd":"value_check","hollow":"venue lot handed fewer than 3 times","args":{"name":"handed","agent":{"cmd":"reflect_get","args":{"path":"Ts3Fixes.Fixes.sCountersCache[6272]"}},"atLeast":3,"untilS":240}},
{"cmd":"value_check","hollow":"fewer than 2 answers kept after another job took the slot","args":{"name":"kept","agent":{"cmd":"reflect_get","args":{"path":"Ts3Fixes.Fixes.sCountersCache[9580]"}},"atLeast":2,"untilS":5}},
{"cmd":"value_check","args":{"name":"out","agent":{"cmd":"reflect_get","args":{"path":"Ts3Fixes.Fixes.sCountersCache[6273]"}},"atLeast":1,"untilS":240}}
```

  A miss on the first two fails as `hollow repro: ...`. Also forbid `ep-venue recloud lot=.* answer lost to` in the job. Limits: 9580 counts every queue, so it does not prove the venue lot was the owner; 6272 also rises on ordinary `(retry)` answers. The new slot order may make the collision rarer, so HOLLOW is possible with a working fix. Not run and not linted.
- `probe-out/mutation/inflight` in the main checkout was empty on 2026-12-19 (folder date 08:47). Nothing deleted.

## Status after the fourth agent

Stopped at its context limit (the hook counted 119k after about ten calls). No code changed, no repro added, no mutants run, selftest-all and gate not run.

- Focused selftests: only `householdexempt` finished (exit 0, 94 s). `keepkinds` was stopped part-way by us, so it has no result. `cloudedhouseboats`, `frozenpageout`, `rhcloud`, `savebarrier` and `recloud` were not started. Run them as one background job: `bash C:/ts3wt/_selftest-logs/rs2-run.sh <names>`; exit codes go to `rs2-summary.txt`, output to `rs2-<name>.log`.
- Mutants:
  - `cloudinggates/run.ts` without `--quick` runs its own table, and that table does NOT hold the five new core mutants. They exist only as `// mutant:` lines in CloudedReentryCore.cs.
  - Three old rows in the table no longer match the code and will fail as "anchor not unique or missing": `ep after: no wait on our op` (`if (busy && ours) return 3;`), `ep after: lost answer loops` and `ep after: lost answer dropped` (`if (busy) return lostOnce ? 1 : 2;`). The code now has `if (ours) return 3;` and `if (!answered) return lostOnce ? 1 : 2;`. Fix these rows and add the five new ones. This is a test edit. [read in code, not run]
  - The marker lines need `gate-check.ts --run-mutants`. The hook selftest-scope-guard.ts allows that only to the ts3-merger agent on a fold, merge, release or master branch, and the tool asks for TS3_SELFTEST_FULL=1. It was not bypassed. The lane gate needs no mutation record; a `--record-mutation` record is hand-entered and fails a `--full-timing` gate.
- Repro: `clouded-epvenue-recloud-run-sv` and the gap2-epvenue job are only on fa0acbd6a, not on this branch. `clouded-epvenue-recloud-sv` is here and has the same id stem. Design for a new entry `clouded-epvenue-recloud-slot-sv`, copied from it:
  - After the 90 s step, poll for the venue lot to end (counter 6273 out or 6274 refused).
  - Then an `until` with `"hollow"`: 6272 (handed) >= 3 and 9580 (answers kept after another job took the slot) >= 2. The old code gave up at the second lost answer, so a third hand is the proof that both losses were exercised. 9580 counts all queues and does not name the owner.
  - Then 6273 >= 1. The job's logForbid gets `ep-venue recloud lot=.* answer lost to`.
  - Open: no source line in mods/ts3agent reads 6271 to 6274 or 9580 by index, so find a way to read them first. The `patches` op prints only named counters (PatchHandlers.cs:431 is the pattern). Adding them there needs a new agent build; a counter line in `CloudedBornCheck status` would need a new ts3fixes build.
- `registry.ts check`, all 5 problems, none names 9580 or this branch: slots in source without a row (5230-5235, 6003-6011, 9232-9235, 9291); fixes-6060 (6060-6139) overlaps fixes-6085, fixes-6090, fixes-6100 and fixes-6104.

Next, in order: table rows in cloudinggates; counter read-back and repro; focused selftests; `selftest-all` (background, log); gate with `--base dev/merge/rc1219d-prep-1219`.

## Status after the third agent

Done:

- Review of the diff: no code change needed. Every queue hands and reads the same op string; a job that answers null behaves as before; the yield of the second pass is bounded and is reset per lot. No refusal in `RcOut` / `RecloudDecide` is touched, so the household, selected and unknown-scope exemptions are as before. [read in code]
- EA 1.69 build: compiled at the first try, no compile fixes. `ts3fixes.package.clouding-recloud-slot-1219-ea169`, sha256 `2c76daa4c4f6066842de0eaeeeac917c6e3ae596e93352c8ff1e10b53794b278`, source 3a1763cf7, row in builds.json, file in the main checkout's game-copy. Only managed code changed, so no native build was made.
- Build command: `TS3_REF_DIR=<main checkout>/game-copy/assemblies-ea169 node tools/setup/build-fixes.ts --tag clouding-recloud-slot-1219-ea169`. Absolute path, and leave `TS3_BUILD_DIR` unset: a relative one fails with CS0006.
- `registry.ts check`: no problem names 9580. It does list 5 problems in all; the one read is an overlap of reservations 6104 and 6060, the others were not read.
- The worktree now has its `game-copy` junction: remove it only with the junction-safe tools.

Not done, in this order:

1. Focused selftests `recloud`, `householdexempt`, `keepkinds`, `cloudedhouseboats`, `frozenpageout`, `rhcloud`, `savebarrier`. `recloud` printed PASS for its 63 random and 294 normal checks, but its mutation part had not ended, and a 280 s limit around it was too short: give it more time. The others have no confirmed result. Any partial output is in `C:/ts3wt/_selftest-logs/rs-*.log`; rerun them.
2. Core mutants of CloudedReentryCore.cs (five new) and the four new source mutants, through `cloudinggates` without `--quick`; then `gate-check.ts --record-mutation <file> --killed N`.
3. repros.json: extend `clouded-epvenue-recloud-run-sv` or add a second-pass variant, and change the gap2-epvenue forbid (see "Left to do").
4. `selftest-all`, then the candidate gate. The gate was not tried, so its blockers are unknown; do not waive it (Rodney decides).

## Combine steps (one EA build, one rerun queue)

`fa0acbd6a` (`bugfix/clouding-gap-rerun-1219`) is **not** in this branch. Merge base is bc42f52eb. `git merge-tree` of 3a1763cf7 with fa0acbd6a had no conflict. The keyed merge of repros.json refused (base not in its writer's format) and fell back to a text merge, so check that file after the merge. `test/clouding-gap-forced-1219` contains fa0acbd6a; it was still being worked on at 4bee5cd9d and its merge was not tried.

1. Finish the list above and wait for the forced-repro branch to report done.
2. In a new worktree, branch from this branch's head; `git merge dev/test/clouding-gap-forced-1219` (brings fa0acbd6a; check with `git merge-base --is-ancestor fa0acbd6a HEAD`).
3. Check repros.json parses, holds the entries of both sides, and that builds.json and docs/registry.md keep both sides' rows. Counter 9580 must still be ours alone.
4. Build ts3fixes again with the command above and a new tag; build the agent too if the forced branch changed it. Register the set with lineage and `--no-repin`.
5. Run selftest-all and the gate on the merged head, pin the single rerun queue to the new set, dry-run it. Do not queue the lane build above: it lacks the harness fixes and forced repros.


## Status after the second agent

Done: answers per op, read by every queue and the trigger; slot order; give-back with a maximum; `sEvrDue` cleared for a missing lot; counter 9580; docs/405 section 10. Selftest rows replay the gap2-epvenue order. Passed: `cloudinggates --quick`, `savecomplete --quick`, `recloudtrigger`, `cloudedalarmcarry`.

Not done, in this order:

1. Compile ts3fixes for EA 1.69 (`TS3_REF_DIR` on the EA files, not Steam), fix compile errors, register `ts3fixes.package.clouding-recloud-slot-1219-ea169` in builds.json. The focused tests compile only the pure cores, so the shell edits (CloudedBorn, Recloud, SaveAll, SecondMark, HouseboatsLive, StoneRecloud, RecloudTrigger, FrozenPageOut) have never been compiled.
2. Focused tests not run: `recloud`, `householdexempt` (sites.json), `keepkinds`, `cloudedhouseboats`, `frozenpageout`, `rhcloud`, `savebarrier`. The five new core mutants and the four new source mutants were not run (`--quick` skips the core ones).
3. repros.json entry and the gap2-epvenue forbid change (see "Left to do").
4. Full selftest-all, gate, repro run.

The sections below are the original design notes; "Left to do" is replaced by this list except for the repro details.

Code was read in the `clouding-gap-rerun-1219` worktree, not in this base. Compare the four `Cloud*.cs` files named below before editing.

## Cause

Seen in code and log (gap2-epvenue, kit rc1219d, EA 1.69, ts3native.log lines 2980 to 3269):

- `sRcJob` / `sRcJobAnswer` (CloudedRecloud.cs) are one shared slot and one shared answer, with no owner.
- `CbStep` runs `EvrStep`, `ScStep`, `RcStep`, `RtStep`, `Cb2Step` in that order. `RcStep` ends the venue lot's job and writes its answer. `Cb2FeedStep` (CloudedSecondMark.cs) then runs in the same step, sees the slot free and begins its next lot, which clears the answer. `EvrStep` only looks in the next step and finds another job there.
- The log shows this twice for 0x7D6F001A00D62480. Both times the answer was a normal `(retry)` refusal (Justine Keaton, then Claire Ursine routes to the lot), printed as the answer of a second-pass lot: `born-second-pass recloud lot=0x6C11001BA7277F80 answer ... lot=0x7D6F001A00D62480`. Next came `recloud begun recloud:0x6C11001C82372890`, and the second time `recloud:0x6C11001D738A2AE0`.
- `CloudedReentryCore.EpAfter` returns 1 (stays in) on the second lost answer. `SaveAllCore.After` would have returned 2 (hand again) for a `(retry)` answer inside `kRetryUs`.
- The reverse also happens: `EvrStep` took the slot before `Cb2FeedStep` had read the answer for 0x6C11001BA7277F80, so the second pass logged the wrong lot's answer. That lot was really out.

The same final `answer lost to recloud:` line is in 12 logs under C:/ts3wt (10 of them rc1219 sweep and mailbox runs). Only the gap2-epvenue log was traced step by step.

`ScStep`, `HlStep` and `StRcStep` read the shared answer the same way, so they can read another lot's answer too (from code; not seen in a log). `RtStep` runs right after `RcStep`, so it normally reads its own.

## Proposed fix (not built)

1. Keep the answer per op: a small map from op string to answer, written where a job ends (`RcStep`, `RcSliceStep`, `RcSliceFlush`, `FpoFCancel`), cleared for that op in `RcBegin` / `RcHand`, and cleared where `sRcJobAnswer` is reset for a world. `EvrStep`, `ScStep`, `Cb2FeedStep`, `HlStep` and `StRcStep` take their own op's answer.
2. `EpAfter` then judges the real answer. Keep the lost-once path only for a job that ended with no answer (`RcSliceQuitCancel`).
3. Slot order: `Cb2FeedStep` does not begin a lot while a venue lot is queued and its retry gap is over. During the gap the second pass may use the slot. The wait is bounded by the venue lot's own retry limit (`SaveAllCore.kRetryUs`).
4. Open choice: time the venue lot spends behind another lot's job counts toward that limit today. If it is given back (as `RecloudCore.UnheldT0` does for a save), add a hard maximum.
5. `EvrStep` returns on `GetLot(next) == null` without clearing `sEvrDue`, so the next lot would start with the old lot's `sEvrFirst`. Clear it there.

Nothing here touches the `RcOut` / `RecloudDecide` refusals, so the household, selected and unknown-scope exemptions stay as they are. Keep it that way.

The fix stops the lost answer. It does not prove the lot goes out: it can still be refused until the limit while a tied Sim routes there.

## Left to do

- Reserve one counter through `tools/registry.ts` (answers kept for an owner after another job took the slot). 6271 to 6274 are taken.
- Tests: `tools/selftest/cloudinggates` (GatesTest.cs rows 230 to 239 and run.ts line 138 pin the current behaviour), `tools/selftest/recloud/run.ts` (line 408 mutant anchor), `householdexempt/sites.json` if lines move.
- `tools/harness/repros.json`: entry `clouded-epvenue-recloud-run-sv` exists and reproduces this; add a second-pass variant or extend it. Job gap2-epvenue forbids `world-builder data (unknown|none in world)`; `none in world` is normal for Sunset Valley, so forbid only `unknown`.
- Update docs/405 section 10, which describes the lost-answer rule.
- Build for EA 1.69 with `TS3_REF_DIR` set to the EA files and register it. In builds.json `ts3fixes.package.rc1219d-fold-1219-ea169` and `-steam167` have the same sha256 (382a51f56654); whether that is expected was not checked.
- Full `node tools/selftest-all.ts` when no other is running, then the gate and a run of the repro.

## Existing fixes

Commit subjects on `dev` since 12-15 (`answer lost`, `job slot`, `recloud`), and PR #3 comments since 12-18: none found. Older comments and branch contents were not searched.
