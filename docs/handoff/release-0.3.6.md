# v0.3.6 contributor release: plan (2026-12-19)

Plan only: nothing built, merged, run, pushed or published. [V] = checked in git, builds.json or GitHub on 12-19. [I] = inferred.
Clouding ships later as 0.4.0-experimental from `merge/rc1219d-prep-1219` @bc42f52eb7.

## 1. Where things stand
- v0.3.5: private source 06fe70f0b (release/v035-final-6), public tag 3840738f7c. Asi 0.36.350-v035rc1; ts3fixes built from b817d1aa2 (Steam 0140b3c5275e, EA 78e88cc97f3c). [V]
- Master 8acb72f16b contains 06fe70f0b plus Redemptor's line (8558a851e), the household audit (be67e7b9f3) and RetiredModules. [V]
- Clouding code is in v0.3.5 and master but off: 37 `kClouded*` tunables false in both, master ini `[Clouded] Born=0`. The newer clouding line (401741db56) is in neither. In the candidate 106 are true and 14 false. [V]
- Master..candidate: 2,740 commits, 2,042 files. [V]

## 2. Base: master, branch `release/0.3.6` (this worktree)
- (a) v0.3.5 plus cherry-picks: the household work is ~100 files over many commits; rebuilding master by hand. Rejected. [I]
- (b) master: already v0.3.5 + household work, clouding off. Recommended.
- (c) candidate with switches off: 2,740 commits of clouding code, and its passes were made with clouding ON, so they do not prove the OFF state. Rejected. [I]

## 3. Include
| Item | Commit | Player effect | Evidence | Credit |
|---|---|---|---|---|
| Household twins | in master, merge 89ba9d96bb (+ a035e86f9e) | Stair, queue, share, reach and EA-bug fixes also work for your own Sims (63 turned on) | offline; no game run recorded in its handoff | Redemptor; original fixes mostly Dalexlol |
| Household audit (docs/1024) | in master, be67e7b9f3 | Throttles, caps, skips, relaxed routing and bug fixes cover your household; teleports, fakes and save changes do not | selftest, mutants 6/6; NOT RUN in game as a lane | ours |
| NPC-stall rule for household | cherry-pick 9368a37540, 5d672d4204 | An own Sim stuck in an autonomous action is freed after 12 sim-hours; ordered actions are never ended | EA game PASS 12-19 (PR #3, 7857681528), on the clouding fold; never run on Steam | Lenovo lane |
| Dalexlol imports, 28 PRs | merge `dev/redemptor/dalexlol-rework-1216` @c7836648c9 | Household moves, family, career, stray, Seasons, food, travel and other EA fixes; several are off by his choice | offline as far as found; per-PR proof NOT checked | Dalexlol, imported by Redemptor |
| EIP 0 stubs | cherry-pick c32c48d12b, d112413a74 | No crash when `[AutShadow] Enabled=0` is set by hand | eip0 repro PASS on EA (Lenovo), on the clouding fold | Lenovo report |
| Retired module cleanup | in master, 7b7ad9c76e | Old shipped modules are moved aside, never deleted (`[Cleanup] RetiredModules=1`) | NOT RUN in game; needs a changelog line | ours |

- The 28 PRs: #1085 1087 1088 1089 1090 1101-1106 1108-1113 1117-1120 1122-1128. They are in neither master nor the candidate, and the branch does not contain 401741db56. [V] All are still open on the public repo. [V for those listed there: #1119-1128]
- v0.3.5 and master ship `[AutShadow] Enabled=1`, so default players should not hit the EIP 0 crash. [V default, I effect]
- School fix: already shipped in v0.3.5 (86c588d270). Not new; do not announce it again. [V]
- savestackmap code is in master. Its default was NOT checked: confirm it is off, or run its save test.

## 4. Exclude
- Weather-stone fix 60c6fe36d: the bug is in clouding code; it goes to 0.4.0-experimental.
- #1091 (occult far Sims) and #1092 (page-in): clouding or far-sim, already in the candidate.
- The other open contributor PRs (195 open in total, #933 to #1209): not imported or reviewed; most new ones are default off.
- d05aecce7e and the other clouding gap, census and npchome lanes: clouding only.

## 5. Conflicts (git merge-tree, no worktree touched)
- c32c48d12b: `native/ts3native/ts3native.cpp` (real) and docs/67. d112413a74: PLAN, docs/67, `tools/selftest/icguard/run.ts`. The second result is approximate because the first conflicted.
- 9368a37540 and 5d672d4204: PLAN and docs/51 only. Drop their CHANGELOG text (clouding section).
- Dalexlol branch: 3 conflicts in a trial from its first import's parent. A real merge may differ. Check switch values afterwards: the audit and these imports both touch household code.

## 6. Tests
Counts as is: nothing proves this exact build. Supporting only: v0.3.5 release runs, the two EA passes above, and rc1219 runs (they contain master's household work, but with clouding on).
1. Incremental selftest against master, then gate-check with explicit base, then the docs/1020 pre-gate.
2. Steam: start + smoke ~15 min; NPC-stall household job ~5 min plus load; one normal-play household run (stairs, ladder, shared doors, queue, meal) ~15 min.
3. EA: smoke ~10 min; `household-on-1215-ea` trimmed to the stair and household jobs ~15-25 min.
4. One save, reload and remove-mod check on Steam, ~15 min: the imports include household-move and family fixes that may change saves. Read docs on the save matrix first; if an import needs the full matrix, turn it off or leave it out.
Total: Steam ~50-60 min, EA ~25-35 min, in parallel on the two laptops. Minutes are estimates from similar jobs.

## 7. Steps
1. Merge the Dalexlol branch, cherry-pick the four commits, resolve, list every switch that differs from v0.3.5 (30-60 min agent).
2. Set native version, build Steam + EA, register builds, assert Born=0 and all kClouded* false in the PACKAGES, not only the source (20-30 min).
3. Changelog v0.3.6, PLAYERS.md for every new switch (a missing line failed CI for v0.3.5), credits (15 min, parallel).
4. Selftest, gate, pre-gate, rule review (30-45 min). Send the EA kit to Lenovo.
5. Game runs (section 6). Triage any FAIL before going on.
6. Public sync, DRY RUN: `node tools/publish-public.ts release v0.3.6 --strip-extra tools/public-strip-preview.json --native-version <x.y.z> --message-file <msg> --ini <tested ini> --package build/ts3fixes.package`.
   Public main (6ba5c018b9) is not an ancestor of master: the script commits a scrubbed tree in a clone. NEVER push master or this branch to `pub`. Read the dry-run file list for private docs, tools/ci, names, paths and EA content. Also check that public-only commits are not reverted.
7. Rodney's explicit OK, then the same command with `--yes` (~12 min). Compare the zip hashes with the tested files.
8. Afterwards: merge release/0.3.6 into master, then master into the 0.4.0-experimental candidate (it lacks the 28 imports), re-gate it. Close or answer the imported PRs.

## 8. For Rodney
1. Are the 28 Dalexlol imports in? They are the main contributor content, but offline-tested as far as found. Without them the release is the household work plus small fixes.
2. The incremental selftest and the mutation waiver were given for the clouding release. Do both also apply to v0.3.6?
