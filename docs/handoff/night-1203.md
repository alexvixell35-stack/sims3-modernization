# Night 2026-12-03 (PHT): armed chains, build window, triage rules

Armed 21:10 PHT from master `c3373913a`. All chains are `node tools/harness/chain.ts` chains, one per lane, each `--stop-on-fail` (a FAIL stops that lane only) and each `--after` the previous lane (new chain.ts option, commit `ac23d9c28`: waits until the named chain has ended, stopped or died). Chain logs: `probe-out/queue/chain-<name>.log` (stamps UTC there; PHT = UTC+8). Status: `node tools/harness/chain.ts status <name>`; heartbeat: ts3-status skill; results: `verdict.ts` / ts3-run-verdict skill.

Phase A and B chains were started with `TS3_NIGHT=1` in the environment (queue.ts stops Spotify at queue start, `queue.ts:3018`; chain.ts passes env through). night1203-m started before that (no Spotify stop on its queue). External-load check (>=10% outside CPU or clock drop = rerun as `<id>-rerun`) is on by default for timing jobs (`queue.ts:37`, `isTimingJob` `:1194`); the leak queue sets `noiseCheck:false` (correctness). Kaspersky stays on.

## Order (est minutes)

| # | chain | queue spec | est | phase |
|---|---|---|---|---|
| 1 | night1203-m | `tools/harness/queues/next-release-on-1203.json` (m1203n, 5 jobs incl. burnttilefloor) | 85 | A |
| 2 | night1203-p0 | `../s3-a1-1203:tools/harness/queues/atlas-p0-cfgprobe-1203.json` (main smoke off/probe on, 4096 + 8192 loads with SceneQuadTreeM + ConfigProbe=1) | 45-100 | A |
| 3 | night1203-rings | `../s3-atlas-a2-1203:tools/harness/queues/atlas-rings-fog-1203.json` | 30 | A |
| 4 | night1203-lotseam | `../s3-a3-atlas-1203:tools/harness/queues/atlas-lotseam-1203.json` | 24 | A |
| 5 | night1203-pond | `../s3-a3-atlas-1203:tools/harness/queues/atlas-pond-world-1203.json` | 30 | A |
| 6 | night1203-timing | `tools/harness/queues/timing-wave2-ab-1203.json` (smoke `bp-w2-bundle-ab-smoke` 10 min, then 8 x 10 min `--ab`, diag off) | 110 | B (quiet) |
| 7 | night1203-leak | `tools/harness/queues/leak-release-1203.json` (world switch x3, menu save/reload x3, IP x2, restart control; MemDiag on) | 170 | B |
| 8 | night1203-final | `tools/harness/queues/final-reverify-1203.json` (folded re-verify on the final set, all read-backs incl. kBurntTileFloor) | 110 | B |
| 9 | night1203-stream | `../s3-atlas-a2-1203:tools/harness/queues/atlas-stream-reader-1203.json` (own2 first, own0, own1) | 135 | A item, moved after B (managed-only, droppable) |
| 10 | night1203-rebase | `../s3-b2-rebase-1203:tools/harness/queues/atlas-rebase-chain-1203.json` (17 jobs P1, P2, P3, R-7, R-8, R-9 build + compare, window restore; stopQueueOnFail) | 301 | B LAST |

Phase A as listed is ~4 h, not 2 h, so Phase B timing starts around 01:00-02:00, not 23:20. The managed-only stream reader moved behind Phase B so the timing still gets quiet night hours; it and the rebase chain run into the morning (correctness runs may run in the day). If the rebase chain is still running when Rodney needs the machine: `node tools/harness/track.ts stop --after-job`, then `chain.ts stop night1203-rebase`. To fit about 2 h instead, run P1 to R-7 only (~150 min); drop the `-off` R-7 reference job first.

## Drop a lane (Lenovo claims it, or skip it)

A chain that has not started its queue yet: `node tools/harness/chain.ts stop <name>`. The next lane's `--after` sees `stopped` and goes on; no re-arm needed. A running lane: `node tools/harness/track.ts stop --after-job` first, then `chain.ts stop <name>`.

- far description store: NOT in the Steam chain (deferred, below); nothing to drop.
- stream reader: `node tools/harness/chain.ts stop night1203-stream`
- rings/fog: `node tools/harness/chain.ts stop night1203-rings`
- lot seams: `node tools/harness/chain.ts stop night1203-lotseam`
- pond world: `node tools/harness/chain.ts stop night1203-pond`
- P0 / config probe: `node tools/harness/chain.ts stop night1203-p0`
- Atlas rebase chain: `node tools/harness/chain.ts stop night1203-rebase`
- lane M, timing, leak, final: `chain.ts stop night1203-m|timing|leak|final` (s3 release lanes, not Lenovo's)

## Deferred

- **far description store** (`../s3-a1-1203:tools/harness/queues/atlas-far-desc-1203.json`, est 50-85 min, dry-run clean): needs Bin state `apex-oop-atlas`; chain.ts does not apply a queue's `binState` (only night-plan.ts does), so in a chain.ts lane it would run on the plain apex Bin without the oop plugin. Run it through night-plan (sets and restores the Bin state) when the machine is idle, or let Lenovo take it: plan `{ "night": "fardesc-1204", "cutoff": "18:00", "runs": [{ "worktree": "../s3-a1-1203", "queue": "atlas-far-desc-1203" }] }`, then `node tools/harness/night-plan.ts --check <plan>` and `--start <plan>`.
- **EA 1.69 set eam1203n** not built (needs the portable-MSVC asi flow); m1203n is Steam only.

## Sets built tonight

- s3 **m1203n** from master 51723b1a7 (#837 burnttilefloor ts3fixes + #838 agent rule), merged `ee5117299`: `ts3fixes.package.m1203n` (be674b3bb48b), `ts3agent.package.m1203n`, `ts3native.asi.m1203n` = m1203m bytes (38fb0c3caa37, version 0.36.311-m1203m), `ts3native.ini.m1203n` = m1203m bytes (7c238f17486a). All in docs/data/builds.json, `builds.ts check` OK.
- Atlas main **bb5ae7f** (fresh clone `C:\Users\<user>\IdeaProjects\boundless-atlas-1203`; the old `boundless-atlas` clone predates today's history rewrite). Main already holds the P0 fixes, both config-probe fixes, far-desc store, rings, P1-R-9 and window restore, so no branch was rebased. Built per lane worktree, pinned by sha256 (builds.json has no Atlas kind):
  - A1 `game-copy/atlas-main-a1-1203/atlas.asi` 1c823586328c, `atlas-oop.dll` 76b469295b05
  - A2 `game-copy/atlas-main-a2-1203/atlas.asi` 51c7e5333ba6, `atlas-oop.dll` 80cc284a96c0
  - A3 `game-copy/atlas-main-a3-1203/atlas.asi` fc72e0ff7934, `atlas-oop.dll` 540f0aa9c5a8
  - B2 `game-copy/atlas-rebase-1203/atlas.asi` a61ba8fb69fe
  - script half (all) `atlas.package` c3af5b8062f6 (pkg=0278d234)
  - The same commit gave different asi hashes per lane build (not reproducible bytes); each queue pins its own copy.
- Branches (pushed to dev): `feature/atlas-a1-queues-1203` 61dd0b33c, `feature/atlas-a2-queues-1203` 2f16352ce, `feature/atlas-a3-lotseam-pond-1203` 6e60a336f, `feature/atlas-rebase-chain-1203` ba60ffc34. Queue-only; merge after the chains end (no harness merges during runs), then retire the old `atlas-*-1126/1127.json` queues.

## Known risks per lane (read these before calling a FAIL ours)

- Atlas read-back regexes changed to `rings=6`, `rings start version 6`, script `rings-7`, reader `CtorRules=1 ... sr 2` / `ctor rules 1 (reader-2)`, ts3native `0.36.311-m1203m`. Several are derived from source or edited from older real log lines, not copied from a log from this build: a first-run regex miss is likely a harness fix, not a product FAIL.
- p0: the 4096 m job fails if the config probe reports source `none`; 8192 m still accepts `none`.
- pond: the z plant (0, -256) has never run; a refusal there is a finding.
- rebase: R-8 jobs expect `R-7 on: 8/8 key sites`; real logs so far say `7/7`. The AtlasStripSet strip pack was built 11-27 09:15; the strip-pack tool changed on 11-27 too, the order is unchecked. Either can fail R-8 onward.
- lane M: `burnttile_learned > 0` is not automated; read it from the repro jsonl.
- leak queue: the regexCases for the `diag: mem` and world-switch lines come from docs/191 and tools fixtures, not a real log.
- Atlas jobs run on Sunset Valley (Baseline-SV, small EA world) and our generated AtlasStrip / AtlasPondSet worlds only.

## Build window 23:00-23:20 (and between Phase B chains)

Phase A runs past 23:00, so the build window opens between lane chains instead: the next lane waits on `--after`, so stopping the chain that is waiting (not yet started) pauses the night cleanly. Log every window in this file.

1. Stop the track cleanly: `node tools/harness/track.ts stop --after-job` (ts3-track skill), check `node tools/harness/track.ts status` is idle.
2. Fold fixes into the final Steam set **m1203n2** in a worktree of master (never in the main checkout):
   - `node tools/setup/build-fixes.ts --tag m1203n2` (ts3fixes); `TS3_BUILD_DIR=<worktree>/build-m1203n2 node tools/harness/build-agent.ts` (agent); a native change: build the asi as the m1203m notes in docs/data/builds.json say, else reuse the m1203n asi/ini bytes.
   - copy into `game-copy/`, add builds.json entries (`builds.ts add`; ini/agent rows by hand as lane M did), `node tools/harness/builds.ts check`.
   - merge with `node tools/agent-merge.cjs` (stage only your paths; other agents' uncommitted registry files in the main checkout stay out).
3. Repin the queues that have not started yet (final-reverify-1203 always; timing/leak if not yet run; version read-back regexes + regexCases if the native version string changes), then `node tools/harness/queue.ts <q> --dry-run` for each: no `** MISSING / REFUSED **`.
4. Smoke (5-10 min) proving the measurement: queue.ts runs it automatically before a timing queue over ~1 h (dry-run line `measurement smoke bp-w2-bundle-ab-smoke (10 min) before 80 timing minutes`: per-arm split, heavy tools off, switch values read back). Verified in the timing queue's dry-run 21:15. For a separate smoke after a fold: `node tools/harness/queue.ts tools/harness/queues/timing-wave2-ab-1203.json --only bp-w2-bundle-ab-smoke`.
5. Resume: re-arm stopped chains with the same names, e.g. `TS3_NIGHT=1 node tools/harness/chain.ts start night1203-final --stop-on-fail --after night1203-leak tools/harness/queues/final-reverify-1203.json` (a chain name is reused once its old run ended or stopped).

## Triage rules (FAIL agents follow these)

On a lane FAIL (the chain stops that lane, the next lane goes on): hand the failed job to a ts3-fail-triage sub-agent at once; read with verdict.ts, never wait for the morning.
- **Ours** -> fix on a bugfix branch, build, repin the rest of that lane and every later lane's queue, rerun the failed job only (`queue.ts <q> --only <id>`, re-armed as its own chain `--after` the currently running one), never the whole queue.
- **EA, non-blocker** -> entry in docs/51 (inference ledger) and `docs/data/ea-later-1203.md`, continue the lane (re-arm the rest of its queue with `--only`).
- **EA, blocker** -> minimal guard behind a default-off switch (household exemption rules apply), or skip the job with a note in this file.
- **Hollow** (repro did not exercise the arm) -> forcing fix to the repro (repro-actions), rerun that job only.
- **Same cause 3x** -> park the feature until morning, note it here, continue the other lanes.
- Crash: crash triage (ts3-crash-triage) before any rerun; cancelled jobs are no data; a timing job flagged by the external-load check reruns itself at the end.
- Build windows between Phase B chains are allowed (stop track, build, smoke, resume as above), each logged here with time (PHT), set name and sha.

## Window log

- 21:10 armed chains 1-10 (night1203-m started 20:56).
