# Handoff: far-Sim lanes merged into feature/far-sim-1212d (2026-12-13, EA laptop)

Worktree `.claude/worktrees/far-sim-1212d` (has a `game-copy` junction: remove only the link, never force-remove). Nothing was run in the game.
Markers: [run] = command run here and read, [code] = read in the source, [inferred].

## Merged (in this order, all pushed to dev)
1. `bugfix/far-mustfix-1212` 1f717e51c: clean.
2. `bugfix/far-household-1212` 4acd546bf: 3 conflicts.
   - `FarSimT4.cs` approach wake: F4's one-per-real-second gate (`near`) kept, with far-review M2's own-spot-first argument
     (`Ft4OwnFirst(live, id, at)`); the `unloaddesim` pin follows the merged line; `farsimsearch/run.ts` keeps both pin blocks.
   - Line endings [run]: every file the lane touched is LF in the index. `Fixes.cs` has mixed endings since the base a51a05941.
3. `bugfix/far-testfix-1212` ca60c271d: clean. 4. `bugfix/far-newrepros-1212` 53738ecdb: clean.
5. `merge/integration-1212d` c17c7fbcd: 7 files.
   - PLAN.md, docs/registry.md: `agent-merge.cjs`, both sides.
   - docs/51: both sides had a section 847. The device listener lock keeps 847 (native code and builds.json name it); the far-Sim
     `-on` set is now **848** (I-848-1..4), references follow.
   - repros.json rows `farsim-search-clouded`, `far-smoke-cloud-bp`: merged per key; the lanes' steps stay, repro-regex-1212d's
     repaired far state read-back replaces the old one.
   - far-smoke draft, event-crowds, liveness-visible, -more: the lanes' side (placeholder pins, far switch read-back notes).
`agent-merge.cjs finish` ran for the four lane branches (exit 0, their worktrees are gone).
NOT merged: `bugfix/desim-dead-refs-fix-1213` (second step).

## Changes made here
- **`kFarSimNraas=False` wins over `farfirst`** [code, selftest]: the switch is now `Instantiator.kFarSimNraas && ShortcutOn("farfirst")`
  and the tuning's default is True (XML line in build-fixes.ts too). Default package: off (farfirst is off). `-on` set: on.
  A package with `kFarSimNraas=False`: shims off, everything else of the set unchanged. The tuning alone no longer turns the
  switch on (the agent's `patches` still can). `compat-scan.ts switchDefaults` reads `a && b` (self-check case), `faron` has
  the cases, `far-on.json` lists `kFarSimNraas` under `tunablesOn`.
- `tools/selftest/farrepro/run.ts` classed PURE (unlisted checks stop the whole run since 1212d).
- repros.json: 30 rows the lanes appended after the `sweep-*` block moved in front of it (`interaction-sweep-report.ts`
  wants the block last). No row changed. The next lane that appends at the end breaks it again.
- `offload-override-scan.ts`: its self-check reads `game-copy/analysis/callgraph/index.json`, which this laptop does not
  have [run: ENOENT]. The local-only `needs` entry in selftest-all.ts now names that file, so the check is skipped here and runs on Alienware.
- Version line **0.36.360-int1212d** (354-359 left free for merge/integration-1212d). Expect a one-line conflict there.

## Selftests [run]
- 1212d cleared the base FAILs: `builds.ts`, `swap-stack-audit.ts`, `cloudedsliced`, `hook-sites.ts --check` all PASS.
- `selftest-all.ts` (run 2, before the last fixes): 560 PASS, 2 FAIL (the two fixed above, both PASS alone afterwards), 2 SKIP
  (no call graph index), 70 TIMING deferred (lane run). The stamp was VOID (files changed during the run).
- Native selftest (`ea-build.bat`): ok. Compile: ts3native EA ok; ts3fixes against EA 1.69 and against Steam 1.67 ok; ts3agent EA ok.
- NOT done: `--timing` (so `farsimshells` and `cloudinggates` were not run after the merge),
  run-mutants.ts for the changed files (`compat-scan.ts`, `selftest-all.ts` have markers).

## Gate on f913e2c82 [run 2026-12-13, after this file's first version]
- `node tools/selftest-all.ts` on the head: **561 PASS, 0 FAIL, 3 SKIP**, 70 TIMING deferred, stamp written (lane stamp).
- `gate-check.ts --branch feature/far-sim-1212d --base dev/merge/integration-1212d`: **GATE FAIL** (rc 2), so no EA copy can start yet:
  1. mutation: no record for the current version of 10 files: `mods/ts3fixes/src/EventCrowdCore.cs`, `mods/ts3fixes/src/FarReproCore.cs`, `mods/ts3fixes/src/FarSimT4Core.cs`, `mods/ts3fixes/src/UnloadDesimCore.cs`, `tools/compat-scan.ts`, `tools/harness/npc-ledger.ts`, `tools/selftest-all.ts`, `tools/setup/build-fixes.ts`, `tools/setup/tuning-defaults.ts`, `tools/static/check-live-map.ts`.
     Run `node tools/harness/run-mutants.ts <file>` for each, one at a time on this machine (C# cores need `--check "node tools/selftest/<name>/run.ts"`).
  2. docs: `docs/data/fix-ledger.jsonl` not touched by the far lanes (add their rows).
  3. build+queues: the Steam originals name `*.integration-1212d` files this laptop does not have. Expected here; the check has to run on Alienware or the originals need the Steam set.
  4. test-audit: the diff touches the save path (`DesimSave.cs`) and no `saveMatrix` job pins a build of this branch. A save matrix is blocked by the empty-lot save bug anyway.
- WARN "side" on the merge 33ec7ef63 (7 files equal the integration side): checked for live-tour.ts, repro.ts, reach-check.ts, fix-ledger.jsonl and the smoke queue: every lane commit on them is already an ancestor of integration, nothing was dropped [run].
- To run the no-save jobs before the gate passes, Rodney has to give a `gateWaived` reason for the queue; no agent may set it.

## Build set `far-sim-1213-ea169` (built from 39813cf39, registered, `builds.ts check` ok for each, lineage far-sim-ea169)
| File in game-copy | sha256 |
|---|---|
| ts3native.asi.far-sim-1213-ea169 (0.36.360-int1212d) | c1e1328f0b80326365ff7bb89eb49968af30b82887124e243e9c348b2613afc0 |
| ts3native.ini.far-sim-1213-ea169 | 84bb98e6ac7e062eb80d1ff4137cdb7df4ec1894e6eb5d4bb6e9a61db5bfc2b0 |
| ts3fixes.package.far-sim-1213-ea169 | 01dea663ca02e09321d5bb1c0f90222e5f173407b742071e38311bd27db2988a |
| ts3fixes.package.far-sim-1213-ea169-on (far-on.json, `faron --package` ok) | 83f7d7139679fd5d3ca7455d3633c548ed6dec88ab0542f88602f8464d81c7a5 |
| ts3fixes.package.far-sim-1213-ea169-main (on without kEventCrowd, plus kCloudedRecloudHomes) | 987f334913a739ed63eb481c646ddf6e61cf2502717246e99b33c0a671ebd6c9 |
| ts3fixes.package.far-sim-1213-ea169-main-eventcrowd (main plus kEventCrowd) | 8b79f35f127f21cdb219aafc55392549bed4275a7996ad42ee9ad99fb1c01435 |
| ts3fixes.package.far-sim-1213-ea169-homeskeep (on plus kCloudedHomesKeepOccupied) | 456ca4b92ae7e2fad071cc6e7bb9e0a00792095640724d40f5e9af5b307808d6 |
| ts3agent.package.far-sim-1213-ea169 | 06ab82f1a117775067529ffc34a79d9fb6d5e9b3347f5ad5d8baabcb7f223ce5 |
The `main`, `main-eventcrowd` and `homeskeep` tunings are my reading of the queue notes [inferred]; check them before a liveness verdict.
The files are only on this laptop (game-copy is not in git).

## Queues: EA copies `tools/harness/queues/<name>-far-sim-1213-ea169.json` (originals keep the Steam pins / placeholders)
`gateBranch` of every copy is `feature/far-sim-1212d`: a real run refuses until `gate-check.ts` passed on the head (not done).
Dry run with `TS3_LAUNCH=ea TS3_EXE=Sims3Launcher.exe node tools/harness/queue.ts <file> --dry-run` [run]:
| Queue | Dry run | Preflight |
|---|---|---|
| far-smoke-1212 (rewind off in the copy: no rewind-spike.exe in this worktree) | rc 0 | ok |
| liveness-visible-1212-smoke | rc 0 | ok |
| far-search-1212 | rc 0 | ok, 1 WARN (search budget) |
| event-crowds-1212 | rc 0 | ok, 1 WARN (`liveness hour:` only through a value) |
| liveness-visible-1212 | rc 0 | ok, 2 WARN (same) |
| liveness-visible-1212-more | rc 0 | ok, 4 WARN (same) |
| desim-return-1212 | rc 0 | **FAIL**, all 4 jobs: `^ts3fixes: livecensus hour: days ...` matches no format in the pinned build |
| far-newrepros-1212 | rc 0 | **FAIL**, all 8 jobs: every `far repro check: as expected: ...` rule matches no format in the pinned build |
Cause of the two FAILs, not settled: both lines are joined at run time (`LcLog(sLc.Line(why, days) ...)` in LiveCensus.cs,
`DiagLine("far repro check: " + r)` in FarReproChecks.cs [code]), and the preflight finds too few of the rule's words in the
package's strings. The lanes never saw this check because their pins were placeholders. Next: `PREFLIGHT_DEBUG=1` on the
dry run prints the missing pieces per rule; then either the rule's wording is wrong (fix the rule) or the checker cannot see
strings built from many small pieces (then the rules need a form it can check). Do not waive it unread.
`liveness-release-gate-1212` (draft): repro `world-liveness-sv` is still not in repros.json after c17c7fbcd.

## Jobs that save, reload or travel (blocked while the empty-lot save bug is open; 1212d holds the save guard, not proven in game)
`save_game` + `load_save`: far-smoke `bp-far-smoke-cloud`, `bp-far-smoke-only`; desim-return `sv-desim-return`,
`sv-desim-return-homeskeep`, `sv-desim-return-far`. No job travels. `switch_household` (no save): `sv-far-switch-household`, `sv-far-switch-race`.
No save, by the repro steps [run: step list]: lvv-smoke-bp-van (10 min), ev-smoke (8), bp-far-search (12), bp-far-search-clouded (20),
ev-van (20), ev-on (20), the liveness-visible arms, sv-desim-return-ctl (23), and the far-newrepros jobs (preflight FAIL first).

## Next commands (worktree root)
```
node tools/selftest-all.ts                       # full run on the head, nothing edited meanwhile; then --timing when the machine is free
node tools/harness/run-mutants.ts tools/compat-scan.ts ; node tools/harness/run-mutants.ts tools/selftest-all.ts   # one at a time per machine
node tools/harness/gate-check.ts --branch feature/far-sim-1212d --base dev/merge/integration-1212d
# first far jobs without a save, shortest first (about 70 min), from the main checkout:
cd C:\Users\user\IdeaProjects\sims-3-modernization
TS3_LAUNCH=ea TS3_EXE=Sims3Launcher.exe node tools/harness/chain.ts start far-1213-ea --stop-on-fail \
  ".claude/worktrees/far-sim-1212d:tools/harness/queues/liveness-visible-1212-smoke-far-sim-1213-ea169.json" \
  ".claude/worktrees/far-sim-1212d:tools/harness/queues/event-crowds-1212-far-sim-1213-ea169.json?--only=ev-smoke" \
  ".claude/worktrees/far-sim-1212d:tools/harness/queues/far-search-1212-far-sim-1213-ea169.json" \
  ".claude/worktrees/far-sim-1212d:tools/harness/queues/event-crowds-1212-far-sim-1213-ea169.json?--only=ev-van,ev-on"
```
The chain command was not started and not tried; it needs the gate pass first (or a `gateWaived` reason from Rodney).
