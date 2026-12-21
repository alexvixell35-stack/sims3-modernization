# 2515. The repo man comes to a lot whose household moved out (repomanlot, 2026-12-21)

Status: built from code, NOT RUN in game. Switch `repomanlot` (tuning `kRepomanLot`), default ON (it restores EA's
intended behavior). Source `mods/ts3fixes/src/RepomanLot.cs`, check `Fixes.RepomanLotCheck run|result`
(`RepomanLotChecks.cs`). Counters 13290-13292 (13293-13299 spare).

## Cause [verified, decompiled]

- `RepomanSituation` keeps the household it collects from in `mHouseholdToReproFrom` (constructor);
  `DelinquencyValue` reads that household's `DelinquentFunds`.
- He waits `Repoman.kDelayBeforeArriving` (1 h) in `WaitToRoute` before he drives over. A move-out in that hour runs
  `Services.ClearServicesForLot`, which clears only the request; the running situation goes on.
- On arrival `InitialRepomanNotifications.Init` reads `Lot.Household.IsActive` with no null test, and
  `RepoWithRegularRouting.Init` reads `Lot.Household.Sims` when it finds an object.
- Empty lot: the NullReferenceException resets him in `RouteToLot`, a state with no timer, so he stands on the empty
  lot for good.
- Another household moved in: he repossesses the new family's furniture for the old household's debt. The
  repossession reads `Target.LotCurrent.Household` (the new one, clamped at 0), so the old debt is never reduced.

## Fix

- A hook on both `Init`s. When the lot's household is not the one he came for (gone or replaced), EA's
  `RepomanSituation.SetToLeave` runs instead (his own `Leave` state). Otherwise EA's body runs unchanged.
- He is never a household Sim; no player order is touched. The hooks go in only when the switch is on at load.

## Forced repro (not run yet)

Played household:
1. Set `DelinquentFunds` and call `Repoman.Instance.MakeServiceRequest(home, true, Invalid)`.
2. While he is in `WaitToRoute`, move the household out (`Lot.MoveOut`, or a move to another lot).
3. Advance past the 1-hour alarm. `RepomanLotCheck run` before arrival: 1 stale situation.
4. Off arm: an NRE on arrival or the repo man still on the lot 2 sim-hours later. On arm: counter 13290 = 1, Leave,
   then Exit.

Committed proof: repro `repomanlot-force`, queue `tools/harness/queues/force-repomanlot-1221.json`.
The agent step `repomanlot_force` starts EA's repo man situation for an NPC lot, moves the household out, and sets
EA's arrival state. Counters: would 14290 (switch off, EA's Init runs on the empty lot), fixed 13290 (13291 other
household), errors 13292. Built from code, not yet run in game.

## Notes

- `serviceleave` (c) guards only RepoWhileRoutingThrough and RepoTeleport, and `repoarrivesettle` only
  SetStateToLeave; neither touches these Inits. `serviceleave` (b) covers a lot with no mailbox in Leave.
- Per-situation work only.
