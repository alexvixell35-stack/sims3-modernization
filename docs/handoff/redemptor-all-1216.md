# Handoff: merge/redemptor-all-1216 (2026-12-16)

Goal: one merged, compiled, selftested dev branch for the public main sync (Rodney 12-16), so Dalexlol's PRs can rebase. No publish, no push to the public repo, no tag.

Base `dev/release/v035-final-7` (de041d1da). Merged in order: feature/stack-map-next-1215, redemptor/rcbase-regex-final7-1215 (R4), redemptor/release-flow-1215 (R1), redemptor/household-on-1215 (R6), redemptor/stack-map-hooks-3 (R3; Duet's commits were already in stack-map-next), redemptor/ci-build-1216 (R7).

Skipped (built on the clouding line, files missing in this base: CloudedSliced*.cs, CloudedSaveLoad.cs, CloudedSaveBarrier.cs, tools/harness/lot-check.ts; RecloudCore.cs conflicts): duet/aw32-unit-recloud, duet/aw34-museum-pagein, redemptor/aw29-scriptless, redemptor/aw33-npchome-checks, duet/aw28-save-proof. They go with the clouding merge.

Done:
- stairwaitendhh slots 9530-9532 -> 9549-9551 (`fixes-9549`, reserved with `--at 9549`; 9546-9548 left for R3's AW32/AW34 proposal), kCounterSlots 9552.
- docs/1021 (was docs/handoff/old-hook-bodies-1214.md, `doc-1021`), docs/1022 reserved (`doc-1022`); 1020 is the R1 file.
- tools/public-strip.json holds back .github/workflows/dev-native.yml, tools/ci, tools/ghidra/Facts.java, docs/1022 and their index / selftest-pure lines.
- Builds, no compile errors in R3/R6 code: ts3fixes EA 1.69 and Steam 1.67 (refs-resolve-check 0/0/0/0 on both), ts3agent both editions, ts3native EA 1.69 (portable MSVC). Parked in game-copy as `*.redemptor-all-1216-{ea169,steam167}`. Native sources are unchanged vs the base.

Open (next agent):
1. ts3native Steam (build.cmd + selftest.exe) and retail (build-retail.cmd) were running; park out/ts3native.asi, ini, out-retail asi, out-ea169 asi under game-copy, `builds.ts add` every set file, repin household-on-1215-ea.json to `redemptor-all-1216-ea169` (asi, package, agent).
2. `node tools/selftest-all.ts` on this head; for each FAIL rerun `--only` on de041d1da (known there: routefailflagfix, interaction-sweep-report --self-check, savenames 1/262 under Roslyn). Mutation runs for changed files without a record.
3. ts3-rule-reviewer verdict on de041d1da..HEAD (was running).
4. `node tools/publish-public.ts sync --ref merge/redemptor-all-1216 --message-file <f>` (dry run, no --yes); fix tool faults.
5. AW33 sv-mbx-npchome stays pending (design question), not in this branch.

## Update 2026-12-16 (second agent, stopped at its context cap)

Done (commits e413fbae3..HEAD):
- Rule-review fixes: save-removal-1214.md:49 uses `<repo>`; RhExitShare.cs says disassembly-verified; tools/ci fixture name neutral.
- Rodney 12-16 "allow clipping if it's to reduce gameplay issues": `kStairObjPassHh`, `kRhExitShareHh` stay ON; 7 clip / snap twins ON
  (`kBlockedUseHousehold`, `kSocialJigClipHousehold`, `kTendClipHh`, `kUnstuckHousehold`, `kReachUseHousehold`, `kReachUse2Household`,
  `kReachMoreHousehold`); `kFireClipHh` (base offline-proven only), `kPetRelaxHousehold`, `kReachPlayHousehold` kept off.
  docs/handoff/household-on-1215.md rows + "Clip accepted" section; docs/23 "Clipping trade-offs (help wanted)".
- Set `redemptor-all-1216` registered (8 rows, `builds.ts check` OK): ts3native asi Steam/retail167/ea169 (0.36.350-v035rc1), ini,
  ts3fixes ea169 ed5f013d014d / steam167 86fe9cc32d31 (built at 0228d5437), ts3agent both editions.
- household-on-1215-ea.json pinned to the set with the version read-back; new jobs hh-rhexitsharehh-force-ea, hh-stairobjpasshh-check-ea
  (stairnear-check is not a forced household repro: write one). Dry run exit 0 after sameMaxS guards on rhexitshare-force / stairnear-check.
- Slots 9549-9551 OK (registry row, reservation, source). `registry.ts check` problems are pre-existing (6060-6139 overlaps, 4 unlisted ranges).
- public-strip.json drops dev-native.yml, tools/ci, Facts.java, docs/1022 (public-strip-preview.json does not; not needed).

Open (next agent, in order):
1. selftest-all ran from 47989fbcb (log: the parent's scratchpad selftest.log); this handoff commit changed the tree, so no stamp: rerun
   `node tools/selftest-all.ts --failed` or a full run; split FAILs vs de041d1da (known: routefailflagfix, interaction-sweep-report, savenames 1/262).
2. Mutants (no record): SsRemapCore.cs, WalkHandCore.cs, StairWaitEndCore.cs (0 mutant lines: add some), tools/ci/*.ts (6),
   fix-repro-check.ts, save-stackmap-verdict.ts, publish-public.ts, release/pre-gate.ts, release/release-combine.ts, selftest-all.ts,
   setup/build-fixes.ts (`--check` per its header), static/household-sleep-hooks.ts: `gate-check.ts --run-mutants <file>` each.
3. refs-resolve-check was skipped for the last ts3fixes builds (no game-copy in the worktree; only Tunable defaults changed since the 0/0/0/0 run).
4. PLAN.md top line: add the clip decision and the set; then `publish-public.ts sync --ref merge/redemptor-all-1216 --message-file <f>` dry run.

## Update 2026-12-16 (third agent)

Done (commits 25afff7f2..HEAD):
- selftest-all full run at 25afff7f2: 582 PASS, 5 FAIL, all fixed, then `--failed` runs green:
  hookbodies (new, R6 changed SwePortalHook.StartHook: released body kept as StartHook_v035), tendskip (kTendClipHh ON is intended),
  fixes-require (privacyshoo-household-force carried the queue's regexCases; dropped from repros.json), proven-fixes (63 twins now
  default ON, removed from the set; stairwaitendhh in the excluded block), interaction-sweep-report (7 save-stackmap repros were
  after the sweep-* block; moved), release-combine.ts PURE violation (now TIMING in selftest-pure.txt).
- ts3fixes rebuilt at a28ec44f3 and re-registered under the same names: EA be2e8ebf9e7e, Steam 9bf21512d7f8 (tuning digests
  unchanged); refs-resolve-check 0/0/0/0 on game-copy/assemblies and assemblies-ea169; household-on-1215-ea dry run OK.
- Mutants (records in probe-out/mutation, all killed, 0 survived): StairWaitEndCore.cs (6 new markers), SsRemapCore.cs,
  WalkHandCore.cs, tools/ci/*.ts (6), fix-repro-check.ts, save-stackmap-verdict.ts, publish-public.ts, pre-gate.ts,
  release-combine.ts, selftest-all.ts, build-fixes.ts, household-sleep-hooks.ts.

Open: publish-public.ts sync dry run (no --yes) on this head, then the real publish after Rodney's OK. AW33 stays pending.
The game-copy junction in this worktree must be removed before the worktree is removed.
- Dry run 2026-12-16 at 21ed98921: exit 1, "public-strip: banned text left in: docs/index-by-area.md". The strip rule
  `^- \[1022-redemptor-ci-builds\].*\r?\n` exists (public-strip.json ~line 316) and line 493 matches it by eye; find which banned
  text is left (run publish-public.ts with the strip step's detail, or grep the strip's ban list against the file), fix, rerun.
