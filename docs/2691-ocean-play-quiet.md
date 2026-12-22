# 2691. Failed autonomous ocean play stays quiet and is not retried (oceanplayquiet, 2026-12-22)

Status: built from code, NOT RUN in game. Switch `oceanplayquiet` (tuning `kOceanPlayQuiet`), default ON (water / boats /
swim rule of 2026-12-22: bugs and improvements here ship ON, each behind its own switch). Source
`mods/ts3fixes/src/OceanPlayQuiet.cs`, check `Fixes.OceanPlayQuietCheck run|clear|result` (`OceanPlayQuietChecks.cs`).
This is an improvement: EA's code works as written and plays badly.

## Cause

- [verified, decompiled `Terrain.GoAndPlayInOcean`, extracted ITUN] GoAndPlayInOcean is autonomous only (its ITUN
  disallows user-directed use). Its test passes on any lot that is partly in the sea or a beach community lot. Its Run takes
  the nearest swimming point, builds a `PlayInOcean.Definition` with `mAutonomyCall` set and runs it; on failure it adds the
  RouteFailed exit reason.
- [verified, decompiled `Terrain.PlayInOcean.Run`] with `mAutonomyCall`, a null `TryPlaceJig` (no spot in 0.2-1 m of water,
  `kPlayInOceanMinJigDepth` / `kPlayInOceanMaxJigDepth`, within `kPlayInOceanRouteDist` of the point) or a null
  `GetSucceededPlanRouteToOcean` skips only the "could not place" notice; `Actor.PlayRouteFailure()` (balloon and
  route-fail animation) still runs.
- [verified] nothing remembers the failure: a steep shore never has the shallow strip, so the NPC picks the same activity on
  the same beach again and again.

## Fix (NPCs, autonomous calls only)

Four swaps with original stubs, installed only when the switch is on at load:

- `PlayInOcean.Run` (yields; stub remap): for an autonomous run of a `mAutonomyCall` definition by a Sim that is not
  household, selected or of unknown scope (`IsPlayerSim`), the Sim is marked as running. A remembered lot ends the run at
  start (no animation; GoAndPlayInOcean adds EA's RouteFailed exit reason).
- `PlayInOcean.TryPlaceJig` and `PlayInOcean.GetSucceededPlanRouteToOcean` (static, no yield): a null answer for a marked Sim
  (the jig's first ignore id / the leading routing Sim) sets EA's own `Sim.PlayRouteFailFrequency` to `NeverPlayRouteFail`
  for the `PlayRouteFailure` call that follows. Run restores the old value right after (EA uses the same save / set /
  restore pattern in its foal follow, Daycare and imaginary-friend code; the interaction queue also resets it to
  `AlwaysPlayRouteFail` at every transition). The lot is then remembered for `kOpqMemoHours` = 4 sim-hours (our own constant;
  no EA tuning value changes). At most 256 lots; cleared at world quit.
- `GoAndPlayInOcean.Definition.Test`: after EA's test passed, an autonomous pick by an NPC on a remembered lot is refused
  (sim thread only; the autonomy worker gets EA's answer, and the Run check above catches a pick made there).

Player-ordered Play in Ocean (a Terrain click, `mAutonomyCall` false) keeps EA's behaviour fully, notice and animation
included. Household, selected and unknown-scope Sims keep EA's path (the 12-22 brief: skips and throttles stay NPC-only).
Only the jig and plan failures are touched; a failed walk to the shore (`FishHere.RouteToFishingLocation`) or an
interrupted wade keep EA's answer. Flipped off at runtime: EA's route failure plays and the failure counts as "would".
Unbounded worlds: memo keyed by lot id, bounded size, nothing tied to world size.

## Siblings checked

- `JoinPlayInOcean.Run` plays `PlayRouteFailure(Ocean)` when the joining Sim's plan to the jig fails; it is a social join,
  not an autonomous solo pick from GoAndPlayInOcean. Listed, not built.
- `PlayWithInOcean` places its jig the same way (`TryPlaceJig`); not marked, so EA's path. Listed, not built.
- Snorkeling's ocean route failure is a separate lead (beach leads A3 / B5) and belongs to another builder.

## Relation to the beach leads

The beach-area lead file does not name PlayInOcean: it lists "SwimHere / Ocean" as not triaged, read the PlayInSand run loop
with no bug, and has two snorkeling leads of the same shape (a route failure played on an ocean activity that cannot route:
A3 "every ocean find first plays a route failure", B5 "one failed lap does not end the swim"). Different interaction and
code path (`Snorkeling.Run`), no shared hook; the two fixes can ship side by side. If both land, the route-fail handling
could share one helper later.

## Overlap

No ts3fixes switch hooks these four methods. `AutShadowLocalList.cs` names `Terrain+PlayInOcean+Definition` in its local
list (autonomy shadow); the test hook here is on `GoAndPlayInOcean+Definition` and answers EA's result on the worker.
`shorememo` caches `World.FindPlacesOnShoreline` for `FishHere.RouteToFishingLocation`, which PlayInOcean.Run calls between
the jig and the plan; both work together unchanged.

## Counters

| Slot | Meaning |
|------|---------|
| 28960 | fixed: route failure skipped, lot remembered |
| 28961 | GoAndPlayInOcean tests refused (remembered lot) |
| 28962 | autonomous PlayInOcean runs ended at start (remembered lot) |
| 28963 | would: jig / plan failure seen with the runtime switch off (EA's route failure played) |
| 28964 | errors (EA's path kept) |

## Proof status

Forced repro `oceanplayquiet-force`, queue `tools/harness/queues/force-oceanplayquiet-1222.json` (Baseline-IP-Spring). The
agent step `oceanplayquiet_force` teleports an NPC to a beach community lot, aims EA's autonomous PlayInOcean definition (the
one GoAndPlayInOcean builds) at a point inland where EA's TryPlaceJig finds no spot (checked first) and adds it to the queue,
off then on. Off must show `would` 28963 up (BROKEN), on `fixed` 28960 up and GoAndPlayInOcean refused on that lot (FIXED),
errors 28964 at 0. Built from code, not yet run in game.
