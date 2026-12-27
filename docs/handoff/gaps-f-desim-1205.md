# Handoff: gap F, Sim-blocked unload stub (2026-12-05)

Branch `gaps/f-desim-stub-1205` (on `gaps/e-classifier-1205` fc55899ab), worktree `.claude/worktrees/gaps-f-1205`. Design and
gap table: docs/370 §42 (§42.1 table, §42.2 closure). Build `ts3fixes.clouded-gapf2-1205`, queue `clouded-desim-gapf2-1205`
(supersedes `clouded-desim-gapf-1205`; dry-run clean, NOT ARMED).

## Done (gapf2)
- D2 / D13: bed owners released (EA `RelinquishOwnership`), resident inventory to the family inventory and back on re-instantiation.
- D4: base `SimDescription.Instantiate(Vector3, ResourceKey, bool, bool)` hooked (page-in by point; EA `SendSimHome` path).
- D7: odd Sims keep the area; babies / toddlers fade without Go Here. R8: EA pattern (`RoleManagerTask` -> `MakeSimGoHome`).
- Area held until each touched Sim is destroyed (EA fade = one sim-minute alarm) or has left the lot.
- D10: branch `gaps/f2-recloud-desim-1205` (worktree `.claude/worktrees/gaps-f2-1205`, off `feature/recloud-1204`): module
  cherry-picked (3-way apply of 66299ffd5 code files, conflicts resolved), then the gapf2 module copied over; `RcFacts` sets
  `DesimClear`, `RecloudDecide` lifts the NPC-home rules, `RecloudOut` calls `ClearArea`. Build `ts3fixes.recloud-rc1j-1204`,
  queue `recloud-rc1j-1204` (NOT ARMED).
- D11: docs/372 §7 pointer committed on `feature/street-cloud-1204` (054fbcf10).

## Open
1. Rodney arms `clouded-desim-gapf2-1205` and `recloud-rc1j-1204`.
2. Merger: `UnloadDesim.cs` / `UnloadDesimCore.cs` are identical on both branches; `CbDiag` is defined on both (same line).
3. docs/51 I-660-31..33 need runtime (soft steps `desimstate`, re-cloud refusal reasons).

## Notes
- `IsPlayerSim` (not `HouseholdExempt`): de-instantiation is a fake/teleport class change, `HouseholdToo` never lifts it.
- selftest: `tools/selftest/unloaddesim/run.ts` (+ `--mutate`); D10 cases + mutation in `tools/selftest/cloudedcensus/run.ts` (f2 branch).
