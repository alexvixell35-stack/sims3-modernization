# Handoff: far-clouding-1208y-1211 (2026-12-11, lane finished)

Branch `feature/far-clouding-1208y-1211` (pushed to dev). Brief: docs/410 far-stack-reuse §4.2, §4.3, §6 S1/S2, §8 Q1
(dev `docs/far-clouding-merge-1210` @2109d329a).

## Done
- S1 gate truth + S2 save keep code, selftests (45e4aa05c); docs/51 §803, registry 6247-6248, version 0.36.341-cc1208y (de09ce2a5).
- Merged feature/test-speed-1211 (6b5cb144f) for per-world rewind, independentJobs and the dry-run reachability check.
- Build set clouded-cost-1208y registered (asi bc135a682d63, ts3fixes 29640450e359, ini 52f88ee22bfb, agent 85e52a0ec741),
  `builds.ts check` OK for all four.
- repros.json: far-state regexes patched in place for the new `on=True gate=open save-keep=.. kept=..` line; four new repros
  (clouded-desimfar-save/-quitsave/-travel/-oldsave-bp) before the sweep-* block; `unloaddesimfarsave` in the agent patch names list.
- Queues dry-run OK (reach: 0 errors, read-back 0.36.341-cc1208y): clouded-far-gate-1208y (3), clouded-desim-save-1208y (2),
  far-rh-l1-1210-1208y (3), clouded-careers-settle-1208y (5), clouded-savematrix-1208y (6). The inherited kCloudedHouseboats
  logForbid was dropped (houseboats ON in every set since 12-10).
- Chain `probe-out/queue/backlog/25-clouded-1208y.sh` (main checkout, gitignored) armed: waits for a fresh chain clouded-1208x3 END,
  then for no chain or game job. No sidecar: the repo has no idle-watchdog backlog format.

## For the merger
- docs/410 number clash: docs/410-clouded-test-speed.md (on this branch) and docs/410 far-stack-reuse (dev branch
  docs/far-clouding-merge-1210). Renumber one and fix the index line, PLAN line and docs/51 §803 references.
- tools/harness/queue.ts, queue-rewind.ts and reach-check.ts changes came in with the test-speed merge: merge between game runs.
