# Handoff: merge/integration-1212d (2026-12-13, stage A, seventh agent: mutants done, selftest and gate next)

- Mutants, all killed, records written: CloudedSaveGuard.cs 113, RecloudCore.cs 7 (new markers, comments only), build-fixes.ts 2, queue.ts 22.
- queue.ts: the rule for `beside-lost=` had no test of its own, because such a line also holds `lost=0` and the lost rule matches it. New self-check case: a job that exempts the lost rule still fails on it.
- Section A below is done except step 3. After the full selftest is green: gate check (section B step 3), no commit after the stamp.

# Handoff: merge/integration-1212d (2026-12-13, stage A, sixth agent: 0.36.354 built and registered, selftest NOT run)

**State.** Native 0.36.354-int1212d, nine files built from c191ff1ec, registered with `--no-repin`, every `builds.ts check` OK. Read back: DeviceListLock=1;
kCloudedTravelHold False and kCloudedSaveComplete True in all six packages; kCloudedSaveRefuseShort True in -on, -noauto, -homes, -homeskeep, False in standard
and -main. Native selftest (Steam) passed whole beside a game; EA 1.69 and retail asi and the EA selftest.exe compile (EA selftest.exe not run).
Docs, registry, reservations (9246-9339, ledger 840-847), PLAN and fix ledger are done. Read-backs of this branch's queues say 354. Nothing is proven in the game.

**One run is alive**: mutants of CloudedSaveGuard.cs, started 08:08 PHT, about 30 s per mutant, about 113 mutants, so about 55 min [estimate from the first 3].
Log `probe-out/i1212d/mut-sg.log`, time limit 2 h. While it runs the file holds a mutant: no `git add -u`, no build, no selftest in this worktree.
If it died: `node probe-out/i1212d/mutrun.mjs probe-out/i1212d/mut-sg.txt` again; it repairs the file from its journal first. Then `git status` must be clean.

## A. Can run beside a game queue, low priority (`nice -n 10`), one at a time
1. Read mut-sg.log: want 0 survived and `mutation record written`. The gate itself asks records only of `*Core.cs` and `tools/**/*.ts` (`isCore` in gate-check.ts),
   so neither CloudedSaveGuard.cs nor CloudedSliced.cs is a gate row, and CloudedSliced.cs needs no markers.
2. **Missing for the gate: RecloudCore.cs, tools/setup/build-fixes.ts, tools/harness/queue.ts** (checked against every changed file since integration-1212c).
   - RecloudCore.cs has no `// mutant:` markers. Add some for `DropPending`, `DropStuck` and `PageInAfterFlush` (model: a333be7a4), and strip marker lines from `text` in
     `tools/selftest/recloud/run.ts` as `tools/selftest/cloudinggates/run.ts:431` does, else its own mutations hit the marker instead of the code.
     Then `node probe-out/i1212d/mutrun.mjs probe-out/i1212d/mut-rc.txt`. Comments only, no rebuild of the set needed. Each check runs the whole recloud selftest.
   - build-fixes.ts (2 markers): `node tools/harness/gate-check.ts --run-mutants tools/setup/build-fixes.ts`.
3. Commit, push, then the full selftest: `node tools/selftest-all.ts --timing --max-hours 3` (about 20 min beside a game). No commit after a green run.
4. queue.ts beside a game queue is allowed with care. Checked in the running chain's checkout (backlog-repin-1212c queue.ts:3876, track.ts:82), the main checkout
   (3777, 69) and this branch (3994, 82): all ignore command lines with `--self-check` or `--dry-run`. Any other node command line with `harness/queue.ts` counts as a queue.
   - `node tools/harness/queue.ts --self-check`
   - Mutants without the name in the command line: `node probe-out/i1212d/mutrun.mjs probe-out/i1212d/mut-q.txt`. Its check starts only `--self-check` and `--dry-run` children,
     and none of the 22 markers changes the argument handling [read in code]. Not run yet.
   - Dry runs of the set's queues: `node tools/harness/queue.ts <file> --dry-run`.
   Never import queue.ts.

## B. Gate and arming
1. Put the armed 1212d backlog items on `.hold`.
2. Stop chain 27-b after its current job with the pause file (docs/handoff/night-1212d.md on bugfix/backlog-1212d; it worked on 12-13 at 06:49 PHT: END, Bin restored, saves unchanged).
3. `node tools/harness/gate-check.ts --branch merge/integration-1212d --base merge/integration-1212c --full-timing`; push the branch and `refs/notes/gates`.
4. Merge the tip into bugfix/backlog-1212d (fb12e6c38 or newer). Expected conflict: repros.json, row far-smoke-cloud-bp (resolution in the fourth agent's section below).
   Its queues and `night-gate-1212d.cjs` must then say 0.36.354: search the forms `0.36.35x`, `0[.]36[.]35x` and `0\\.36\\.35x`
   (`probe-out/i1212d/bump354.cjs` changes all three from 353; 351 needs its own pass).
5. Dry-run every queue of the night script, compare the required version per queue with the registered file, then arm. One mismatch = do not arm.

# Handoff: merge/integration-1212d (2026-12-13, stage A, fifth agent)

- rewind-smoke failure: the window list of a rewind snapshot was cut short under load; fixed with a red test first (docs/270 §62).
- The five archived burnttilefloor-sv-1116 queues: two doc paths in docs/277 corrected; no tool or selftest names the old path.
- On b87fec520: full selftest 632 PASS, 0 FAIL; queue.ts mutants 17 of 17 killed, record 56adb3fe16 (valid while queue.ts does not change); native selftest (Steam) passed on its first whole run.
- **No gate stamp, on purpose**: 1212d still has an object loss (a lot clouded again comes back with 1 of 22 objects). The coordinator stopped the arming; the fix goes in first.
- Next: merge that fix, full selftest again, gate on the new tip. The gate dry-runs queues, so it needs a time without a game queue: end 27-b as before (the pause file worked at 06:49 PHT: END, Bin restored, saves unchanged). Put the armed backlog items on .hold first.

# Handoff: merge/integration-1212d (2026-12-13, stage A, fourth agent)

- **Selftest fault fixed**: 11 default-off switches of this set were in neither list of tools/harness/sets/proven-fixes.txt; they are in the excluded block now (not yet proven in game).
- **Two stale mutation anchors fixed** (runners only, no game code): farsimshells followed `int x = FarSimShadowCore.Excl(...)`; cloudinggates ignores the `// mutant:` lines, which repeat its anchors since a333be7a4. Killed 216/216 + 41/41 and 159/159 + 20/20.
- **Liveness coverage after the move to drafts** (release 2026-12-19, only the visible world is judged):

  | Moved job | Its question | Where it is answered |
  |---|---|---|
  | liveness-release-gate-1212, all 12 jobs | town totals, vanilla against ours | replaced by liveness-visible-1212: lvv-bp-van / lvv-bp-main, lvv-sv-van / lvv-sv-main (vanilla arm = no ts3native, no ts3fixes) |
  | lvv-bp-hk, lvv-sv-hk | is the world fuller with homes kept | back in liveness-visible-1212-more, package -homeskeep (differs from main also in RecloudHomes off and RefuseShort on) |
  | lvv-bp-fo, lvv-sv-fo | what far-Sim brings | **no live queue**: needs a package as -main without the far-Sim switches |
  | lvv-bp-sw, lvv-sv-sw | our other switches without clouding and far-Sim | **no live queue**: needs a package with kCloudedBorn off |

- **Open release items**: (1) liveness-visible-1212 has not run; the proof is `liveness-ratio.ts` PASS for Bridgeport and Sunset Valley, not the job PASS.
  (2) fo and sw only find the cause after a FAIL or CHECK; build their two packages then. They prove nothing for the release by themselves.
- `cloudedrecloudauto` exemption: hides nothing untested. integration-1212d-recloud-auto judges it (sv-rcauto-visits and -homes on, -visits-ctl off), plus tools/selftest/recloudtrigger. Not run in the game yet on this set.
- **No green selftest and no gate stamp on this tip.** Full run on a624ac831: 629 PASS, 3 FAIL, all three fixed and passing alone.
  Rerun on 713743ecc was stopped by hand after its first FAIL: `rewind-smoke.ts --self-check` (toy selftest, spike exe exit code), which had passed in the run before.
  Cause not known; a game ran both times. Look at its output in probe-out/i1212d/selftest-full-5.log (line 639) before a rerun.
- **Gate preview (no stamp) on 713743ecc** failed three rows: selftest (none yet), mutation (queue.ts, needs the quiet window), build+queues (8 queues).
  Fixed after it: ts3fixes.package.recloud-trigger-1211 is registered under the name its queues use (same file as the row ts3fixes.recloud-trigger-1211);
  the five burnttilefloor-sv-1116 queues are in queues/archive (their 11-16/17 builds are deleted). Dry run repeated only for recloud-trigger-c1: rc 0.
  Not checked: whether a selftest or doc link expects the five queues at the old path.
- `gate-check.ts` has no `--dry` option for `--run-mutants`.
- 27-b was not asked to stop and still runs its queues on set 1212c. The night script 29-int1212d-night.sh.hold is not armed.

Next:
1. rewind-smoke cause, then `node tools/selftest-all.ts --timing --max-hours 3` (about 20 min beside a game), then the gate preview with `--no-stamp`.
2. Only when both are clean except the queue.ts mutation row: end 27-b (docs/handoff/night-1212d.md on bugfix/backlog-1212d), 17 queue.ts mutants, native selftest, gate.
3. backlog-1212d is fast-forwarded to 6339ca5bb (not pushed as bugfix/backlog-1212d). `git merge-tree` with this branch shows one conflict: repros.json, row far-smoke-cloud-bp.
   Resolution: the row of backlog-1212d (its steps) without the four regexCases this branch removed; no step uses them. Entry counts before: backlog 1684, this branch 1683,
   base 7cd02ffe9 1683; expected after: 1684 (new: clouded-save-refused-repeat-sv).
4. Coordinator: backlog-1212d queues still read back 0.36.351 (integration-1212d-nosave, clouded-movieset-slot-1212-rerun2-1213). After the merge repin every queue the night script
   names with repin.ts, with regexes, regexCases and any version text in night-gate-1212d.cjs; list the required version against the registered file per queue. One mismatch = do not arm.

# Handoff: merge/integration-1212d (2026-12-13, stage A, third agent)

- **Set**: name unchanged, native is now **0.36.353-int1212d** (asi and ini rebuilt and registered again; the 0.36.351 files were never run and are
  overwritten). The six ts3fixes packages and the agent are the files of 0f926b687: the cores have changed in comments only since then.
- **Merged**: bugfix/mutants-1212d 17d6da10e and bugfix/device-listener-lock-1213 497634235 (`[EaCrashFixes] DeviceListLock=1`), no textual conflicts.
- **Ini registration**: `builds.ts add` knew no ini or agent files, so those rows were always written by hand. It takes both now and checks the content.
- **Read-backs**: 353 in all queues of the set. Six files used the form `0[.]36[.]351`: search for both forms at the next version.
- **Selftest data faults fixed**: `live_census` row in gameplay-preconditions.csv; `sweep-*` block is last in repros.json again, the recloud generator inserts before it.
- **EA 1.69**: asi and retail asi compile; selftest.exe compiles again, but stops with an access violation after the "mono thread M5" line.
  It never compiled with the EA table before, so this is no regression. Not looked into.
- **Native selftest (Steam)**: passed whole once; two runs before it stopped at two different P5c asserts (p5c-test.h, load-dependent) while a game ran.
- **Queues with unbuilt packages are drafts now** (the gate dry-runs every changed queue): `liveness-release-gate-1212` (superseded) and the fo / hk / sw jobs of
  `liveness-visible-1212-more` (`liveness-visible-1212-parts`) are `docs/handoff/*.queue-draft.json`. Move them back when their packages exist.
- **Waiting for a time without a game queue**: the mutation record of `tools/harness/queue.ts` (17 mutants). A queue that starts during that run exits 3.
- **`cloudedrecloudauto` has its exemption in fix-repro-check.ts back**: only the superseded release-gate queue covered it.
- **NOT RUN on this tip: the full selftest and the gate.** No stamp exists. No process of this agent is left.

Next, in this order (no commit after a green selftest, the stamp belongs to the commit):
1. `node tools/selftest-all.ts --timing --max-hours 3` in this worktree. Checked by reading: no selftest starts `harness/queue.ts` without `--dry-run` or
   `--self-check`, and queue.ts of 1212d does not count those as a second queue. Not safe while a game queue runs: `--only tools/harness/queue.ts` and
   `--run-mutants tools/harness/queue.ts` (the name stands in their own command line).
2. In a window without a game queue: `node tools/harness/gate-check.ts --run-mutants tools/harness/queue.ts --check "node tools/harness/queue-wiring-selftest.ts --self-check && node tools/harness/queue.ts --self-check"`.
   Time not measured; `--dry` first. queue-wiring alone took about 140 s on master, so 17 mutants can take up to about 45 minutes [estimate].
3. `node tools/harness/gate-check.ts --branch merge/integration-1212d --base merge/integration-1212c --full-timing`. A look at the records shows only
   queue.ts without one among the tools and cores (files under tools/selftest/ have none either; not checked whether the gate skips them).
4. Worktree backlog-1212d (6b7fa7f99, untouched): merge bugfix/save-refused-pattern-1213 6339ca5bb, then the 1212d tip after its gate. That branch
   may conflict in repros.json, because the entries after the `sweep-*` block moved here.

# Handoff: merge/integration-1212d (2026-12-13, ninth agent: packages built, set registered, queues dry-run)

- recloud selftest: PASS (247 checks, 0 failed), probe-out/i1212d/s5-recloud.log.
- Six packages built (logs probe-out/i1212d/pkg-*.log, build/int1212d*), tunables read back (probe-out/i1212d/rb.cjs): kCloudedSaveComplete True in all; kCloudedSaveRefuseShort True in -on/-noauto/-homes/-homeskeep, False in standard and -main; RecloudAuto/RecloudHomes/HomesKeepOccupied as in the table.
- game-copy/*.integration-1212d[-v] copied; rows in builds.json (ini and agent by hand); registered with --no-repin; builds.ts --self-check ok.
- queue.ts --dry-run and test-audit --at start: rc 0 for all 10 queues (logs probe-out/i1212d/dry/). Open: clouded-rabbithole-1211-rerun2-1213 wants snapshot-worlds.ts (rewindGroupBySave); recloud-auto and liveness-visible-1212 carry wait-progress / repro-sim-wait P lines (violations from 2026-12-15, not blocking). save-empty-lot-1212 is pinned to save-paged-empty-1212: not checked. far-smoke-1212 only as docs/handoff draft.
- Not run: full selftest and gate, native/queue.ts mutants.

# Handoff: merge/integration-1212d (2026-12-13, eighth agent: save guard merged, compiled, queues pinned; packages NOT built)

## Done
- Merged: bugfix/save-paged-empty-1212 27357911d (conflicts PLAN.md, reach-check.ts LOCAL_OPS, cloudedcensus mutants: both sides kept) and
  bugfix/save-paged-empty-fix2-1212 c1ce11311 (conflict PLAN.md only).
- Version line `0.36.351-int1212d` (350 = save guard test build, 349 never built). The line in `ts3native.cpp` is the only reservation.
- native (selftest ok), ts3fixes and ts3agent compile, logs `probe-out/i1212d/native5.log`, `fixes5.log`, `agent5.log`.
- Selftests passed on this code (`probe-out/i1212d/s5-*.log`): saveguard, savebarrier, savecomplete, householdexempt, cloudedcensus, rhcloud,
  cloudedsliced, cloudinggates, frozenpageout, unloaddesim. `recloud` was still running at the handoff: read `s5-recloud.log`.
- Queue pins and version read-backs set to `integration-1212d` / 351. **Not dry-run, the set does not exist yet**: desim-return-1212, far-search-1212,
  integration-1212d-recloud-auto (generator changed alike, its self-check passes), event-crowds-1212, liveness-visible-1212, -smoke, -more (van-2 and main-2
  only), docs/handoff/far-smoke-1212.queue-draft.json, clouded-movieset-slot-1212-rerun2-1213, clouded-rabbithole-1211-rerun2-1213,
  clouded-far-gate-1208z-rerun3-1213, and the new keepset-recloud-drop-1212-rerun1-1213 (repro fix e6aaef27d; its control arm keeps the old control set).
- `[Far] Surface=1` added to the three recloud-auto jobs: their packages have `kFarFirst` on, and without it every far take is refused. The shipped ini keeps 0.

## Next, in this order
1. Packages, one at a time, from the worktree root:
   `TS3_BUILD_DIR=<worktree>/build/int1212d node tools/setup/build-fixes.ts --tag integration-1212d` (standard), then per variant
   `TS3_BUILD_DIR=<worktree>/build/int1212d-v node tools/setup/build-fixes.ts --tag integration-1212d-<v> --name <v> --on "<list>"`.
   B = `kCloudedHbSailLive=True,kCloudedDesimReturn=True,kCloudedDesimWake=True,kCloudedDesimTied=True,kFarRebuildUnseen=True,kFarSimSearch=True,kFarSimBuffs=True,kEventCrowd=True,kNpcPartyHostWake=True,kFarFirst=True,kFarSimFloor=True,kFarSimVisitT4=True,kClubKeep=True`

   | Package | List | kCloudedSaveRefuseShort |
   |---|---|---|
   | standard | none | False (release-like) |
   | -main | B + `kCloudedRecloudHomes=True` | False (release-like: the liveness runs judge what a player sees) |
   | -on | B + `kCloudedSaveRefuseShort=True` | True |
   | -noauto | as -on + `kCloudedRecloudAuto=False,kCloudedRecloudHomes=False` | True |
   | -homes | as -on + `kCloudedRecloudHomes=True` | True |
   | -homeskeep | as -on + `kCloudedHomesKeepOccupied=True` | True |

   Read the tunables back from each package; kCloudedSaveComplete must be True in all six.
2. Copy asi, ini (`build/int1212d/native`), ts3fixes and ts3agent to `game-copy/*.integration-1212d[-v]`, add them in builds.json (ini and agent rows by hand),
   `node tools/builds.ts register integration-1212d --lineage integration --no-repin` (without `--no-repin` it rewrites live queues), `check` each.
3. `node tools/harness/queue.ts <file> --dry-run` for the queues above. Then full selftest and gate, after the far-Sim parts.

## Open
- `kFarFirst` is in the test packages although the RX-9 sign-off is missing; it is a test build, not a release decision.
- `farsimring` has no tunable (Lenovo lane). Correction to the list below [read in code]: eventcrowd and farsimfloor are not dead without it. They still
  bring bodiless far Sims (eventcrowd also removed and homeless ones); only the parked far Sims are missing (`EventCrowd.cs:226`, `Liveness.cs:264`).
  `kClubKeep` does nothing without PJSims Social Clubs.
- The far smoke steps S1-S7 are only on dev `bugfix/far-testfix-1212` (9deb73bb1), not merged; that merge conflicts in PLAN.md and repros.json (row far-smoke-cloud-bp).
- Placeholders left: liveness-visible-1212-more fo / hk / sw (variants -faroff, -homeskept, -others, needed only after a FAIL) and liveness-release-gate-1212 (superseded, do not arm).
- `node tools/builds.ts --self-check` and the native and queue.ts mutant records were not run here.

# Earlier handoff (seventh agent)

**Code tip: 17b2847a5** (pushed to dev; the only commit after it is this handoff). Nothing is packaged for a set, registered or gated.
The version line is still 348; 0.36.349-int1212d is free, 0.36.350 is taken (save-paged-empty-1212).

## Added in this round (after a51a05941)
| Merge | Branch | Conflicts |
|---|---|---|
| c4ce0c53f | merge/integration-1212c e8cb1eca9 | PLAN.md both sides; sites.json per row (stays 490 rows) |
| 0feab5bec | feature/festival-repro-1212 85929ace7, contains liveness-ratio 2d3f562b2 and liveness-release-gate 5727ddc73 | none |
| b0488a80d | bugfix/movieset-slot-relink-1213 0b29096bf | PLAN.md both sides |
| dd43803e5 | bugfix/rhcloud-simson-1213 988d66af9 | none |
| e6d3666ed | bugfix/fargate-baseline-1213 078c96fa8 | reach-check.ts LOCAL_OPS, union |
| 17b2847a5 | bugfix/repro-regex-1212d 8721ab254 | none |

## Missing
- bugfix/save-paged-empty-1212 and bugfix/save-paged-empty-fix2-1212: last, when their agents are done. feature/far-sim-1212d: Lenovo.

## Compile and selftests (code of 17b2847a5)
- ts3fixes, ts3agent and ts3native compile (build/int1212d, logs probe-out/i1212d/fixes4.log, agent4.log, native4.log); native "selftest ok".
- Passed: householdexempt (490 rows), cloudedcensus, rhcloud, cloudinggates, frozenpageout, modguard, identitykeep, reach-check, repro-wiring, live-tour, festival-read, liveness-ratio. No `--mutate` run beyond what these run by themselves, no selftest-all, no gate, no queue dry run.
- `registry.ts check`: 0 problems. Doc numbers, ledger sections, repro ids and build names: no double that a51a05941 did not have.

## Open
- `node tools/builds.ts --self-check` is red: the three `recloud-trigger-1211` rows have no lineage. They were in a51a05941 already; `builds.ts backfill` is the named fix, not run here.
- The liveness and festival queues still name `PLACEHOLDER-1212d`; the festival repro needs the opening hour from `ev-smoke` (docs/handoff/festival-repro-1212.md).
- `farsimring` still has no tunable (see the switch list).

## Merged earlier, in this order
feature/folds-1212d 7a6f711d7, bugfix/desim-return-1212 ec7dd712c, bugfix/far-tpgate-1212 141f53540, bugfix/far-rebuild-1212 494fda924,
bugfix/far-search-1212 10b704400, feature/recloud-auto-tests-1212 e129aabb6, feature/far-buff-rule-1212 a93f7ae26 (merge e6ce83d3f),
feature/event-crowds-1212 6e1c83d9a (merge 5198ed33d), bugfix/npc-party-far-1212 ca4abdfba (merge f300e40bf).

## Counters
Map from the code, no slot used twice: 9248-9255 desim return, 9256-9290 far search and who (reserved to 9299), 9300-9307 far rebuild,
9308-9323 festival crowd, 9324-9329 far moodlets, 9330-9332 generic catch-up, 9333-9339 free. Array 10000.
`fixes-9330` (3 slots) is reserved in the shared file of the main checkout (not committed there, like the other reservations of today).
Use the tools/registry.ts of this branch for reservations: master's version does not know the block 9200-9999 and refuses.
The queue on dev/feature/generic-catchup-1212 still names 9248-9250.

## Switch list for `-on` (tunable names checked in Fixes.cs / Instantiator.cs; all default off)
- farsimbuffs kFarSimBuffs, eventcrowd kEventCrowd, npcpartyhost kNpcPartyHostWake, clouddesimreturn kCloudedDesimReturn,
  clouddesimwake kCloudedDesimWake, clouddesimtied kCloudedDesimTied, farrebuildunseen kFarRebuildUnseen, farsimsearch kFarSimSearch.
- **farsimring has no tunable and no default case in Fixes.cs, and farfirst does not turn it on.** `--on` cannot set it: only the agent's
  runtime switch can. eventcrowd and farsimfloor do nothing without it. Open: give it a tunable (or tie it to farfirst) before the `-on` package.
- From the far-Sim plan (docs/handoff/far-sim-on-1212d.md): kCloudedHbSailLive, kFarFirst, kFarSimFloor, kFarSimVisitT4, kClubKeep.
  kFarFirst still waits for the RX-9 sign-off (plan, section 0 and decision 2).
- ts3native.ini: `[Far] Surface=1`, else every far take is refused.
- Already on by default: kUnloadDesimFar, kUnloadDesimFarSave, kUnloadDesimFarWake, kCloudedSaveLoadNpc, kFarCareer, kFarRhL1, kCloudedRecloudAuto.
- Stay off: kFarSimOccult, kUnloadDesimFarBlock, kCloudedHomesKeepOccupied, kCloudedRecloudHomes, kDirectSimSave, kDirectSimItems, farsimshadow.

## Next
1. Merge the two save-paged-empty branches, 3-way, and compile again. 2. Settle farsimring. 3. Version line, packages, registration, full selftest, gate
("After that: build agent" below; its package list is older than the switch list here).

## Reconciled by hand
- FarSimT4.cs: Ft4Wake keeps the go-live log and the DsClaim after a failed rebuild; Ft4AgeOk has the occult rule. A rebuild with
  farrebuildunseen no longer overrides the footpath a search chose (sFt4AsPlaced), pinned in the farsimsearch selftest.
- FarTake.cs: the far census names an occult as occult, not as age.

# Earlier handoff (fourth agent); its state and selftest list are older than the merges above
Base: 1212c @a3c216d4c + feature/clouded-recloud-trigger-1211. Version line still 348 (0.36.349-int1212d is free). Nothing staged or registered.

## State
- da5bd595e: ts3fixes compiles (exit 0). Distance settings built (docs/416 sec. 1c), homes / live time / cap as before (sec. 6).
- Household review of the failing checks, reasons in the commit text of da5bd595e. One code change: `CaArrive` returns early for NPCs only.
- Selftests on this code: NONE run (the 1212c gate asked for a quiet machine). Cases and mutants are written, anchors unchecked.
  Earlier results are for older code: cloudedarrive passed, the recloud run was ended at mutant 59 of about 150 with no failure.

## FIRST: selftests (next agent)
Start only when the 1212c gate agent (a3b019a3510e72714) says its full run is done, or `node tools/harness/track.ts status` shows a game job of 0.36.348-int1212c.
From the worktree, in the background, logs in `probe-out/`:
1. `node tools/selftest/recloudtrigger/run.ts` then `--mutate`
2. `node tools/selftest/frozenpageout/run.ts --mutate`
3. `node tools/selftest/householdexempt/run.ts` (8 sites reviewed and listed, 1 replaced; a text mismatch shows with `--list`)
4. `node tools/selftest/cloudedarrive/run.ts --mutate`, `node tools/selftest/rhcloud/run.ts`, `node tools/selftest/farsimshells/run.ts`
5. `node tools/selftest/recloud/run.ts` (limit 900 s or more)
Fix a wrong anchor or regex in the test; for a household-scope failure read the code first. Homes cases are source-shape checks with
mutants, not behaviour cases: RtNpcHold and the gates need game types.

## Homes: the two open cases
1. Resident arrives unseen without a go-home action: settled. The second pass queues its homes with the same op, `RcHarness("recloud:<id>")` (CloudedSecondMark.cs:195, home gate :135), and `CaState` treats a born and a re-clouded lot alike (CloudedArrive.cs:36-41), so `CaArrive` (:44) acts the same for both.
2. Does a tired Sim still choose home? Only partly [read in decompiled code]. At bedtime yes: GoHome's score adds the late-hour term from the Sim's sleep schedule, and town-wide autonomy reads no home object. Outside bed hours, a Sim choosing on a lot scores GoHome through the home lot's commodity map (bed, fridge, toilet), and that part is expected to be missing while the lot is out [inferred: not checked what the page-out does to the map]. So homes stay OFF in `-on` and ON only in `-homes`.
   Deciding game check: an exhausted resident at noon on a community lot, home out against home in: does GoHome get queued within the same time?
Still to prove in game: resident leaves, home goes out, resident comes back by foot, car, work and school, lot in before arrival, sleeps and eats there, inventory and bed ownership intact, resident count over a day equal to the control, save and reload with homes out, hh-out=0, no in/out cycling.

## After that: build agent
1. After the 1212c gate: merge `merge/integration-1212c` (37d117497 or newer) into 1212d, 3-way, then `feature/recloud-auto-tests-1212` (e129aabb6, the test queue).
2. Version line 0.36.349-int1212d; compile native (`native/ts3native/build.cmd <out>`), ts3fixes (`TS3_BUILD_DIR=<worktree>/build/int1212d nice -n 10 node tools/setup/build-fixes.ts`) and ts3agent.
3. Packages: standard, and the four the queues need: `-on` (`--on kCloudedHbSailLive=true,kCloudedDesimReturn=true`), `-homeskeep` (`-on` + `kCloudedHomesKeepOccupied=true`, the fallback of desim-return-1212, decided 2026-12-12), `-homes` (`-on` + `kCloudedRecloudHomes=true`), `-noauto` (both trigger switches off: `-on` + `kCloudedRecloudAuto=false`, `kCloudedRecloudHomes=false`).
4. Register `--lineage integration --no-repin`. Commit and hashes to the main agent, names to a4dc063995f63dda4. Tell that agent the line changes: status has `out-m= cam-m=` between `capped=` and `round=`; start and out lines end in `out-m= cam-m=`.
5. Selftest rerun of the list above on the merged code, then the gate.
Do not edit repros.json except through that merge.

# Stage A gate, first agent (2026-12-13 03:00 PHT, stopped at the context cap). Gate and full selftest NOT run, no stamp
Stage A = `gate-check.ts --branch merge/integration-1212d --base merge/integration-1212c --full-timing` (1212c is an ancestor, gate stamp e8cb1eca9). Looked at on 7cd02ffe9:
- **docs** PASS. **test-audit --at gate** rc 0, no V line. The only `saveMatrix` queue of the save fix pins 0.36.350 (`save-empty-lot-matrix-1212`), so add one that pins integration-1212d (0.36.351) and dry-run it: not done. **build+queues, side, pushed**: not looked at.
- **selftest** FAIL, no stamp. Two known reds: (1) `festival-read.ts` had no class, so the run would stop at once: fixed in this commit (PURE). (2) `fix-repro-check.ts --self-check` fails with 16 errors, NOT fixed:
  - no repro and no exemption: eventcrowd, farrebuildunseen, clouddesimwake, clouddesimtied, farsimbuffs, farsimoccult. cloudedrecloudauto is exempt but covered by the world-liveness-bp / -sv queues: drop the exemption.
  - regexCases that are no mustMatch of their entry: clouded-tpgate-far-bp, clouded-tpgate-farfirst-bp, recloud-auto-visits-sv (2), recloud-auto-homes-sv, far-smoke-cloud-bp (4). Read what the steps really check before removing a case; a regex that nothing uses can mean a lost check. `gen/recloud-auto-visits-1212.mjs --self-check` pins its repros to its output, so change both.
- **mutation** FAIL, 22 files. With markers (12): festival-read, reach-check, release-defaults-check, repro-wiring-selftest, liveness-ratio, npc-ledger, repro, queue, selftest-all, CloudedCore, UnloadDesimCore, build-fixes.
  Without markers (10): CloudedFrozenPageOutCore, CloudedRhCloudCore, CloudedTeleportGateCore, FarSimRingCore, RecloudTriggerCore, ea-ini (hand record), fix-repro-check, fixes-require, live-tour, dogfood.
  - Take the C# ones from the mutant lists in their `tools/selftest/<name>/run.ts` (farsimring has none; `GoLiveLeft` has no test either). Put the marker lines at the END of the file: those selftests replace the first match, and a marker above the code would be hit instead. Comments only, so the registered packages still match the source.
  - Check the markers that the branch changed: `CloudedFrozenPageOutCore.Drive` (`if (!it.Current) return kRunMore;`), `mustMatchFail` N/A rule in fixes-require.

## Mutant batch: started 02:58, results NOT read to the end
Runs in the scratch worktree `.claude/worktrees/mutants-1212d` (detached 7cd02ffe9, no game-copy link, nothing to merge, remove afterwards), one file after the other, below-normal priority; log `<scratchpad>/b2.log`, last line `ALL DONE`. Records go to the main checkout by content.
- First result: `release-defaults-check.ts` 5 killed, 1 NOT FOUND ("pinned tuning never checked": the marker text no longer matches the code). Repair the marker, run again.
- A file whose unmutated check fails there writes no record (repro, queue, selftest-all and build-fixes may need game-copy): run it in this worktree then.
- If the batch died, `probe-out/mutation/inflight` holds its journal and the scratch worktree one mutant; the next `--run-mutants` repairs it. An open journal fails the gate.

Traps:
- **Never have `harness/queue.ts` in a node command line without `--self-check` or `--dry-run` while a game queue runs.** A starting queue takes it for a second queue and exits 3, and script 27a starts a queue per job. So `--run-mutants tools/harness/queue.ts` and `selftest-all.ts --only tools/harness/queue.ts` are both unsafe then. The batch calls `runMutantsCli` from a script that reads the names from a list, and checks with `queue-wiring-selftest.ts --self-check && queue.ts --self-check`.
- The default check of `--run-mutants` compiles ts3fixes and ts3native for every mutant (30 s). `--check "node <file> --self-check"` takes under 1 s for most files.
- `build-fixes.ts` has no `--self-check`: the call makes a real build in `build/`. This happened once here; the registered package was checked afterwards and is unchanged.

Next: 1. the 16 errors and the markers, 2. missing records, 3. matrix queue, 4. targeted: householdexempt, recloudtrigger, frozenpageout, rhcloud, tpgate, 5. commit, push, `selftest-all.ts --timing` at low priority, 6. gate. After a pass no commit on this branch.
Stage B (base master) was not counted.


# Stage A gate, second agent (2026-12-13, stopped at the context cap). Gate and full selftest NOT run
- **Packages** unchanged: the six ts3fixes packages, asi, ini and agent match builds.json (`builds.ts check <file> --expect <full file name>`, and sha256).
- **fix-repro-check** passes, the 16 errors are solved (commit 5ebe4c45b says how).
  - `fixes-require.ts` now counts `args.match` of `log_match` and `native_log` as checked regexes.
  - `expectLog` does nothing in a `run.repro` job: only `profile-world.ts` prints the checkpoint. `clouded-epvenue-recloud-sv` and `clouded-destroy-gate-sv` still carry it; not checked whether their queues' `logRequire` has the line.
- **gateBranch**: desim-return, event-crowds and the three liveness-visible queues named lane branches; they now name `merge/integration-1212d`, so they need this branch's gate stamp to start.
- **Save matrix queue**: `save-matrix-integration-1212d.json`, dry run rc 0, not run in the game.
- **Dry runs after the edits**: rc 0 for event-crowds, desim-return, recloud-auto, liveness-visible and -smoke. liveness-visible-1212-more is refused (rc 2) for its six PLACEHOLDER packages, as known.
- **selftest-all --changed --base merge/integration-1212c --defer-timing** (log `probe-out/i1212d/st-changed2.log`): the compile gate passed, then 2 FAIL, both data faults, NOT fixed:
  1. `tools/harness/realism.ts`: agent command `live_census` has no row in the realism CSV.
  2. `tools/harness/interaction-sweep-report.ts`: entries in `repros.json` stand after the `sweep-*` block; move them before it. Check `gen/recloud-auto-visits-1212.mjs` afterwards, it writes at the end of the file.
  - `live-tour.ts` had no class and stopped the first run: now PURE-TRAP. TIMING checks were deferred, not run.

Next:
1. Fix the two FAILs.
2. Merge `bugfix/mutants-1212d`. At this point its agent had no commit yet, only 13 changed files in its worktree.
   Its markers for `fix-repro-check.ts` and `fixes-require.ts` were tested on the old text: record both files again after the merge, and add markers for the new `args.match` rule and its m flag.
3. Full selftest and gate, as in the section above.
