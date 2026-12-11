# Handoff: test-speed-1211 (2026-12-11)

Branch `feature/test-speed-1211`, docs/410. Done and committed: §0 time split, part 1 (docs/270 §42-§43 carried from
`feature/rewind-s1s2-1206`, `tools/harness/snapshot-worlds.ts`), part 3 (`independentJobs`). Harness only; merge between runs.

Left (agent stopped at the context cap):
- Part 2: generator for `clouded-world-all-<world>` (23 worlds) from the per-check repros. Master has `clouded-sweep-<w>` for all
  23 worlds but catch-up / saveload / roundtrip only for SV/BP (`clouded-catchup-sv`, `recloud-sv`, `clouded-savecomplete-sv`);
  the merge line (`merge/clouded-cost-1208x`) adds `clouded-saveload-sv/bp/rv`. The checks differ in game structure (saveload is
  game 1 with save/reload, recloud needs no hold, sweep holds and pages everything), so a plain step concatenation is unsafe.
  Proposed: per check, steps after the shared prefix (`groupCut` / `snapCut`), each check marked `"check": "<name>"` and soft,
  order catch-up -> saveload -> roundtrip -> sweep (sweep last: it pages every lot and may reload); repro.ts prints
  `check <name>: PASS|FAIL` lines; verdict.ts lists them. Better alternative: one job per check in one rewind group per world
  (part 1 already gives one load per world) — ask Rodney which.
- Part 4: queue.ts --dry-run reachability (world key resolves, EP installed, save/snapshot exists, agent ops exist in the built
  ts3agent, hollow-risk: a check right after play without an until-wait).
- Push to dev was asked; check `git log dev/feature/test-speed-1211`.
