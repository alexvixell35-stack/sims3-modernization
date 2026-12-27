# 12545. Friends after school: the bus and the old visit (2026-12-27)

Status: built from code, NOT RUN in game. Source `mods/ts3fixes/src/SchoolFriend.cs`, check in `SchoolFriendChecks.cs`. No tuning value changes.
Code claims are [verified, decompiled] (`School`, `GoToSchoolInRabbitHole`, `CarpoolManager`, `VisitSituation`). Mutation run: skipped (small fix).

| Switch | Default | Counters (would / fixed / errors) | What it does |
|---|---|---|---|
| `friendbuswait` | on | 120517 / 120518 / 120519 | a pupil in detention gets no school friend for the day and no seat on the bus; a friend who comes along leaves the club for the bus |
| `friendvisitstale` | on | 120520 / 120521 / 120522 | the pair of an after-school visit counts only on the day it was made |

## Cause

- `School.PickUpYoungsters` skips pupils with a club today, but not pupils in detention. It also draws the friend for the day (`FriendsAfterSchool`). The friend then rides off alone while the child sits in detention, or the bus waits for the child in vain.
- When the school has a club that day, half of the pupils of other households stay for it (a coin). A friend who was promised to come along can be one of them. The bus waits for him and leaves without him. EA ends the club stage early only for field trips.
- `SimToVisit` / `SimToBringOver` are cleared only when the next school day starts. `VisitSituation.Create` greets the guest and takes that Sim as the host whenever he lives on the lot. So the classmate of Friday walks in without ringing all weekend and on holidays, and his host may be out in town.

## Fix

- `School.FriendsAfterSchool`: no draw for a pupil in detention (EA's own "asked today" mark is set). A field trip goes before detention, as in EA's day.
- `School.PickUpYoungsters` and `School.SimsGoingToVisit`: a pupil in detention without a friend is taken off the list. A friend of another household who is in the club stage, has a pair and no club of his own gets `ExitReason.StageComplete`, as EA's bus does for a field trip. The bus asks for the list all the time it waits, so this happens after the bell too.
- `VisitSituation.Create`: a pair from an earlier day is cleared on both Sims, then EA's usual greeting and choice of host follow. EA keeps no day for the pair, so it is noted for the session (nothing new in the save). After a load the pair counts only on a school day after the bell.
- `ridehomeveh` (docs/9301) and `friendvisitdecline` (docs/2620) hook two of the same methods; the hooks are stacked and both keep working.

## Not covered

- Detention given after the friend was chosen (the last minutes before the bell): the pair stays, as EA has it.
- A friend of another household who is in detention himself is not fetched.

## Test

Repros `friendbuswait-force` and `friendvisitstale-force`, queue files `tools/harness/queues/force-friendbuswait-1227.json` and `force-friendvisitstale-1227.json` (Baseline-SV-Spring). A Sim of the household and one of another household in the world get a scratch school each, and the field EA reads for "on the same lot" is set for both; nobody moves and no school day is needed. EA's own calls, reading and clean-up are one command. EA's notice about the friend appears in the off arm.

- `friendbuswait` off: the pupil in detention gets the friend and is on the list, the friend stays in the club: `verdict: BROKEN`; on: `verdict: FIXED`
- `friendvisitstale` off: with yesterday's pair the friend is greeted on arrival and the pair stays: `verdict: BROKEN`; on: he is a guest who has to ring, the pair is gone: `verdict: FIXED`
