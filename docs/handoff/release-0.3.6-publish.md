# v0.3.6 publish checklist (2026-12-20, updated after decisions)

**Status 2026-12-20 (merge/v036-final-1220 @ see git log, private dev only):** decided: save issue = option A (ship rc4 as v0.3.6, fix in v0.3.7); `kHeckleFailScale` and `kHeckleFailScaleHh` stay ON (Rodney 2026-12-20 with the full numbers: death per heckled trick at low skill ~1.5% -> ~7-8%, at skill 10 ~0.5% -> ~3%, no change without heckling, NPCs too; intent unclear, not called EA's value; named in notes and changelog). DECIDED 2026-12-20 by Rodney: every new fix in rc4b stays ON; only `kFireClipHh` waits: stays ON if its game test passes (chain v036rc4-riskfixes-1220), if it fails Rodney decides; no package change. New player text added to CHANGELOG (Money, ageing, traits and moving). `kMermaidHydrophobicHh` is OFF in rc4b (PLAYERS.md lists only `kMermaidHydrophobic`, correct; Fixes.cs:2489 comment wrong). Open (old): the other new switches (two audits running: recount with proof clouding is OFF, evidence per switch; no switch count in public text until then). PUBLISHING WAITS FOR BOTH AUDITS. Nothing is public.

Done on the branch: 4 test/notes branches folded (3-way; same-named `v036-steam-v036rc4b-rerun1-1220.json` keeps both jobs; PLAN.md keeps both entries), CHANGELOG known-issue text final, Tested filled (Steam), docs/release-notes/v0.3.6.md written, packages untouched (hashes below match game-copy).

Red or open:
- P5 of pre-gate FAILS: `private pattern in the public tree: .claude/hooks/orchestrator-guard.ts: agent scratch folder (+2 more)`. The strip rule for that file (tools/public-strip.json ~line 325) only renames the repo name; the hook gained text in 8acb72f16b that the public scan rejects. Needs a strip rule or hook text fix on a tools branch (not done here), then rerun pre-gate (P6-P8 not reached).
- EA result for `rc4b-rest-1220` and `rc4b-smoke-1220`: not on PR #3 (last comment 2026-12-19 22:32Z). CHANGELOG and docs/release-notes/v0.3.6.md carry a TO-FILL marker.
- CHANGELOG date is still `TO-FILL date`: set it at publish. "Automatic tests: 634 passed" must be replaced by the final selftest count (log probe-out/selftest-final-1220.log, started by this agent, may still run).
- gate-check, mutants (`TS3_SELFTEST_FULL=1 node tools/harness/gate-check.ts --run-mutants tools/harness/queue.ts`), PLAYERS.md check by pre-gate P7: not reached/run.
- Not run: `agent-merge.cjs finish` for the 4 folded branches (their worktrees hold the rc4 result files used above and may be in use).

Exact remaining order (publish steps only after Rodney's explicit OK, after both audits):
1. Fix P5, commit, push dev; rerun `node tools/release/pre-gate.ts --ref merge/v036-final-1220 --tag v0.3.6 --prev-ini game-copy/ts3native.ini.v035-public-steam167 --prev-package game-copy/ts3fixes.package.v035-public-steam167 --package game-copy/ts3fixes.package.v036rc4b-steam167 --publish-dry-run --json pre-gate.json` (reads the public repo, makes nothing public).
2. `node tools/harness/gate-check.ts --branch merge/v036-final-1220 --base master` (background waiter if the lock is held), mutants for queue.ts.
3. Fill EA result, date, test count; commit, push dev.
4. PRIVATE: `git switch release/0.3.6 && git merge --no-ff merge/v036-final-1220`, push to dev only.
5. PUBLIC (needs Rodney's OK): `GH_TOKEN="$PERSONAL_GITHUB_TOKEN" node tools/publish-public.ts release v0.3.6 --ref <RC> --strip-extra tools/public-strip-preview.json --native-version 0.36.372-v036rc4 --message-file <msg> --ini game-copy/ts3native.ini.v036rc4b-steam167 --package game-copy/ts3fixes.package.v036rc4b-steam167 --yes` -> public PR, merge, tag v0.3.6, CI, GitHub release.
6. PUBLIC: build EA zip (see below), `gh release upload v0.3.6 ts3native-ea169-v0.3.6.zip -R rodneypantonial/sims3-modernization`; download assets, compare hashes.
7. PRIVATE: `node tools/builds.ts add <dir>/ts3native.asi --name ts3native.asi.rel036 --commit <tag commit> --note "v0.3.6 release asi"`; merge release/0.3.6 into master (dev only).
8. PUBLIC by Rodney: announcement, ModTheSims (release/mts/CHECKLIST.md), answers on imported PRs.

## HANDOFF 2026-12-20 (agent stopped at ~125k context; branch tip = see git log)
Done: P5 root cause = pre-gate got no public paths; orchestrator-guard.ts is ALREADY public (pub/main holds it, public settings.json registers it, RELEASE.md line 118), its text passes the guard. Fixed in tools/release/pre-gate.ts (default = fetched refs/remotes/pub/main, `git fetch pub main` first). publish-public --self-check ok, pre-gate --self-check ok. With public paths P1-P7 PASS on bed54ba5ac (P7 = PLAYERS.md ON-switch check ok).
Red/open:
- P8 (publish dry run) FAILED once because I ran `--from P6` (native version came out empty) and used relative game-copy paths. Rerun the whole pre-gate with ABSOLUTE paths and no --from (pg3 run below may have finished: log in the agent scratchpad pg3.log; it ran on the first commit, rerun on the tip anyway).
- Full selftest `probe-out/selftest-final-1220.log` is VOID (tree changed mid-run by my commits; also dogfood.ts --self-check FAIL = libuv assertion at exit after "dogfood self-check ok", flake, rerun once). Not usable. gate-check on merge/ and release/* needs a fresh full stamp with TIMING at the final tip: run it ONCE, after the last commit.
- CHANGELOG "634 passed": replace with the final count from that run.
- Still TO-FILL: EA result, date. kFireClipHh game test result (chain v036rc4-riskfixes-1220).
Commands, in order, from `.claude/worktrees/merge-v036-final-1220` (G = main checkout game-copy, absolute):
1. `git fetch pub main` then `GH_TOKEN="$PERSONAL_GITHUB_TOKEN" node tools/release/pre-gate.ts --ref HEAD --tag v0.3.6 --prev-ini G/ts3native.ini.v035-public-steam167 --prev-package G/ts3fixes.package.v035-public-steam167 --package G/ts3fixes.package.v036rc4b-steam167 --publish-dry-run --json pre-gate.json` (all P1-P8 PASS needed).
2. After EA result, fire test and date are in: fill TO-FILL, commit, push dev (`git -c credential.helper= -c 'credential.helper=!f(){ echo username=x-access-token; echo "password=$PERSONAL_GITHUB_TOKEN"; }; f' push dev merge/v036-final-1220`, then `push dev refs/notes/gates`).
3. `TS3_SELFTEST_FULL=1 node tools/selftest-all.ts --full` in this worktree, do not edit files meanwhile (log probe-out/selftest-final-1220b.log); rerun failures once with `--failed`.
4. Mutants: `TS3_SELFTEST_FULL=1 node tools/harness/gate-check.ts --run-mutants tools/harness/queue.ts` and the same for `tools/release/pre-gate.ts`.
5. `node tools/harness/gate-check.ts --branch merge/v036-final-1220 --base release/0.3.6` (exit 4 = a gate runs: wait, do not restart; low priority, laptop may run a game).
6. Public scan over the full public diff: pre-gate P5/P8 dry run covers paths, emails, machine names, secrets; also grep the dry-run file list for save names, EA content, `riskread`.
7. Then steps 4-8 of the list at the top (private merge to release/0.3.6, public only with Rodney's OK).

## HANDOFF 2026-12-20 (third agent: tip settled, P8, strip count, queue.ts mutants, builds row)
Tip: 28a7457fdb is a descendant of cb73067646 (it adds the checklist commit on top); both are on dev/merge/v036-final-1220, nothing lost. The "HANDOFF 2026-12-20" section and the pre-gate public-paths fix are both in the tree.
- P8: tools/release/pre-gate.ts now passes `--ini <file>` (new flag `--ini`, required with `--publish-dry-run`, else P8 FAILs with a clear line) and `--strip-extra` (default tools/public-strip-preview.json, flag `--strip-extra`). Selftest + 3 new mutants (14 killed, 0 survived, record a3c8ba6ef8). Rerun command: step 1 above plus `--ini <G>/ts3native.ini.v036rc4b-steam167`.
- Strip count (177 vs 415): the baseline is not a release count. probe-out/publish-strip-last.json (main checkout) was written 2026-12-19 20:06 local by a real push that did NOT update publish-public-last.json (sha marker 12-18 11:06), so a `--branch-only` push of some other, larger tree set it. Every master I simulated (publicStrip on `git archive`, extra list from the tree, public paths from pub/main) strips 159-160 files (12-19 00:00Z 159, 12-19 10:00Z and master tip 160; 12-18 00:00Z 86); this ref strips 177 (release/0.3.6 167). The extra 17-19 over master are new docs/handoff + docs/data/results + queues files (removeNew rule: files not yet public). Gone from the public list: 0 files; new in public: 178 files (56 mods/ts3fixes/src, 30 docs, 26 queues, 3 native, selftests). 415 was never reproduced from any ref I tried; the marker is per repo and any push, also branch-only, overwrites it. Not loosened, not --accept-low-strip: Rodney decides.
- New public files scan (178 files): no EA/binary extensions, no emails, no machine names, no secrets. Notes: `native/ts3native/out-v036-build.log` (committed build log, holds `C:\Users\<user>` paths twice; the scrub step rewrites the name, 22 other out-*-build.log are already public, but strip it or accept); docs say "decompiled" 55x as prose only; docs/release-notes/v0.3.6.md names `Documents\Electronic Arts\The Sims 3\Saves` (a path in advice, fine); "Rodne" hits are the first name in author credits, scrub handles.
- queue.ts mutants: 5 survivors killed by source assertions in `--self-check` (pinsOptional line + its exit, test-audit spawn with --only/--from, audit exit rule). Record: see mut-queue-1220e.txt.
- builds.json: row `ts3fixes.package.v036-final-1220` (same bytes as v036rc4b, sha b5b98ab9..., `builds.ts check --expect` OK); no rc4 row changed except a comma.
TO-FILL still: kFireClipHh game result, EA results (rc4b-smoke-1220, rc4b-rest2-1220), date, final test count. Repeat after filling: carry selftest, pre-gate, gate-check (list below).

## Fourth agent 2026-12-20 (check results at 7bde8d7729, fold, strip)
- Full selftest at 7bde8d7729 (probe-out/selftest-final-1220e.log): 602 PASS, 0 FAIL, 0 TIMEOUT, 0 SKIP, exit 0. Test count for the notes: **634** = 602 run + 32 TIMING checks carried from 28a7457fdb ("timing: scoped, 30 of 62 TIMING checks rerun, 32 carried", docs/1015 section 11; `selftest-all.ts --list` shows 634 self-checks). Not silently skipped; the 32 are checks the diff since the last TIMING stamp does not reach.
- Pre-gate at 7bde8d7729 (probe-out/pregate-1220e.txt): P1-P7 ok (P5: 177 files stripped, scrub and guard clean). P8 FAIL only on the strip-count guard: "the strip removed 177 files, the last publish removed 415 (under 50%) (--accept-low-strip if intended)". Waits on Rodney; `--accept-low-strip` NOT used. Origin of 415: see the third-agent note above (marker from an unrelated larger branch-only push).
- Folded bugfix/v036-rc4-ea-smoke-rule2-1220 @c17ea86903: test rule only (tools/harness/repros.json buffgridtick mustMatch + regexCases, docs/handoff/ea-smoke-1220.md). No shipped code or package.
- native/ts3native/out-v036-build.log (user path) removed from the branch and covered by a removeMatch rule in tools/public-strip.json. The other 22 out-*-build.log files stay as before.
- retired-modules.json: `modules` is empty; shipped file names (tools/mts-zip.ts ALLOW) did not change since v0.3.5, so nothing to retire; `gen-retired-modules.ts --write` gives no git diff.
- kFireClipHh game test came back HOLLOW (another agent fixes the test): stays TO-FILL, as do the EA results and the date.

- 2026-12-20 Rodney: all non-clouding fixes go into v0.3.6 (save fix, save-failure detector, remaining save hooks, mood panel change); this build will not ship. The reruns at the new tip (pre-gate, incremental selftest) were stopped; no gate-check was run on this tip. Next candidate: merge/v036rc5-1220, built from this branch.
- P8 cause (so the next candidate does not repeat it): the publish dry run itself runs fine; it stops only at the strip-count guard (177 removed vs 415 last publish). Rodney decides; never --accept-low-strip without him.

## After filling the TO-FILL placeholders (EA result, test count, date; docs only)
Every later fill commit changes only docs. Repeat after each one, on the new tip:
1. `node tools/selftest-all.ts --carry` (carries the full stamp over a docs-only diff, docs/1015 F1): ~5-20 min, TIMING checks that read docs rerun.
2. `node tools/release/pre-gate.ts ...` (all P1-P8, absolute paths, command above): ~10 min.
3. `node tools/harness/gate-check.ts --branch merge/v036-final-1220 --base release/0.3.6`: ~15-30 min.
4. Push dev, `push dev refs/notes/gates`.
Mutants do not repeat (no tool changed). kFireClipHh: ON if its game test (chain v036rc4-riskfixes-1220) passes; the result is not yet in; if it fails, Rodney decides.

---
(older checklist below; decisions 1 and 2 are now made as stated above)


Prepared on `release-notes/v0.3.6-1220` from rc4 d928468ec0. Nothing is public. Times are estimates. RC = the final sha on release/0.3.6.

## Decide first (Rodney)
1. Save issue: A (ship, fix in 0.3.7; keep the OPTION A block in CHANGELOG, remove its two comment lines) or B (fix first; new build, new gates; delete the block).
2. DECIDED 2026-12-20: stays ON. (Old text: the PR #1103 import note said 3% to 13% after a failed trick; that was only the chance of dying after a failure.) OFF means a new package and new game runs.
3. `kVaccinationFill` is ON although its import turned it off (it runs a retyped copy of an EA method, which v0.3.5 took out). Same cost to change.
4. Many imports were OFF "until a behaviour repro runs" and went ON in the defaults pass f133b5c5fa. CHANGELOG "Tested" says so. OK as is?

## Steps
| # | Step | Who | Time | OK? |
|---|---|---|---|---|
| 1 | Steam result: `node tools/harness/verdict.ts tools/harness/queues/v036-steam-v036rc4b-1219.json` | agent | 5 min after the run | no |
| 2 | EA queue: fix check below, then Lenovo runs `node tools/harness/queue.ts tools/harness/queues/v036-ea-v036rc4b-1219.json` | Lenovo | ~45 min | no |
| 3 | Fill every `TO-FILL`: `grep -n TO-FILL CHANGELOG.md README.md`; write docs/release-notes/v0.3.6.md (files, hashes, tests) | agent | 10 min | no |
| 4 | After the rc4 queue ends: `git switch release/0.3.6 && git merge --no-ff merge/v036rc4-1219 && git merge --no-ff release-notes/v0.3.6-1220`, push to dev | agent | 5 min | yes |
| 5 | `node tools/harness/gate-check.ts` at RC, normal shell and PowerShell with System32 first on PATH | agent | 15-30 min | no |
| 6 | `node tools/release/pre-gate.ts --ref <RC> --tag v0.3.6 --prev-ini <v0.3.5 ini> --prev-package <v0.3.5 package> --package <main>/game-copy/ts3fixes.package.v036rc4b-steam167 --json pre-gate.json` | agent | 10 min | no |
| 7 | Dry run (command below, without `--yes`); read the list of public files | agent | 10 min | no |
| 8 | Read CHANGELOG v0.3.6, name the RC sha | Rodney | 10 min | **yes, explicit** |
| 9 | Same command with `--yes`: public PR, merge, tag v0.3.6, CI, GitHub release | agent | ~12 min | covered by 8 |
| 10 | Build and attach the EA zip (below); download all assets and compare hashes | agent | 10 min | covered by 8 |
| 11 | `node tools/builds.ts add <dir>/ts3native.asi --name ts3native.asi.rel036 --commit <tag commit> --note "v0.3.6 release asi (published asset ts3native-v0.3.6.zip)"` | agent | 2 min | no |
| 12 | Merge release/0.3.6 into master, push to dev only, after the test chains end | agent | 15 min | yes |
| 13 | Announcement, ModTheSims (release/mts/CHECKLIST.md), answers on the imported PRs | Rodney sends | 15 min | **yes, each text** |

Publish command (token in GH_TOKEN, never printed):
`node tools/publish-public.ts release v0.3.6 --ref <RC> --strip-extra tools/public-strip-preview.json --native-version 0.36.372-v036rc4 --message-file <msg> --ini <main>/game-copy/ts3native.ini.v036rc4b-steam167 --package <main>/game-copy/ts3fixes.package.v036rc4b-steam167`

EA zip: copy the three `*.v036rc4b-ea169` files to an empty folder as ts3native.asi, ts3native.ini, ts3fixes.package, zip as ts3native-ea169-v0.3.6.zip, then `gh release upload v0.3.6 ts3native-ea169-v0.3.6.zip -R rodneypantonial/sims3-modernization`.

## sha256 (docs/data/builds.json, set v036rc4b)
| File | sha256 |
|---|---|
| asi Steam (the public CI build will differ) | 567d7a7e99a3fd5376e7265895dbf33e13a1d4f331e81877cb135c8cf3e6d044 |
| ini Steam | bfc16375a838c97aae55540f9bd4b076d371518878490c22edd3bf6cf9bdfa4e |
| asi EA | 47c2e04eb707b08a5088f6cbb5aa0b6bd7a8d1085b5948348353249a7e1ef41f |
| ini EA | 5f10565f2a7075679f6069456ca3df017b69213cfbb3e707b6fccec722a0e60b |
| ts3fixes.package, both editions | b5b98ab9ed5084a6b2d27902198a2b39ac6b11c1b4c5d1c64886f7ed079383e4 |

## Gaps against docs/RELEASE.md
- rc4's docs/PLAYERS.md lacked 286 ON switches, which would fail the public release job. This branch lists them; the final check is pre-gate P7.
- Gate: the last recorded full gate (71c2f33d7a) failed on 45 mutation records and 10 old queues. The later handoff note records three mutant runs; no green gate is recorded. The PowerShell run is open.
- pre-gate P7 failed its self-check on the first rc4 (`kGoHomeShortcut: command not found`), cause unchecked.
- EA queue: the showerpeeplan regex was reported without the `ts3fixes: ` prefix. The rc4 handoff says rc4b fixed it. Not checked here: check before step 2.
- RELEASE.md asks for the save matrix and a soak. Neither is in the rc4 queues as the handoff lists them. The save test failed on rc3 (decision 1).
- `[Cleanup]` and the household 12-hour release have no Steam game result found; loading a save made while mounting a horse has no test.
- docs/data/retired-modules.json: not checked for modules renamed since v0.3.5.

## Announcement draft (not sent)
> v0.3.6 is out for Steam 1.67 and the EA app. It fixes the moodlet panel that could get stuck in v0.3.5, brings 28 pull requests by Dalexlol with fixes for the game's own bugs (moving house, dating, trips, food, pets, Seasons), and makes many fixes work for your own Sims too. Back up your saves before you update. Known issue: some Sims who were busy when you saved can start over after loading; v0.3.5 has this too, and a fix is planned for v0.3.7. Thanks to Dalexlol and Redemptor.

With option B, drop the known issue sentence.
