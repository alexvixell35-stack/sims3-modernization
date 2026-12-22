# Handoff: v0.3.3 final release steps (2026-12-03)

Branch `release/v033-final` (worktree `.claude/worktrees/release-v033-final`) = `release/v0.3.3` (809c047f9) + `bugfix/v033-gate-fails-1203` (185d9344e) + `release/v033-depth128` (a67a76af4), no conflicts, plus the docs commit (CHANGELOG `## v0.3.3`, release notes, PLAYERS, build.yml stable list). NOT published. Native sources are byte-identical to set m1203d (8bfeb6c6a).

Checked: `/Brepro` builds of this branch and of release/v033-depth128 are identical (Steam `35918446bbcf`, retail `0ba6b62f17b7`); a `build.cmd`-flags build differs from recorded m1203d (`5d84a4ec71e7`, retail `60ff53a26d8d`) in 4 bytes (link timestamps only). ea-ini self-check ok, selftest-all 422 PASS / 0 FAIL, check-docs-code ok, PLAYERS names every enabled section and tunable, publish-public sync + release dry runs OK (60 files, private-content check clean), release-defaults-check vs v0.3.2 OK.

## Remaining, in order

1. **FINAL STEP FOR LENOVO: merge `bugfix/depth128-ea169-1203`** (EA Depth128 rows, EA P4 fix 3d3c2dafe, docs/269 section 10, EA suite) once it is pushed to dev: in the worktree `git merge --no-ff dev/bugfix/depth128-ea169-1203` (never in the main checkout). Resolve builds.json and docs keeping both sides. Then rerun: `/Brepro` build of `native/ts3native` Steam and retail (flags in docs/data/builds.json m1124c note; `cl /LD /O2 /MT /W4 /WX ... /link /DLL /Brepro kernel32.lib`, retail adds `/DTS3A_TABLE /DTS3A_RETAIL`) and compare with Steam `35918446bbcf` / retail `0ba6b62f17b7`: they must stay identical (EA rows are `TS3A_TABLE`-gated; if Steam differs, stop and diff). Then `node tools/ea-ini.ts --self-check`, `node tools/selftest-all.ts` (0 FAIL), `node tools/ts3addr-check.ts`, `node tools/check-docs-code.ts`. Fill the EA row in `docs/release-notes/v0.3.3.md` (EA asi sha). Push `release/v033-final` to dev.
2. **Final verdicts:** `node tools/harness/chain.ts status v033-final-1203`, then `node tools/harness/verdict.ts` per queue (`v033-final-suite-1203`; Lenovo EA `ea2` suite). All PASS, no FAIL/HOLLOW (those go to ts3-fail-triage). Bar service pass = counters 3600-3605 > 0. Put the verdicts in `docs/release-notes/v0.3.3.md` "Tested" and check CHANGELOG "Tested" and the bar service wording against them. If any result changes native code, rebuild, repin and rerun.
3. Re-run the dry runs from the worktree (no `--yes`):
   `node tools/publish-public.ts sync --message-file <msg> --ref release/v033-final` (stop on any private-content path/text; last count 60 files) and
   `GH_TOKEN="$PERSONAL_GITHUB_TOKEN" node tools/publish-public.ts release v0.3.3 --native-version 0.36.310 --message-file <msg> --ref release/v033-final --ini game-copy/ts3native.ini.m1203d --package game-copy/ts3fixes.package.m1203d --prev-ini game-copy/ts3native.ini.m1124d --prev-package game-copy/ts3fixes.package.m1124f` (game-copy lives in the main checkout; use its absolute path). Message file used: first line `🔖 v0.3.3: stable release (...)`.
4. **Rodney's OK**, then the same release command with `--yes` (needs `GH_TOKEN="$PERSONAL_GITHUB_TOKEN"`, never print it). It syncs, tags, watches the tag build, verifies the zip, attaches `ts3fixes.package`, publishes as latest. Never push local master to the public repo.
5. **EA zip:** build the EA asi from the merged source on the Lenovo machine (`ea-build.bat`, version `0.36.310-...`); zip `ts3native.asi` + EA `ts3native.ini` (from `node tools/ea-ini.ts`) as `ts3native-ea169-v0.3.3.zip`; `GH_TOKEN="$PERSONAL_GITHUB_TOKEN" gh release upload v0.3.3 ts3native-ea169-v0.3.3.zip --repo rodneypantonial/sims3-modernization`. Check the log line `ts3native 0.36.310` on EA.
6. **Tag CI:** `gh run list --repo rodneypantonial/sims3-modernization --limit 5`, watch the v0.3.3 tag run including the `release` job (non-`-exp.` tag; checks CHANGELOG section, stable list, PLAYERS). Also the sync PR's checks. Record run ids; zero failures.
7. Close-out: record the published asi: unzip `ts3native-v0.3.3.zip`, `node tools/builds.ts add <dir>/ts3native.asi --name ts3native.asi.rel033 --commit <tag commit> --note "v0.3.3 release asi (published asset ts3native-v0.3.3.zip)"` (the CI build is not byte-identical to a local one). PLAN.md entry, release URL. Remove worktrees by junction link only (ts3-cleanup). ModTheSims post per `release/mts/CHECKLIST.md`.

Re-enable nothing else (the experimental task re-enable is a separate decision).

## Facts for the notes

- Credits: Dalexlol only. twopointjj rule (memory): only the Dalexlol PRs merged 2026-11-23, which already shipped in v0.3.2. Blastorix and IntelligentMight1124: their fixes shipped earlier (v0.2.6, v0.2.10), not credited here.
- No new speed numbers (no new timing run); the v0.3.1 README table stands.
- The stray DoorFast line in the v0.3.2 CHANGELOG section moved to v0.3.3.

Waived by Rodney 2026-12-03: ip-natural-combined-rc1119 Steam final suite, 1 script error ScriptError_…C26B631F (EA bug, docs/51 §636); next release: run boatroutenull-ip-1127 + destroyed-boat GetOut check, then decide ON.
