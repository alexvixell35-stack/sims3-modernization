# Handoff: clouded world / calendar mutations, lane A (2026-12-09, round 2)

Branch `feature/clouded-mutation-catchup-seasons-1209` rebased on dev `merge/clouded-cost-1208` @ `736211c29`. Study + table:
`docs/clouded-mutations-seasons.md`; design and switches: docs/370 §161; ledger docs/51 §952; counters 6090-6099. Nothing run.

All 18 sites covered or self-healing. Open: run `clouded-seasonmut-gate-1209` (M18 exactness gate; chain it after the merger repins
asi / ini / agent to the merged set and builds the EA 1.69 kit `ts3fixes.package.seasonmut-1209-gate-ea169` with EA refs), then
`clouded-seasonmut-catchup-1209` when catch-up is back in focus. By hand after the gate: ensure-delta equal across the fix and vanilla
arms (different vacant homes may be picked; compare per lot class). Inferred mappings to confirm: I-732-3 (objects visible right after
the sync page-in), I-732-7, I-732-9, I-732-10, I-732-11.
