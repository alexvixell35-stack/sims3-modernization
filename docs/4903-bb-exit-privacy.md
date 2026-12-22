# 4903. Door privacy after a build/buy exit (bbexitprivacy, 2026-12-22)

Status: built from code, NOT RUN in game. Switch `bbexitprivacy` (tuning `kBbExitPrivacy`), default ON. Source
`mods/ts3fixes/src/BbExitPrivacy.cs`, check `Fixes.BbExitPrivacyCheck run|result` (`BbExitPrivacyChecks.cs`).

## Bug

- [verified, decompiled `Lot.UpdateDoorPrivacy`] While a privacy situation runs (shower, toilet, bath), every door of its
  room gets the route cost `kPrivacyPortalCost` (100000) and the others the normal cost. The pass runs from the lot's
  `Simulate` only when `mbNeedPrivacyUpdate` is set.
- [verified] The flag is set when a portal-path-plan handler is added or removed (a privacy situation starts or ends), at
  lot load, and by `Door.RecalculatePortalCost`, which a new door calls from `OnCreation` / `ImportContent` only when
  build/buy is NOT on.
- [verified, `LotManager.ExitBuildBuyMode`, `Door.OnBuildBuyExit`, `PrivacySituation.OnExitBuildBuyMode`] The exit
  re-applies each door's stored cost and re-registers the privacy room callback; nothing requests a privacy update.
- Effect: while a Sim holds privacy, a door added to that room in build/buy keeps the normal cost (other Sims route through
  it), and a door that had privacy and was moved out of the room, or whose room id changed with the walls, keeps the
  privacy cost (Sims route around a door that is no longer private) until that privacy situation ends.

## Fix

A subscriber on EA's own `LotManager.ExitingBuildBuyMode`: the active lot's doors are compared with the rooms EA's
`UpdateDoorPrivacy` would give privacy (targets of the lot's portal-path-plan handler that are `PrivacySituation`s). When a
door's cost disagrees with its room, EA's own `Lot.RequestPrivacyUpdate()` runs, so the lot's next `Simulate` runs EA's
pass. Doors with velvet ropes or in an inventory are skipped (`SetPortalCost` ignores them). No method swap; the handler
goes in only when the switch is on at load and is re-added on every world load.

- Routing: only EA's own privacy costs, recomputed by EA's own pass; no cost value changes.
- Player orders: untouched. Scope: all Sims; no teleport, fake or save change.
- Cost: one door scan of the active lot per build/buy exit.
- Unbounded worlds: one lot per exit; nothing tied to world size.

## Counters

| Slot | Meaning |
|------|---------|
| 43030 | would: switch off at runtime, an exit left a door with the wrong privacy cost |
| 43031 | fixed: update requested |
| 43032 | errors |
| 43033 | doors found wrong |

## Proof status

Forced repro `bbexitprivacy-force`, queue `tools/harness/queues/force-bbexitprivacy-1222.json`. Each arm gives one door of
the home lot EA's `EnablePrivacy()` while no privacy situation covers its room (what a door moved out of a showering Sim's
bathroom keeps), then EA's real build/buy enter and exit run (buy_open, buy_close). Off must leave the privacy cost with
no request (`would` 43030), on must request EA's update (`fixed` 43031; the cost is back to normal or the update is
pending), errors 0. The door gets EA's `DisablePrivacy()` at the end. Built from code, not yet run in game.
