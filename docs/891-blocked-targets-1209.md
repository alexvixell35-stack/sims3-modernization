# 891. Blocked targets from the 12-09 player log: Tend Garden repeats, and four leads that are not new bugs

2026-12-09. Source: player log 1209c (one 79-min Icolopolis session, ts3native 0.36.308, experimental switch set), leads 1, 3,
4 and 5. Read with the decompiled C# (ilspycmd) and our own code. Built from code, not yet run in game.

## 1. Tend Garden plans again and again to a plant it cannot reach (`tendskip`, `tendskiphh`)

**Symptom** [verified, log 1209c]: George's Tend Garden planned to one frostable plant 5 times, each `NoPathToDestination`
with `blocker LightingFloorFairyLampNatural` and the same goal; three of them in one run, two of those with the Sim standing
on the same spot.

**Root (EA)** [verified, decompiled]: `Plant.TendGarden<T>.Run` loops over its wrapped chores (harvest, weed, water, optimum
fertilize, emotion charge) on its one target. `TryWrappedInteraction` clears the Sim's exit reasons and runs the next chore
whenever `IsChainingPermitted(previousSuccess)` holds, and that test lets `RouteFailed` through. Every chore starts with
`Plant.DoPlantRouteAndCheckInUse` (one radial plan to the plant's soil, valid room = the plant's room, `DoRoute`), so a
plant that needs three chores is planned three times, each failure with the route-fail walk and balloon. Only after the
last chore does the run add the plant to `IgnorePlants` and push itself onto the nearest other plant. EA's single-chore
chains (`WaterPlant`, `WeedPlant`, ...) add the target to `IgnorePlants` right after one failed route: dropping a plant after
one failed route is EA's intent; the wrapped loop misses it.

**Fix** (`TendSkip.cs`, `TendSkipCore.cs`): `Plant.DoPlantRouteAndCheckInUse` is swapped. When the route of a Sim whose
current interaction is a Tend Garden fails for good (after our `DoRoute` rules: `blockeduse`, `reachuse` and the rest had
their turn) and the Sim has `RouteFailed`, the run (interaction instance) and the object are remembered. A later route of
the same run to the same object answers at once the way EA's failed route does (`RouteFailed`, false): no plan, no
route-fail walk. The run then finishes its chore list on that plant with no further plans and continues to the next plant,
exactly as EA's loop does after the last failed chore. A route that reaches the object, another run or another object
forgets the record (one record per Sim, table capped at 256).

- No redirect: the player's pick is tried first with EA's full answer; the next plant is the one EA's loop would pick.
- No tuning; no clip, no snap, no wait.
- Scope: `tendskip` = Sims the player does not control (Tend Garden is pushed on other Sims by socials,
  `SocialCallback`), `tendskiphh` = household and selected Sims, only with `tendskip` on. Off = compare mode ("would").
- Installed only when `kTendSkip` is on at load (`ApplyTuned`); proof packages: `build-fixes.ts --on kTendSkip,kTendSkipHh`.
- Counters 8420-8424 (8425-8429 spare): skipped / would / exempt / remembered / errors. Line `tendskip:` (first 100).
- Self-check `tools/selftest/tendskip` (rule), `TendSkipCheck run|result` (in game).
- Repro `tendskip-check`: a 2x2 room closed by four walls (`build_layout`), `garden_plant` (new agent step) puts a weedy,
  dry plant inside and one outside, the selected Sim is ordered to Tend Garden on the boxed plant. Case check: the plant
  route has no fallback but the radial plan itself (min 0.7 m, any distance, the plant's room only), the closed room has
  no door, so every chore's plan fails; `blockeduse` only snaps to routing slots and `reachuse` needs no wall between.
  Off: `would` >= 1; on: `skipped` >= 1.

Siblings: `ClearExitReasons` + `RunInteraction` inside one interaction also appear in BarAdvanced, BoxStall and some store
objects (bar, casino tables, sauna); not reviewed for this shape (leads). Bookshelf ReadSomething (lead 4's second case) is
a slot route (`RouteToSlot`), one attempt per interaction: covered by `blockeduse` / `blockedusehh`, not by this fix.

## 2. Lead 1: sarcophagus on a raised Platform: evidence for `blockedusehh`, no EA bug found

[verified, log + decompiled] `Sarcophagus.Sleep` routes with `RouteToSlotAndCheckInUse` (slot `RoutingSlot_0`, `DoRoute`):
the `blockeduse` path. The NPC Morgana got there through `blockeduse` (`clip 2.2 m to slot ..., walked up first`); the
household Sims failed because `blockedusehh` is off in that session. The second goal of each attempt (the Platform's
origin) is not a retry: it is EA's route-fail walk (`SimRoutingComponent.GetRouteFailPath` re-plans the same `Route` to
1-3 m of the blocker, then to the blocker's location). The strand line shows the slot on level -1 room 13, which the
Sim's room graph does not reach (`rooms connected to 0: 0 8 9`); the Platform is an `IPortalConnectionObject` whose
lanes are registered natively (`Route.AddPlatformPortals`, `LaneInfoFlags.NoLanesAvailableFailsRoute`): no script-side
fault to fix; a native portal check would need a game run. So this is field evidence for `blockedusehh` (clip after the
walk-up, not at a portal).

## 3. Lead 3: the Dance order was not lost; our gohere log blamed later walks on it (fixed)

[verified, log 1209c lines 5311-5878] cmd 125 (Dance on DanceFloor3x3): plan 1 succeeded (32.8 m), one replan during the
walk failed (`blocker None`), the next replan succeeded, and the last route ended `0.0 m from goal`. The Sim reached the
dance spot. The "ends 376 m away, 400 s later" lines are later routes (going home) that our gohere tracker reported as
cmd 125's end: `RflCmdEnd` listens to every route end of the Sim and only checked that a command record existed.
`COVERS GOAL` names the dance floor whose own spot the goal is: expected.

Fix (`RouteFailLog.cs`, diagnostics only): a route end while the Sim runs another interaction than the command's drops
the command record and prints nothing.

## 4. Lead 5: socials toward a Sim in a tub: one failed plan, then EA's route-fail walk; evidence for `socialreachhh`

[verified, log lines 4700-4722 + decompiled] The four "attempts" of cmd 112 are one route object: attempt 1 is the
social's plan (`SocialInteraction.SocialRouteA`: two radial rings round the target's position, valid room = the target's
room); attempts 2-4 are `GetRouteFailPath` re-planning the same route near each blocker (CornerBathtub, then BubbleBath,
then the hot tub, which succeeds) for the balloon walk, so the plan counts in our gohere lines include EA's balloon walk.
The plan near the corner tub itself found 0 candidate spots (`candidates 0/0/0`, 14 objects within 2 m): there is no free
standing spot beside the tub in that room, so a "plan to a spot beside the tub" has nothing to plan to. EA allows talking
to a bathing Sim (`Bathtub.TakeBath` is `IGroupTalk`); privacy is not the cause (no `privacyroom` line during the plan,
and the strand says the portals into the room were open). No EA bug; `socialreach` / `socialreachhh` (docs/686 §17: talk
from within 3 m, else walk to the nearest place within 2 m) is the existing answer for household Sims.

Lead (diagnostics): mark gohere plans made by EA's route-fail walk (`DoRouteFail` cleared on the same route) so they are
not counted as the order's attempts.
