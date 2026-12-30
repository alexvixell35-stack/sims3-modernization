# v0.3.6 final candidate handoff (12-21, merger stopped at context limit)

Branch merge/v036-candidate-1220 (worktree .claude/worktrees/merge-v036-candidate-1220), local only, NOT pushed.

Done (committed):
- snap-out household switches OFF (Instantiator.cs 822/888/891, build-fixes.ts 1528/1561/1564); walls branch not folded.
- hh-regressions-1221 cherry-picked WITHOUT 13a674eca6 (objfailmemo): Rodney has not decided on it.
- registry row (BoatRoamCap [1395]), docs/1024 section, PLAN.md row.
- Built from this tree: ts3fixes (build-fixes --tag v036final-1221), agent, native/out-final (Steam asi, ini), native/out-ea169 (EA asi /DTS3A_TABLE, ea-ini rc). Staged in game-copy as *.v036final-1221-steam167 / -ea169.
- builds.json rows for both sets (8 rows, lineage release-v036). `builds.ts register` was started for steam167 and was still running (repin dry-runs) at handoff: check `git status`, rerun `node tools/builds.ts register v036final-1221-steam167 --lineage release-v036` then ea169 if no repin happened.
- release notes v0.3.6.md has the new sha256 values.

EA ini list decision: tools/ea-ini.ts without ALLOW/ALLOW_ON gives a byte-identical ts3native-ea169-rc.ini (and -test.ini) to the run with the v0.3.5 lists. Only the minimal ini differs. The release uses the rc ini, so no list needs a guess. EA ts3fixes = Steam package bytes (as rc5d); no game-copy/assemblies-ea169 exists.

NOT done: full selftest-all (--full), selftest-trace --stale, mutants per changed core file (ShowStageRelease, BoatRoamCap/Core, OutfitWait/Core, CelebrityFans/Core), rule review, gate-check, `builds.ts check` of the 8 files, repin of rc5d queues (v036-steam-v036rc5d-general-1220.json lives in worktree rc5d-steam-general-1220, 6 jobs; copy into this worktree and pin to v036final-1221-steam167 with version read-backs), final EA queue, chain script/arming, push to dev.

## Session 2 (12-21 ~03:25 PHT)
- EA package doubt: game-copy/assemblies-ea169 does NOT exist on this PC or in any worktree (builds.json:477 says so for v0.3.5 too; refs live on the EA laptop). v0.3.5 final EA ts3fixes (78e88cc9) differed from Steam (0140b3c5), so it was built on EA refs. Every v0.3.6 set rc1..rc5d and final reuses the Steam bytes (bf67fa92 / b5b98ab9 / 2779daef / 6e17205d identical in both editions). Evidence for safety is only docs/235 §5 ("same source compiles against 1.67 and 1.69, csc binds by name, not MVID", [inferred]) plus EA runs by Lenovo on rc4b (smoke, armwait, privacyshoo PASS, STATUS line 103; older builds). UNPROVEN on the final bytes; the final EA queue is the test. Release notes hashes unchanged (no file changed).
- builds.ts check: 8 files OK (map rows are not in the DB, as before). `register` for both sets WROTE the DB rows (lineage release-v036) but auto-repin REFUSED (stale queue v036-ea-buffgrid-rounds-1220.json pins game-copy/ts3fixes.package.buffgrid-rounds-1220-ea169-late, unreachable from the worktree); no queue was repinned. Not repeated.
- Queues committed b9355df6b9: tools/harness/queues/v036-steam-v036final-1221.json (v036-smoke-rc5-steam + 6 rc5d general jobs, "repin": false because test-audit rule 7 sees the later EA set as newer), v036-ea-v036final-1221.json (v036-smoke-ea + v036-showerpeeplan-ea; privacyshoo ships OFF, not run; armwait = smoke rule). Both dry-run exit 0. Save proof srm3-rc5d PASS on rc5d, save code unchanged, not rerun.
- Rule review (ts3-rule-reviewer c611d87a02..261523c5c2): 0 BLOCKER, 2 WARN (no docs/index.md line for this handoff; EA package rows repeat Steam hashes, intended).
- selftest-trace --stale: 8 stale, 5 shown FAIL "no entry, static inputs" (night-run, proven-fixes, queue-wiring-selftest, rewind-smoke + 1) = tooling, not checked against master.
- selftest-all --full (log probe-out/selftest-final.log, started 03:07 PHT): ended 644 PASS, 1 FAIL, 0 TIMEOUT, 0 SKIP, stamp VOID (tree changed during the run). The one FAIL, proven-fixes.ts --self-check (snap-out twins not in the excluded block), fixed in 402b2ebdaa. Rerun on a clean tree in session 3.
- NOT done: full-selftest verdict + stamp, mutants (`TS3_SELFTEST_FULL=1 node tools/harness/gate-check.ts --run-mutants <file>` for BoatRoamCap(+Core), CelebrityFans(+Core), OutfitWait(+Core), EpCareerCore, Instantiator), gate-check --branch merge/v036-candidate-1220 --base c611d87a02 (--full-timing), chain arming (clouding chain hhaway-rerun1-1220j was still in game: `node tools/harness/chain.ts status hhaway-rerun1-1220j`; arm from the worktree `TS3_PROPAGATE=0 node tools/harness/chain.ts start v036final-1221 <abs v036-steam-v036final-1221.json>`), push to dev (branch only, no force; then refs/notes/gates), add docs/index.md line for the handoff.
