# 955: Lead sweep 2026-12-04 (top open leads of the lead queue)

Source: `node tools/harness/lead-queue.ts` (docs/901, branch post/leadq-1203) over the run archive (1,198 logs: 731 fixes-on,
182 default, 285 player; 6,726 issue keys, 2,924 open). The 15 highest-scoring open leads outside the areas other agents own
(placement, autonomy scoring, idle gaps, door-adjacent objects, elevator / bathroom waits, crash and script-error buckets,
reach / locked-door routes, NRaas, memory growth, native audit, SU start / car spawns) were worked. Outcomes are rows of
`docs/data/lead-outcomes.jsonl`. Method: decompiled C# found by grep / semgrep, then the logs.

## 1. Outcomes

| lead | verdict | why |
|---|---|---|
| `reserved\|blocked by Sim (SocialInteractionB target Sim)` | built (docs/686 §30) | 3,686 lines, distance to goal 0-0.5 m in 99%: the starter ends its walk on top of the receiver, whose 0.5 m walk to its jig spot then fails every stand-and-wait replan (13-42 per route) with the starter as blocker. Exactly the case of standwaitfix + standwaitsocial (ON since 2026-11-29) and socialreach. No new fix. |
| `syncwait\|none / partner SocialInteractionB: failed` | no-gain | 908 lines: the starter's wait is 0.0 sim-min median, 0.5 p90 (socialreceivefail ends it); the failure itself is the receiver route of the lead above. |
| `routefail\|UseDishwasher target DishwasherCheap: NoDestinationSpecified` | built (§2) | one dishwasher on one lot (856 of 866 lines): the walk's replans lose the routing slot and fail "no destination" 5-6 times a walk. The wait cannot end by waiting: standwaitnodest. The slot loss itself is layout-specific (not found). |
| `routejob\|Watch target GrandPiano: result 16` | by-design | `MusicalInstrument.DoRouteForWatchOrDance`: three plans (cone in the room, full circle, platform allowed), each 0 ms with 0 nodes; ~4 lines a run. |
| `routejob\|Scare target Sim: result 10`, `routefail\|Scare target Sim: NoDestinationSpecified` | by-design | `Sim.BaseScare.Run`: a radial plan behind the target in its room first, then `RouteToDynamicObjectRadius`; the scare completes (BeScared sync ok in the same log). 0-1 ms. |
| `routejob\|TakeCellPhonePhotoSingleSim target Sim: result 16` | by-design | one `RouteToDynamicObjectRadius`, 0 ms; the photo is skipped. Repeats of up to 25 a run by one paparazzo are autonomy re-picks (autonomy owner). |
| `routejob\|RouteToSim target Sim: result 10` / `result 16` | by-design | `ScenarioSituation.RouteToSim`: one radial plan in the target's room, result ignored, the scenario's route-away alarm follows. 0 ms. |
| `held\|kd cam recheck would hold, in view` / `held, in view` | by-design | measurement lines of the native `kdcutcamrecheck` (docs/197), 30 a minute; not a Sim hold. |
| `held\|interaction running > 120 sim-min: Visit <lot>` | by-design | the Visit runs for its situation; `still` 0.3 sim-min = the visitor moves. |
| `held\|... Sleep Until Fully Rested`, `held\|... Work out until fatigued` | by-design (§3) | stand still by design; added to `stuck-rule.ts`. |
| `rising\|world precompute:`, `rising\|door memo x mode N:`, `rising\|door memo x misses:`, `rising\|disc yield:`, `rising\|ts3fixes: hold:` | by-design (§3) | periodic status lines and hold-start lines; they follow play time, not a loop; excluded from the rising rule. |

Left to their owners: `blocked by LoveseatDanishModern (PillowFight / SocialInteractionB)` (a social jig placed into a loveseat:
placement), `blocked by BarstoolDive (ServingContainer_CleanUp target Plate)` (a stool on the plate's routing slot: placement /
object-adjacent), every `DestinationPortalLocked` and `NoPathToDestination` lead (reach), the engine-lock leads (native).

## 2. standwaitnodest / standwaitnodesthh (standwaitnodest on by default since the v0.3.4 RC, standwaitnodesthh default off; counters 6220-6224)

[verified, decompiled] `ObstacleEncounteredRouteInterruptAction.StandAndWaitCycleHandler` replans a failed route each cycle and
answers "keep waiting" when the replan fails, whatever the failure was. standwaitfix (docs/686, default ON) adds a replan without
people; when that fails with `FailedBecauseNoDestinationSpecified` the route has no goal left even with every Sim ignored, and the
wait runs to its timeout (20 sim-minutes in the tuning) for nothing.

[verified, logs] routes with 3 or more "no destination" replans: 1,621 (up to 34 on one route; UseDishwasher 102, UseToilet 171,
MopPuddle 75, WashDishes 86, GrabAServing 41). standwaitlog waits that ran to the timeout after failed people-free passes:
MopPuddle 21.9 sim-min (4 passes, nobody near), GoHome 21.8-22.1 (3), GetInPool 20.0-22.1 (2). Waits whose no-destination
replan later succeeded (128 "end replan", 25 "end pass" with standwaitfix on) never reach the rule: it needs failed
people-free passes in a row.

Fix (`StandWaitNoDest.cs`, rules `StandWaitNoDestCore.cs`, hook in `StandWait.cs`'s pass): after `kStandWaitSocialPasses` (2)
people-free passes in a row that found no destination, the wait ends the way the timeout ends it (the route fails the game's
way, ~17 sim-minutes sooner). The sibling of standwaitsocial (docs/686 §30), sharing its decision and pass count; social halves
keep that rule. A pass that fails for another reason (no path, a lock, an object) restarts the count; a Sim at the route's end
gets no pass (standwaitfix). Nothing is teleported. `standwaitnodest` = NPCs, `standwaitnodesthh` = household and selected Sims.
Off = compare mode (would). Check: `StandWaitNoDestCheck run|result`. Self-check: `node tools/selftest/standwaitnodest/run.ts`
(9/9). Proof status: **built from code + log evidence, not yet run in game**.

Sibling rule `sweep-wait-blind-replan` (`tools/static/sweep-siblings.semgrep.yml`) over the decompiled gameplay code and our
mods: 1 hit, the seed. `DestinationObstructedRouteInterruptAction`'s cycle has the same blind failed replan in a different form
(it pushes and rechecks the obstruction each cycle): lead, not fixed.

## 3. Harness: lead-queue hygiene

- `tools/harness/stuck-rule.ts`: `Sleep Until ...` and `Work out until fatigued` stand still by design (the held leads above
  close at the census instead of each run).
- `tools/harness/log-issues.ts` rising rule: `world precompute`, `door memo x`, `disc yield` status lines and `ts3fixes: hold:`
  start lines are not rising issues.

Self-checks: `node tools/harness/stuck-rule.ts`, `node tools/harness/log-issues.ts --self-check`.
