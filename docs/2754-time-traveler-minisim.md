# 2754. Time traveller: a MiniSim before the trip, no throw when the stored id resolves to nothing (timetravelermini, 2026-12-22)

Status: built from code, NOT RUN in game. Switch `timetravelermini` (tuning `kTimeTravelerMini`), default ON because it is a crash guard and restores EA's intended behavior. Source: `mods/ts3fixes/src/TimeTravelerMini.cs`. Counters 47020-47027.

## Cause

[verified, decompiled `CauseEffectService`, `MiniSimDescription`, `TimePortal`, `TimeTravelerRole`, `TimeTraveler`]

1. `CauseEffectService.RequestTimeTravelerSimDesc` resolves the stored time traveller id. With an id stored it tries `SimDescription.Find(id)`, then `MiniSimDescription.Find(id).UnpackSimAndUpdateRel(false)` with no null test. The create branch runs only when the id is 0.
2. The id lives in `[PersistableStatic(true)]` data: it is the same in every world.
3. The Sim is first made in the home world as a plain `SimDescription` in the NPC household (the time portal's arrival scene, an opportunity). No MiniSim is made there. (EA's two other creation paths dispose the new description with `addMiniSim: true`, so they do make one.)
4. `MiniSimDescription.AddMiniSims`, run on departure, only gives a MiniSim to a world Sim that already has one or has a relationship with a traveller.
5. So a traveller who never built a relationship with him arrives in the Future world with the id set, no description there and no MiniSim. The request throws `NullReferenceException` for every caller: the time traveller role fill (`Role.GetCustomRoleSimDescription`), the `TimeTraveler` service, the portal scene, the opportunity. The role is never filled. The same happens after anything removes his MiniSim.

## Fix

1. Root: whenever the time traveller's description is in the loaded world and no MiniSim has his id, EA's own `MiniSimDescription.AddMiniSim` makes one. The MiniSim is marked `Instantiated`, as EA's request marks it after an unpack (he is a full Sim in this world). This runs at world load and after each request that returns him.
2. Guard: a request whose stored id resolves to no description and no MiniSim returns null instead of throwing. Every caller that can reach this branch tests for null (the two callers that do not are reached only with the id 0). No new time traveller is created there: that would orphan the first one and change the stored id.

Scope: one NPC. No teleport, no fake. Part 1 adds one MiniSim to the saved MiniSim table, the entry EA's travel code expects. The hook goes in only when the switch is on at load.

## Counters

| Slot | Meaning |
|---|---|
| 47020 | would: switch off, a request that cannot resolve, left to EA (it throws) |
| 47021 | fixed: such a request answered null |
| 47022 | errors |
| 47023 | MiniSims added for the time traveller |
| 47024 | MiniSim seen missing with the switch off |
| 47025-47027 | spare |

## Proof status

Not run in game yet. Forced repro `timetravelermini-force` (queue `tools/harness/queues/force-timetravelermini-1222.json`) is built but not yet run. It needs Into the Future installed.

The harness cannot travel to the Future world, so the repro builds the same state in the loaded world: inside one synchronous call the stored id is set (EA's `SetTimeTravelerSimID`) to an id that names no description and no MiniSim, EA's own request runs, and the real id is put back in a `finally`. Off: `NullReferenceException` (would 47020). On: null (fixed 47021). The MiniSim-on-load part is covered by rule rows in the same step, not by a live trip.

## Not done here

A save that is already in the Future world without his MiniSim gets no time traveller until the household has been home once (part 1 runs there): the request returns null. Creating a second one was ruled out (see Fix 2).

## Siblings checked

`MiniSimDescription.Find(id).Unpack*` with no null test: `PerformanceCareer.GetSteadyGigProprietors` (docs/2757, `steadygignull`).

## Overlap

None. The time-traveller items in leads-itf-1219 are other paths; `rolekillrelisten` (docs/2750) re-subscribes `TimeTravelerRole.KillSim` and does not touch this method.
