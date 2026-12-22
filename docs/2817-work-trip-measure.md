# 2817. Go-to-work push lead from the measured push-to-enter time (worktripmeasure, 2026-12-22)

Status: built from code, NOT RUN in game. Switch `worktripmeasure` (tuning `kWorkTripMeasure`), default ON: EA-plausible
quality of life. It moves EA's own autonomy push earlier, never past EA's own show-up-early window, keeps nothing in the
save and needs no new behaviour from the Sim; no risk found that would call for OFF (see "Risk"). Source
`mods/ts3fixes/src/WorkTripMeasure.cs`, check `Fixes.WorkTripMeasureCheck run|result` (`WorkTripMeasureChecks.cs`).

## How EA does it

- [verified, decompiled `Occupation.CreateGoToWorkHandle`] At the "two hours before start" alarm EA adds the go-to-work
  push alarm at `(StartTime - now.Hour + 24) % 24 - AverageTimeToReachWork` hours from now (at least 0). School has an inline
  twin of the same sum (`School.RegularWorkDayTwoHourBeforeStartAlarmHandler`). Nothing else reads `AverageTimeToReachWork`
  in the game's scripts, so the getter only decides the push lead.
- [verified, `Career.AverageTimeToReachWork`] The mean of the `mHoursToReachWork[5]` entries that are not -1, else
  `Occupation.kHoursBeforeAutonomyPushesToGoWork` (1 h). New careers start at {-1, 1, 1, 1, 1}; the day end shifts the
  array and sets [0] = -1.
- [verified, `WorkInRabbitHole.RouteNearEntranceAndIntoBuilding`] The sample's clock is read after
  `EnsureSimHasOccupationOutfit` and before the spin and the route; on success `Career.UpdateHistoryOfTimeTakeToReachWork`
  writes it to [0] if [0] is -1. So the time from EA's push to the start of the work interaction (a sleeping Sim waking, the
  interaction before it finishing, queue order) is never in the sample.
- [verified, `Career.RegularWorkDayGoToWorkHandle`] The push queues the work interaction only at autonomy level Two or
  more for household Sims (always for NPCs). upstream already swaps this method (`gotoworkstale`, `CareerLogic.cs`); this fix
  does not touch it.
- Effect [inferred from the code above]: a Sim that is busy when the push fires starts its trip late, its sample does not
  show it, and the next push comes just as late again: late for work every day although EA learns trip times.

## The better rule

The next lead is the larger of EA's mean and the last measured push-to-enter time, never more than the show-up-early window:
`lead <= NumHoursEarlyCanShowUpForWork - 5 sim-minutes` (live property; shipped `kNumHoursEarlyCanShowUpForWork` = 2, code
default 1).

- Push time: after EA's `CreateGoToWorkHandle`, the time the alarm EA just added fires (`AlarmManager.Global.GetTimeLeft`
  on `mRegularWorkDayGoToWorkHandle`).
- Enter time: after EA's `UpdateHistoryOfTimeTakeToReachWork` (the route into the work rabbit hole succeeded), the trip is
  now - push time. It is used only when it is above 0 and at most 24 h (a player's early order, a carpool, a missing push or
  an old push are discarded, counter 30275). One push gives at most one trip.
- In-memory only: a side table keyed by `SimDescriptionId`, holding a weak reference to the Career. EA's
  `mHoursToReachWork` is never written by us; nothing goes into the save. Pruned at each recorded push: career gone, career
  no longer the Sim's job (career change), Sim gone (no owner), a pending push older than 24 h (day roll) and a trip older
  than 5 sim-days (EA's own history length). An entry of an earlier career of the same Sim is dropped when met.
- When the cap is not wider than the margin (an occupation with no window) the cap is not applied.
- The cap also clamps EA's own mean when that is larger than the window: the same rule as fix/workleadclamp (docs/2815),
  carried here as its own copy.
- Scope: all Sims. It moves EA's own push earlier inside EA's own window; no skip, relax, redirect, teleport or save change
  (CLAUDE.md household rule). A household Sim below autonomy level Two gets no push at all, as in EA. Player orders are
  untouched (an early player order only makes the trip discarded).

## Risk (why ON)

- Bound: the lead never exceeds the show-up-early window minus 5 minutes, so a Sim pushed earlier still arrives inside
  the window EA itself allows (`Career` line ~4821 uses the same window for "can go to work now").
- No stranding or lost service: the push is EA's own interaction at an earlier time; nothing is skipped.
- A trip measured on an unusual day (a long detour) raises the next lead at most to the window, once; the next trip
  replaces it.
- No save change; a reload starts with EA's numbers only.

## Code

Three method-body swaps with original stubs, installed only when the switch is on at load:
`Career.get_AverageTimeToReachWork` (returns the new lead; the runtime switch off returns EA's), `Occupation.CreateGoToWorkHandle`
(records the push; for Careers only, the `ActiveCareer` callers are left alone) and `Career.UpdateHistoryOfTimeTakeToReachWork`
(records the enter after EA's own write). Counters 30270-30272 count only inside EA's push set-up, not in other reads of the
getter (our `CloudedRabbitHoleHousehold` reads it every tick for household commute bookkeeping; it now sees the same lead
EA uses).

- No EA tuning value changes.
- Cost: one dictionary lookup per getter read; one walk over the table (working Sims only) per push.
- Unbounded worlds: per-Sim work, nothing tied to world size.
- Efficiency: no clear waste in the EA code touched (a 5-entry loop and one alarm add); no efficiency switch.

## Overlap

- fix/workleadclamp (docs/2815) hooks the same getter with only the cap. This branch carries its own copy of the cap. When
  both merge, the two getter hooks must be folded into one (one swap of `Career.get_AverageTimeToReachWork`); two different
  hooks would stack (the second's stub runs the first) and apply the cap twice.
- `gotoworkstale` (upstream, `RegularWorkDayGoToWorkHandle`): untouched, no conflict.
- `CloudedRabbitHoleHousehold.cs` reads the getter for the vanilla leave hour; with this fix on it gets the raised lead,
  which is the hour EA's push now fires.
- simler90's core mod was not checked for these methods.

## Sibling leads (not fixed)

- School: `GoToSchoolInRabbitHole` never calls `UpdateHistoryOfTimeTakeToReachWork`, so a school's lead stays EA's 1 h
  default; the cap applies to it, the measurement does not.
- `PerformanceCareer` gig push (`kHoursBeforeAutonomyPushesToGoWork` fixed 1 h before the gig) and `ActiveFireFighter`
  (Occupation's constant getter): fixed leads, no samples at all.

## Counters

| Slot | Meaning |
|------|---------|
| 30270 | would: the runtime switch is off and the measured trip is larger than EA's mean (lead would grow) |
| 30271 | lead raised |
| 30272 | lead capped at the window - 5 min |
| 30273 | errors (EA's value kept) |
| 30274 | trips measured |
| 30275 | enters discarded (no push recorded, before the push, or over 24 h) |
| 30276 | side-table entries pruned |

30277-30279 are spare. The slots and the doc number were taken by hand (tool ranges full) from the batch block.

## Proof status

Forced repro `worktripmeasure-force`, queue `tools/harness/queues/force-worktripmeasure-1222.json` (default on, so the
normal package has the hooks in at load; the off arm flips the runtime switch). The agent step `worktripmeasure_force` sets a
Sim's EA history to a 0.25 h mean (saved and put back), seeds push-to-enter trips of 1.5 h and 3 h, runs EA's own
`UpdateHistoryOfTimeTakeToReachWork` and `CreateGoToWorkHandle` (the added alarm removed) and reads the getter. Off must show
the lead at 0.25 h and `would` 30270 up; on must show 1.5 h and the capped value with `fixed` 30271 and `capped` 30272 up;
errors 30273 at 0. Built, not yet run in game.
