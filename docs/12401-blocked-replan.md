# 12401: a new plan around a Sim who stands on the goal

Status: built, NOT RUN in game. EA's code read in the decompiled scripts and in the IL [verified].

## What EA does

`SimRoutingComponent.DoRoute`, after a walk with the option `CheckForFootprintsNearGoals` (on for every Sim route):

1. `Route.IsPointObstructedBySim(PositionOnFloor)`: does another Sim stand where this one ended? The target of the running order does not count.
2. `PushSims` asks that Sim to step aside. If he does, the walk is done.
3. If he can't, the route is planned again with Sims as obstacles (`BlockedByPeople`).
4. The new plan is walked only if `IsPointObstructedBySim(PositionOnFloor)` now names nobody. The Sim has not moved since step 1, so the same Sim is still there (unless he left by himself while the plan was made).
5. So the good plan is dropped: a walk of 0.6-2.5 m away, the thought balloon, and the route has failed. The order usually ends.

The IL has the same two calls with the same argument, so this is not a mistake of the decompiler. simler90's core mod has the same body, and so has the copy of the loop in NRaas GoHere.

A player's log of a wedding cake (docs/12400) shows it: a new plan of 1.0 m, then a walk of 3.4 m, and the cut was over [the link between the two is inferred].

docs/686 §9.1 and §9.3 say that this replan "finds another spot around the object" and that only its fallback fails. It does find the spot, but EA does not use it.

## The fix

| Switch | Slots (would / fixed / errors) | Who |
|---|---|---|
| `blockedreplan` ON | 119621-119623 | Sims the player does not control |
| `blockedreplanhh` ON | 119624-119626 | household and selected Sims |

Hook on `ScriptCore.Route.IsPointObstructedBySim`; in EA's code only `DoRoute` calls it. The question of step 4 is answered for the end of the new plan, with EA's own test. `DoRoute` itself is not hooked again and not changed, because Sims are saved in the middle of it (docs/242).

- Nobody at the first place, which is nearly every walk: one comparison more, nothing allocated, no further plan or question.
- Step 4 is known by the same route, the same Sim and exactly the same spot as in step 1.
- A Sim at the new goal too: EA's answer stays (119628).
- A Sim with any exit reason, so also after a cancel by the player: EA's answer stays (119629). Without this a walk that ends at once would be started again and again.
- Once per route within 10 sim minutes. EA's loop has no other end. **Our own numbers:** the 10 minutes, and 8 Sims at a time in the table.
- The new goal is one that the order allows; nothing about goals, distances or pushing changes. No teleport, no walking through Sims.

Nothing is stored in the save.

## Proof

`blockedreplan-force` (queue `blockedreplan-1225`), SIMULATED in one command per Sim: a test Sim stands in the open, the walker is set on the same spot, and EA's calls are made in EA's order. Off: the free new goal is dropped (BROKEN). On: it is taken (FIXED). Controls in both arms: the same route once more, a route whose only goal is the taken spot, a cancelled Sim.

Not shown: the walk to the new goal and how often this happens in a normal game; the counters tell the second.
