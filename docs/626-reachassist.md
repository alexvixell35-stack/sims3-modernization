# 626. ReachAssist: one mechanism for tasks whose spot objects close (`reachuse2`, `reachuse2hh`)

Status: built 2026-12-06, branch `post/reachuse2-1206`, default off, **built from code, not yet run in game**. Offline
self-check `tools/selftest/reachassist` (52 checks). Forced repro `reachuse2-force` (spool job `s2710-reachuse2-force`).
Counters 8000-8019 (`kCounterSlots` 8020). Code: `mods/ts3fixes/src/ReachAssist.cs`, `ReachAssistCore.cs`; hook chain step
`RouteReach2` and the slot-route policy in `BlockedUse.cs`; `FrsRouteSlot` in `FridgeShare.cs`.

Player's wish (2026-12-06): "We've done it for cleaning when things are not accessible because of other objects, but more
of these tasks that get Sims stuck, with a bit of clipping (in scenarios where needed), would be fine." Follow-ups the same
day: walk through the obstacle first, the near spot second, a faded snap last; one holistic mechanism every blocked-target
fix goes through.

## 1. Ranking (route-failure logs) [verified]

Source: the `routefail:` lines (household Sims: interaction, target, result, blocker) of 1,676 distinct ts3native logs under
the run folder, a blocker Sim and a locked portal (`DestinationPortalLocked`) not counted. "Episodes" = one Sim failing the
same interaction 3+ times in one log (a retry loop). Script: `tools/static/route-reach` lists the route calls; the tally is a
read-only pass over the logs (not committed: it reads private run logs).

| task (interaction) | failed plans | of them no destination | episodes (3+) | logs | covered before this |
|---|---:|---:|---:|---:|---|
| MopPuddle | 2,720 | 1,328 | 279 | 229 | reachuse (floor) |
| WashDishes | 1,417 | 1,065 | 150 | 414 | reachuse slot fallback -> blockeduse |
| **Fridge_EatLeftovers** | 1,155 | 496 | 106 | 265 | **no**: Fridge.RouteToOpen answers before DoRoute (§2) |
| **ServingContainerGroup_GrabAServing** | 1,145 | 373 | 74 | 402 | no (not a reachuse kind; blockeduse only for NPCs) |
| **Fridge_Have** | 1,101 | 318 | 69 | 376 | **no** (§2) |
| **ServingContainer_CleanUp** (second leg: dishes to sink / dishwasher / can) | 762 | 264 | 46 | 284 | first leg reachuse; second leg no |
| Clean | 603 | 447 | 77 | 158 | reachuse slot fallback |
| **UseDishwasher** | 574 | 519 | 82 | 59 | no |
| **PutDownHeldObject** | 550 | 161 | 47 | 160 | no |
| **PutAwayLeftovers** (to the fridge) | 539 | 274 | 54 | 197 | no (goal is not the target) |
| **Book_PutAway** | 503 | 58 | 52 | 193 | no |
| GetHomeworkForDoWith | 408 | 50 | 44 | 145 | reachuse (small) |
| BedMakeBed | 241 | 121 | 31 | 102 | makebedboth / reachuse |
| **Pot_CookOnStove** | 226 | 220 | 41 | 43 | no |
| **FoodTray_Prepare** | 142 | 137 | 21 | 38 | no |
| **Cuttingboard_CleanUp** | 101 | 101 | 15 | 13 | no |
| **Fridge_CleanOutBadFood** | 72 | 45 | 5 | 25 | no (§2) |
| PutCarriedChildInCrib | 53 | 24 | 6 | 20 | no (lead, §6) |
| RepairShower | 48 | 33 | 4 | 11 | reachuse slot fallback |

All-Sim `routefail job:` lines (NPCs too) add: DisposeOutside (trash to the outdoor can) 2,168 / 136 episodes, EmptyTrash
1,383, PutDownChild 979 / 146 episodes, GetMailEx 1,402 (NRaas Overwatch's mail interaction: third party, not touched).
Plants, unclog, bug zap, pet bowls, broken doors, mail (EA's) and repair beyond the shower are rare in these logs (< 30 each).

Bold rows are what this builds (top 3-6 clusters): the fridge (3 interactions), the counter and stove (GrabAServing,
CookOnStove, FoodTray_Prepare, Cuttingboard), the dishwasher, and carry legs (dishes, leftovers, books, held objects, trash).

## 2. Root bug: plans answered before DoRoute [verified, decompiled; tools/static/route-reach rule PREPLAN]

`Fridge.RouteToOpen` plans the walk to `RoutingSlot_0` and answers a failed plan itself (`PlayRouteFailure`, `false`) before
`DoRoute`. Every DoRoute rule (blockeduse, reachuse, viewlenient, unstuck) therefore never sees a closed fridge, NPC or
household. `FutureFoodSynthesizer.RouteToOpen` is a copy; fridgeshare's `FrsRouteSlot` copied the shape. The Roslyn rule
`PREPLAN` (route planned, `PlanResult` tested, `return false` before `DoRoute(route)`) finds 36 sites in the decompiled
gameplay code; the two food ones are fixed here, the rest (jigs for dancing, magic wand, jetpack, boats, performer jigs,
scares, pet greet, werewolf hunt) are leads (§6).

Fix: with `reachuse2` on (hook installed only then, ApplyTuned) and the Sim in scope, the failed plan goes on to `DoRoute`
(`RaWalk`); when the steps keep the case, the game's early answer comes back: the balloon when the caller asked for one, no
`RouteFailed` exit reason the Sim did not have.

## 3. The mechanism (ReachAssistCore order)

Detect: a failed plan with no destination (10), obstructed slots or points (14, 15) or no path (16), no Sim as blocker.
Locked portals (18), aborted plans and missing objects keep the game's answer. Then, once per case:

1. **Grace**: the Sim stands the shared grace (`HhGraceMs`, 2.5 s) and the game plans again; an open spot is walked normally.
2. **Goal repair**: the same route planned with slot obstruction overridden and footprints near the goal not checked; a
   normal walk to the real spot.
3. **Clip walk**: the same route with `PassThroughObjects` (walls and locked doors still count), at most 6 m, no Sim at its
   end; EA's own animation runs at the real spot.
4. **Near spot** (point routes): the nearest place `MinDist..Reach` from the goal, on its level, no wall between.
   Not for a player's order to food, a kitchen task or a carry (the order keeps its goal); fire, cheer, come and see and
   dance keep it for every Sim: a place near the goal is what those ask for (`ReachAssistCore.NearOk`).
5. **Faded snap**: onto the goal, at most the policy's limit (cap 2 m), same lot and level, no wall between, never into a
   room the player locked against the Sim (`HhDoorLockedAgainst`), no Sim there; faded when it can be seen. Since the
   shared end rules (`HhSnapEnd`, docs/686) also: the Sim's own room only, no privacy situation, no crib.
6. **Keep**: the game's answer; the case cools down 30 sim-min (no retry loop).

Slot routes keep blockeduse's steps (walk up to the object's room, clip, snap) with this order and limits: the grace first,
snap at most 2 m. Scope (once, `ReachAssistCore.Scope`): the base switch = Sims the player does not control; the hh switch =
household and selected Sims and acts only with the base switch on. Humans only. Nothing is redirected: the Sim keeps its
object and its order, so a player's order is served, never moved.

Policy table (`ReachAssistCore.Policy`): fire 4 m / min 0.5 m / snap 1.5 m (`fireclip`, `firecliphh`, for the fireclip
branch); food, kitchen, carry 1.5 m / snap 1.5 m point, 2 m slot (`reachuse2`, `reachuse2hh`).

Counters [8000-8019]: cases, would, exempt, grace walks, goal repairs, clip walks, near spots, snaps faded, snaps unseen,
kept, cooling, walks stopped, hand-overs, hand-overs kept, errors, per task fire / food / kitchen / carry, slot cases.
`ReachUse2Check run|result`.

## 4. Public entry (for fireclip and later migrations)

`Fixes.ReachAssist.TryResolve(Sim sim, Route failed, InteractionInstance ia, IGameObject target, Vector3 goal, ReachPolicy policy)`
plans (never walks; the grace sleeps, so call it from the Sim's own task) and returns a `ReachResult` (`Step`, `Walk`, `At`,
`Why`, `Tried`). `Fixes.ReachAssist.Finish(sim, failed, res, walked)` restores the clip options, does the snap, faces the
goal and sets `failed.PlanResult` to arrived.

## 5. Migration onto the core

| fix | now | move | in this PR |
|---|---|---|---|
| reachuse (§686/12) | own near-spot step in DoRoute, fire plan hook | its point kinds become policies; `RuNearPlan` is already shared | no: it is ON upstream and proven; follow-up, one commit, same counters kept as aliases |
| fire (fireclip branch) | its own | calls `TryResolve` with `kTaskFire` | the API is ready for it |
| blockeduse (§686/10) | slot steps | ReachAssist uses them for slot routes (BuCase.Assist) | yes, the policy hook only |
| seatreach (§686/39) | its own grace + clip + snap on blockeduse | a seat policy (grace, snap with seatsnap) | no: ON upstream; follow-up |
| dooradj (#907), stairadj (#955) | open PRs, portal policies (no grace) | `Grace = false` policies | no: not on upstream main yet |
| stalls past the grace | clipwait | detection of a stalled walk feeding `TryResolve` | follow-up |

## 6. Leads (not built)

- PREPLAN siblings (§2): `Sim.BaseScare`, `Sim.PetGreetSim`, `Sim.WatchComedyShow`, `Terrain.WerewolfHuntTerrain`, dance and
  salute jigs, `MagicWand` spells, `Jetpack`, boats; check per site whether a DoRoute rule should see the plan. In our own
  code the rule also finds `ReadWalk.RwTry`, `BoatTrip.BtDriveToLanding` and `RhEntry627.AltSlot` (own fallbacks, not task
  walks; listed only). fridgeshare's `FrsRouteSlot` had it and is fixed here.
- `PutDownChild` (979 failed plans, 146 episodes, all Sims) and `PutCarriedChildInCrib` (53): a Sim as target and a toddler in
  arms; needs its own policy (no clip into the crib).
- `TrashPile.PutHeldTrashInCan` loops over cans (`do ... while (acceptsGarbage == null)`), bounded by `kMaxDisposeTries` and the
  lists; no change needed. `TrashPile.DisposeTrash` gathers piles in a `do` loop whose failed walks add the pile to the
  skip list: bounded.
- GetMailEx (NRaas Overwatch) fails often; EA's `Mailbox.GetMail` is a slot route that reachuse2 does not list.
- Service NPCs (maid's DisposeOutside / EmptyTrash) are carry legs: covered by `reachuse2` (NPC switch) once on.

## 7. Proof status

Built from code, not yet run in game. Offline: `tools/selftest/reachassist` 52/52, `reachuse` and `blockeduse` self-checks
unchanged and passing; ts3fixes builds. Game: spool job `s2710-reachuse2-force` (fridge with an object on its routing slot,
off/on/on/off in one firing).

## 8. Household scope and snap (2026-12-19, `bugfix/reach-snap-household-1219`)

Fault [verified, code]: the 12-17 narrowing (6dd5dd46f5) made `RaScope` pass `player=false`, so the household twins
(`reachuse2hh`, `fireclip`hh) no longer controlled household / selected Sims and the 1.5 m / 2 m `HhSnap` ran for them with the
twin off. Rodney 2026-12-19: short jumps are fine when they fix an EA route failure. Decision per site [verified, code]:
- `RaScope` reports the real scope again (`IsPlayerSim`): a twin OFF stops the snap (and the feature) for household, selected
  and unknown-scope Sims.
- reachuse2 point route (ReachAssist step 5) and slot route (BlockedUse, `k.Assist`), blockeduse (`BuBegin`), reachuse slot
  chores (they use blockeduse's steps): entered only for a failed EA plan (`pr.mType`, `Kind`); `ReachAssistCore.SnapRun(failed,
  scope)` pins "failed route and in scope" at the point-route snap. reachuse itself has no position write.
- fireclip (FireReach.cs:162, `FrSnap`): runs after `FireClipCore.IsCase` (EA's put-out found no plan, or its walk stalled);
  scope `FireClipCore.Decide(IsPlayerSim)`. Household snap no longer unseen-only (`SnapUnseenOnly=false`); seen snaps fade.
- Twins now ON (C# default and `build-fixes.ts` tuning): `blockedusehh`, `reachusehh`, `reachuse2hh`, `firecliphh`. Other
  teleports (seatsnaphh, movefinishhh OFF, ...) unchanged.
Selftest `tools/selftest/reachassist`: household twin on + failed route snaps, twin off no, no failed route no, mutants killed.
Pre-mortem: a failed EA plan that a later grace would have healed still snaps after the grace/repair/clip/near steps (the
snap is step 5, last); a household Sim now fades and snaps up to 2 m in view (accepted by Rodney).
Static review: three call sites + one pure function + four defaults.

reachuse (ReachUse.cs) lines 197 (`RuOnFor`), 217 and 270 (the two plan hooks) passed a literal `false` as the player flag to
`BlockedUseCore.Decide`; they now pass `IsPlayerSim(sim)` (household, selected, unknown scope), so `reachusehh` (ON) controls them.
