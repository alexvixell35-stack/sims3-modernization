# 4300. Role Sims' hang-around wander count (rolewander, 2026-12-22)

Status: built from code, NOT RUN in game. Switch `rolewander` (tuning `kRoleWander`), default ON because it restores EA's
intended behavior. Source `mods/ts3fixes/src/RoleWander.cs`, check `Fixes.RoleWanderCheck run|result`
(`RoleWanderChecks.cs`).

## What EA left unwired

- [verified, decompiled `Sims3.Gameplay.Roles.RoleHangAround`] The loop that stylist and tattoo-artist role Sims run at
  their station (`StylingStation.HangAround`, `TattooChair.HangAround`) has a private counter `mWanderAmounts`. `Loop`
  reads it three times: `< kWanderAmount`, `== 0` and `> 0`.
- [verified, whole decompiled tree] Nothing writes it, so it is always 0.
- Effect: each pass that acts takes the wander branch (every `kHangAroundDuration` = 20 min, 3-9 m from where the Sim
  stands). The tunables describe a cycle: hang around 20 min, wander `kWanderAmount` = 2 times `kWanderDuration` = 15 min
  apart, then route back to 1-4 m of the station (shipped values, not the code defaults). The return branch only runs once a random walk takes the Sim
  `kWanderDistanceThreshold` = 12 m away, so the Sim drifts round the venue instead of staying near its station.

## Fix

A wrap of `RoleHangAround.Loop` (method-body swap with an original stub). Before EA's body the hook makes EA's own branch
test (count < kWanderAmount and distance < threshold) on the same tick; after it, when EA acted (`mTimeOfLastAction`
moved), it adds one to the count after a wander and sets it back to 0 after EA's return walk. EA's `Loop` does every walk;
no tuning value changes.

- Scope: role Sims only (the definition's `Test` needs an active role of the target's type). No player order is touched.
- Save stacks: `Loop` yields (it routes), so the swap keeps a stub (`swap-stack-audit.csv`, stub remap).
- Cost: two reflection reads and one distance per loop pass of the few role Sims in this loop.
- Unbounded worlds: per-Sim work only.

## Counters

| Slot | Meaning |
|------|---------|
| 39400 | wanders counted (on) |
| 39401 | cycles reset by EA's return walk (on) |
| 39402 | would: a wander EA left uncounted (runtime switch off) |
| 39403 | errors (EA's loop ran unchanged) |

## Proof status

Forced repro `rolewander-force`, queue `tools/harness/queues/force-rolewander-1222.json`. The agent step
`rolewander_force` takes a role Sim in the loop (or gives an active Stylist / TattooArtist role EA's own role-start push),
then moves `mTimeOfLastAction` back four times so EA's next pass acts at once. Off must show `would` 39402, on `fixed`
39400 (and a reset 39401 after the second wander), errors 39403 at 0. It needs a world with such a role (a StylingStation
or TattooChair on an open community lot); without one the setup step fails the job as NOCASE. Built from code, not yet run
in game.
