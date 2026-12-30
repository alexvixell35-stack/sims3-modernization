# Handoff merge/clouded-cost-1208x3 (2026-12-11, stopped at the 180k context cap)

Done (worktree .claude/worktrees/merge-clouded-cost-1208x3):
- Lenovo fold cherry-picks: 3cede7f96 China CslStage (docs/370 §206), 4fca656ec hbdock KeepPose (§207), 1a8a5f4cb + e1869c6c9 sweep repro fixes.
  Not taken: f26c5e6a5 France ClKeptOf and 3fb0a474c TB/OL keep-row originals, superseded by Steam 9d03311d1 (keep identity).
- Native 0.36.340-cc1208x3; set clouded-cost-1208x3 built at low priority, 4 rows registered, builds.ts check OK x4; native selftest ok.
- Queues (repin.ts 6 OK): clouded-sweep-allworlds-1208x3 (11 Steam-half sweeps), clouded-smoke-ea-half-1208x3 (12 smokes, new repros
  clouded-smoke-<world>), and the 4 x2 queues as -1208x3. All 23 world files exist on the Steam install (EP1-EP11, InstalledWorlds).
- Chain probe-out/queue/backlog/20-clouded-1208x3.sh written (NOT started); chain-clouded-1208x2.sh renamed .superseded.

Open:
- selftest-all (full, locked, low priority) was still running at the stop: log
  C:/Users/user/AppData/Local/Temp/claude/s/232753893578/scratchpad/selftest-all-x3.log. Read its counts; on a FAIL fix before the chain starts.
- Dry-run each of the 6 queues explicitly (`node tools/harness/queue.ts tools/harness/queues/<q>.json --dry-run`); repin.ts ran the same parse checks.
