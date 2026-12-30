# Handoff: second fold (merge/second-fold-1223, 2026-12-23)

Base: master c137df00a5. Not landed, no gate, no TIMING run, nothing run in game.

## In
| Branch | Head |
|---|---|
| bugfix/lostsim-repair-1222 | 340319293a |
| bugfix/save-audit-small-1222 | cad0709975 |
| bugfix/save-audit-fixes-1222 | dad363edfb |
| bugfix/contributor-review-rule-1222 | f98c46c70d |
| bugfix/git-env-guard-1222 | dae6c023fd |

Review record used: the STATUS.md "MERGE LIST after F" line (no separate per-head verdict file found for the first four).

## Resolutions
- CloudedSaveBarrier.cs: both sides (linked direct save plus BuSaveRefuse).
- savewrite.cpp: travel-save source (SwTripSource) plus .part copy and SwRename; "a half copy stays" mutant keeps the .part form.
- ts3native.cpp: version 0.36.373-secfold1223.
- preflight.ts, waitfor.ts, pr-preflight.ts, docs/index.md, PLAN.md: both sides.
- Source pins updated after the merge: cloudedalarmcarry, cloudedsliced, pageincollections (save flush now walks a copy), savecomplete; repros.json sweep block moved back to the end.

## Build
Set secfold1223-steam167 (lineage integration): asi, ini, ts3fixes built; agent = cfold1222f bytes. Only the save-audit-1222, save-small-g25-1222 and save-small-j31-1222 queues are repinned (old-build control arm keeps its pin). No auto repin of other queues. EA 1.69 build not made.

Repro notes for those queues: they skip Edit Town; gen-moved=1 means rerun; read the j31-old reason.

## Selftest
`--base c137df00a5 --defer-timing`: 171 PASS, 5 FAIL; after the pin fixes `--failed`: 176 PASS, 0 FAIL. 72 TIMING checks deferred. Native selftest ok in build.cmd.

## Next leg
1. Merge the Duet branches (heads in STATUS.md; restore 10 CRLF lines in fix-ledger.jsonl for save-merge-tokens; each needs a builds.json row).
2. Rebuild the set, register with auto repin (`builds.ts register <set> --lineage integration`).
3. Triage catalog entries (docs/378 section 6) for every folded branch; not done here.
4. `selftest-trace.ts --stale`, full TIMING selftest, mutants, gate, rule review, land.
5. `agent-merge.cjs finish <branch>` for each folded branch after landing; not run here.
6. Then lostsim-recreate, trip-hold.

## Leg 2 (2026-12-23)

Merged, one merge commit each: cost-lines 7cb6fa551, carry-redo 4e8e4784a, save-merge-tokens 4c1c64f65 (10 CRLF lines restored), token-prune b714d87f6, hh-lint-noise d3651a943, crowdport-elevator-hh 6b35011de. No head had moved. elevskiphh left off; no switch changed. Duet `probe-out/mutation` records were left out of git (pre-commit refuses them).

Resolutions to review:
- CloudedSaveBarrier.SbRunTwice: a redo now needs BOTH guards: native says our carry write broke (carry-redo) and neither backup nor copy step was entered (save-audit fixes). Core tests and source pins follow.
- CloudedBorn.CbWorldQuit: lot-type pending log moved above TkpWorldQuit (token-prune pin needs TkpWorldQuit right before RcWorldQuit).
- tokenprune/run.ts reads sources with LF. PLAN.md, docs/370, docs/1024, docs/index.md: both sides.

Build: secfold1223b-steam167 (0.36.374), asi, ini, ts3fixes, ts3agent rebuilt, refs-resolve-check 0 unresolved, native build ok. EA 1.69 not built: no `game-copy/assemblies-ea169`. Register log: build/secfold1223b/register.log (check its refusals before arming any queue).

Open: ts3fixes row added by hand if missing below; triage catalog: no entries (no folded branch fixes an observed game-check failure); selftest-trace --stale, changed-scope selftest, source-pin review of leg 1's 5 updates, mutant count: see the next section or not done.

### Leg 2 stopped here (context cap)

- ts3fixes row added; all four secfold1223b files pass `builds.ts check`.
- Auto repin REFUSED, no queue written: `atlas-lazyslide-pond-1204.json` and `-rerun1-1204.json` fail dry-run (preflight: the atlas.log require for "Rd registry census" matches no format in the pinned build). No queue pins secfold1223b, the save-audit queues included (still on secfold1223). Fix or archive those two, then `node tools/harness/repin.ts --auto secfold1223b-steam167`.
- NOT done: selftest-trace --stale, changed-scope selftest (`node tools/selftest-all.ts --base c137df00a5 --defer-timing`; only the cloudedcarry, crowdport, tokenprune and costlines selftests ran, all pass after the fixes), triage-diff / triage-pack --self-check, review of leg 1's 5 pin updates (commit be3866a0e8), mutant count and estimate, ts3agent compile is OK but nothing run.
- No background run is left alive.

## Leg 3 (2026-12-23, stopped at context cap)

- Leg 1 pin check: all 5 updates match an intended branch change, no lost code. alarm carry: AcCapture moved into the drop try, still before destroy (save-audit-fixes). sliced `Replaying` skip and save-flush walks a copy (save-audit-fixes G1). savecomplete `DsWatchTick` (lostsim-repair). repros.json: order only, 1829 entries identical.
- atlas-lazyslide-pond-1204 and -rerun1: both ran on 12-04, retired with `"repin": false` (docs/1010).
- Merged bugfix/fhalarm-v035-body-1223 @153a6b8f7 (PLAN.md both sides). savekept now pins the SimHook_v035 / SaveHook_v035 source to tag v0.3.5 and requires the void RecloudSavePageIn (fails on the pre-merge file). docs/1021 and ledger corrected.
- Published v0.3.5 ts3fixes.package is 0140b3c5 (GitHub asset digest) = builds.json. The local game-copy `.v035-final4-1215-steam167` (8153cf3a) is a different build: do not use it as reference.
- IL sums, fold build vs the reviewer's v0.3.5 DLL (%TEMP%/fhrev1223/old, not re-derived from the published package): SaveHook_v035 0xcf61b3bd, SimHook_v035 0x7c4d439a, equal.
- Build secfold1223c-steam167 (0.36.375; agent = secfold1223b bytes), refs-resolve 0 unresolved, native selftest ok, builds.ts check 4/4. save-audit-1222, save-small-g25-1222, save-small-j31-1222 repinned (keepPin arm unchanged).
- triage-diff and triage-pack --self-check ok. selftest-trace --stale --dry: 33 of 80 TIMING checks stale; NOT retraced.
- savekept, savebarrier, hookbodies PASS.

Open:
1. `tools/selftest/recloud/run.ts` FAILs 3 wiring checks: R5 barrier flag before settle; section 114 RcStep one slice; section 205 travel save through the barrier. Cause not read: stale pin or code fault unknown. (A 4th, the stepped-guard count 9 to 10, was a stale pin from save-audit 809c59e48a, fixed.) Leg 2 did not run recloud.
2. Changed-scope selftest of the whole fold (`node tools/selftest-all.ts --base c137df00a5 --defer-timing`) NOT run.
3. Auto repin of all other lineage queues NOT done (`node tools/harness/repin.ts --auto secfold1223c-steam167`; dry-run takes over 10 min).
4. Triage catalog entries, EA 1.69 build (no game-copy/assemblies-ea169), mutants, gate, TIMING, landing: not done.
5. Mutants the gate would want: 36 changed core files without a record, 582 marker mutants, rough guess 2-5 h sequential (not measured). 11 of the 36 have no marker lines and may FAIL as "no record" unless type-only: claude-clear-probe drive, counter-slots, default-branch, export-plugins, git-env, skip-fixed, pr-evidence, pr-preflight, save-merge-real, turbo-compat, worktree-clean.
- No background run is left alive.

## Leg 4 (2026-12-23)

- recloud 3 wiring FAILs: all stale pins, no product code change. `SaveFreeze` (+`sSbDead = false`) and `SaveThaw` (+`!SaveGate.Shared()`) came from save-audit-fixes dad363edfb; `RcStep` (+`RcStepEnd()` before the return) from cost-lines e8dad4eb1a. Pins updated, still exact text; each shown to fail on a broken source. No new build.
- v0.3.5 bodies re-derived from the published release package (0140b3c5): SaveHook_v035 0xcf61b3bd and SimHook_v035 0x7c4d439a match; all 19 `_v035` bodies in secfold1223c match and are unique.
- Changed-scope selftest (`--base c137df00a5 --defer-timing`): 194 PASS, 0 FAIL, 76 TIMING deferred. The one UNLISTED (tools/save-merge-real.ts) is now in NO_SELF_CHECK.
- `selftest-trace --stale`: 4 of 33 retraced, stopped (about 9 min each). 29 remain.
- 11 changed core files without mutant markers: listed in leg 3, open point 5.
- Still open: leg 3 open points 3, 4, 5. No background run left alive.

## Leg 5 (2026-12-23)

- Review finding fixed: `SbSweep` calls `SaveGate.Reset()` before `SaveThaw()` (the gate was unstamped for twice kStaleMs, so a save left under the dead one is dead too). Shape check + mutant in savebarrier.
- `repairlostsim` ON (Instantiator.cs, build-fixes.ts). While ON `clearnpc` removes nobody; a failed repair keeps the save refused (open choice, lostsim-repair-1222 Agent 9). No post-build static review, not run in game. No verified-switches entry (tunable only; master default applies).
- clearnpc selftest was red before this leg (stale copy-step pin, born-urn refusal); that also made every wiring mutant count as killed. Both fixed.
- The four merge commits with `# Conflicts:` after the trailer (374d8c02ef, c4248d5fbf, 981328aaaf, d42559c1c6) stay: rewriting needs a force push.
- Build secfold1223d-steam167 (ts3fixes new; asi/ini/agent = secfold1223c bytes, version read-back unchanged). Three save-audit queues repinned (old-build control keeps its pin). Auto repin of other queues: `build/secfold1223d/repin.log` (30 min cap); check refusals before arming.
- Changed-scope selftest since 7e2e531e86: 70 PASS, 0 FAIL, 31 TIMING deferred; exit 1 from `PURE VIOLATION tools/hh-lint.ts` (not from this leg's diff; open).
- Mutation runs: driver `build/secfold1223d/mutants.mjs` (31 files, 688 mutants, save-code files first, skips files with a record, 8 h cap), log `build/secfold1223d/mutants.log`, mutates in place. Re-run the same command to resume:
  `TS3_SELFTEST_FULL=1 node build/secfold1223d/mutants.mjs >> build/secfold1223d/mutants.log 2>&1`
- Stop (PowerShell), then restore the file a mutant may be left in (after the repin ended):
  `taskkill /T /F /PID (Get-Content <main checkout>\.claude\worktrees\merge-second-fold-1223\build\secfold1223d\mutants.pid)`
  `git -C <main checkout>\.claude\worktrees\merge-second-fold-1223 checkout -- mods native tools`
- 11 changed core files without markers (list only): claude-clear-probe drive, counter-slots, default-branch, export-plugins, git-env, skip-fixed, pr-evidence, pr-preflight, save-merge-real, turbo-compat, worktree-clean.

### Leg 5 mutation result (run ended, nothing left alive)

- The driver ended with exit 1 during `tools/publish-public.ts` (22 of 31 files reached), cause not read. It left a mutant in that file; restored. Public main is unchanged since 2026-12-21.
- Survivors: 1, `CloudedSaveBarrier.cs` "the world load clears the refusals" (save code: write a better test).
- Stale markers (NOT FOUND, test nothing), `CloudedSaveBarrier.cs`: "freeze outside the try", "any save frees the gate", "gate never left", "gate left only without a throw".
- NOT mutated, `0 scripts selected` for the unmutated check (needs a `--check "<cmd>"` header): savewrite.cpp, CloudedCarryCore, CloudedBorn, ClearNpcCore, ClearNpc, CloudedCore, CostLinesCore, TokenPruneCore, UnloadDesimCore. Most of the save code is in this list.
- NOT mutated, unmutated self-check fails: tools/harness/fix-repro-check.ts (1 failed check), tools/hh-lint.ts.
- No survivors in: CloudedSaveGuardCore (48), sandbox-run, cleanup, gate-check, mutation-plan, mutation-store, preflight, propagate, run-mutants, test-audit, waitfor.
- Not reached: publish-public (partial) and the files after it in `node build/secfold1223d/mutants.mjs --list`. The same resume command reruns them; files without a record run again.

## Leg 6 (2026-12-23, stopped at context cap; NOT landed)

- Done, pushed: 1eac6065cf (fix-repro-check + hh-lint green: agent names list, EXEMPT row, split path for the PURE scan, hh-allow on the save write gate), 9c938f710d (`repairlostsim` OFF; leg 5's "Rodney decided ON" was the main session's own release condition, not his; no game run). With it OFF, `clearnpc` removes never-played NPCs again after failed saves.
- Build set secfold1223e-steam167 added to builds.json (ts3fixes + agent new, asi/ini = secfold1223c bytes). NOT yet `builds.ts register secfold1223e-steam167 --lineage integration`, so queues still pin secfold1223d (repairlostsim ON): register before any game run.
- repin.log of secfold1223d: only refusals besides started queues are rc1219d2-fpidle-rerun1/2-1220-ea (also pin rc1219d, another lineage): leave as they are.
- `builds.ts add` printed a regex-cases V line for queue clouded-census-rerun1-1204 (`/[/]Users[/][^<]/` has no regexCases); look at it.
- Left: register; delta review `git diff 7e2e531e86..HEAD` (ts3-rule-reviewer); full selftest, non-TIMING first, TIMING in a gap between game chains; gate with the mutation waiver as in dddd7d5c28; ff master (keep the main checkout's uncommitted docs/data/fix-ledger.jsonl line, its only real change; the other ~1250 status lines are line endings); push dev master; one PR #3 comment.
