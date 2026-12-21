# 886: Deleted follower breaks a group trip (`followveh`, `ea-follower-vehicle-nre`)

2026-12-02, decompiled C# + IL (ilspycmd, EA and simler90 core 242 `Sims3GameplaySystems.dll`, local only) + in-game forced
repro. Switches `followveh` / `followvehhh` (tuning `kFollowVeh` / `kFollowVehHh`), default ON (import 2026-12-03, forced repro BROKEN to FIXED). Code:
`mods/ts3fixes/src/FollowVeh.cs`. Counters 5250-5255.

## 1. The error

Known script error `ea-follower-vehicle-nre` (`tools/harness/known-script-errors.json`, first seen 2026-10-16): a
`NullReferenceException` in `Sim.GetOwnedAndUsableVehicle` (5-argument overload, called from the 1-argument one), from
`SimRoutingComponent.CanBePreferredLeader` <- `GetProperLeader` <- `CreateGoHereWithInteractionInstance` <-
`DoRouteWithFollowers` <- `Sim.DoRouteWithFollowers`, under a community-lot visit (LynMods' VisitCommunityLot subclass) or
`GoHome`. The error ends the leader's whole trip interaction.

## 2. The null [inferred by elimination, confirmed by forced repro]

- [verified, decompiled] `DoRouteWithFollowers` (non-empty list) -> `CreateGoHereWithInteractionInstance` ->
  `GetProperLeader(OwnerSim, followers)`. When the leader is not a horse and its own vehicle answer is not a `Car`,
  `GetProperLeader` calls `CanBePreferredLeader(leader, follower)` for each follower, and that calls
  `follower.GetOwnedAndUsableVehicle(follower.LotCurrent)`.
- [verified] This install runs simler90's core mod 242, which replaces `GetOwnedAndUsableVehicle`: with `bAddPending`
  false (the 1-argument overload) both career-car branches are skipped (`if (bAddPending && ...)`). The script
  interpreter does not inline, so a null inside a getter would show its own frame. What is left in the method's own
  frame without a null check is one reference: `Inventory.FindAll<IOwnableVehicle, Vehicle>(true)`.
  (In EA's own version, `CareerManager.OccupationAsCareer` is a second one; `CareerManager` is null only after
  `SimDescription.Dispose`, which points the same way.)
- [verified] `GameObject.Inventory` is `InventoryComp?.Inventory`, `InventoryComp` is `GetComponent<InventoryComponent>()`,
  and the component list is set to null only in `GameObject.Dispose`. So `Inventory` is null for a Sim object that was
  already deleted.
- So a follower in the list is a deleted Sim. [inferred] The trip gathers its followers first and plans the route
  after; a follower removed from the world in between (an NPC sent off-world, its description disposed) stays in the
  list.
- Forced repro (§4): the game's `GetProperLeader` with a just-deleted Sim as the only follower throws exactly this
  exception.

## 3. The fix

`SimRoutingComponent.DoRouteWithFollowers(Route, List<Sim>, OnFailBehavior, Vector3)` is swapped (`FvRouteHook`). With
the switch on, when the follower list holds a deleted Sim (`HasBeenDestroyed` or no inventory component), the game's
body gets a copy without it. Otherwise the caller's own list is passed through unchanged, with no allocation.

- A live follower is never dropped. Nobody is moved, teleported or rerouted. The order keeps its priority and target.
- With no live follower left, the game's own `followers.Count == 0` branch runs (`DoRoute`: the Sim goes alone).
- NPC trips only. A trip whose leader or a live follower is a household, selectable or unknown-scope Sim
  (`IsPlayerSim`) needs `followvehhh` too. Without it the list stays as it is (counter 5254).
- Counters: [5250] deleted followers dropped, [5251] trips fixed, [5252] trips left with no follower, [5253] trips with a
  deleted follower seen while the switch is off, [5254] household trips left alone, [5255] errors.

## 4. Proof

In-game, Sunset Valley, run s1040 (native ci-46837677584, both arms this branch's ts3fixes, 20 min idle soak after
the check; "Bin pair restored" afterwards). `FollowVehCheck` makes a throwaway NPC next to an NPC leader with no car
(River McIrish) and deletes it; after the delete finishes the follower reads `HasBeenDestroyed` True with its
inventory component gone.

| arm | switch | game's `GetProperLeader([deleted])` | list given to the game | verdict | counters after soak | new script errors |
|---|---|---|---|---|---|---:|
| def | off | NullReferenceException | 1 follower, NullReferenceException | BROKEN | 5253=1 (the check's own call) | 1 unrelated (SacsTimeout, `Bed_BeReadToSleep` animation) + ErrorTrap load log |
| fv | `followveh followvehhh` | NullReferenceException | 0 followers, ok (the leader leads) | FIXED | 5250=1, 5251=1, 5252=1 (the check's own call), 5255=0 | 0 + ErrorTrap load log |

- The game's own code throws the reported exception for a deleted follower, which confirms §2.
- Not seen naturally in either 20 min soak (no group trip met a deleted follower). The soaks are a regression check
  only: no new script errors with the switch on.

## 5. How to test

`FollowVehCheck prep`, a few seconds later `FollowVehCheck run` (repro `follower-vehicle-deleted` in
`tools/harness/repros.json`): off `verdict: BROKEN`, on `verdict: FIXED`.

Caller's list (PR #898, [5256]): queue `tools/harness/queues/force-pr898-1221.json` runs that repro with `mustMatch` on
each step. Off: `verdict: BROKEN` and `followveh result (switch off): would 5253=` 1 or more. On: the caller's list is empty
after the route, `verdict: FIXED`, `fixed 5256=` 1 or more, `errors 5255=0`. Built from code 2026-12-21, not yet run in game.
