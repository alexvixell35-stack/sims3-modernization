# 2503. Autonomous rake: Test and Run look at the same tile (rakepick / rakepickhh, 2026-12-21)

Status: built from code, NOT RUN in game. Switches `rakepick` (tuning `kRakePick`, NPCs) and `rakepickhh` (tuning
`kRakePickHh`, household and selected Sims, needs `rakepick` too). `rakepick` is ON by default because it restores EA's intended behavior; `rakepickhh` stays off (household scope). Source `mods/ts3fixes/src/RakePick.cs`,
check `Fixes.RakePickCheck run|result` (`RakePickChecks.cs`).

## Bug

- [verified, decompiled `LeafPile.AutonomousRake`] `AutonomousRake` (Seasons) is the autonomous way into raking.
  [verified, its interaction tuning] It advertises BeMaid, BabysitterClean, ServoBotCleaner and TraitNeat (200 each), so
  maids, butlers, babysitters, cleaner bots and Neat Sims pick it.
- `Definition.Test` passes when any leaf tile on `a.LotCurrent` passes EA's `CanLocationBeRakedBySim`. That check is a
  routable point, plus, for service Sims on the active home lot, not a public apartment tile.
- `Run` takes one tile: `Rake.GetClosestLeafPuddle(lot at the Sim's position, the Sim's tile)`. It accepts only tiles in
  the Sim's own room and level, and it skips `CanLocationBeRakedBySim`. It then pushes `Rake` as autonomous, and `Rake`'s
  tests refuse a world-lot point, an unroutable point, a pool tile, and Sims with a trait in
  `kTraitsNotAllowedAutonomousRake` (Evil, Insane, Daredevil, Pyromaniac).
- Effect: a Sim indoors (no leaves in its room) or upstairs gets no tile. Others get a tile that `Rake` refuses. `Run`
  returns false with nothing done, and autonomy picks it again. [verified, autshadow.jsonl of a pfx-ge run]
  AutonomousRake picks rose from 9 at pick 3500 to 85 at pick 5000. In autumn, the maid or butler inside the house keeps
  choosing a rake that does nothing.

## Fix

A swap of `AutonomousRake.Definition.Test`. For an autonomous test, with the switch for the Sim's scope on, it first works
out `Run`'s own tile the way `Run` does (EA's `World.GetLotLocationAtFloor` and `Rake.GetClosestLeafPuddle`). It refuses
the test unless that tile is one the pushed `Rake` can use:

- there is a tile (the Sim's room and level),
- the point is not on the world lot,
- the tile has no pool,
- EA's own `CanLocationBeRakedBySim` (called through a delegate, not copied) passes on it, and
- the Sim has none of EA's `kTraitsNotAllowedAutonomousRake` traits.

EA's `Test` then runs unchanged (snow, and its own tile scan).

- Player orders: a test that is not autonomous goes straight to EA.
- Scope: NPCs with `rakepick`; household and selected Sims also need `rakepickhh` (AGENTS.md household rule).
- `Run` is unchanged. Autonomy simply stops choosing it when it would do nothing. A Sim that walks outside, where
  `Run`'s tile is usable, picks it as before.
- Cost: the hook goes in only when one switch is on at load. Per autonomous test it makes one `GetLeavesTiles` call and at
  most one routability check, which is less than EA's own scan (one check per leaf tile until one passes). Unbounded
  worlds: one lot's leaf tiles; nothing tied to world size.
- Sibling, not fixed here (leads-svc-gardener lead 2): `Rake.TryFindNextLeafPuddleAndRoute` continues to the next closest
  tile without EA's `CanLocationBeRakedBySim` or pool test.

## Counters

| Slot | Meaning |
|------|---------|
| 13210 | autonomous AutonomousRake refused, NPC |
| 13211 | refused, household or selected Sim |
| 13212 | errors (EA's answer kept) |

## Proof status

Not run in game. Offline: build and self-checks only. Forced repro to run later: in autumn, set 3 leaf tiles outside a
house and put a hired maid (or a Neat Sim) in a closed room inside. Call `AutonomousRake.Singleton` Test (autonomous), then
Run. With the switch off, Test is true, Run is false, and no Rake is queued (`RakePickCheck run` counts the Sim in "no
usable tile"). With it on, Test is false and 13210 (or 13211) counts. Then count AutonomousRake picks over 30
sim-minutes with autshadow: off keeps picking, on stays at 0 while the Sim is inside.
