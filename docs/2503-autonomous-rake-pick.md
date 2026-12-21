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
| 14040 | would: the same case for an NPC with rakepick off (EA's answer kept) |
| 14041 | would: the same case for a household or selected Sim with rakepick or rakepickhh off |

## Proof status

Forced repro `rakepick-force`, queue `tools/harness/queues/force-rakepick-1221.json` (both switches). The agent step
`rakepick_force` puts leaves on 3 outdoor tiles of the lot of a Sim standing indoors (an NPC, then a household Sim) and calls
EA's autonomous Test and Run's tile pick, off then on. Off must show `would` 14040 and 14041 with Test true and no Run tile;
on `fixed` 13210 and 13211 with Test false; errors 13212 at 0. Built from code, not yet run in game.
