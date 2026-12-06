# Handoff: gap audit C (clouded + re-cloud), 2026-12-05

Branch `gaps/c-audit-1205` (from `gaps/clouded-1205`), worktree `.claude/worktrees/gaps-c-1205`. Table: docs/370 §38.
Build `ts3fixes.clouded-gapc-1205` registered (G1 re-key, G9 household move-in drop, G10 household-born log), not armed,
no queue written yet.

Unfinished, in order:
1. Queue: repin `clouded-bp-rerun9-1205` / `clouded-p2-rerun21-1205` to gapc (forbid `household-born`, `wbdkept=[1-9]`).
2. G4: read `0xB1E2B0` and the node+0x15/+0x18 fields; if confirmed, destroy layer Stairs no record names (excess over the
   mark's Stairs count), selftest + mutation. Wait for rerun9 ip `unpaired` first.
3. Re-cloud fixes on `feature/recloud-1204` (own branch from it): R4 occupied fact in both rule arrays; R5 saving flag in
   `RcStep`, `TryGetValue` in the save page-in, never prune a manifest holding a `CL_PAGED` row; R2 statics once per world;
   R3 epoch passed to the task. Then rebuild rc1i and repin `recloud-rc1h-1204`.
4. G3 / G12 runtime lines if wanted: stairs use on a paged-in lot; GoHome routefail houseboat facts.
5. G5: merge gaps A's catalogue result into §38 when it lands.
