# repro-fixes-1212 (one gate for all rerun queues)

Branch `merge/repro-fixes-1212`, worktree `.claude/worktrees/repro-fixes-1212`, from `bugfix/wait-progress-trial-1212` (e510dcac6). Merged in:
rabbithole-repro, tpgate-unloading-retry, hb-desimsave-repro (all -1212). repros.json conflicted each time; merged by repro and step, fixed steps
kept, guards put on them. NOT RUN: no game job, selftest, mutant, audit, dry run or gate. Only checked: repros.json and the new queue parse, the
regexCases of the changed repros hold, the pins of the new queue exist.

## Second fault list
- careers-settle-saveload-bp: only step 26 (load 2) accepts "0 of 0". Load 1 stays strict: saveload-hh, -pageone and -roundtrip each need a deferred lot.
- careers-settle-sv, careers-park-all-sv and their fold-g1 copies: rhactive polled up to 60 s in both places. [verified: 1208z log "lots 0 out 0"]
  The second poll (PrivateEye) can be met by the fire station's row until the next scan, as before.
- sv-careers-settle-whole failed on something else: `recloud refused ...: a Sim refers to the lot`. The step now retries on that (90 s).
- ip-clouded-hbdock step 26: covered by the hb-desimsave branch (feed off around every RecloudPending and CloudedBornLeft wait).
- sv-saveload: vacate_home added as in -bp. 0 deferred lots stays a FAIL. bp-saveload already had it; no repro change, cause of its missing defer list on
  1208x NOT found (no log read). A FAIL there may be a product fault.
- alarmcarry: the answer said `B13PtHook.EvaluatePlantGrowth:8`, our own patched class. Both class names are accepted, a count of 0 fails.
- `$`-anchored answers: script over 94 strings in the 121 repros of the 08z / 1211 / 1212 queues against mods/ts3fixes/src; hits read by hand for
  the ids, farrhl1, nraas, npc-digest and houseboat answers: none has a later field. Not covered: native and ts3agent answers, fields added by a helper.

## Queues, in this order (minutes = estimates, not measured)
| # | Queue | Jobs | Min | For the 12-17 decision |
|---|---|---|---|---|
| 1 | clouded-repro-fixes-rerun1-1212 | sv-saveload, bp-saveload, bp-careers-settle-saveload, sv-careers-settle-whole, -keep, alarmcarry | 150-200 | yes: first three |
| 2 | desimsave-fix-rerun1-1212 | 8 | 120-200 | yes |
| 3 | clouded-far-gate-1208z-rerun2-1212 | 2 | 30-50 | yes: page-out and teleport gate |
| 4 | clouded-rabbithole-1211-rerun1-1212 | 2 | 90-120 | page-out of rabbit-hole lots |
| 5 | clouded-hbdock-live-rerun2-1212 | 1 | 40-60 | Isla Paradiso only |
| 6 | clouded-hbsail-live-rerun1-1212 | 2, after 5 | 60-100 | Isla Paradiso only |

Queue 1 pins: the saveload jobs integration-1212b, careers 1208z, alarmcarry 1208z-fix-1212. Decide before the start whether to repin the last four to
the release build. bp-saveload is a copy of the sv job's checks: compare its logRequire with Bridgeport in the dry run. 11 logRequire / logForbid strings
of the careers jobs have no regexCases (nor had their source queue).

## Open, one at a time, after the hold "landing harness batch" is gone (`node tools/harness/track.ts status`)
1. Light: dry run and `test-audit.ts <queue> --at start` of the six queues at low priority; fix what they report (wait-progress, regex cases).
2. Mutants of the trial branch: other agent (docs/handoff/wait-progress-1212.md, round 7). If it commits on the trial branch, merge it here first.
   This branch changes no harness .ts file; CloudedRabbitHoleLive.cs comes from the rabbithole branch with its own build.
3. Full run: `node tools/selftest-all.ts`, on the final tip.
4. `node tools/harness/gate-check.ts --branch merge/repro-fixes-1212 --base f56c6e98e`, then start the queues. Any later commit needs a new gate.
Integration moved past bd5323e43 with the landing? Merge it here before 3.
