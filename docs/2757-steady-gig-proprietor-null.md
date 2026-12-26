# 2757. Steady gig proprietor lookup: a gig whose proprietor is gone no longer throws (steadygignull, 2026-12-22)

Status: built from code, NOT RUN in game. Switch `steadygignull` (tuning `kSteadyGigNull`), default ON because it is a crash guard. Source: `mods/ts3fixes/src/SteadyGigNull.cs`. Counters 28872-28879.

## Cause

[verified, decompiled `PerformanceCareer`, `Phone`]

1. `PerformanceCareer.GetSteadyGigProprietors` walks the performer's steady gigs. For each gig it takes `gig.Venue.mProprietor`; when the venue has no proprietor Sim right now it looks the proprietor up by `gig.ProprietorId`: `SimDescription.Find`, and when that finds nothing, `MiniSimDescription.Find(id).UnpackSim()`.
2. The MiniSim lookup has no null test, and `gig.Venue` is read with no null test either.
3. Once a proprietor is gone for good (died, deleted in Edit Town, no MiniSim) or the venue lot is gone, the method throws `NullReferenceException`.
4. Its two callers are the `Test` and the picker of the phone's steady-gig call (`Phone.cs`). The `Test` runs whenever the phone menu is built, so it throws every time, and the gig can no longer be called off through that interaction.

## Fix

The hook looks at the gig list first. Gigs that cannot resolve (no gig, no venue, or no proprietor Sim, description or MiniSim) are left out of the list for this one call, and EA's body runs unchanged on the rest; the performer's own list is put back in a `finally`. With no unresolvable gig the call is EA's, untouched.

EA's body can reach a yield (unpacking a proprietor from a MiniSim). While it runs, the performer's list field holds the filtered copy; both callers run it from an interaction `Test` or picker, and the field goes back in the `finally` in every case. A gig added by another task during such a yield would be added to the copy and dropped at the restore [inferred: not reachable from the two callers, which do not add gigs].

Scope: a performer is usually a household Sim. The result is what EA returns once the bad gig is skipped: a null guard, not a teleport, fake or save change. The gig list is not edited and nothing new is saved. The hook goes in only when the switch is on at load.

## Counters

| Slot | Meaning |
|---|---|
| 28872 | would: switch off, a call with an unresolvable gig, left to EA (it throws) |
| 28873 | fixed: such a call answered without the unresolvable gigs |
| 28874 | errors |
| 28875-28879 | spare |

## Proof status

Not run in game yet. Forced repro `steadygignull-force` (queue `tools/harness/queues/force-steadygignull-1222.json`) is built but not yet run.

The repro builds the state on a throw-away object: a `SingerCareer` made without running a constructor (no owner, never attached to a Sim), one `SteadyGig` whose venue is a lot of the world without a proprietor and whose proprietor id belongs to no description and no MiniSim, then EA's own `GetSteadyGigProprietors`. Off: `NullReferenceException` (would 28872). On: an empty list (fixed 28873). Nothing in the world changes.

## Not done here

- The dead gig stays in the performer's list (removing it is steady-gig cleanup, a separate lead: external-bug-leads-1115 row 38).
- A proprietor that EA unpacks from a MiniSim in this method is instantiated with no household and is not marked `Instantiated`; left as is (noted in leads-save-transit-1222 item 10).

## Siblings checked

`MiniSimDescription.Find(id).Unpack*` with no null test: `CauseEffectService.RequestTimeTravelerSimDesc` (docs/2754, `timetravelermini`). The other unpack sites listed in the transit sweep test the MiniSim or come from a MiniSim list.

## Overlap

`PerfJobMissedListener` touches other steady-gig code and does not hook this method.
