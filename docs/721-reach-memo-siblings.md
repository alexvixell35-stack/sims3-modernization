# 721: Shared reach memo: EA scans that re-plan unreachable targets (`reachmemofire`, `windowreachmemo` siblings)

2026-12-09. Sibling search for docs/714 (`windowreachmemo`): EA code that runs **sync** route-plan tests against many
targets from an alarm, a repeating loop or a per-object scan, and keeps **no memory** of the targets it could not reach,
so every pass plans them again. Static search over the decompiled gameplay code (ast-grep rules + a one-level caller walk);
player and test logs only as support. Built from code, offline self-check; **not yet run in game**.

## 1. Search

- ast-grep rule: a `foreach` / `for` / `while` whose body calls a planner (`Route.Plan`, `PlanToSlot`, `PlanToPoint*`,
  `RouteToObjectRadius`, `CanRoute*`, `PlanRoute*`, ...): 57 loops in Sims3GameplaySystems / Objects / StoreObjects.
  Most sit in an interaction's own `Run` (one Sim, one walk) and are not the shape.
- One level up: every method that plans, then every `AddAlarm*`, `OneShotFunction`, `GetClosestObject` / `GetObjects`
  predicate and `InteractionDefinition.Test` that reaches one of them.
- Logs (`routefail:` lines of the phase-* test runs, 4,903 files): the lines name the Sim's interaction, not the caller of
  a probe plan, so they cannot rank probe sites. Extinguish / ServingContainer_CleanUp sync failures are rare in those
  runs (no house fires in them); the big same-goal repeats there are mid-walk `Replan` loops of one Sim (not a scan).

## 2. Ranked (cost = scan rate x targets x chance a target is unreachable; ~1.3 ms per failed plan, docs/714)

| # | Site | Trigger | Memory of failures | Estimate | Done |
|---|------|---------|--------------------|----------|------|
| 1 | `Windows.SpreadWindowFire` -> `TestCanBeSetOnFire` -> `PlanRouteToExtinguish` | 5-min alarm per burning window | none | measured 2,794 plans, 3.6 s in one fire (docs/714) | `windowreachmemo(hh)`, now on the shared memo |
| 2 | `ExtinguishBase.RemoveFire` -> `Fire.PlanRouteToExtinguish` | every pass of every extinguish run (household, firefighter, pushed again by the situation) | none: `Fire.StartExtinguishAlarm` is empty | 2-3 plans per unreachable fire per pass; 5-30 fires in a house fire: tens to hundreds of plans, ~0.1-0.5 s per fire event | `reachmemofire(hh)` |
| 3 | `ServingContainer_CleanUp.GetBestObjectToWashDishes` -> `CheckInUseAndRoutable` -> `Sink.CanRouteToSink` / `Dishwasher.CanRouteToDishwasher` | every dish clean-up (room, then whole lot) | none | 2-6 slot plans per clean-up; a geometry-blocked sink is rare, locked rooms are `reachcache`'s (docs/688) | lead |
| 4 | `SocialTest.TestHorseWooHoo` -> `GetClosestAvailableBoxStallForWooHoo` | social / autonomy test of a horse pair | none | one radial plan per box stall per test; Pets with horses only | lead |
| 5 | `GhostHunter.VerifyConsistency` -> `IsObjectInValidLocation` | 10-min alarm during the job | self-heals (moves the spirit) | a few plans per 10 min | no |
| - | `Lot.GetRoutableIndoorPositions` (party guests, firefighter small fires) | once per party / emergency | none, but one-shot | a closed room plans every object x fire position | `indoorcap` (CandidateLoops.cs #5) already caps it |
| - | `LotManager.RunStuckCheck`, `CarNpcWithNoDriver`, `PrivateEye` snoop | alarm / loop | random points | not memo-able (no fixed target) | no |

Lead noted on the way (not fixed): `NpcParty.TryGetPositionForSim` with `indoorOnly: true` never ends when no indoor spot
plans (the 10-try budget only resets for `!indoorOnly`); its one EA caller passes `false`, so it is not reachable today.

## 3. Shared memo (`ReachMemo.cs`, `ReachMemoCore.cs`)

One table for every site: key (site, target, router, side), value (the failure EA's plan gave, sim-minute, target
position, stamp). Fresh while: within the site's sim-minutes (30), the target has not moved, the clock did not go back
(another save), and the stamp is the same. The stamp is the lot's portal-cache version
(`Lot.GetObjectCacheVersion<IPortalConnectionObject>()`: EA bumps it in `LotManager.ExitBuildBuyMode`, when a portal
object is placed or moved, and in `Lot.RefreshObjectCacheUsers` on a door lock or room-restriction change), so any build
or buy change on the lot drops the lot's answers, plus the site's own part. A hit hands back a route whose plan result is
the remembered failure; the caller runs EA's failure branch. No teleport, no route change, nothing redirected. Each site
keeps only its listed result types (planner aborts, Sim-blocked spots and the generic failure are never kept).

- `windowreachmemo` / `windowreachmemohh` (docs/714): unchanged rule (only "no destination"), now on the shared table and
  also dropped on a build / buy change.
- `reachmemofire` (NPCs) / `reachmemofirehh` (household and selected Sims), tunings `kReachMemoFire`, `kReachMemoFireHh`,
  `kReachMemoMinutes` (30): `Fire.PlanRouteToExtinguish(Sim)`, key (fire, router, router's room and level), keeps no
  destination, all points obstructed, no path and a locked portal. Stamp part: the set of fires on the lot (a fire is an
  obstacle for its neighbour's ring), so a fire put out or a new one drops the fire answers. Installed after `reachuse`'s
  hook on the same method (chained), so a hit also skips reachuse's extra plan.
- Counters 8230-8237: [8230] fire plans skipped NPC, [8231] household, [8232] would skip (switch off), [8233] answers
  remembered, [8234] errors, [8235] EA calls, [8236] EA ms, [8237] stale entries dropped (all sites). 8238-8249 spare.
- Self-check: `node tools/selftest/reachmemo/run.ts` (replaces tools/selftest/windowreachmemo).

## 4. Proof status

- Built (Roslyn on Linux, against the game DLLs), offline self-check 74/74, fix-repro-check, swap-stack-audit,
  check-live-map, tuned-gate-check clean. **Not run in game.**
- No repro run: an off arm would need a house fire whose fires an extinguishing Sim cannot reach and that stay lit
  across repeated extinguish runs; no agent step lights fires in a chosen closed room, and docs/714's window repro needs
  a firefighter emergency no step starts. Next step: a `ReachMemoCheck fire` step (light 3 fires in a doorless room,
  push Extinguish on an NPC twice, read 8230-8236) before any timing claim.
