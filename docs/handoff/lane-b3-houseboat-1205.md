# Lane B3 houseboat unit re-cloud (2026-12-05): handoff

Branch `gaps/lane-b3-houseboat-1205` off `gaps/lane-b-recloud-1205` (f2fbc29e9). Pushed to remote `dev` only.
Design + status: docs/370 §78.2 (managed half), ledger docs/51 §675.

## Done
- `mods/ts3fixes/src/CloudedRecloudUnit.cs`: unit op (houseboat lot out, PagedExt; port lot out, PagedExt), hull guard before
  its Dispose, re-parent after page-in. Switch `cloudedrecloudunits` / `kCloudedRecloudUnits` (default off). Counters 6000-6002
  (registry reservation fixes-6000; `kCounterSlots` 7000 brought from master 04d92d663).
- Pure rules in `CloudedHouseboatsCore` (`FreeUnit`, `UnitLift`, `UnitUndo`); selftest `cloudedhouseboats` 10/10 mutations.
- Builds `native.lane-b3-houseboat-1205` (lane B native, version 0.36.312-lb3hb1205, rebuilt `out-laneb3`, native selftest ok; registered at cd232444b) and
  `ts3fixes.lane-b3-houseboat-1205` (`--on` the clouded-integ-1205b2 list + kCloudedRecloudUnits), staged in game-copy.
- Queue `tools/harness/queues/recloud-hb-unit-1205.json` (repros `recloud-hb-unit`, `recloud-hb-unit-npc`): dry-run clean,
  NOT armed. Chains after the lane B queue (`recloud-laneb-1205`) or alone.

## Next
1. Run `recloud-hb-unit-1205` (correctness, ~1.5 h, Bin state apex). A hollow `household sails` answer means the played IP
   family lives on a houseboat: add `picker_play {name}` with a land family to both repros.
2. If a Sim or boat walks through a paged-in docked hull: call the hull's `EnableDynamicFootprint` in `RcHullRebind`
   (docs/51 I-675-4).
3. Merge after lane B (this branch contains it).

## Risks
- `World.DeleteHouseboatLot(0)` is a no-op by disassembly of 0x788800 given lookup(0) = null [inferred]; the reload census line
  of the houseboat lot is the check.
- A port lot re-cloud refused past the 55 s retry pages the houseboat lot back in (never half out); a damaged state
  (PagedExt refused on the port) sets `sRcDamaged`.
