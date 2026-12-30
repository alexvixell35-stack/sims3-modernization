# Re-cloud commit step (branch feature/recloud-commit-1228)

Base: merge/clouding-release-1228 at 856b203a5. Nothing compiled, selftested or run in game.
Design: lane note recloud-commit-stall-1228 (reading only).

## Done: step 1
- `recloud-commit: lot=... ms census= stale= npchold= walkstale= globalrelease= festival= owner= task= rhgate=
  idsrelease= acrunning= layout= nativeonly= fx= same= fingerprint= begin= seed= nativewrite= record= detach=`
  (`RcLap`, CloudedRecloud.cs). One line per commit that reaches the drop; a refused or failed commit prints none.
- `RcStale` returns its `RcGen`; `WalkStale` reuses it (0 = not read, then it reads).
- `MgDirtyWhy` is now `MgDirtyLater` (copies inputs) + `MgDirtyFlush` (next RcStepBegin / RcStageDone).
- Labels: a `recloud stage=X` line is printed when X STARTS. stage=seed to stage=write is the seed,
  stage=write to stage=detach is EA's native write. Stage names unchanged (queues match them).

## Written: step 2 (byte stamp), not compiled or run
- Pure rules: `RecloudCore.StampChanged / StampSeedDoubt / StampExpand`, tests and mutants in tools/selftest/recloud.
- Glue: `CiWalk` (records, `Again`), `CiLate` in CloudedIdentity.cs; `RecHash` icall (CL_IC_VERSION 22).
- `cloudedrecloudstampshadow` (off): the old walk decides; `recloud-stamp:` line per commit.
- `cloudedrecloudstampdecide` (off): the stamp decides. Doubt and the 1st, 9th, 17th ... decided commit run the old walk.
  A miss seen in such a check or in shadow turns the stamp off for the session. With shadow on, the old walk decides.
- A miss is only seen on commits that run the old walk: between checks, decide trusts the stamp.
- The stamp needs the sliced walk (`cloudedrecloudidsslice`, on).
- Queue tools/harness/queues/recloud-stamp-1228-ea.json: smoke, shadow, control. Not started.

### What could fool the hash
- GC moves nothing (Boehm) [inferred from docs/12390]; the kept list holds the objects, so no address reuse.
- Struct fields are walked as boxed copies; the copy never changes, the holder's inline bytes do (covered).
- Array mutation: the hash follows arrays from the object, and arrays are nodes themselves.
- Below depth 4, leaf-only fields, statics, native references: the walk is equally blind today.
- A hit test can change with no byte change (object moves onto the lot): the census SameIds check covers lot
  objects; player status of a description is compared (point 4).
- A player path reaching an object first claimed by an NPC root is pruned by today's first walk; today's late
  walk (fresh seen) can still catch it, the stamp cannot unless seeds go player first (point 3).
- 64-bit FNV collision: ignored.

## Build and test list
1. Native: build ts3native for EA (/DTS3A_TABLE) and Steam, native selftest. Cherry-pick 93d6e4cdb (stage-frame line,
   tools/harness/recloud-frames.ts, branch recloud-freeze-r3-1228) first; without it there are no frame numbers.
   Bump the version string in ts3native.cpp. Register `ts3native.asi.rst1228-ea169`.
2. Script: build ts3fixes twice, `rst1228-ea169` (defaults) and `rsts1228-ea169` (kCloudedRecloudStampShadow on); register.
3. Selftests: recloud, recloudtrigger, cloudedidentity, modguard, frozenpageout, saveaudit, then `node tools/selftest-all.ts`.
4. Queue dry-run, then smoke. Shadow and control are timing jobs: quiet machine.
5. Mutants at the fold (anchors changed earlier: modguard M line, frozenpageout Global release; new: 9 stamp mutants).

## Risks
- `recloud-commit` adds up to 20 small string concats to the commit step.
- A commit that ends before the drop leaves no lap line: the refusal path is untimed.
- The dirty-why line of an unstepped one-step op prints at its stage=done.
- RecHash hashes 4..16 MB per lot on the calling thread, twice (record + commit): cost not measured.
- A first-walk hit or refusal is kept as is; a chain slot reached again by a shallower path costs one depth level in the re-walk.

## Lot writer measurement (step 1 of lane note sliced-lot-write-1228), not compiled or run
Behaviour and save bytes unchanged. Lazy tokens and the sliced write are not built.

Log lines, one each per written page:
- Always (native): `clouded: recloud-write lot=0x... us lotsave=N tablesave=N teardown=N readcrc=N publish=N rest=N` (microseconds).
  lotsave = object loop, script part and stream close; publish = rename + header; rest = object list, posts, copy, row.
- With `kRecloudWriteProbe` on (default off): `recloud-write-probe: lot=0x... save-ms= end-ms= rest-ms= before-end-ms= after-end-ms= ...
  seed-ms= statics-ms= scan-ms= addobject-ms= walk-ms= ... tokens-added=N tokens-used=N writers=...`.
  end-ms = script part (PersistWriter.End); before-end-ms = native object loop (plus lot save start). `sample-ms` is the probe's own
  cost inside save-ms (caller samples): subtract it.
  tokens-used = distinct token indexes the writer looked up after the seed (RefTableHook). -1 = not seen: unknown, not zero.
- Not measured: raw (uncompressed) stream size; compression apart from the rest of after-end-ms; token record write time.

Lazy tokens go on only if BOTH hold:
1. tokens-used / tokens-added < 0.5.
2. Token cost > 60 ms. Lower bound of the saving: (1 - used/added) * addobject-ms. The token records' share of end-ms comes on
   top and is not timed (inference: proportional to unused tokens). If the lower bound is over 60, the answer is yes.
   If it is not, the numbers alone do not say no.

Queue: recloud-stamp-1228-ea.json does NOT cover it (it does not set kRecloudWriteProbe; it would give only the native line).
tools/harness/queues/recloud-write-probe-1228-ea.json (+ rerun1) on branch test/recloud-write-probe-1228 sets it, but needs that
branch's repro recloud-write-probe-sv (tools/harness/repros.json) brought over and a new build of this head. Not brought over, not started.

Unchecked: compile (native and script), selftests, that EA's writer reaches mVisited only through the hooked ReferenceHashtable
methods (inferred; a tokens-used far below the lot's plausible references means a path is missed), no selftest for the counter.

## 2026-12-29: merged d1439b045, sizes queue

- Merged merge/clouding-final-1229 (d1439b045); it already had step 1 (timers) and the sliced walk. Cherry-picked the
  stage-frame line (93d6e4cdb). Native version 0.36.379-rcm1228, CL_IC_VERSION 22.
- New queue `tools/harness/queues/recloud-commit-sizes-1229-ea.json` (smoke, then release, new, new, release; repros
  `recloud-commit-sizes-smoke-sv`, `recloud-commit-sizes-sv`). Lot sizes are from the earlier logs and the holders
  matrix [inferred until a run prints the counts]. Not dry-run until the builds are registered.
- Builds expected: `ts3native.asi.recloud-commit-1229-ea169` (+ Steam `ts3native.asi.recloud-commit-1229`),
  `ts3fixes.package.recloud-commit-1229-ea169` (defaults), `ts3fixes.package.recloud-commit-dec-1229-ea169`
  (`--on kCloudedRecloudStampDecide`).

### What the code removes (from the design's measured table, not from a run of this code)
- Only the Sim recheck walk (165-361 ms), and only with `cloudedrecloudstampdecide` on (default off until a shadow run
  has no miss). The hash that replaces it is not measured. The 1st, 9th, 17th... decided commit still walks.
- With the switch off the commit step is as in the release build.
- Left for the 278-object lot, parts of the 1067 ms release figure: before-gates 244, between 89, seed 120, native write
  223, detach 27 = about 0.7 s plus the hash, in one step. Largest rest: EA's native write (120-342 ms, one pass, no
  resume point) and the unattributed part before the recheck (36-244 ms; the `recloud-commit:` line now splits it).
  The 50 ms target is NOT reached. Next: run the queue, read the laps, then the sliced write (docs/12390).
- No new slice boundary is added, so no new way to leave a half lot. Interrupt coverage is source-order checks
  (savebarrier, cloudedsliced, playwait, recloud), not a behaviour run.
- The shadow run (`recloud-stamp-1228-ea.json`, older pins) is still the gate for turning decide on.

### State after the builds (same day)
- Built and registered (lineage recloud-commit): the two asi and three packages named above, plus Steam
  `ts3fixes.package.recloud-commit-1229`. Native Steam selftest passed. Queue dry run rc 0. Not started.
- Suites: recloudtrigger, cloudedidentity, modguard, frozenpageout pass; recloud failed to compile (local `h` twice),
  renamed to `hs`, rerun result in `C:/ts3wt/recloud-commit-1228-st-recloud.log`; saveaudit, savebarrier,
  cloudedsliced, playwait in the matching `-st-*.log` files.
- Open: PLAN.md and fix ledger rows, gate, shadow run.

## Gate state 2026-12-29 (after bec30c599 and 2916cfcbe)
- Fixed: swap-stack-audit table rows (bec30c599); builds.json notes name the lane (2916cfcbe). Sizes queue dry run exit 0; pins unchanged.
- gate-check on 2916cfcbe (vs c93455b9ea) still FAILs:
  - selftest: no stamp for the new tree; the gate run makes it.
  - `recloud-stamp-1228-ea.json`: repinned 2026-12-29 to the lane's `recloud-commit-1229` / `-shadow-1229` EA builds (215571a1b, no `mods` or `native` change since) and the `clouding-final-1229b` agent; the planned rst1228 builds were never made. Dry run exit 0. Not run; its shadow run is still the gate for turning decide on.
  - `trip-hold-port-1228.json`: fix-ledger row bugfix/chain-audit-lane-builds-1221 has commit "pending". Next: `node tools/harness/propagate.ts fix-pending --dry-run`, then without the flag, checking which ledger file it writes.

## 2026-12-29: chain119 sizes queue failed at the smoke (triage, WIP, not fixed)

Verdict: test fault (repro). Job `recloud-sizes-smoke` FAIL "events not fired: log /recloud-commit: lot=0x6C11001BA7277F80 ms / 0 lines
(want >= 2); log /recloud-stamp: / 0 lines". The queue stopped there; the other 5 jobs did not run. No stall numbers.

Verified from the job's logs (probe-out/queue of this worktree, job 13:09 UTC):
- Page-out 1 (13:16:34Z): `recloud: REFUSED busy with recloud:0x6C11001B51A4D8B0`. The born second pass was still feeding
  lots through the one re-cloud slot, after the 130 s "EA's own takes end" wait.
- Page-out 2 (13:18:34Z): `begun`, then `recloud refused lot=0x6C11001BA7277F80: near a household Sim (before the freeze acts)`.
- The repro has no mustMatch on either answer, so it printed `PASS: steps done`.
- The second pass also refused the other target lots: 0x6C11001AE6152170 `near a household Sim`, 0x6C11001FE4606BD0
  `a Sim routes to the lot ... route=near`, 0x7F80 first `walk stale`. So `recloud-commit-sizes-sv` would fail too.
- Clouded.Born=1 is set (not the stereo-smoke mistake). Job took 10.8 of 30 min: no time limit hit.
  Machine load: these are refusals, not timeouts; load may have lengthened the second pass (inferred).

Next (both repros, `recloud-commit-sizes-smoke-sv` and `-sv`), not done:
1. Before the first page-out wait: `until` log_match `born-second-pass feed done`, maxS about 600 (check that line appears:
   not confirmed in this run's log).
2. Get household Sims away from the target lots (`CldNear`, `kCldFarM` in mods/ts3fixes/src/CloudedCensus.cs; agent `place_sim`
   takes sim, x, z; needs the first family's names and a far point), or pick lots far from their home. Not verified which.
3. Each page-out: check the answer (`recloud-poll` must match `^recloud: recloud out lot=`), mustMatch so a refusal fails the step
   with its reason. NPC route refusals are transient: a few soft retries.
4. Then a rerun queue (new name, smoke first) and dry run. Never change the refusal rules to make the test pass.

## 2026-12-29: repros fixed, rerun queue (not run)
- `tools/harness/queues/recloud-commit-sizes-rerun1-1229-ea.json` replaces `recloud-commit-sizes-1229-ea.json` (same pins, arms, smoke first). Dry run exit 0.
- Lots: Shotgun Style 0x...A64BDBA0 (55), Garden Cottage 0x...B93EA3970 (104), Ye Olde Tudor 0x...FE4606BD0 (278). In the failed smoke all three passed the near-household rule and were refused only for NPC routes [verified in the log]; a harness `recloud:` op cancels NPC routes instead of refusing [inferred from GameOp / RouteStep]. Smoke uses the 55 lot.
- Waits for `born-second-pass feed done` (printed, verified in the log); sends the Altos home before each page-out [inferred to be enough]; each page-out polls until `recloud out lot=`, re-sending on a refusal for up to 240 s.
- Not done: the household stays unfrozen; lot coordinates were not available, so no distance is computed. If a lot is refused "near a household Sim", place the Altos by coordinates from `lot_info`.
# recloud-commit-1228 handoff (2026-12-30)

- Next: run tools/harness/queues/recloud-commit-sizes-rerun2-1230-ea.json (release pins, stamp off, about 30 min, quiet machine). Not run.
- clouded-writehash.inl pre-filter: not compiled, not tested. Build the asi and run the writehash native test before any stamp arm.
- Untracked scratch build-steam167-recloud-commit-edit.mjs in the worktree can be deleted.

## 2026-12-30: walk cost measured offline, region cache (not built, queues not prepared)
- The VirtualQuery cost grows with the pages left in the region. Fake heap, 256 MB committed, 2000 records, 14000 words: code before 10bcfe729 11.3 s, with the 10bcfe729 pre-filter alone 11.7 s (first timing run, cold: 19.6 against 17.0 s), with the region cache 5-7 ms; same hashes [measured offline]. That this is the in-game 4-5 s stays [inferred].
- Pre-filter safety [verified, code]: it reads only the GC tables inside `__try`; every read of the word itself still follows `ClRwhReadable`. A real array base always has room >= 16, so no real array is skipped.
- Shipped settings never reach the walk: `RecHash` is called only from `CiWalk.Hash` (CloudedIdentity.cs:578), behind `Stamped` and the stamp switches (CloudedIdentity.cs:541, 562; both default false, Instantiator.cs:1311-1312).
- Checked: native `selftest --clouded` PASS (new TestClRwh). Not run: full native selftest, selftest-all.
- Next: bump TS3NATIVE_VERSION (rcm1230); build and register EA and Steam asi; new queue recloud-commit-stamp-1230-ea.json (smoke, shadow, new-1, new-2 from rerun1-1229, new asi, run after rerun2); in rerun2 add logRequire for `recloud-seed: lot=<lot> ... objs=` per lot and forbid `settings on: ... kCloudedRecloudStamp`; dry runs, test-audit gate mode, PLAN.md, fix-ledger row, docs/12391 pre-mortem and static review, preconditions rows.
- Untracked scratch left (a hook refused deleting): build-steam167-recloud-commit-edit.mjs, recloud-commit-{old.inl,time.cpp,time.cmd,unit.cpp,selftest.cmd,selftest.log}, recloud-commit-out/.

## 2026-12-30 (second agent), stopped at the context limit
- Done: rerun2 queue (a7e61164) requires seed object counts, forbids stamp switches; dry run exit 0. Version bumped to 0.36.379-rcm1230.
- Native `selftest --clouded` PASS. Full selftest once: assertion at clouded-test.h:1025 (`put` in the shared %TEMP%\ts3n-clsrc-test, likely a parallel selftest [inferred]); no hang. Rerun result in the final report.
- Stamp queue `recloud-commit-stamp-1230-ea.json` written, NOT dry-run: its asi `ts3native.asi.recloud-commit-1230-ea169` is not built.
- Next: build EA (`set CL=/DTS3A_TABLE&& native\ts3native\build.cmd out\rcm1230-ea169`) and Steam (`out\rcm1230`), copy to game-copy, register both (lineage recloud-commit), dry run + test-audit the stamp queue, gate.
- Gate open: test-audit `save-matrix` V (branch diff touches the save path, no queue has a saveMatrix job). `queueGate` for rerun2 not confirmed.

## 2026-12-30 (third agent, branch feature/recloud-stamp-1230)

- Cause of the assert at clouded-test.h:1025 class: two selftest runs sharing fixed %TEMP% names. Same unfixed `--clouded` binary: shared TMP, one of two concurrent runs failed 3 of 3 times (a different line each time); private TMP, 6 of 6 passed [verified]. Fix: selftest sets a per-process TMP.
- The region cache is not involved: `ClRwhPages` is a local of one `ClRwhWorker` call, no static or thread-local state [verified, code]; the private-TMP runs include `TestClRwh`.
- The earlier hang was not reproduced; the same sharing is the likely cause [inferred].
- A TMP path containing `\ts3native\` breaks the `SwKeepNow` check (test-only artifact): keep test TMP outside the repo.
- New queue `recloud-commit-savematrix-1230-ea.json` (saveMatrix, about 35 min); run it before the stamp queue.
