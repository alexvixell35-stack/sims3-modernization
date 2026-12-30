# Third fold merger handoff (2026-12-23)

Branch `merge/third-fold-1223`, worktree `.claude/worktrees/merge-third-fold-1223`. Do not land on master or push there without the coordinator's go.

## State

- Duet mutation markers and tests merged at `4354871f70`. Its committed `probe-out/mutation` JSON files are not in the tree.
- Full selftest before that merge: 696 PASS, 0 FAIL, 0 TIMEOUT, 102 TIMING deferred (`probe-out/selftest-third-fold-full.log`).
- After the merge: self-checks of the 10 changed tools pass (skip-fixed uses `--self-test`).
- 29th file `tools/claude-clear-probe/driver/drive.ts`: 2 killed, 0 survived (driver packages stubbed through `NODE_PATH`).
- Mutant run `--run-mutants-missing` (background task `bc1sqaoyc`) may still be alive. It edits worktree files: do not run tests there until it ends. If killed mid-mutant, the next run repairs the file.

## Open

1. 17 `mods/ts3fixes/src/*Core.cs` files failed the base check in that run (default check selects nothing). Names: core `.cs` files with `// mutant:` lines that got neither "record exists" nor "record written" in the run output. Find each `--check` (the file's header or `tools/selftest/<name>`), post ONE comment on dev PR #3 asking Duet to run and publish them (title "**From Alienware, for Duet: 17 more mutation files for the third fold (2026-12-23)**", check it is not posted yet; no personal paths). Files without a usable check: list to the coordinator instead. Run them here only if Duet has not acknowledged when the run ends.
2. `tools/default-branch.ts`: 1 survivor, mutant "old default changed" (reported NOT FOUND; inferred CRLF). Fix or list as equivalent.
3. The run prints "record NOT published (store unreachable)" for its own records; they stay local.
4. Run `tools/selftest/desimrefs/run.ts` alone (was TIMING deferred, not passed; far-sim says its pin rejects the FchAtTake line). If it fails, confirm the scrub comes before the destroy, then take only the pin change from `merge-farsim-live-duet-1223` (`cd15aa9ac0`, `docs/handoff/farsim-live-duet-1223.md`).
5. `bugfix/ea-refcheck-fix-1223` stays out. At the final EA build run the reference check by hand with `--game` on the EA 1.69 assemblies; report unresolved per DLL.
6. Then report "only TIMING and the gate left"; the coordinator confirms a quiet PC first.
7. Owed in the gate table: Lenovo EA 1.69 and claims-tied rerun.
8. Follow-up fold: `tools/pr-preflight.ts:378` splits on `/s+/`, should be `/\s+/` (verified).

## log-guard

Refused three commands that read no game log (compound git/node commands, one naming a `.jsonl` pid file). Reported; not worked around.

## Decided

- DECIDED BY RODNEY 2026-12-23: the child/beeper code stays in the third fold. Issues found later are fixed in later folds.
- Rodney 2026-12-23: non-game tests go to Duet or Redemptor where the gate accepts their records. Duet has the 17 `*Core.cs` files (PR #3 7985897378); 17 `.ts` mutation files from the end of the list and 21 slow selftests were asked in 7986611693. Do not repeat a file whose record is in the store.
- No TIMING on this PC until the coordinator says so (claims-tied rerun19 runs here).

## Leg 3 (second worktree `.claude/worktrees/third-fold-fixes-1223`, branch `bugfix/third-fold-mutants-1223`)

Done (commit 7203be9169 and the builds.json commit after it):

- `tools/default-branch.ts`: 4 killed, 0 survived. `tools/harness/audit/pins.ts`: 10 killed, 0 survived with `--check "node tools/harness/test-audit.ts --self-check"`; the store and the local record are replaced. `tools/selftest/desimrefs/run.ts`: 35/35.
- Set `thirdfold1223-steam167` (asi, ini, ts3fixes, ts3agent): TEST build for the claims-tied run. Built from 7203be9169; `mods/`, `native/` and `tools/setup` are identical to 4354871f70. `builds.ts check` 4/4, refs-resolve 0 unresolved (Steam 1.67), native selftest ok. The asi keeps the version string `0.36.375-secfold1223c` of the second fold (log text, comments and one `inline` differ), so tell them apart by sha256. `builds.ts register` (auto repin) was NOT run.

Next:

1. Pid 41068 (mutation run in the merge worktree, below-normal priority) may still edit files there. Wait for it, or stop it between two files once the store has the rest.
2. Then: merge worktree clean and no mutant left, merge this branch into `merge/third-fold-1223`, publish the local-only records, push. For the store, fetch `records/mutation` with the personal login first.
3. Store count shortly before 17:20: 14 changed core files have a valid record, 75 do not. Some of those should have local records only (inferred from the run output, not counted), 17 `.cs` and 17 `.ts` files are with Duet (the `.ts` half not acknowledged at last check). 23 `*Core.cs` files and `tools/release/evidence.ts` have no `// mutant:` line, so `--run-mutants-missing` skips them; the gate row will report them unless a record exists. Ask the coordinator before adding markers or a waiver.
4. log-guard refused a script that read the local records directly, so the local-only list was not made and nothing was published from it. `run-mutants.ts <file> --publish` writes both copies but reruns the mutants. No repo tool publishes an existing local record.
5. All gate rows, final builds from the fold head, Lenovo reference check on the ts3fixes package. Then report "only TIMING and gate left".

## Leg 4 (18:00 PHT, replaces every "Open" and "Next" item above that it contradicts)

State: `bugfix/third-fold-mutants-1223` is fast-forwarded into `merge/third-fold-1223` (`39d7df20f1`, on dev). The local mutation run (pid 41068) was stopped by us on purpose between two files, after `npc-ledger.ts` (33 killed, 0 survived) and after Duet acknowledged the rest. The worktree was clean, no mutant left.

Gate rows, run on `39d7df20f1` with `--full-timing --no-stamp` (snapshot, rows read before Duet published its 16 records):

| Row | Result | What is owed |
|---|---|---|
| docs, build+queues (29), test-audit, tip, pushed | PASS | rerun at the final head |
| mutation | FAIL, 57 of 89 core files | table below |
| selftest | FAIL | full stamp with TIMING on the final head, quiet PC only |
| review | FAIL | `ts3-rule-reviewer` on the final head |
| mutant-left | FAIL | not this fold: an open journal of a killed run in worktree `log-guard-game-1223` (`.claude/hooks/log-read-guard.ts`). Its owner reruns `--run-mutants` there, which repairs it |
| household (13), also-changed (11), side (12), lenovo (16 queues) | WARN | household: `Fixes.cs:282` is a teleport site without a visible exemption, for the reviewer. side: the `Side:` reasons are missing for `074941cfff` and `a9ee883983` |

Mutation records (57 refused in the snapshot):

| Files | Count | Who |
|---|---|---|
| `*Core.cs` of PR #3 7985897378 without `RecloudCore.cs` | 16 | Duet, done. In the store, 0 survivors, checked valid at this head with `recordStale` |
| 23 `*Core.cs` and `tools/release/evidence.ts`, markers and runs | 24 | Duet (7987680132), branch `duet/third-fold-markers-1223` |
| tool files: `swap-stack-audit`, `build-fixes`, `selftest-all`, `pre-gate`, `publish-public`, `managed-callgraph`, `verdict`, `save-matrix`, `repro-loop`, `repro`, `recloud-free`, `reach-check`, `queue`, `profile-world` | 14 | Duet (7986611693 B) |
| `npc-ledger.ts` | 1 | done here, local record; Duet's list has it too |
| `RecloudCore.cs` | 1 | this PC (Windows rounding), 22 mutants, after the game chain |
| `lot-check.ts` | 1 | this PC, last: its record depends on the whole `tools` and `native` trees, so each commit that changes them makes it stale |

Every file has an owner; no further PR comment is needed.

The gate reads the main checkout's local record first, then the store. Verified in its output: 19 files that are not in the store were accepted. Local-only records need no publishing for a gate on this PC.

The store needs the personal login. `fetchStore` in `tools/harness/mutation-store.ts` has no token helper (`publish` uses it only for the push), so a plain gate run or `--publish` on this PC can miss the store ("store unreachable"). Until that is fixed, set `GIT_CONFIG_COUNT=2`, `GIT_CONFIG_KEY_0=credential.helper` (empty value) and `GIT_CONFIG_KEY_1=credential.helper` with the token helper of the merger brief before `gate-check.ts`. Follow-up fix, outside this fold.

`desimrefs` passed 35/35 alone in leg 3 on the same mod, tool and test content; no rerun needed for this head.

Next, in this order:

1. After the chain claims-tied-steam-1223 ends, in the fold worktree: `TS3_SELFTEST_FULL=1 node tools/harness/run-mutants.ts mods/ts3fixes/src/RecloudCore.cs --check "node tools/selftest/recloud/run.ts" --publish`.
2. Merge `duet/third-fold-markers-1223` when Duet reports it. First check that its diff against `39d7df20f1` only adds `// mutant:` lines.
3. Final builds from that head, `builds.ts register`, `builds.ts check`; reference check with `--game` on the EA 1.69 assemblies (Lenovo).
4. `ts3-rule-reviewer` on the head, then `lot-check.ts` mutants, then the gate again.
5. Report "only TIMING and the gate left"; the coordinator confirms a quiet PC first.

Small leg after this list (18:10 PHT):

- Step 1 done: `RecloudCore.cs` 22 killed, 0 survived, in the store. `run-mutants.ts` takes the repo root from the current folder: start it inside the worktree.
- Step 2 waits: no `duet/third-fold-markers-1223` on dev and no PR #3 comment after 7987680132.
- `npc-ledger.ts` record is local only (the gate on this PC reads it): the publish script was refused by the live log guard. Duet's list has the file.
- `mutant-left`: journal gone. `log-read-guard.ts` mutants 12 killed, 0 survived, with a `..` path fix, `600a083086` on `bugfix/log-guard-game-logs-1223` (dev), not in this fold.

Before the child/beeper switches go on in an all-ON build (read from source, not run): `CloudedTeleportGate.cs:363` calls `FbpCareerOk(d, false)`, the takes at `FarTake.cs:174` and `FarSimT4.cs:350` call `FbpCareerOk(d, true)`. They differ only while a beeper page is running: the gate then refuses, while the take closes the page and goes on. Decide which one is right.

## Leg 5 (replaces Leg 4 "Next")

Done: `duet/third-fold-markers-1223` merged (`15a68e580d`, 407 `// mutant:` lines only). Three tool files run and published: `build-fixes.ts` 5/0, `repro.ts` 27/1, `profile-world.ts` 4/1. All 17 survivors (Duet's 15, these 2) closed test-only (`b8f1cc0f52`, `2a54e6ae07`); three equivalent markers removed, reasons in the `b8f1cc0f52` body. No code fault.

Mutant rerun of the 11 changed files: all killed, 0 survived, published. Worktree clean, nothing of this leg still running.

Next, in order:
1. Push `merge/third-fold-1223` to dev.
2. Final builds (Steam, EA 1.69) from the head, `builds.ts register` + `check`; give sha, packages, sha256 (EA package goes to Lenovo for reference check and EA run).
3. One `ts3-rule-reviewer` on the head; blockers only get a fix and re-review.
4. `lot-check.ts` mutants, after the last tools or native change.
5. Gate without TIMING, store fetched with the token helper (GIT_CONFIG_* as in Leg 4); report every non-PASS row.

Not this fold's job: TIMING, landing, master, bridge. Minor: `recloud-free.ts` has one invalid marker (PR #3 7988681281 gives the replacement).

## Leg 6 (stopped at ~120k context; a fresh merger finishes)

Done:

- Set `thirdfold1223r-steam167` / `-ea169` built from 761b32a050, registered `--no-repin` (`53f24e3dbb`). NOT final: the rule review of 761b32a050 is FAIL and its fixes change code and the version. Build script `build/thirdfold1223r/build.cmd` (untracked; run with `ALLOW` / `ALLOW_ON` from build.yml `native-ea169`, `TS3_BUILD_DIR`, then build-fixes and build-agent with `TS3_REF_DIR=<wt>/game-copy/assemblies`). EA ini = `ts3native-ea169-rc.ini`; EA ts3fixes and ts3agent = the Steam bytes.
- `lot-check.ts` mutants: 8 killed, 0 survived, published (stale after any later `tools/` or `native/` change).
- Full selftest started on `53f24e3dbb` with `--defer-timing`, stopped at once: no result. Gate not run.
- Review item 1 (PLAN.md clouding-off rows) and item 5 (build log deleted): done. Owner and date are "unknown".

Open review items:

2. `CloudedRecloud.cs` `RcRouteClear`, `if (DhKeeps(x.S))` line: not changed. Seen so far: claims-tied `58837ae7e3` (12-21, docs/405 §27) removed the retry for non-household Sims (`RcRouteCancelEarly` cancels before ClearArea) and `e1cac88129` has no such line; `RcRouteCancelEarly` is in this head. Candidate later second-fold commits: `7ab0c67b06`, `ef7922e466` (12-22/23). Read their bodies before deciding (keep and correct docs/405 §27, or restore for non-household only with selftest and mutant marker); tell the coordinator.
3. Version bump: `native/ts3native/ts3native.cpp:21` still `0.36.375-secfold1223c`. The other hits are old queues pinned to old builds (leave them unless repinned).
4. 66 new `docs/**/*.md` without a `docs/index.md` line (check `docs/README.md` and the second fold's practice first).

Then: rebuild Steam and EA (new set name), `builds.ts add` + `check` + `register --no-repin`, mutants of changed files (`lot-check.ts` last), `TS3_SELFTEST_FULL=1 node tools/selftest-all.ts --full --defer-timing`, `gate-check.ts --branch merge/third-fold-1223 --full-timing --no-stamp`. Owed: EA 1.69 refs check and run (Lenovo).

## Leg 7 (rule review fixes; stopped at ~116k context before the builds)

Done:

- `RcRouteClear`: non-household Sims a situation names fall through again (cancel, wait, fade), `!RouteCancelsKeeper(...) && DhKeeps`. Claims-tied 58837ae7e3 was the deliberate choice; the guard was lost in the merge resolution d8f6bd3b7c ("route block kept keepnear side"). New mutant marker; recloudtrigger and desimrefs pins follow.
- DsRepair and the hhbodiless reset: covered is now `CoveredStill` (native op 17 must confirm the copy, else the Sim is no longer warned and the save is refused behind a new copy). Two mutant markers, test asserts. A copy armed on the write, or no old save, cannot be confirmed: one extra refusal.
- Version `0.36.376-thirdfold1223s`; 57 `docs/index.md` lines; `registry.ts check` 0 problems (3468 slots).

Next, in order: build Steam and EA 1.69 (new set name, `build/thirdfold1223r/build.cmd` as model), `builds.ts add` + `check` + `register --no-repin`; mutants of CloudedRecloud.cs, ClearNpcCore.cs, DesimSave.cs, ts3native.cpp (`lot-check.ts` last); `TS3_SELFTEST_FULL=1 node tools/selftest-all.ts --full --defer-timing`; `gate-check.ts --branch merge/third-fold-1223` without TIMING (rows not rerun since 39d7df20f1 need a rerun unless a diff proves the code unchanged).

Open points (text only, no change):

- `recloudrefusalrelease` (Instantiator.cs:1061) is ON but was never seen releasing in game.
- `repairlostsim` is ON by Rodney's decision; only its never-played NPC path has run in game.
- The known "Save As limit" of ClearNpcCore.cs `GoRun` stays.
- Owed: EA 1.69 refs check and run (Lenovo).

## Leg 8 (final builds and gate, 2026-12-23)

Done:

- Sets `thirdfold1223s-steam167` (lineage `integration`) and `-ea169` (`integration-ea`), version `0.36.376-thirdfold1223s`, built from 5868bf3a3e, registered `--no-repin`. No compile error. `builds.ts check` 8/8, refs-resolve 0 unresolved (Steam 1.67 `Ts3Fixes.dll`). Build script `build/thirdfold1223s/all.sh` (untracked).
- Mutants, 0 survivors, published: `ClearNpcCore.cs` 33, `CloudedRecloud.cs` 3, `RecloudCore.cs` 22, `recloud-free.ts` 17 (1 invalid marker, not counted), `lot-check.ts` 8. `run-mutants` publishes only with `--publish`.
- `selftest-all --full --defer-timing` at 47b4b3c47a: 697 PASS, 0 FAIL.
- Gate without TIMING at 47b4b3c47a (`--full-timing --no-stamp`): docs, build+queues (33 dry-runs), test-audit, tip, mutant-left PASS. FAIL selftest (TIMING deferred, 102 checks), mutation (the `RecloudCore.cs` and `recloud-free.ts` records were stale; rerun after this gate run, the gate itself NOT rerun), review (no stamp), pushed (not yet pushed then). WARN household (`Fixes.cs:282`), also-changed, side (074941cfff `export-plugins.ts`: harmless, `windowsHide: true` is at HEAD), lenovo (16 queues).

Open, none changes code:

- TIMING, then the gate again; `ts3-rule-reviewer` stamp for the final head.
- `pr-preflight` (run against `dev/master`): docs number 1040 is used twice (`far-take-teen-elder`, `moodlet-grid-stale-rebuild`); not renumbered, both are cited from code comments and master already has doubled numbers. The two counter-slot lines are moved or widened registry rows (`registry.ts check` 0 problems in Leg 7). The `check:` lines are queue regexCases with no log rule in queues of finished lanes. The pre-push hook's own run compares to `origin/main`, which this clone does not have.
- Delta review of 5868bf3a3e (PASS), minor, not fixed: `savewrite.cpp:520,602` op 17 reports the last copy-only file, not the copy that covered this Sim (an older copy still exists, no loss path found); `ClearNpcCore.cs:306` does not tell the player that the earlier safety copy is gone; the `CloudedRecloud.cs:893` fall-through is proven only by source-shape checks, no behaviour test or game run.
- Owed: EA 1.69 refs check and run (Lenovo).

## Leg 9 (TIMING, gate, landing, 2026-12-23)

Order: this text, one `ts3-rule-reviewer` pass for 5868bf3a3e..head, the deferred TIMING checks, the full gate, fast-forward of master. No code, tool or build change.

Household WARN at `Fixes.cs:282`: false positive. It is the `ApplyTeleportCommunityLot` call; the hook only turns `TeleportToCommunityLot.Definition.Test` false when there is no valid community lot (`Batch582cLogic.cs`, menu only). Nothing is teleported.

### Known open (none blocks landing; follow-up fold)

- Placeholder take not released after a refused re-cloud. Lenovo fix: `bugfix/recloud-refused-hold-1223`. Save and reload is safe by code reading.
- Wake at a forced page-in: not proven in game (rerun21).
- A second age alarm during the alarm wake may delay a held age-up, because EA's `PreInstantiateSim` can sleep (inferred; Lenovo fixes it).
- Docs number 1040 is used twice (`far-take-teen-elder`, `moodlet-grid-stale-rebuild`); renumber in the follow-up fold.
