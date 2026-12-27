# 2581. Stale extra-bartender counts keep spawning hired bartenders (bartendercount, 2026-12-21)

Status: built from code, NOT RUN in game. Switch `bartendercount` (tuning `kBartenderCount`), default ON because it
restores EA's intended behavior (NPC service). Source `mods/ts3fixes/src/BartenderCount.cs`, rule `BartenderCountCore.cs`,
offline self-check `tools/selftest/bartendercount`, agent check `Fixes.BartenderCountCheck`.

## What EA does

- [verified, decompiled `BartenderService`] three global statics, persisted: `sFirstBartender`,
  `sNumAdditionalBartendersRequested`, `sNumAdditionalBartenders`.
- [verified, `BartenderServiceSituation.Bartending.Init`] the first hired bartender on a lot with more than one bar sets
  `sFirstBartender`, zeroes both counts and stores the number of extra bartenders the player types in.
- [verified, `WaitToRoute.Init`] an extra is counted only when `sFirstBartender != 0` and it is not that Sim.
- [verified, `BartenderServiceSituation.Dispose`] the first bartender leaving zeroes `sFirstBartender` only.
- [verified, `BartenderService.NeedsAssignment`] for a lot that is not requested but has a bartender assigned, EA answers
  `sNumAdditionalBartenders < sNumAdditionalBartendersRequested`. `Services.Simulate` visits each service every 30 ticks
  per service, and `FindAssignment` tries the active household's home lot first, then every lot.
- So if the first bartender goes (dismissed, reset, shift end) before every requested extra was assigned, the counts stay
  stale. From then on each pass assigns one more bartender to a lot that still has one (that hire, or any later hire, also a
  one-bar lot), uncounted because `sFirstBartender` is 0, until no bartender is assigned there. `CanRequestServiceFromPhone`'s
  cap of 10 per lot is not checked on this path. [inferred] how often the window arises in play is unmeasured: it needs the
  first bartender to leave within the few sim-minutes it takes to assign the extras, or a pool that cannot supply them.

## Fix

A swap of `BartenderService.NeedsAssignment` (method-body swap with an original stub). When EA says yes, the lot is not
requested (the second branch) and `sFirstBartender` is 0, the answer is no and both counts are zeroed (the values EA itself
sets at the next multi-bar hire). A real request and a live multi-bar hire stay EA's.

- Scope: hired bartender service, every lot and household. Nothing is teleported or faked; the only saved change is EA's
  own zero values in its counts.
- The hook goes in only when the switch is on at load.
- Counters 13610 extra bartenders refused on stale counts, 13611 stale counts zeroed, 13612 errors,
  14500 would (switch off, EA's yes rests only on the stale counts).

## Proof status and forced repro (not run yet)

With reflection set `sNumAdditionalBartendersRequested` 3, `sNumAdditionalBartenders` 0, `sFirstBartender` 0, then hire a
bartender to a one-bar lot and count `BartenderServiceSituation.GetBartendersOnLot` after 2 sim-hours. Off: more than one
and growing. On: one, counters 13610/13611 move. `BartenderCountCheck run` shows `stale=1` before the hire.

No forced repro is committed: EA's stale branch needs a hired bartender really on the job on a not-requested lot, and
the assignment list cannot be faked, so the job above (a bar placed, a phone hire, 2 sim-hours) is still a manual test.
The fix stays EXEMPT in fix-repro-check for that reason. In normal play the patches dump shows `bartendercount_would`
(14500, switch off) and `bartendercount_fixed` (13610); `BartenderCountCheck result` logs them. Built from code, not yet
run in game.

## Overlap

None in the repo, the switches or the leads. simler90's core mod: `NeedsAssignment` is the same as EA's.

## Forced repro (2026-12-21)

Queue `tools/harness/queues/force-pr1331-1221.json`, repro `bartendercount-force`. The agent step `bartender_force` hires a
bartender for real on the home lot (EA's request and EA's own service pass), withdraws the request, sets EA's three statics
to the stale state for one EA `NeedsAssignment` call per arm and puts them back in the same call. Off: EA answers yes on
the stale counts (would 14500). On: no (fixed 13610). `BartenderCountCheck("result")` logs the line. Built from code, not
yet run in game.
