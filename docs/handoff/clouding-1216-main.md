# Handoff clouding-1216-main (2026-12-16, part 1) - merge IN PROGRESS, nothing committed

Worktree `.claude/worktrees/merge-clouding-1216-main`, branch `integration/clouding-1216-main` from `dev/merge/redemptor-all-1216` 7f7f71150.
`git merge --no-commit dev/merge/clouding-1216` (87e6d7786, newest clouding tip; contains integration/clouding-1215-steam ef198c807) is
in progress with merge.conflictStyle=diff3. Not yet merged: `dev/bugfix/clouded-yield-lotsim-1216` (032f43bc0, docs only, on top of clouding-1216).
Keep-both resolver used: scratchpad kb.cjs (per-hunk modes o/t/b); rewrite if gone (20 lines).

## Resolved (not yet `git add`ed: run `git add` per file after a last marker check)
- agent-merge.cjs: PLAN.md (check 0 markers, then add), docs/51, docs/registry.md, PatchHandlers.cs.
- Keep both: docs/ai-usage.md, change-ledger 2026-12.jsonl, gameplay-preconditions.csv, swap-stack-audit.csv (regenerate if a selftest says so), docs/index.md (check doc-number clashes, docs/900 line may be doubled).
- registry-reservations.json: union by entry (38 from clouding) + new `fixes-9552` (9552-9576).
- Counter slot clashes moved (clouding side, not public): FarSimWho kFwho 9266 -> 9552 (9552-9574, clashed with buffgridtick/reuse 9283-9289);
  FarSimSearch FqNeedsPage 9289 -> 9575 (offset 319); CloudedRecloud kRcFxReslotFailed 6036 -> 9576 (6036 = readyowndone). selftest farsimsearch text
  updated. TODO: registry.md rows 6029-6040 (L1) and 9256-9299 (far-search) text to say so; kCounterSlots = 10000 (theirs) kept, note added.
- proven-fixes.txt: household twins from base (ours), clouding new off-list lines added.
- Fixes.cs: both Apply lists; one kCounterSlots line (10000).
- CareerLogic.cs: live PushHook = clouding (GwPush/WorkPush), frozen PushHook_v034 kept, GwSkip restored for it. gotoworkstale selftest = theirs.
- CloudedBorn.cs: clouding SbRun save hooks + SaveNamesLog("save") inside; frozen _v034 bodies kept; WalkHandSave + CiTreeWatchLog both.
- CloudedVenues.cs: VnInst restored to the v0.3.4 landing body (docs/1016); clouding run gate moved to new class VnRunGate, installed in ApplyVnInst on
  RunInteractionWithoutCleanup instead of the VnRun/VnImmediate pair (gate must refuse runs). Yielding frame again: TELL RODNEY.
- CheckLiveMap.cs: both; swapinvokediag = clouding's index 0.
- ts3native.cpp: version `0.36.368-cm1216` (367 taken by playwait1214). ts3addr-ea169.h / -retail167.h: union, count = rows (1868 / 1866), sorted, no dup.

## Left (in order)
1. Instantiator.cs: 20 hunks. Hunks 1-19 = household twins: take ours (base). Hunk 11: ours + kRhExitShareClear already present once (line 1054), so ours only.
   Hunk 20 (OnWorldQuit/OnWorldLoadFinished delegates): union of the try-calls of both lines.
2. tools/*: check-live-map.ts (both Patch lines + clouding `// live-swaps:` comments), harness fix-repro-check, idle-watchdog, player-baseline, preflight,
   queue, reach-check, repro-loop, repro, repros.json (24; merge-driver refused keyed merge), public-strip(.json, -preview.json), publish-public.ts,
   release-defaults-check.ts, selftest-all.ts, selftest cloudedcensus/savecomplete, setup/build-fixes.ts. Mostly keep-both; read each.
3. git add all, `node tools/agent-merge.cjs` once more, commit merge; then merge 032f43bc0; then `agent-merge.cjs finish` for both.
4. Builds (native Steam/retail167/ea169, ts3fixes + ts3agent both editions), register set clouding-1216-main, selftest-all (split new vs known on base),
   mutants, reference check, queue repins (version read-back 0.36.368-cm1216 + regexCases), LAN share copy, PLAN.md, push branch to dev.

## Part 2 (2026-12-16, continued)
- Instantiator.cs: hunks 1-19 ours, hunk 20 = ours + `SpeakerReloadWorldLoad` (theirs). The handoff's "kRhExitShareClear already
  present" was wrong: it was missing (Fixes.cs reads it); theirs' line re-added after kRhExitShareHh.
- repros.json: keyed 3-way merge by id (no row changed on both sides; 1784 rows), written as JSON.stringify(rows, null, 2).
- docs/index.md: the clouding line's index was already doubled (3 "# Docs index" headers); merged file deduped (exact lines,
  base lines changed on one side dropped, one header, newer "Doc numbers" paragraph). docs/900 line once.
  Doc-number clashes left as they were before this merge: 1006 (process-leaks / selftest-speed, both lines), 409
  (idle-watchdog / player-options-live-census, clouding line).
- registry.md rows 6029-6040 and 9256-9299 now name the moved slots (9576, 9575, 9552-9574).
- **Open question for Rodney (kept as built, do not change without his answer):** CloudedVenues.cs VnRunGate is installed on
  `RunInteractionWithoutCleanup` instead of the VnRun/VnImmediate pair, so a gated run yields a frame again. It was moved
  there because the gate must be able to refuse runs and VnInst went back to the v0.3.4 landing body (docs/1016).

## State at stop (part 2, context cap)
- Committed: merge 401741db5 (clouding-1216) + merge of bugfix/clouded-yield-lotsim-1216 (ledger §994, no clash).
- Fixed after the handoff: retail C4505 (SwKeep guarded `#ifndef TS3A_RETAIL`), sSmSave name clash (clouding's -> sSmSaveNo),
  v0.3.4-signature wrappers ScPageInAll()/CbSaveFlush(bool) for the frozen save hooks, Fixes.GwPush qualification (live map).
- Built in the worktree, NOT registered (rebuild from the committed tree before registering): ts3native Steam (out/, selftest:
  1st run saveslim-test.h:208 assert, rerun ok = flake), retail167 (out-retail/), ea169 (out-ea169/, cl /DTS3A_TABLE, script
  scratchpad build-ea169.cmd: same line as build-retail.cmd without /DTS3A_RETAIL, -> out-ea169\ts3native-ea169.asi);
  ts3fixes EA and Steam compile (TS3_REF_DIR absolute: game-copy/assemblies-ea169, game-copy/incoming-steam167/x/assemblies-steam167).
- Known: hookbodies selftest FAILs 117 hooks vs dev/release/v035-final-3 (clouding hook changes without kept _v034 bodies or
  allow.txt lines); check on 87e6d7786 whether it fails the same (expected) and decide allow.txt vs kept bodies.
- queue.ts --self-check passes only with TS3_LAUNCH unset (machine env).
- Game-copy junction exists in this worktree: remove it before any worktree removal.

## Next
1. `node tools/agent-merge.cjs finish merge/clouding-1216` and `... finish bugfix/clouded-yield-lotsim-1216` (main checkout).
2. Rebuild native x3 + ts3fixes/ts3agent x2 from HEAD, park under game-copy/*.clouding-1216-main, `builds.ts add` + check.
3. selftest-all (split new vs known on 7f7f71150 / 87e6d7786), mutants for changed files, repin queues naming clouding
   1215/1216 sets (0.36.368-cm1216 read-back + regexCases, dry-run each), LAN share copy with README + SHA-256, PLAN.md, push.

## Part 3 (2026-12-16, build set + checks)
- finish done for bugfix/clouded-yield-lotsim-1216 and merge/clouding-1216 (local ref made at dev tip 87e6d7786).
- Set `clouding-1216-main` registered (lineages per edition: clouding-1216-main, -ea169, -retail167; one lineage for all
  editions made the Steam pins "superseded"). Native from 7473aa778 (native/ unchanged since), packages from 0404d8f93;
  refs-resolve-check 0 for Ts3Fixes on EA 1.69 and Steam 1.67.
- Native selftest: 3/3 pass from PowerShell/cmd; 3/3 FAIL on different file asserts when run from the sandboxed Git Bash
  tool (saveslim-test.h:208, selftest.cpp:2393, clouded-offload-test.h:16) = sandbox file writes, not a code flake.
- hookbodies: 0 FAIL (821a7ebdf: 17 kept _v035 bodies, 100 hooks allowed with reasons, docs/1021 §5). Some "never yields"
  reasons for EA methods are inferred, not checked in the disassembly.
- selftest-all FAILs on the merged tree, all new (pass on both parents), fixed: gotoworkstale, cloudedspawngate (c4ee11c82),
  saved-hook-names (BurntTileHook retired), savedlanding, swap-stack-audit (0404d8f93). Full selftest-all rerun: NOT done.
- Queues repinned (tools/harness/queues/*-clouding-1216-main.json): clouding-1215-steam, hhtwins-readback-1216,
  saveload-resave-1214-steam. Dry runs: hhtwins + saveload exit 0; clouding-1215-steam exit 2 on an inherited repro issue
  (clouded-sweep-ip step 15 `reflect_call: soft` "keys the runner ignores"; the original queue fails the same).
  save-matrix-csfix-1214-steam not repinned (only its agent names a clouding set; it tests the csfix set).
- LAN share: \\LAPTOP-M15\ts3-exchange\from-lenovo\clouding-1216-main\ (Steam asi, ini, ts3fixes, ts3agent, README SHA-256).

## Next
1. Mutants: a loop over 82 changed files without a record was running in scratch worktree wt-mut (c4ee11c82; records go to
   main probe-out/mutation); rerun for files changed since (SaveNames.cs, hookbodies run.ts, saved-hook-names.ts, savedlanding,
   swap-stack-audit.ts) and any survivors.
2. Full selftest-all on HEAD (0 FAIL expected), then gate-check --full-timing.
3. Fix the clouded-sweep-ip repro `soft` key on reflect_call (or the runner).
4. Rodney: VnRunGate sits on RunInteractionWithoutCleanup (yields) with kCloudedVenues on: keep or move?

## Part 4 (2026-12-16, sweep-ip fix, EA smoke queue, gate) - stopped at the context cap
- 05b9f915d: repro.ts honours `soft` on clouded_sweep reload steps (49 clouded repros carry it on the CloudedBornCheck status
  read); "soft" is a known reload key. 8 long waits of clouded-sweep-ip / -travelhome-sv / -travel-during-pageout-sv got
  progress guards (write audit V). clouding-1215-steam-clouding-1216-main dry-runs exit 0 (the original queue too with
  --no-preflight; its clouding-1216-steam167 pins are not on this machine).
- selftest-all on 05b9f915d: 616 PASS, 0 FAIL. Head 23690bce3 changed only repros.json + one queue: the stamp is stale, rerun.
- 23690bce3: EA smoke queue tools/harness/queues/clouded-sweep-sv-smoke-1216-ea-clouding-1216-main.json (one job
  sv-sweep-smoke-1208-ea, EA 1.69 pins of the set, gateBranch, rewind off), dry run exit 0. Pushed to dev.
- Smoke NOT run: chain smoke-cm1216-ea refused "no gate pass for the sha the pinned set was built from".
  gate-check vs dev/master (stale base, do not use): FAIL selftest (stale stamp), mutation (records missing), build+queues
  (old 12-05..12-07 queues with missing pins / rewindRequire). Next: `node tools/selftest-all.ts` on 23690bce3, then
  `node tools/harness/gate-check.ts --branch integration/clouding-1216-main --base 7f7f71150` (from PowerShell), triage only
  what fails against that base; then `node tools/harness/chain.ts start smoke-cm1216-ea2 --stop-on-fail
  ".claude/worktrees/merge-clouding-1216-main:tools/harness/queues/clouded-sweep-sv-smoke-1216-ea-clouding-1216-main.json"`
  from the main checkout (its chain.ts takes no ?--only).
- Mutants: loop scratchpad/mutloop.cjs (wt-mut at c4ff1a3f5, base 58bc891e3, log scratchpad/mut2.log) still running;
  BurntTileFloorCore 11/0. Core files with no mutant markers at all (gate FAIL, need markers + run): BoatTripCore,
  CatchupTimedCore, CloudedAlarmParkCore, CloudedArriveCore, CloudedCareersSettleCore, CloudedCarryCore, CloudedCensusCore
  (list continues in mut2.log NOMARKERS). repro.ts / repro-loop.ts changed after the loop's base: run their mutants again.
- PUBLISH BLOCKER: preview/clouding-1216 already exists on the public repo (6bc327af0, 12-15 21:10 UTC, from 87e6d7786).
  publish-public.ts --branch-only refuses an existing branch. Rodney's OK names that branch: ask him for a new name
  (e.g. preview/clouding-1216-main) before publishing. Message file draft: scratchpad preview-1216-msg.txt (re-create).

## Part 5 (2026-12-16, markers, publish --append, selftest) - stopped by the coordinator: Redemptor runs the 7 mutants
- MARKERS REVERTED (commit after ea4dfddb8): offline selftests (cloudedcensusflags: 'mutation anchor not unique or missing') need each mutated code text to occur ONCE in the file, so a marker line repeating it breaks them; careerssettle replaces the first match. Redemptor: keep the markers in a scratch copy only, or give each marker a 'from' that is unique after masking and change those selftests to mask '// mutant:' lines first. Planned markers were (placement below the code tried: tools/selftest/careerssettle and others mutate by first-match
  replace, a marker above the code made 9 of its own mutants "survive"; selftest FAIL on ea4dfddb8, fixed in the next commit):
  | file | markers |
  |---|---|
  | mods/ts3fixes/src/BoatTripCore.cs | 15 |
  | mods/ts3fixes/src/CatchupTimedCore.cs | 5 |
  | mods/ts3fixes/src/CloudedAlarmParkCore.cs | 9 |
  | mods/ts3fixes/src/CloudedArriveCore.cs | 8 |
  | mods/ts3fixes/src/CloudedCareersSettleCore.cs | 8 |
  | mods/ts3fixes/src/CloudedCarryCore.cs | 24 |
  | mods/ts3fixes/src/CloudedCensusCore.cs | 11 |
  None run (local loop stopped at the coordinator's word; CatchupTimedCore restored by repairInflight, no journal left).
- **For Redemptor** (run from the branch head, one file at a time; never two run-mutants on one worktree, the compile gate
  of one sees the other's mutant):
  `node tools/harness/run-mutants.ts <file> --check "node tools/selftest-all.ts --only <each tools/selftest/<dir>/run.ts whose dir mentions the file name> --timing --no-lock"`
  Test dirs: BoatTrip/CatchupTimed farsimshells; CloudedAlarmPark/CloudedCensus cloudedcensus + cloudedcensusflags;
  CloudedArrive cloudedarrive + farsimsearch; CloudedCareersSettle careerssettle; CloudedCarry cloudedcarry + namedwarphold.
  Record: `probe-out/mutation/<git blob sha of the file at the head>.json` in the MAIN checkout (probe-out/ is gitignored:
  records are not pushed by git; copy the json files into this machine's probe-out/mutation/). Format:
  `{"file":..., "killed":N, "survived":N, "equivalent":[], "ran":true, "mutants":[{"name":..., "result":"killed"|...}], "mutantHashes":[...]}`.
  gate-check reads `probe-out/mutation/<blob>.json`: killed >= 1, survived - equivalent.length == 0; `ran: true` is needed
  only on a --full-timing gate. The blob must equal the file at the gated head (any later edit of the file = new blob, rerun).
  Survivors: fix with a selftest case, rerun.
- Other missing mutation records vs 7f7f71150 at ea4dfddb8: 138 (74 of them have no markers at all). List:
  docs/handoff/clouding-1216-main-missing-mutants.txt (path, blob, markers/NO-MARKERS). The local loop
  scratchpad/mutloop.cjs (wt-mut at c4ff1a3f5) still runs some of them; its blobs differ from the head for files changed since.
  repro.ts, repro-loop.ts, builds.ts, publish-public.ts: runs failed (started beside the .cs loop: compile gate clash), no record.
- publish-public.ts `--append <tip sha>` (ea4dfddb8, self-check ok): `sync --branch-only --branch preview/clouding-1216
  --append 6bc327af0 ...` fetches the public branch, refuses unless its tip is exactly 6bc327af0, commits the scrubbed tree as
  its child, plain push (no force). Exact dry run (no --yes; GH_TOKEN="$PERSONAL_GITHUB_TOKEN" from PowerShell):
  `node tools/publish-public.ts sync --branch-only --branch preview/clouding-1216 --append 6bc327af0 --ref <head> --message-file <msg>`
  First dry run on ea4dfddb8 stopped at the strip: public-strip.json rule for propagate.ts / docs/377 ("Claude-Session:")
  matched nothing (the merge kept clouding's 943b31f5e, which dropped that trailer); rule removed in the next commit. Rerun
  the dry run for the scrubbed diff size (its "stage" step prints the shortstat vs 6bc327af0).
  Private-side sizes: main side, 87e6d7786..401741db5: 406 files, +135201 / -73269; clouding after the merge,
  401741db5..HEAD: ~35 files, +7.6k / -0.1k.
- selftest-all --defer-timing on ea4dfddb8: 615 PASS, 1 FAIL (careerssettle, marker placement above; fixed). gate-check has no
  --defer-timing flag: an integration/* branch is a lane gate, a deferred stamp passes there. Gate not run (waits for records).
