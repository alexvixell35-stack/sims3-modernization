# 2582. Booing Sims at a DJ booth: homeless Sims never leave, player's Sims get an uncancellable go-home (djboohome, 2026-12-21)

Status: built from code, NOT RUN in game. Switch `djboohome` (tuning `kDjBooHome`), default ON because it restores EA's
intended behavior. Source `mods/ts3fixes/src/DjBooHome.cs`, rule `DjBooHomeCore.cs`, offline self-check
`tools/selftest/djboohome`, agent check `Fixes.DjBooHomeCheck`.

## What EA does

- [verified, decompiled `DJTurntable.BooDJ`] autonomous only (Test needs `isAutonomous` and music playing). The first boo
  stores the time in `SimBooWaitTime`. A later boo while `HasBooTimeExpired` says no (3-7 sim-minutes) leaves with chance
  `kChanceBooingSimWillLeave` (0.5): `GoToLot.Singleton.CreateInstance(Actor.LotHome, ..., isAutonomous: false,
  cancellableByPlayer: false)` pushed as a must-run continuation, and the entry is removed.
- [verified, `InteractionObjectPair` / `InteractionDefinition.Test` / `InteractionQueue.InsertInteraction`] with
  `LotHome` null (homeless townies, tourists) the GoToLot has a null target; the insert Test returns `Root_Null_Target`,
  nothing is queued, and the booing Sim stays at the club. EA's own leave path for a Sim without a home lot is
  `Sim.MakeSimGoHome`, which queues `GoToVirtualHome`.
- [verified] an active-household Sim can boo autonomously and then gets a go-home the player cannot cancel.

## Fix

Two swaps (method-body swaps with original stubs):

- `BooDJ.HasBooTimeExpired` records EA's answer per Sim, only while one of our Run hooks waits for it.
- `BooDJ.Run` runs EA's body. The leave branch fired when the Sim had a boo entry, EA's answer was "not expired" and the
  entry is gone after Run. Then: an NPC with no home lot gets EA's `Sim.MakeSimGoHome`; for a player's Sim with a home lot
  the GoToLot EA just queued (queue compared before and after) is made cancellable by the player. A player's Sim with no
  home lot keeps EA's result (nothing queued). Every other case is EA's.
- No tuning value changes; no teleport or fake. The hooks go in only when the switch is on at load.
- Counters 13620 homeless NPCs sent to EA's virtual home, 13621 player's Sims' go-homes made cancellable, 13622 errors, 14510 would (either case seen with the switch off, EA's result kept).

## Proof status and forced repro (not run yet)

On a club lot with the DJ booth playing, take a homeless townie, set `Target.SimBooWaitTime[id]` to now and push BooDJ
(autonomous) with `kChanceBooingSimWillLeave` forced to 1 for the test only. Off: no go-home queued, the Sim stays. On:
`GoToVirtualHome` queued, counter 13620. Same with an active-household Sim: off the GoToLot is not cancellable, on it is
(counter 13621).

Committed: repro `djboohome-force` (agent step `djboohome_force`, homeless townie case, Baseline-BP-Spring), queue
`tools/harness/queues/force-djboohome-1221.json`. It reads `djboohome result` lines: would 14510 off, fixed 13620 on,
errors 13622 zero. Built from code, not yet run in game.

## Overlap

`djboothcleanup` hooks other members of DJTurntable (DoPlay.Cleanup, RequestMusic), not BooDJ. simler90's core mod:
BooDJ is the same as EA's.
