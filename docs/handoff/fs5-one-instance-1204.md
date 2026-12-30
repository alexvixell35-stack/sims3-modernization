# FS-5 handoff: one-instance guard

### FS-5 One-instance guard per SimDescription (2026-12-04 UTC, sub-agent)
- State: built, self-tests PASS, queue written + dry-run; NOT RUN in game
- Goal (docs/340 §6.3 row FS-5, docs/324 §5.5, docs/355 §4 line 1): no description is ever built twice; a build during a running build gets that build's Sim; the far queue never starts a build beside one in progress (a deferred age-up's own instantiate goes first) and never builds a household Sim
- Changed: `mods/ts3fixes/src/FarInst.cs` (hook, queue entry `FarSimBuild`, repro checks), `FarInstCore.cs` (decision + table), `Fixes.cs` (apply call, counter line), `CheckLiveMap.cs` (generated), `mods/ts3agent/.../PatchHandlers.cs` (switch name), `tools/selftest/farinst/`, `tools/harness/repros.json` (2 repros), `tools/harness/queues/fs5-one-instance-1204.json`, `docs/registry.md` (row 5150-5157), `docs/data/swap-stack-audit.csv` (one row)
- Branch: `feature/fs5-one-instance-1204` (on main c72e8c62)
- Build: ts3fixes + ts3agent from this branch in `game-copy/fs5-1204/` with the far1129 native (0.36.308-m395)
- Switch: `farsimoneinst`, default off; no hh switch (household, selected and unknown-scope descriptions always keep EA's path; HouseholdToo is not read)
- Counters: 5150-5157 (block 5150-5159 assigned centrally; 5158-5159 spare), meanings in `FarInst.cs` and docs/registry.md
- Tests: `node tools/selftest/farinst/run.ts` (two concurrent requests = one build, wait returns the first Sim, age-up first then queue = no build, failed build back to none, household exempt / refused, off, re-entry, wait cap, leak churn)
- Repros: `farsim-dup-build`, `farsim-ageup-build` (2 rounds off/on each; ageupdupinst held off so the off arm shows EA's #553 exception)
- Facts found:
  - Every Instantiate overload, `InstantiateOffScreen` and `Sim.Placeholder.Rematerialize` end in `SimDescription.Instantiate(Vector3, ResourceKey, bool, bool)` [verified, decompiled]
  - Its only yield before `CreatedSim` is set is `AgingState.PreInstantiateSim` (deferred age-up) [verified, decompiled]; the race window of #553
- Not covered: Sim objects built without `SimDescription.Instantiate` (docs/612 §1); dispose side = `simdisposelink` (docs/612 §3); NRaas-specific hooks (FS-14)
- 4x / streamed world: one row per build in progress, no world-size constant
- Next: run the queue (gate: 2 repros PASS); FS-6 builds the ownership table on top; FS-11 calls `FarSimBuild`
