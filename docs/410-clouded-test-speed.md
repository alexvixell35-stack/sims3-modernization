# 410. Faster clouded game tests: where a job's time goes, per-world snapshots, independent jobs

2026-12-11, branch `feature/test-speed-1211` (harness only, no game run, no native or managed change). Rodney 12-11: speed up the
clouded game tests. Ledger §802.

## 0. Where a ~12-min clouded job spends its time [measured]

Source: the queue.ts job logs (`probe-out/queue/<queue>-<date>-<job>.log`) and queue jsonl start times of the 1208v chain
(`chain-clouded-worlds-1208v`, 11 queues, 12-10) and the 1208x chain (2 jobs done at the time), 21 clouded jobs with a known end.
Phases are cut at the log lines: job start -> `now start: ... serve --launch` (prelaunch: Bin and package install, script cache),
-> first `load_world` (launch to the main menu and the Mod Scripts dialog), each `load_world` step to the next step (world load),
`picker_play` (Play until live), steps before the last Play (setup), steps after it (the checks), last log line -> next job start
(quit and teardown; the last job of a queue uses the chain's queue end). 16 of 21 jobs load the world twice (game 1, `main_menu`,
then the born-clouded game).

| Phase | Median s | Mean s | Share of the mean |
|---|---|---|---|
| prelaunch (install, cache clear) | 29 | 30 | 3.8% |
| launch to main menu | 47 | 48 | 6.2% |
| first world load (game 1) | 208 | 198 | 25.4% |
| second world load (born game, 16 jobs) | 150 | 141 | 18.0% |
| Play until live (both games) | 23 | 23 | 2.9% |
| setup steps before the last Play | 5 | 7 | 0.8% |
| **the checks themselves** | **92** | 265 | **34.0%** |
| quit and teardown | 14 | 69 | 8.8% |
| total | 720 | 779 | |

So a median job is 12 min, of which ~7.6 min (63%) is getting a world loaded twice and ~1.5 min is the checks. The long-check jobs
(allon-compare 25 min, frozen-pageout-sv 21 min, timed-stone 11 min) are the mean's tail. Script: the phase split is a one-off
analysis (not kept); the numbers above are its output.

## 1. One rewind snapshot per world

A rewind snapshot (docs/270) is process memory held by `rewind-spike serve`; a new TS3W.exe has other threads, handles and heap,
so no snapshot survives a game start [inferred, ledger §802]. "One snapshot per world" is therefore a queue property: every job of
a world sits in one rewind group, the group's first job loads the world cold and snapshots it, every later job rewinds (~8 s,
docs/270 §26) and runs only its own steps. A world with no snapshot yet, or a refused or failed rewind, loads cold (fallback, as
before).

Why no clouded job rewound so far [verified: all 21 jobs above say `"start":"fresh"`]: clouded repros start at the main menu
(`save: "menu"`) and master's rewind groups need a shared save. The 12-06 branch `feature/rewind-s1s2-1206` fixed that and was
never merged; this lane carries its two commits to master:

- docs/270 §42 menu-prefix groups: a menu repro job joins a group keyed by the queue key + its repro steps up to the first hard
  `picker_play`; the group's cut is the longest shared step prefix ending after a hard Play (game 1 Play, or the born game's Play
  when every member shares it). First job: `repro.ts --steps 0:<cut>`, snapshot, `--steps <cut>:`; later jobs rewind and run
  `--steps <cut>:`. Clouded skip files (clearUserDirs) travel with the snapshot.
- docs/270 §43 two-level snapshots (`rewindAt` S1 / S2 / S2b) and `queue.ts --rerun <id> [--times N]` for triage reruns.
- Left out: the c13 / c14 queues of that branch (pinned to the 12-05 integ set; their repros are not on master).

`rewindGroupBySave: true` (docs/272 §3) reorders a queue so each key's jobs follow its first job; with the menu-prefix key that is
per world. New helper **`tools/harness/snapshot-worlds.ts`**:

    node tools/harness/snapshot-worlds.ts <queue.json> [...]          per-world plan: jobs, snapshot keys, cold loads now -> grouped
    node tools/harness/snapshot-worlds.ts <queue.json> --out <file>   write the queue with rewind auto, rewindGroupBySave, independentJobs

The plan is static (world from the save or the repro's first `load_world`, key = asi, ini, save, clearUserDirs, content and the
repro prefix); `queue.ts --dry-run` prints the real grouping. Planned over all 13 master `clouded-*-1205` queues as one list: 107
jobs, 7 worlds, cold loads 98 -> 47 [measured: static plan]. Per later job of a world the saving is ~5 min (game 1 only) to ~8 min
(born game too), minus the ~8 s rewind [inferred from §0, ledger §802]. Self-check: grouping, opt-outs (sweepRewind, `rewind:
false`, no Play), an ini mutation splits the key, flag writer.

Bin state: rewind needs a Bin whose bridge pair has rewind mode (`apex-rewind`, or `player-rewind` on the player's Apex, docs/270
§41); the 1208v chain's bridge logs already say `rewindMode = True`. Queues need `"rewind": "auto"` (the helper writes it).

## 3. independentJobs: a FAIL does not stop the rest

Queue key `independentJobs: true` (default off): no queue-level `stopQueueOnFail` default reaches the jobs (both true at queue
level is refused as a contradiction), and a reuseSession FAIL restarts instead of stopping the queue (daytime rule, docs/170).
Kept: a job's own `stopQueueOnFail` (smoke gates), the crash stops (`crashStop`), the baseline-save-changed stop and the harness
VOID stop. Inside a rewind group a FAIL in a job's own steps already lets the next job rewind (docs/270 §42). Self-checks in
queue.ts (default dropped, own gate kept, FAIL goes on, contradiction and type refused).

## 2. Dropped: no combined per-world job (Rodney 2026-12-11, taken as recommended)

A generator for one `clouded-world-all-<world>` job (catch-up, saveload, roundtrip, sweep as steps of one game) is not built. One job
per check stays; every world shares a single load through the §1 rewind grouping, so each check keeps its own verdict, ini and
failure scope.

## 4. queue.ts --dry-run reachability (`tools/harness/reach-check.ts`)

Per job and repro, static: save exists in Saves/ (ERROR), every `load_world` file resolves (installed, so its EP is installed,
staged or generated; ERROR), every step op is a `Register("op"` in `mods/ts3agent/src` or a harness / native op (ERROR; checked
against the source the package is built from, not the compressed package), and hollow risk: a check step (reflect_call,
reflect_get, native_check, list_sims ...) right after a non-soft `picker_play` with no `until` (WARN). Prints `reach: ...` lines and
`reach: N error(s)`; an ERROR exits 2, dry run only. Self-check: clean, save, world, op, harness-local op, hollow, until, step
between, soft play. [verified: master clouded-sweep-1205 dry run: 0 errors, 6 WARN, the check after each Play]

`snapshot-worlds.ts --repros <repros.json>` plans queues whose repros live on another branch.

## 1208x3 proposal (not armed)

`*-rw.json` next to the six 1208x3 queues (merge-clouded-cost-1208x3 worktree, untracked, dry-run OK): static cold loads 39 -> 37.
Only far-rh-l1 (3 -> 1) gains: every other job differs in ini (Clouded.SaveLoad, ReserveIds, KeepScriptState, ...), and a switch
change needs a new game start, so those cannot share a load. [verified: planner over the queues]

## Queues

No game run in this lane (a chain was running). Nothing queued yet: the first use is the next clouded chain written with
`snapshot-worlds.ts --out` (correctness queue: BP 10 min, switch read-back, `scriptErrorsMax: 0`, household check as each job's
repro already has). The rewind smoke repros `rewind-s1-smoke-sv` / `rewind-s2-smoke-sv` (from the 12-06 branch) belong at the
head of that chain with `stopQueueOnFail` (a job-level gate, allowed with independentJobs).
