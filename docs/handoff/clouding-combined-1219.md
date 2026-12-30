# Clouding branches combined (2026-12-19)

Branch `test/clouding-combined-1219`, from `dev/merge/rc1219d-prep-1219` @1990709c5. State: everything merged, built for EA 1.69, both queues pinned, dry runs clean, not run in game. Selftest and gate results belong to the branch head and are not in this file (the gate needs a fixed head): see `probe-out/selftest/<sha>.json`, `probe-out/gate/test__clouding-combined-1219.json` and the logs `combined-selftest.log` and `combined-gate.log` in `C:/ts3wt/_selftest-logs`.

## Taken

| branch | sha |
|---|---|
| `bugfix/agent-package-pin-1219` | 2b31186b3, then 18c1d73f6 |
| `bugfix/clouding-recloud-slot-1219` | 0aad4a43f, then 7c7d89971 |
| `bugfix/clouding-gap-rerun-1219` | fa0acbd6a |
| `test/clouding-gap-repros-1219` | 53f26b56a, then d91341a7f |
| `test/clouding-gap-forced-1219` | 6cab01acf, then 3c3702253 |
| `test/clouding-gap-faraway-1219` | cea44a486 |
| `bugfix/combined-old-queues-1219` | ca823ef7a |

Conflicts were text only: PLAN.md (both entries kept) and `clouding-gap-forced-1219.md` twice (sections of both sides kept).

Source against what the branches built: `mods/ts3fixes` equals 3a1763cf7 (source of the lane package `clouding-recloud-slot-1219-ea169`), `mods/ts3agent` equals dab76c7bc (source of `situationclear-1219-ea169`). No native source change against the base.

New here, beyond the merges: the queue, and repro `clouded-epvenue-recloud-slot-sv` (the design from `clouding-recloud-slot-1219.md`: steps of the `-run-sv` repro plus read-backs of counters 6272, 9580, 6273). It has never run.

## Build (from 095013f7d, set `clouding-combined-1219-ea169`)

| file in `game-copy` | sha256 |
|---|---|
| `ts3fixes.package.clouding-combined-1219-ea169` | `960e2c40413367d3c1d47851b976944d392c93a8107b28156fdb4819b8ab74e0` |
| `ts3agent.package.clouding-combined-1219-ea169` | `c5d049a14f8698b3dcdb5077686cc4ac50354437b2250dcd6278729f1d3c2ac9` (same bytes as `situationclear-1219-ea169`) |

asi and ini stay `rc1219d-fold-1219-ea169`: `native/` is equal to 849ea55a7, the commit of that asi, and both file hashes match builds.json. Read back from the packages: `situation_clear` in the agent, `JobAnswers`, `kRcAnsKept` and `GiveBack` in ts3fixes; the rc1219d packages have none of these. References resolve against the EA 1.69 assemblies (0 unresolved).

The last merges (7c7d89971, d91341a7f) changed no file under `mods/` or `native/`: `git diff 095013f7d HEAD -- mods native` is empty, so the packages stay valid.

## Queue order

Edition EA 1.69. Run one after the other, in this order:

| # | queue | jobs | time |
|---|---|---|---|
| 1 | `tools/harness/queues/clouding-gap-combined-1219.json` | 7 | time limits add up to 368 min; not measured, no estimate |
| 2 | `tools/harness/queues/save-matrix-recloud-slot-1219-ea.json` | 6 | about 3 to 3.5 h (estimate in its notes); time limits add up to 409 min |

Start, from this worktree, with no game and no other queue running:

```
cd C:/ts3wt/clouding-combined-1219
TS3_PROPAGATE=0 node tools/harness/chain.ts start clouding-combined-1219 tools/harness/queues/clouding-gap-combined-1219.json tools/harness/queues/save-matrix-recloud-slot-1219-ea.json
```

Both name `gateBranch` `test/clouding-combined-1219` and have no `gateWaived`: `queue.ts` refuses to start (exit 2) without a gate pass that covers the pinned files.

`TS3_PROPAGATE=0` keeps chain.ts from touching the pins.

The save matrix uses the same four pins as the first queue and now reads back `^ts3native 0\.36\.370-rc1219n ` in every job.

Wait added after Play: in 5 steps of 4 repros (`clouded-destroy-gate-run-sv`, `cloudedownedhold-check` twice, `clouded-festival-sv`, `clouded-savecomplete-sv`) the `status` check ran directly after `picker_play`. A bp-saveload job on 12-10 read `marks 0` one second after Play, so the reach warning is right. Each step now polls the same answer every 3 s for at most 90 s. `mustMatch` is unchanged and a timeout is still a FAIL.

Known limit of `cloudedownedhold-check` step 9: counter 6003 (`marks`) only grows within a session, so after game 1 it does not prove that game 2 is a born game. Steps 11 and 12 carry the result.

## Queue 1 in detail

`tools/harness/queues/clouding-gap-combined-1219.json`, sum of time limits 368 min (limits, not expected time). It replaces `clouding-gap-lenovo-1219`, `-lenovo-rerun1`, `-lenovo-rerun2` and `clouding-gap-faraway-1219`; do not run those too.

| job | repro | taken from |
|---|---|---|
| gap2-destroy-gate | clouded-destroy-gate-run-sv | rerun1 |
| gap2-owned-hold | cloudedownedhold-check | rerun1 |
| gap2-epvenue | clouded-epvenue-recloud-slot-sv | lenovo, repro replaced, only `unknown` world-builder data forbidden |
| gap2-festival | clouded-festival-sv | rerun2 |
| gap2-festival-vanilla | clouded-festival-vanilla-sv (control, `Clouded.Born=0`) | rerun2 |
| gap2-claims-tied | far-claims-tied-sv | rerun2 |
| gap2-far-away | far-away-sv | faraway (`faraway-forced`) |

Other logRequire and logForbid lines are unchanged. The version regex stays, because the asi stays.

gap2-epvenue result lines, read in `EvrStep` (CloudedBorn.cs) and `SaveAllCore.After`: a `(retry)` answer within the 60 s limit queues the lot again and returns before the log line. So a correct run prints exactly one `ep-venue recloud lot=... out` line, however many retries it took, and the "at most one line" rule stays. Giving up prints one `stays in: ...` line instead. That already failed for Central Park (required `out` line missing); the new forbid `ep-venue recloud lot=0x[0-9A-F]{16} stays in: ` (0 allowed) names the reason and covers any other venue lot.

## Old queues that blocked the gate (solved)

The trial gate on a9271e3d4 failed on `build+queues` because 11 older queues that use a changed repro failed their own dry run. `bugfix/combined-old-queues-1219` (ca823ef7a) is merged: the finished or replaced queues are in `tools/harness/queues/archive/`, the others are repinned (list in `combined-old-queues-1219.md`). After that merge both queues above dry-run with exit 0, and `git diff 095013f7d HEAD -- mods native` is still empty, so the packages stay valid.

## Next steps

1. With a gate pass: run the two queues as above. A fresh agent does this.
2. On a HOLLOW festival job: read "The festival party" in `clouding-gap-repros-1219.md`.
3. Remove the worktree only with `tools/worktree-clean.ts` (it has a `game-copy` junction).

## Checks done

Self-checks passed: recloud-free, agent-pin, builds, reach-check, agent-merge, farawayhomes, realism (after the 3c3702253 merge). Changed JSON parses, no conflict markers, all entries of the branches present in repros.json. The personal path scan found only the `someone` placeholders in regexCases. No added file is a binary or package. The C# diff was not read line by line for copied code here. `registry.ts check` lists 5 problems, the same as in the re-cloud slot handoff; none names 9580.

After the build: selftests situationclear (69 checks) and cloudinggates (173/173 core and 24/24 shape mutants killed) pass on this tree. Preflight and dry run: 0 fail in all 7 jobs. Warnings left: festival 6, claims-tied 3, far-away 1 (patterns the checker cannot match to a whole format). No reach warnings. Save matrix queue: 0 fail, 0 warnings in all 6 jobs.

The 5 `registry.ts check` problems do not come from this branch: its diff against the base adds no line with those slots or reservations. Not changed here.

Not run: native selftest on its own, game.
