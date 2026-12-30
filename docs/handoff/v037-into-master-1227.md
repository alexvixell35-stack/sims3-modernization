# v0.3.7 into master, phase 1 (WIP, 2026-12-27)

Branch merge/v037-into-master-1227: 955fc05bdd + e02d9de6bc (pushed to dev as bugfix/v037-post-release-docs-1226).
All 58 conflicts resolved (no markers left). NOTHING is compiled or tested yet.

## Resolution choices
- Master wins (ours): BurntTileFloor.cs (design 3 BtMemo; release renewal design dropped), gate-check.ts, preflight.ts,
  queue.ts, queue-wiring-selftest.ts, orchestrator-guard.ts, ts3addr-ea169.h, symbol CSVs, selftest-inputs.json (cache: retrace),
  swap-stack-audit.csv, verified-switches.json, index-by-area.md, docs/270, inusesweephh line.
- kCounterSlots = 119131 (release; master 10000).
- TS3NATIVE_VERSION 0.36.377-v037into (check not taken in builds.json). dirwatch.cpp: release comment.
- ini: DeviceListLock kept, release SimNoTexture* added (SimNoTexture=1); clouded-save text = release, says Steam and EA.
- clock_hour: master's `day` plus release `step`/`exact` (kept disabled when day is given).
- Others: both sides. registry-reservations.json: deep union (re-serialized with indent 1: check the diff is not all reformat).

## Left to do, in order
1. BurntTileFloor follow-up: repros.json has release `burnttilefloor-force` (uses expire/read/counter 97945, dropped with
   master's design): remove that repro and any other reference (grep kCBtRenewed, 97945, burnttilefloor-force).
2. repros.json: `moneyfix1214-check` appears twice (see diff, drop the release copy unless it differs on purpose).
3. Switch/tunable before/after proof, master vs merged, over the WHOLE tree (auto-merged files too, not only conflicts):
   ts3native.ini keys, ts3fixes `static ... k* =` bools and tuning XML in build-fixes.ts, ModOn/ShortcutOn defaults in
   Fixes.cs, PatchHandlers default list. Nothing ON on master may be OFF; keep master's ON values.
4. registry.ts check (9688/9691/9694 known); ts3a-raw-addr-check; check ts3addr-ea169.h header count with addr-codemod;
   every new source file in the builds; JSON/TS parse of tools; repro.ts merge needs its selftests (retryStep/rereadVerdict
   vs master's missingSave/onPoll).
5. Build asi, ts3fixes, ts3agent (Steam + EA); fast selftests of touched parts. No TIMING, gate or selftest-all while a
   chain runs. Deleted-on-master queues stay deleted (check `git diff --diff-filter=A 955fc05bdd -- tools/harness` for them).
6. Commit, push to dev. Do not land, register, arm or sync public. Mutant need: open question to Rodney.

## Phase 2 (2026-12-27), stopped at the context limit

Done (commit 69e3904302 onward):
- Switch comparison, whole tree (`C:/ts3wt/tmp-v037m/sw.js <master> <release> <merged> <base>`, output `sw-final.txt`, run on
  f0ff730176): no v0.3.7 switch is OFF in the merge, no master ON value lost. Only master-vs-merged differences:
  `kCounterSlots` 10000 -> 119131 and the version string. Release-only values not in the merge: the burnt tile renewal
  constants (restored since, different names). `SaveHold.kMax` and `ReserveIds` were removed by master before this merge.
- Burnt tile: renewal (one failed try per lot and expiry instead of per tile) was not covered; ported into `BtMemo`
  (kRenewed, counter 97945), offline selftest ok. `burnttilefloor-force` repro + `force-pr850-1221.json` removed.
  `kCBtLists`/`kCBtEmpty` (1136/1137) have new meanings in design 3; check `PatchHandlers.cs` labels.
- OPEN (Rodney): v0.3.7 (design 2) also hid unreachable burnt tiles from household Sims; design 3 (master, made before the
  2026-12-17 exemption narrowing, not in docs/1024) does not. So household Sims lose that v0.3.7 fix on master.
- repros.json is LF in git; write it LF.

Partly done, harness files taken from master (`miss.js` in tmp-v037m lists release-added lines that the merge lacks):
rewind tooling markers (reloadStepAfter, leavesWorld, rewindExe, applyWaiver, "not grouped") exist in master too. Still to read:
preflight.ts (2 lines: rewindExe 'stale' wording), queue-wiring-selftest.ts (3), queue.ts (1 import), gate-check.ts (1),
orchestrator-guard.ts (1 test line), swap-stack-audit.csv (3 rows MtfHook/MtfAddHook/MlqHook), verified-switches.json (3
reasons, PR #1110/#1111/#1113), docs/270 (1), ts3addr-ea169.h (header count line), symbol CSVs (large diffs: release has
rows master's lack?), selftest-inputs.json (retrace).

Not started: moneyfix1214-check duplicate, version vs builds.json, step 3 checks (registry, raw-addr, deleted queues,
reservations diff), CRLF check of the files f0ff730176 committed, step 4 builds and selftests. Then land.

## Waiver: mutant runs (Rodney 2026-12-27)

Skip the mutant runs for merge/v037-into-master-1227, this merge only. Everything else still applies: selftests, gate, Steam
and EA builds, game smoke. (This replaces the open mutant question under "Left to do" item 6.)

## Phase 3 (2026-12-27), stopped at the context limit

- Builds ok, no source errors: ts3native.asi Steam (native selftest ok) and EA 1.69 (out-ea169), ts3fixes and ts3agent Steam
  (build-steam167, untracked; rebuilt after a6cb2ae0a7). EA 1.69 ts3fixes/ts3agent NOT built: game-copy/assemblies-ea169 is
  absent on this PC (Lenovo makes them).
- BurntTileFloor: household exemption removed (a6cb2ae0a7), verified against 335c0b9d8f.
- Checks: ts3a-raw-addr ok; none of master's 88 deleted files came back; duplicate moneyfix1214-check removed;
  registry-reservations.json back to indent 2.
- registry.ts check: 14 problems. Beyond the known 9688/9691/9694: overlaps 1135-1140, 8810, 9040, 9549, 9617-9661,
  9838-9883, 9962-9988 and source slots 12200-12203, 14530, 27290-27292 in no doc row. NOT compared with master.
- ts3addr-ea169.h: header comment says 1498 pairs, ts3addr_count = 1868; NOT checked with addr-codemod.
- pre-push prints "pr-preflight skipped (timeout or error)"; cause not looked at.
- Left: the two checks above, native version 0.36.377-v037into against docs/data/builds.json, line endings of merge-changed
  files, kCBt labels (PatchHandlers hhkept removed; lists/empty labels already gone), release-side lines not in the merge
  (step 4 list), rerun sw.js, selftests (repro.ts, parse of tools). Then land.

## Phase 4 (2026-12-27)

- registry.ts check: 14 problems, now 4; all left are not merge-caused (9688/9691/9694 doubled rows are on master; 12200-12203,
  14530, 27290-27292 are reserved in this branch's JSON and resolve once it is on master). Fixed: farscene, farwalk,
  farschoolbus, houseboatnodest counters collided with ageup, traitweights, far census and recloud slots; moved to
  119131-119211, kCounterSlots 119212. Duplicate rows 1135, 1139, 8810, 9040, 9549 removed.
- ts3addr-ea169.h is byte-identical to master (header says 1498, count 1868: stale on master, not touched); every release
  address is present. Native 0.36.377-v037into is not in builds.json (highest 376). Five CRLF files renormalized.
- Release lines brought in: 3 swap-stack-audit rows, orchestrator-guard test clock. Rest: master is newer.
- sw.js rerun: no master ON value lost (kCounterSlots and version differ).
- Steam ts3fixes rebuilt ok (build-steam167, untracked). Native and ts3agent sources unchanged since phase 3.
- Selftests: runner C:/ts3wt/tmp-v037m/st.js (log st.log, failures st-*.log).
- Selftest run (TS3_MUTATE_QUICK=1; without it farsimshells runs a long mutation loop): 49 jobs, 42 passed first time, 2756
  json files parse. Merge damage fixed: second WAIVER_BRANCH/applyWaiver block in gate-check.ts, repeated imports in
  repro-loop.ts, release repro speed "paused" (master wants "pause"). The 7 failed checks then pass (two needed
  --self-check; repro.ts's own checks are repro-loop.ts, reprostep/run.ts, repro-wiring-selftest.ts).
- Left: land (not armed or synced). The 30 first-pass selftests ran without TS3_MUTATE_QUICK. Stale ea169 header count.
  Household Sims and burnt tiles: done in a6cb2ae0a7.

## Review fixes (2026-12-27), stopped at the context limit

Done:
- clock_hour throws only when not `kept`, and (`day` set or `step` >= 24) and the target is not reached: step=1 returns `left`, a full walk that misses still fails.
- houseboatnodest reader moved to 119204-119211 (kSlot 119204, registry row). Grep of mods/native/tools for the old farscene, farwalk, farschoolbus, houseboatnodest ranges: no other reader (hits are other owners' slots).
- Five contributor switches and Hh twins stay ON: Rodney 2026-12-22 (PLAN.md line 110, verified-switches.json, v036-keep-return-1220.json KEEP-REPRO). Open for Rodney: v0.3.7 brief kept them out as save-data fixes (v037-candidate-1224.md lines 736-737, 1613: lifting is his call), so the release has them OFF. Hh twins have no household-case proof.
- Merge review (files changed on both sides): ts3addr-ea169.h and ts3w symbol CSVs equal master; no release-new symbol key missing; gameplay-preconditions.csv and swap-stack-audit.csv have nothing lost or doubled. gate-check.ts release lines absent = the dropped second waiver block; repro.ts combines both sides.

Left:
- NOTHING built or tested after these edits: rebuild Steam ts3agent (and check ts3fixes unchanged), selftests with TS3_MUTATE_QUICK=1.
- clock_hour selftest (step, kept, real failure) not written.
- tools/harness/repro-loop.ts: the progressSignal and progressStuck self-check blocks (about lines 809-854) are there twice (both sides kept); drop one.
- tools/waiting-hook-locals.ts: master's inline union at the `put` helper is replaced by `joinType`; check joinType cannot append the same type again (master's comment: V8 died).
- Not checked: docs/data JSON merge by key (registry-reservations.json, verified-switches.json, builds.json had only a line-level pass), queue.ts missing import line, other auto-merged harness files changed on one side only.
- builds.json row: not added (files not final).
- Runs alive: none.

## Final offline pass (2026-12-27)

- Set `v037into-1227-steam167` (asi, ini, ts3fixes, ts3agent) in `game-copy/`, builds.json rows, lineage `v037into` (no repin). NOT RUN.
- Done: clock_hour rules in `ClockHourCore.cs` + `clock-hour-core.ts`; doubled repro-loop self-check removed; doubled `fixes-6029`
  reservation removed; docs/data key compare and queue.ts imports clean; five contributor switches' Hh twins are covered by
  Rodney 12-22 (PLAN.md, "with their `hh` twins"), unchanged.
- Queue `tools/harness/queues/v037into-steam-smoke-1227.json`: dry run 5 of 5, 0 errors; 3 WARN on fireblastbake result formats.
- Selftests run: clock-hour-core, repro-loop, queue, builds (all pass). registry.ts check: the 4 known problems.
- Left (needs a game-free PC): the smoke, selftest-all with TIMING, gate, then land. EA ts3fixes/ts3agent: Lenovo.
- Runs alive: none.

## Slot overlap settled (2026-12-27)

- v0.3.7 (published) keeps 9845-9850, 9875-9876, 9977-9980: rows added to registry-reservations.json (`fixes-9875`, `fixes-9970`).
- Far-Sim code (on master) was already moved to 119131-119211 on this branch. Duet: far-Sim work must use those
  (farscene 119131, farwalk 119153, farschoolbus 119177), not 9838-9883 / 9962-9988. Not posted.
- The main checkout's uncommitted registry-reservations.json still has `fixes-9838`, `fixes-9860`, `fixes-9962`: drop them
  when merging that file, or they come back.

## Gate preparation (2026-12-27)

- `side` WARN (12 lines of f0ff730176), checked against both parents, nothing lost, nothing restored: orchestrator-guard.ts
  (release lines present), docs/270 (master's newer wording of the same bullet), dirwatch.cpp (release side has master's
  change too), ts3addr-ea169.h (only the generated header count differs), 8 symbol CSVs (release files are the public
  export of master's: same addresses and names, master's comments are equal or richer).
- ForceFamilyFireHandlers.cs:162 `household` WARN: ts3agent test setup (`firesafe` repro moves a child, household child
  preferred, inside its home and back in FffqUndo). Not a mod fix path; no change.
- build+queues: release queues pinned release or old builds without master's f66817f54f; force-toweloutdoors used
  build/ts3fixes.package (absent in this worktree). All 23 repinned to v037into-1227-steam167 (+ new variants
  -famappreciate, -onaging), gateBranch set to this branch. Steam set not rebuilt: only a comment changed since 074d2c7e3f.
- build-steam167/ is untracked scratch output (copies are in game-copy/); left in place, delete by hand.
- mutation NOT changed: gate-check.ts `WAIVER_BRANCH` names one fold and `WAIVER_FILES` limits the waiver to three gate
  tools, so adding this merge means widening the check. Needs Rodney: e.g. a per-branch file list for this branch.
- Dry runs: 23 of 23 pass (variant rows carry no lineage, else they supersede the set).
- Left: mutation decision, review (ts3-rule-reviewer on the final sha),
  full selftest with TIMING on a quiet PC, game smoke, then land.

## Mutation waiver (2026-12-27)

- `gate-check.ts` has a second, separate entry `V037_BRANCH`/`V037_FILES` (52 files); the note on refs/notes/waivers names one head, so write it again after any new commit.
- Not covered (conflict resolution or gate-row fixes only): `mods/ts3fixes/src/BurntTileFloorCore.cs`, `mods/ts3fixes/src/FarSceneCore.cs`, `tools/apply-tuning-gate.ts`, `tools/harness/clock-hour-core.ts`. The row FAILs until their mutants run (`--run-mutants <file>`).

## After the first full selftest (2026-12-27)

- oldframes: `StrayHook@v0.3.6` allowed after comparing both IL (same checksum, locals, call offset, stack, result type). A resumed frame skips `SepPick` once, as in v0.3.6.
- Open: the comment on `StrayHook_v036` (StrayCap.cs:327) says the old frame lands there. It lands in `StrayHook` (own name and checksum). Fix at the next ts3fixes rebuild.
- Mutants run for the four files outside the waiver: all killed (BurntTileFloorCore's stale `pending hides` marker repaired).

## FvcRoad fix folded (2026-12-28)

- Merged bugfix/fvcroad-stall-1228 @ec806d570c. mods/ and native/ equal that commit. Smoke queue repinned to set
  `fvcroad-stall-1228b-steam167` (5 jobs, bp job does save plus reload); dry run 5 of 5, 0 fail. Not run.
- Reload freeze added to known issues (CHANGELOG v0.3.7, release notes).
- After the fvcroad chain ends, from this worktree, clean tree:
  1. `node tools/selftest-trace.ts --stale`
  2. `TS3_SELFTEST_FULL=1 node tools/selftest-all.ts --full`
  3. FarWalkCore.cs, FarViewCore.cs, FarSchoolBus.cs carry mutant lines and are not in `V037_FILES`:
     `TS3_SELFTEST_FULL=1 node tools/harness/gate-check.ts --run-mutants <file>` for each, or Rodney widens the waiver.
  4. The waiver note names 2889e88e80; write it again for the final head (Rodney 12-27).
  5. `node tools/harness/gate-check.ts --branch merge/v037-into-master-1227 --base master --full-timing`
  6. `TS3_PROPAGATE=0 node tools/harness/chain.ts start v037into-steam-smoke-1227 C:/ts3wt/v037-into-master-1227/tools/harness/queues/v037into-steam-smoke-1227.json`
