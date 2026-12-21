# 2002: siblings of the combo-1211 fixes: unseen follower meet-ups (`unseenskipmeet`), npcstallend's exempt split (`npcstallendorphan`)

2026-12-12, branch `fix/siblings-1212` (off `test/combo-1211j`). Both switches default off, **built from code, not yet run in
game**. Household and selected Sims are in neither (a Sim of unknown scope counts as household).
Upstream port (2026-12-12): this was docs/745 on the fork (taken upstream by docs/745-sprinkler-basement). unseenskipmeet builds
on unseenskipwalk (docs/2011, brought in with this PR); the exempt split builds on npcstallend's joint-activity exemption
(`NseJoint`, PR #1049, brought in as its commit). Soak readings are in §6.

## 1. Which combo-1211 mechanisms paid off, and where their siblings are

The combo-1211 soaks (`combo1211-sum.py`): npcstallend cancels 90 -> 9 (Bridgeport), 35 -> 1 (Isla Paradiso) once the stall
exits (npcloopexit, workoutexit, waitbound, watchwaitdead) were in; door host calls per plan dropped with doorgen / door asks.
The sibling search took each paying mechanism and asked which EA paths of the same shape it does not cover. Frequencies are
from the last 60 run logs (`phase-20261211-*`, `phase-20261212-*`, 399,516 lines, `routefail job:` lines parsed by
interaction, result and seen tag) and the player logs 1211b / 1211c.

| Mechanism | Sibling not covered | Evidence (60 runs) | Here |
|---|---|---|---|
| unseenskipwalk (unseen NPC lot trip ends after one failed plan) | **follower meet-up of a group outing** (`FollowerMeetUpAtPoint`, `GoHereWithHoldingInteraction.Run`) | **1,190** failed plans of unseen NPCs (NoPath 664, NoDestination 526): the top unseen NPC failure no fix covers; trouble rank 1211 row 4 (6,950 NoPath, 32 stalls overall); unseenskipwalk refuses leaders with followers (`unseenskipwalk_group` 6-16 a run) | **built**: `unseenskipmeet` (§2) |
| npcstallend (3 h stall, EA cancel) | instances pushed **above Autonomous** are exempt with the household ones; nothing ends a pushed loop whose situation is gone | `npcstallend_exempt` 216-387 a run on the npc / all arms, never split by cause | **built**: exempt split counters (always on) + `npcstallendorphan` (§3) |
| unseen NPC failed plans on the lot (not trips) | `ServingContainerGroup_GrabAServing` 426, `PetStartle` 327, `EmptyTrash` 208, `GetMailEx` 133, `GoToVirtualHomeInternal` 192 (unseen) | counts on the left | lead (§4): the route-failure agent's area |
| mopclaim (tile hold for the nearest puddle) | `Terrain.AbsorbPuddle` (Plant Sims, same `GetClosestPuddle` + `CanMopPuddle(ignoreSims: false)` after the walk), `LeafPile.Rake` (`GetClosestLeafPuddle`, same race, autumn) | not seen in the logs (rare Sims / season) | lead (§4) |
| laneholderpush (forced push of a lane-end holder) | pets: `LaneHolderPushCore.Decide` keeps "not a human"; EA's `BePushed.Run` has its own dog / horse / foal distances, so EA means pets to be pushed | no pet holder in the soaks (no pet households there) | lead (§4) |
| boatroutenull (null route from a boat without RoutingComponent) | `Terrain` follower placement `boat.CreateRoute()` (Terrain.cs ~11850), `Helm` map-view route `houseboat.CreateRoute()`, `PositionBoatForAttack.Run` `Target.CreateRoute()` | 7 hits of the original in 10 days; siblings rarer | lead (§4) |
| preplancbgreet, papaoutside | other ungreeted NPC roles that target an indoor room of a home | papaoutside's note: no other EA role says it waits outside | none found |

Stairs were left alone on purpose (EA's strictness stays; another modder is changing toddlers on stairs).

## 2. `unseenskipmeet` (tuning `kUnseenSkipMeet`, default off)

**EA** [verified, decompiled `GoHereWithHoldingInteraction.Run`]: a follower plans to a `RadialRangeDestination` round the
meeting point (radius branch, `mbUseRadius`), up to `kNumberOfTimesToRoute` (3) times, the point moved at random by
1.5 x spacing after each failure. A failed walk still counts as a success when the Sim ends within `kMaxFollowerRadius`
(3.5 m, + 0.375 m per follower over 4) of the point. After the last failure the group's route callback gets false and the
follower gets `RouteFailed`.

**Fix** (`UnseenSkipMeet.cs`, rules `UnseenSkipMeetCore.cs`): at the end of `RouteBackoffHook.PlanHook`, next to
unseenskipwalk's pass (no swap), armed only when the tuning was on at load (`ApplyUnseenSkipMeet`, from `ApplyTuned`):
the first failed `Route.Plan` of an NPC follower whose own task runs `FollowerMeetUpAtPoint` with a live group, when

- the follower is not a household or selected Sim, and neither the leader nor any other follower is one (an unreadable
  group counts as one);
- it is unseen (`UfWhy` 0, `TownieUnseen`: on foot, standing, not riding), a human child or older, carrying nobody, not in
  a rabbit hole (hover train meet-ups);
- the leg is the plain radius one: not the `RouteToPoint` branch (no success radius there), no boat (`BoatWillBeUsed`),
  no swim (`SwimHereWith` leader), no hover train (`mUseHoverTrain`); the flags are read by reflection, unread = refused;
- the meeting point (the plan's original destination) is valid, not on the active household's lot, and out of view
  (`FarFromViewers` + `UfGoalUnseen`); no placement of this Sim by this fix in the last 10 sim-minutes,

then EA's `FindGoodLocation` for the Sim's footprint looks for a spot at most 3 m from the point (`MaximumSearchRadius`).
The spot must be outdoor ground (`UfOutdoorGround`: never a room, so never a locked one), not a pool or below ground, not a
tomb or hidden room, not on the active lot, with no other Sim within 0.75 m, out of view, and within 3 m of the point;
the case is asked again after the search (it may yield). The Sim is placed (`PlaceSim`) and the same Route is planned once
more from there (`UswReplan`, with this fix's counters). EA's Run goes on: a plan that works is walked (a step or two), one
that fails leaves the Sim inside EA's own success radius, so the group goes on as EA's own fallback lets it.

Rule fit: the unseen-NPC skip-walk the player approved on 2026-12-11 ("an NPC nobody can see may arrive at an off-screen
destination ... after one failed plan"); nothing seen moves, no lock or privacy is crossed (outdoor ground only), no
player order is touched. Works with: unseenskipwalk (one nested mark `sUswTasks`, one replan helper; a lot trip is never a
meet-up), groupwaitbound (the leader's wait ends sooner because the follower reports success), the trip shortcuts (leaders
only). Differs from EA: the follower arrives without the walk; EA would have tried two more random points and then failed.

Counters 9600-9611 (docs/registry.md). Agent check `UnseenSkipMeetCheck`. Offline: `node tools/selftest/unseenskipmeet/run.ts`
(44 checks, 29 hand mutants, wiring by source text). Judged in the soaks by counters 9600-9611 and the
`FollowerMeetUpAtPoint` `routefail job:` lines tagged `unseen`.

Forced repro `unseenskipmeet-force` (2026-12-21: the off and on arms of the former `unseenskipmeet-force-off` / `-on` in one load; Bridgeport): two settled townies, the
follower boxed by `strand_box`'s 8 counters on East Tradewinds Shipping Co. (unseen), the leader stood 8 m away, then
EA's own `GoToLot` with `Followers` = [follower] (agent `meet_force`, TEST-ONLY). The follower's `FollowerMeetUpAtPoint`
plans from the box and fails. Compare mode: with the switch armed at load and set off after, the case and the spot are
judged and a spot that would be taken is counted (9830, `UnseenSkipMeetCore.kWouldSlot`); nothing moves. Every failed
meet-up plan that reaches the fix leaves a record per Sim (`UnseenSkipMeetCheck("did:<full name>")`, 8 lines per Sim,
256 Sims): `off: would place` / `placed` / `kept (<gate>)` / `replan <result>`. Off shows EA's outcome (still in the box,
the meet-up failed); on shows `placed` and the replan.

Run 2 (2026-12-17, VOID): the off arm's box sealed but the fix kept the case as seen (the follower was in view),
and the on arm's single wall leaked on 61 of 62 rings. Since then `meet_force {cameraAwayM: 150}` moves the camera to a lot
150 m or more from the pair, a gate waits for `UnseenSkipMeetCheck("seen:<name>")` to read `why 0 unseen, townie unseen
True, posture Standing`, a `kept (seen)` record names ufplan's why, and the box is `strand_box {plansOnly, walls: 2}` in both
arms on the fork's harness (a second wall of counters 2 tiles out; sealed when his plans out all fail). The
upstream agent's strand_box has neither: here the repro keeps the single immediate box.

Run 3 (2026-12-17, VOID): the follower read unseen 4 s after meet_force moved the camera, but his first plans had already
failed with the camera on the box lot (`kept (seen: why 4 active or camera lot ...)`). Now `camera_away {sim, m: 150}` moves
the camera to the nearest lot 150 m or more from the box, never the active household's lot, and answers `box_lot_active`;
the seen gate runs after it and before `meet_force`.

Proof plan (2026-12-21): queue `tools/harness/queues/force-pr1066-1221.json`, job `force-unseenskipmeet`, package built
`--on kUnseenSkipMeet`. Each arm reads `UnseenSkipMeetCheck("force:<name>")` (`verdict: BROKEN` off, `verdict: FIXED` on) and
`UnseenSkipMeetCheck("result")`, which writes `unseenskipmeet result (switch on|off): would 9830=n, fixed 9601=n, errors 9611=n, ...`
to ts3native.log. `npcstallendorphan` writes `npcstallendorphan result (switch ...): would 9617, fixed 9616, errors 9618` from
`NpcStallEndCheck("result")`. Built from code, not yet run in game.

Pre-mortem:
- `GetApproximateOriginalDestination` of a radial-range route is assumed to be the ring's centre (the meeting point); if it
  is not, the 3 m spot is still near where EA wanted the Sim, but EA's radius test may not pass on a failed replan (the
  follower then fails as before). Counter 9603 (replan failed) next to the group's outcome shows it.
- A spot in a closed pocket: the next leg's plan fails too; the 10 sim-minute loop guard leaves the second failure to EA.

## 3. npcstallend's exempt split and `npcstallendorphan` (tuning `kNpcStallEndOrphan`, default off)

`NpcStallEnd.cs` counted every stall past the mark that it does not end as "exempt" (4101), mixing household Sims, joint
activities with a player Sim and NPC instances pushed above Autonomous priority (a situation's, a role's or a script's).
The last kind is EA's own NPC behaviour while the situation lives, but nothing ends it when the pushing situation is gone.

- Always (counting only, our own code): an exempt stall is counted once by kind: household (9612), player joint or doubt
  (9613), pushed above Autonomous while the Sim is in a situation (9614), pushed with no situation left on the Sim (9615,
  `SituationComponent.Situations` empty; unreadable = in one).
- `npcstallendorphan` on: a 9615 stall is judged like an autonomous one (`NpcStallEndCore.DecideOrphan`): past the mark, not
  an allowed kind (sleep, work, performing, service, fishing, reading, watching), not busy (routing, rabbit hole, parented,
  role, baby or toddler), not in an outfit wait, not cancelled before: npcstallend's EA cancel
  (`InteractionQueue.CancelInteraction(head, false)`), logged `pushed with no situation left, ended (npcstallendorphan)`.
  Off: 9617 counts the stalls it would end. Errors 9618.

Household Sims and joint activities with them stay exempt in every case. Offline: `node tools/selftest/npcstallend/run.ts`
(the new rules, an exhaustive "only an orphan is ever ended" check, 6 hand mutants). Read 9612-9617 in the soaks
too.

Forced repro `npcstallendorphan-force-off` / `-on` (built 2026-12-17, not yet run; Bridgeport): EA's call-over wait
(`Sim.WaitToBeTalkedTo`, pushed at UserDirected by `SocialInteraction.CallOver`, target the caller) on a settled townie
whose caller never comes (agent `wait_talk`, TEST-ONLY). It loops until `CanceledByScript` with no situation behind it.
The 3 sim-hour wait cannot fit a short load, so the TEST-ONLY aid `NpcStallEndCheck("age:<full name>")` sets the tracked
stall's start back past the limit; the next pass judges it. Off: 9615 and 9617 count it and the wait stays; on: 9616 and
the wait is gone. `NpcStallEndCheck("where:<full name>")` reads the head, situations, role and the tracked verdict.

Run 2 (2026-12-17): proved in both arms. Off: the orphaned wait stayed at 3.92 sim-h, `verdict exempt`, `off: would
end 1`; on: `orphans ended 1`, then the Sim's head was Go Home; errors 0 / 0 in both. Run 3's off arm read `orphans ended 2` (rerun
1): with the switch off, `DecideOrphan` answers exempt and nothing is ended, so these were town orphans ended in the
passes between the load, where the fork's package had the orphan switch on, and the repro's `patches` step. The off arm
needs the orphan switch off at load.

## 4. Leads (not built)

1. **Unseen NPC on-lot plan failures** (60 runs, unseen): `ServingContainerGroup_GrabAServing` 426 (NoPath),
   `PetStartle` 327, `EmptyTrash` 208, `GetMailEx` 133 (NoDestination, 0 ms), `GoToVirtualHomeInternal` 192 (+258 seen).
   The same approved relaxation could place an unseen NPC at the object's slot after one failed plan; that is the
   route-failure work of the other agent, so only listed here.
2. **mopclaim for Plant Sims and rakes**: `Terrain.AbsorbPuddle` runs the same tile loop as `Mopping` (GetClosestPuddle,
   walk, `CanMopPuddle(ignoreSims: false)`, shrug); `McPickHook.ClosestHook` acts only for `Mopping` (`(object)this is
   Terrain.Mopping`). Extending the type test (and a hold release for AbsorbPuddle's run) covers it. `LeafPile.Rake`
   (`GetClosestLeafPuddle`) has the same nearest-tile race with no reservation. Both rare.
3. **laneholderpushpet**: pets on a door's lane end are never pushed (`kPet`); EA's `BePushed.Run` sizes pet pushes itself.
   Needs a pet-household repro (a dog lying in a doorway, a Sim ordered through).
4. **Boat route siblings of boatroutenull**: `Terrain.cs` ~11850 (follower placement `boat.CreateRoute()` then
   `SetOption2`), `Helm` map-view drive (`houseboat.CreateRoute().IsPointRoutable`), `PositionBoatForAttack.Run`
   (`Target.CreateRoute().SetOption2`): the same null route when the boat lost its RoutingComponent.
5. **Group leaders**: unseenskipwalk still refuses a leader with followers (`kGroup`); with unseenskipmeet on, the
   followers' meet-ups no longer hold the group, so a leader rule (place leader, followers meet at the new point) is the
   next step once 9601 shows meet-ups placed.

## 5. Status

| Switch | Status |
|---|---|
| `unseenskipmeet` | built from code, offline selftest + 29 mutants; not yet run in game |
| `npcstallendorphan` (+ the always-on exempt split counters) | built from code, offline selftest + 6 mutants; not yet run in game |

## 6. Soak readings (fork combo sets combo-1211k and combo-1211m, 2026-12-12)

Both switches were on in both arms of the combo-1211k and combo-1211m soaks (with many other fixes on), on Isla Paradiso and
Sunset Valley (combo-1211k also on Bridgeport). These runs show the switches running, not a gain of their own:
- unseenskipmeet: 40 cases judged over the k/m runs, 2 placed, both replans succeeded, 0 errors; most cases were kept by the
  leg kind (boat, swim, hover, non-radius), the group rule or a seen Sim.
- npcstallendorphan: 2-4 orphans ended per IP run, 0-1 per SV run; exempt kinds counted on every run (household, player joint,
  pushed); npcstallend errors 0.
- npcstallend stalls of 3 h+ stayed at the low level the earlier combo sets already had (IP 3 / 7 / 8, SV 1 / 3 / 4 / 0 against 35
  and 55 on the release baseline). That drop came with the earlier sets, so it is not these switches'.
