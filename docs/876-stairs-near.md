# 876. Problems near stairs: objects by a landing, objects on a landing, stairs removed under a Sim (2026-12-05)

Player request (2026-12-05): "think of other issues stair placement etc can create, and also issues near stairs", then
"those problems near stairs should all be relaxed" and "also fix the bugs". Branch `post/stairnear-1205`. Status of
every fix: **built from code, not yet run in game** (offline selftest 32/32, ts3fixes compiles).

Doc number: docs 900-999 (alexvixell35-stack's block) is full on upstream/main and every origin branch; `registry.ts`
has no block past 999. 876 is free on every branch and inside the shared contributor block 500-899. Renumber at
import if the maintainer prefers another number.

Sources: decompiled `Sims3.Gameplay.Core.Stairs` (+ `StairsPortalComponent`), `StaircaseSpiral`, `PortalComponent`
(+ `AcquireLaneRouteAction`), `Route.RouteOption` (ilspycmd); docs/92 §3.3 (portal tunnel footprints); route-fail,
lane-wait, stand-wait and stair-time lines of the run logs. Marks: [verified] = read in the code or counted in logs;
[inferred] = concluded.

Not duplicated: `sharelanes` / `simpass` / `clipwait` / `standwaitfix` / `lanewaitspot` (Sims on lane ends and in the
way, docs/686 §8-9, docs/989), `stairwaitend` (30 sim-minute deadline, docs/612), `stairflow` / `angleentry`,
`stairend` + `[StairStack]` (docs/999), `ladderkeep` (docs/992), `dooradj*` (docs/914, doors and arches only),
`elev*` (docs/996).

## 1. Issues checked

| # | Issue | Verdict | Where |
|---|---|---|---|
| 1 | Object whose routing slot lies by a stair landing cannot be used (counter, fridge, chair beside the stairs) | **fixed + relaxed: `stairadj`** [cause inferred, same as docs/914 for doors] | §2 |
| 2 | Object on a landing (buy mode, moveobjects, Library lot): every lane end obstructed; Sims walk to the stairs, fail there, plan the same stairs again | **EA bug, fixed: `stairobjpass`** [verified] | §3 |
| 3 | Stairs deleted or hidden (tomb stairs) while a Sim walks them: the walk never ends | **EA bug, fixed: `stairreset`** [verified code path; trigger frequency not measured] | §4 |
| 4 | Reset of the active Sim in a stair walk leaves the camera in stair mode | **EA bug, fixed: `stairreset`** [verified] | §4 |
| 5 | Sims standing or chatting on a landing block others; crowded landing makes Sims wait | covered: `sharelanes` (people-free replan of "destination portal locked"), `simpass` / `clipwait` (clip near portals), `lanewaitspot`; EA itself pushes Sims off the exit landing during each walk (`OnPortalStart` pushes Sims within 0.6 m of the exit slot) [verified]. Straight stairs' lane test never counts Sims [verified] | docs/686 §8-9, docs/989 |
| 6 | Sim picks the far stairs because the near one's landing is crowded | not a stair-script choice: the planner prices portals; standing Sims only matter through their footprints (docs/92), which `sharelanes` replans past. No log line shows it (0 `lanewait` on straight stairs in 204 storms, docs/989 §2) | lead (no evidence) |
| 7 | Toddlers, puppies, kittens routed through stairs | `OnPortalStart` refuses them and fails the route [verified]; whether the planner ever sends them there is native (portal age flags) | lead |
| 8 | Horses, pets near stairs | pets use EA's lane fallback like Sims; dogs going down have their own exit side test [verified]; nothing found | not a bug found |
| 9 | Placement: landing blocked by wall, half wall, railing, fence, door, window, column; top on a platform edge or another floor height | EA's validator checks landing tiles (`0xCB4570` / `0xCB0860`, docs/999 §2) [verified static]; which step refuses is logged by `[StairStack] Log` (docs/999). Objects placed later on a landing are issue 2 | relaxed only via docs/999 `Relax`; rest lead |
| 10 | Wall built across a used landing | build mode's wall tool vs stair landing: native, not read | lead; `StairNearCheck lot` names the obstructed ends |
| 11 | Library / Exchange lots with invalid stairs | same symptom as 2 (obstructed ends) or 10 | `StairNearCheck lot` |
| 12 | Stairs ending at a pool edge or slope; landing in a room locked against the Sim | locks: kept (EA, `HhDoorLockedAgainst` / "destination portal locked" never bypassed); pool edge / slope: no code path found | not a bug found |
| 13 | `Stairs.RouteUpOrDownStairs` ("Go Up/Down"): first level test is overridden by the distance test | redundant code, same pick; retry bounded (once, then shrug) [verified] | not a bug |

## 2. `stairadj` / `stairadjhh`: objects by a landing

[verified] Stairs are room portals (`Stairs.GetRoomConnections`, `IsAllowedThrough`); the planner writes each room portal's
tunnel footprint per Sim (docs/92 §3.3, `0x632460`). [inferred] A routing slot whose Sim footprint reaches into that
keep-clear area is refused as a destination, the docs/914 cause for doors. EA's planner has the option to leave it out,
`IgnorePortalTunnelFootprintsAtDestination` (`0x80000000000000`), used by EA only for the horse stall and the mysterious
device door.

Fix (RouteBackoff.cs Plan / Replan, after `ladderfootshoo`, before `blockeduse`): a failed plan to an object, with a
straight or spiral stair lane end within 1.5 m (flat, same level) of a wanted routing slot (2.5 m of the object for ring
routes), is made again once with that option. Kept as EA: "destination portal locked", a room locked against the Sim, a
Sim as the blocker, a plan that already had the option. The walk is EA's plan; only its end may reach into the landing's
keep-clear area (clipping at stairs is allowed). Humans. Off: counted as "would", one `stairnear: adj:` line each.

## 3. `stairobjpass` / `stairobjpasshh`: an object on a landing (EA bug)

[verified, `PortalComponent.AcquireLaneRouteAction.AcquireLane`] Before the lane lock the action asks `IsFullyBlocked`:
every lane's `IsLaneUnobstructed`. For straight stairs that test passes `checkForSims: false`, so it counts objects only;
spiral stairs use the base test, also called with `checkForSims: false`. All lanes obstructed -> `AcquireLane` returns
false and the route fails at the foot of the stairs after the whole walk there; nothing remembers it, so the next plan
uses the same stairs. The lane search right after it (`GetFreeRoutingLane`) keeps the first obstructed lane as its
fallback (`slot3`) and returns it when no free lane is left: EA's own rule is "an obstructed lane rather than none", and
the planner already routed through the stairs.

Fix: `IsFullyBlocked` answers false for straight stairs (not hidden) and spiral stairs, for Sims that may walk stairs (not
toddlers, puppies, kittens: `OnPortalStart` refuses them anyway). The Sim takes EA's fallback lane and walks the stairs,
clipping the object at the landing. Doors (their override calls the base and keeps EA's answer), ladders, elevators and
every other portal keep EA's answer. Swap: `PortalComponent.IsFullyBlocked` (swap-stack-audit row added, no yield).

Root cause vs relaxation: the object on the landing is the player's placement (buy mode or moveobjects); EA's build
validator keeps landing tiles free for stairs placed afterwards (docs/999 §2). Not moved or deleted by us (the player's
object). The warning lead: `StairNearCheck lot` names stairs whose every lane is obstructed.

## 4. `stairreset` / `stairresethh`: stair state left behind (EA bugs)

[verified, `Stairs.StairsPortalComponent.OnPortalStart` / `Stairs.OnStairsCompleted`]
1. A walk that started sleeps in `while (entry.mbSleeping) Simulator.Sleep(10)` until the native completion callback.
   `OnStairsCompleted(stairs, follower)` looks the stairs up by id and returns when they are gone, so a Sim on stairs that
   are deleted never wakes. EA waits forever; `stairwaitend` (on) ends NPC waits after 30 sim-minutes and keeps household
   waits. Hidden stairs (tomb stairs, `SetHiddenState(true)`) remove their portals; whether the native walk then calls
   back is not known, so they get a longer grace.
   Fix: StairDup82.cs's existing `OnPortalStart` hook arms a repeating 1 sim-minute alarm (removed when the walk
   returns). When the Sim still waits and its stairs are gone (2 ticks in a row) or hidden (10 ticks), the wait ends as
   `HandleStairsCompleted(false)` ends it and the Sim gets EA's elevator failsafe `SetObjectToReset` (no walk teleports:
   the Sim is mid-air on stairs that no longer exist).
2. `Camera.SetOnStairs(true)` is set for the active Sim and undone only on the method's normal returns; a reset during
   the walk (`ResetException` out of the sleep) leaves the camera in stair mode. Fix: the same hook undoes it when the
   walk leaves by an exception.

Siblings (`tools/static/stairnear-siblings.semgrep.yml`, run over all decompiled game code and `mods/`): the
callback-woken sleep loop occurs only in `Stairs.OnPortalStart` (elevators have EA's own 30 sim-minute failsafe);
`Camera.SetOnStairs` is set only there. No other site.

## 5. Switches, counters, check

| Switch | Default | Scope |
|---|---|---|
| `stairadj` / `stairadjhh` | off / on | NPCs / household and selected Sims (hh acts only with the base switch) |
| `stairobjpass` / `stairobjpasshh` | off / on | the same |
| `stairreset` / `stairresethh` | off / on | the same |

Counters 7760-7779 (docs/registry.md), `kCounterSlots` 7800. Check `StairNearCheck`:
- `run`: the rules with controls;
- `result`: counters and the last `stairnear:` line;
- `lot`: read-only scan of the active lot: per staircase each lane end, obstructed or free for the selected Sim (objects
  only, EA's stair test), the objects within 0.75 m of each end, "ALL LANES OBSTRUCTED (EA fails routes here)", and every
  object with a routing slot within 1.5 m of a lane end. This is the diagnostic for the player's own lots.

Repro `stairnear-check` (tools/harness/repros.json), selftest `tools/selftest/stairnear` (32 checks).

## 6. Test steps (player, on the other PC)

1. Install the branch's ts3fixes package. With everything off, open each of your own lots and run `StairNearCheck lot`
   (agent `reflect_call Ts3Fixes.Fixes.StairNearCheck ["lot"]`); send the line. Any "ALL LANES OBSTRUCTED" or "OBSTRUCTED"
   end is a candidate for steps 3-4.
2. Turn on `stairadj`, `stairobjpass`, `stairreset` (tuning `kStairAdj`, `kStairObjPass`, `kStairReset`, or agent
   `patches`); the hh variants are already on.
3. Objects by a landing: put a fridge or a counter with a stove right beside the bottom and the top landing of a straight
   staircase (buy mode, no moveobjects). Order a household Sim to use each; let NPC visitors use them. Expected: used;
   `stairnear: adj: ... plans` lines for any slot EA refused. Off arm: the same objects may shrug.
4. Object on a landing: with `moveobjects on`, put a plant or end table on the top landing of a staircase that has a
   second free route upstairs blocked (only these stairs lead up). Order a Sim upstairs. Expected on: the Sim walks the
   stairs and clips the object; line `stairnear: objpass: ... passed`. Off: the Sim walks to the stairs and fails
   (route-fail shrug), line `... would pass`.
5. Stairs removed under a Sim: while a Sim walks a flight, pause, delete the flight in build mode, resume. Expected on:
   within 2 sim-minutes the Sim is reset to a valid spot, line `stairnear: reset: ... gone`. Off: the Sim may stay stuck
   (household) or until 30 sim-minutes (NPC, `stairwaitend`).
6. Camera: with the camera following the active Sim on stairs, reset the Sim (`resetsim` / MasterController) mid-walk.
   Expected on: the camera behaves as off stairs afterwards.
7. Send `StairNearCheck result` and the `stairnear:` lines. Errors counter must stay 0.

## 7. Leads (not built)

- Toddlers routed onto stairs (issue 7): needs a game check whether the planner ever sends a walking toddler there.
- Build-mode warning when a buy-mode object covers a landing (issue 2): EA has no hook in the managed buy tool for
  this; native `0xCB4570` (landing test) is only reached by the stair tool. `StairNearCheck lot` is the diagnostic.
- Wall built across a used landing (issue 10): native wall tool, not read.
- Ladders with an obstructed end: same `IsFullyBlocked` shape; left to EA (a climb into an object at the top is not a
  landing clip).
- `stairadj` and docs/914 `dooradjport` both retry with the same route option; when both merge, a plan by a door and a
  stair is retried once by each (the second skips when the option is already set and kept; dooradj resets it on failure,
  so a second identical plan can run). Merge note: share one retry.
