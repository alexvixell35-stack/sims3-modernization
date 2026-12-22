# 4302. Virtual-home townies' bedtime go-home push (vhomebedtime, 2026-12-22)

Status: built from code, NOT RUN in game. Switch `vhomebedtime` (tuning `kVhomeBedtime`), default ON as a logic
improvement. Source `mods/ts3fixes/src/VhomeBedtime.cs`, check `Fixes.VhomeBedtimeCheck run|result` (`VhomeBedtimeChecks.cs`).

## Cause

- [verified, decompiled `Sim.GoToVirtualHomeMeta.Definition.CalculateScore`] The meta "go home" of Sims with a virtual home
  (homeless townies and other Sims with no home lot) adds the late-night push (`MetaAutonomyVenueType.GoHomeWhenItsLate`
  intensity, downtown value in a downtown world) only when `actor.IsTimeForBed && actor.SimDescription.IsPlayableGhost`.
- [verified, decompiled `GoHome.Definition.CalculateScore`] Its sibling for every Sim with a home lot adds the same push on
  `IsTimeForBed` alone, except for a Sim checked in at a resort during local autonomy. There is no ghost test.
- So virtual-home townies never get the bedtime push. At night only the `GoHomeToFillQuota` curve sends them home, and they
  stay on community lots late. [inferred] The ghost-only test reads like a slip: a playable ghost is the one Sim with no
  reason to go home at bedtime. Either way it is the odd one out against GoHome.

## Fix

A wrap of `GoToVirtualHomeMeta.Definition.CalculateScore`: after EA's score, the push GoHome gives is added for virtual-home
Sims that are not playable ghosts (ghosts keep EA's score, which already has it). It uses the same tuning row, the same
downtown choice and the same resort exception, and reads EA's values at use; no tuning value changes.

- Autonomy only: this score is reached only from autonomy's meta / local scoring, so a player order is never scored.
- Out for the night (added 2026-12-22): no push while the Sim is in a venue that EA keeps open past midnight and that is open now
  (every bar, lounge and dance club, the performance venues; read from EA's hours of operation), at a party, or in a group
  away from home. Reason: the push is 3000 and starts at 22:00 (wake-up 06:00 less 8 hours); a bar pulls with 40-60 (shipped
  `Intensity` / `Intensity_Downtown`), so the first version emptied the nightlife of exactly the townies who can stay late. There
  EA's own score decides, as before the fix. When the venue closes, the push works again.
- Effect: at bedtime, virtual-home townies leave parks, libraries and shops as townies with homes already do.
- Cost: one tuning lookup per scored GoToVirtualHomeMeta at bedtime.

## Lead (not changed here)

[verified, decompiled `MetaAutonomyTuning`, line with `Intensity_Downtown : Intensity`] One intensity read in
`MetaAutonomyTuning` picks `Intensity_Downtown` when the world is NOT downtown, the reverse of every other call site. This
needs its own triage.

## Vampires (corrected 2026-12-22)

Bed time is 22:00-6:00 for a Sim without a job, and by day EA lets no vampire go to a venue (`Lot.HowMuchItWantsSimToCome`), so with the push a homeless vampire was left with the hours from sunset to 22:00. A grown vampire therefore keeps EA's answer here, unless `vampbedtime` (docs/10801) is in the build and on: that fix lets a vampire without fixed hours get up at sunset, and then this fix fits him too. The
switch is asked by name, so the two branches merge in any order.

## Counters

| Slot | Meaning |
|------|---------|
| 39420 | bedtime push added |
| 39421 | would (runtime switch off) |
| 39422 | errors (EA's score kept) |

## Proof status

Forced repro `vhomebedtime-force`, queue `tools/harness/queues/force-vhomebedtime-1222.json`. The repro sets 02:00, and the
agent step `vhomebedtime_force` picks a non-ghost virtual-home NPC for whom `IsTimeForBed` is true and calls EA's own
`CalculateScore` once per arm. Off must show `would` 39421, on `fixed` 39420, errors 0. Built from code, not yet run in game.
