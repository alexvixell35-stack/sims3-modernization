# 977: Sims that block each other in doorways, halls and kitchens: the replans that cannot change, and the long way round

2026-12-04, branch `post/rcong-1204`. Decompiled C# (`Sims3.Gameplay.Routing`, `SimRoutingComponent`, `RoutingComponent`) +
the routefaillog, standwaitlog and stall-watch lines of the run logs. Built, default off, **not yet run in game**.
Switches `simblockmemo`, `simblockmemohh`, `simdetour`, `simdetourhh`, `simdetourlog`; counters 6540-6579
(`docs/registry.md`); `SimBlockMemo.cs`, `SimBlockMemoCore.cs`, `SimDetour.cs`, `SimDetourCore.cs`, hooks in
`RouteBackoff.cs` (Replan / Plan) and `StandWait.cs` (the obstacle wait's cycle). Offline check
`tools/selftest/simblockmemo/run.ts`. Follows docs/686 (stand-and-wait, `standwaitfix`, `simpass`, `clipwait`, `sharelanes`,
`partnerpull`, `doorseat`, `stairflow`), which this work does not repeat.

## 1. What is still missing after docs/686

docs/686 ends a stand-and-wait that cannot end (a failed replan every cycle, §2-§3), shares portal lanes (§8), lets Sims walk
through Sims after the grace (`simpass`, `clipwait`) and fixes many single objects. Four things were open:

| Gap | Code [verified, decompiled] | Logs |
|---|---|---|
| A route plan treats a standing Sim as a wall | `ObstacleEncounteredRouteInterruptAction.StandAndWaitCycleHandler` replans with `BlockedByPeople` in cycle 0 (no wait yet) and every later cycle; a success with nothing in the way is followed at once, at any length | no length is logged; compare-mode counter 6553 and `simdetour:` lines will show it |
| Idle and chatting Sims never step aside | `RoutingComponent.PushSimsStatic` pushes only a Sim whose current interaction is null, or implements `IBePushedCanCancel` (three objects in the game: `BarAdvanced`, `TanningBooth`, `Treehouse`), and never a Sim in a `Conversation` (`PushSims(list, bWait)` passes `allowPushOutOfConversation: false`) | all 238 Sims named `near:` in 1417 `standwait:` lines are unpushable |
| Both Sims replan at the same moment | each cycle of each waiting Sim replans; two Sims in each other's way both replan every ~3.7 sim-min | below |
| Cost of Sim-avoidance replans | no test that anything changed since the last failed plan | below |

Replans that failed with a Sim named as blocker (`routefail: ... Replan ... blocker <Sim|Object> 0x.. Sim at`), all run logs
without the `-full` copies (558 logs with such a line; every one was a household Sim: NPC Sims have no people-blocked plans
when unseen, `unseenrelax`):

| | Failed replans | Identical repeat of the same route's last failure | Sim-thread ms of the repeats | Repeats >= 50 ms |
|---|---|---|---|---|
| blocker a Sim | 6009 | 3944 (66%) | 101,164 | 672 |
| no blocker named | 17987 | 12250 (68%) | 209,464 | 992 |
| blocker an object | 2298 | 690 (30%) | 15,363 | 69 |

"Identical" = same route id, same result type, same blocker id, and the walker, the blocker and the goal in the same place
to 0.1 m. It does not check other Sims nearby, so it is the upper bound of what the memo can answer; the memo's own scene
test (§2) is stricter. Of the Sim-blocked replans, 2134 of 4166 parsed ones had the blocker within 0.3 m of the walker (in
each other's footprint, where `IsSimAvoidable` answers no). Latency of the Sim-blocked failed replans: p50 12 ms, p90 111 ms,
p99 2.9 s (sync plans waiting on the route lock included). Stall-watch stacks inside a wait's replan: 10 (6
`ObstacleEncountered...PerformAction`, 2 + 2 cycle handlers).

## 2. `simblockmemo`: a people-blocked replan whose scene has not moved

Hook: `RouteBackoffHook.ReplanHook` (the Replan funnel every caller goes through), before the plan; `SbmNote` after every
real Replan; `PlanHook` forgets the route's memo. Rules `SimBlockMemoCore`:

- Remembered: a real Replan that failed with `BlockedByPeople` set: result type, blocker id, the route object, a scene hash
  (the walker, the goal, every Sim within 6 m of either, each position on a 5 cm grid, order-free sum), the plan's ms.
- Answered: a Replan of the same route object, `BlockedByPeople` still set, the route still holding that failure (nobody
  planned it in between), the same scene hash, less than `kSimBlockMemoMaxAgeMin` (15) sim-min after the real plan and at
  most `kSimBlockMemoMaxSkips` (2) answers in a row. The answer is the route's own `PlanResult`; the route is not touched.
- Forgotten: any success, any Replan without `BlockedByPeople` (standwaitfix's people-free pass), any Plan of the route.

What can differ from the game: a door or an object that moves (the hash sees Sims only) is seen at the next real plan, at
most two wait cycles (about 7 sim-min) later; the game's cycle would have seen it one cycle later. A Sim that moves
5 cm or more near the walker or the goal, a new Sim, a Sim that leaves: real plan at once. The selftest models a 50 sim-min
wait: 14 real replans in the game, 5 with the memo on a still scene, 14 when the scene moves every cycle.

Scope: `simblockmemo` NPC walkers, `simblockmemohh` household and selected walkers (`HhSharedCore.Scope`). All logged cases
are household, so `simblockmemohh` is the switch with the measured effect. Off: counter 6543 counts what would be answered
(the skip cap is applied, so the count matches the on arm).

## 3. `simdetour`: the route is kept instead of the long way round

Hook: `StandWait.cs SwfObstacleHook.CycleHook`, before and after EA's body. Rules `SimDetourCore`:

1. Before the body: the remaining distance of the route the Sim was on (`GetDistanceRemaining`), when its plan held.
2. After the body: EA elected to exit with `ContinueAndFollowPath` and the plan is now at least `kSimDetourExtraM` (8) metres
   and `kSimDetourRatio` (2) times longer: a long detour. One wait cycle (about 3.7 sim-min) is about 8 m of walking, so
   holding is never slower than the detour beyond one cycle.
3. The route is planned again without people. When that is the same route (at most 10% + 0.5 m longer than before) and only
   Sims (toddler or older) stand on it, none within 0.6 m of its end: the Sim keeps it and the wait goes on, **held**.
   Otherwise the detour is planned again as EA planned it and taken (counter 6558).
4. Each held cycle runs instead of EA's body (no replan): a push request or outside cancel takes EA's own exit; nothing in
   the way, or already ignoring obstacles: walk on; an object in the way: EA's body runs this cycle (never through an
   object); after the shared grace (`kClipGraceMinutes` 2.5 sim-min since the wait began): the game's ignore-obstacles timer
   for `kSimPassMinutes` and walk on, through the Sims (the player's rule: clipping after 2-3 s); else EA's push of the
   pushable Sims in the way and one more cycle. With nobody moving the hold lasts one wait cycle (selftest).

No teleport, no new goal, no door or lock bypassed (the kept route is the one EA planned before the Sim stopped), stairs
and portals untouched, a player's order keeps its route. Scope: `simdetour` NPC walkers, `simdetourhh` household and
selected walkers. `simdetourlog`: one `simdetour:` line per long detour (`would hold` with the switches off; `held, end
<how>` with them on), with route and detour metres and who stood in the way.

Inferred, to confirm in game: that `Route.FindObstaclesForSim` on the people-free plan names the standing Sims (EA's own
`CollectObstacles` calls it on the same route in the same handler).

## 4. Checks (2026-12-04, no game)

- `node tools/selftest/simblockmemo/run.ts` (TS3_CSC on Linux): 42 checks PASS (the wait model, every Decide branch, the
  hash, the detour and held-cycle rules).
- `node tools/setup/build-fixes.ts`: builds, refs-resolve-check 0 unresolved.
- No new method swaps (both fixes ride existing hooks), so no swap-stack-audit rows.

## 5. Siblings and leads

Rules `tools/static/rcong-siblings.semgrep.yml` (semgrep needs `--no-git-ignore` on `game-copy/`), run over the decompiled
gameplay assemblies, 12 hits:

| Rule | Hit | Verdict |
|---|---|---|
| wait-cycle replan | `ObstacleEncountered...StandAndWaitCycleHandler` (cycle top) | fixed (simblockmemo, the seed) |
| wait-cycle replan | `ObstacleEncountered...` cycle, people replan after obstacles | fixed for failures; a success changes the scene |
| wait-cycle replan | `DestinationObstructed...StandAndWaitCycleHandler` | fixed by the same Replan funnel (people-blocked) |
| wait-cycle replan | `GetInBoatRouteAction.StandAndWaitCycleHandler` | covered when its route has `BlockedByPeople`; lead otherwise (Sim or boat at the dock; 4 stall-watch stacks are this handler's obstruction query, not the replan) |
| wait-cycle replan | `SimRoutingComponent` route loop: Replan after `MidRouteBePushed`, near-goal footprint replan | not the shape (the Sim moved) / covered when it fails |
| people replan, length not compared | `ObstacleEncountered...StandAndWaitCycleHandler` | fixed (simdetour, the seed) |
| people replan, length not compared | `ObstacleEncountered...PerformAction` forced initial replan | lead: the forced replan runs for an object or a Sim within 0.3 m before the cycle hook sees a length; an object detour is right, the Sim case is docs/686 standwait's |
| people replan, length not compared | `DestinationObstructed...PerformAction` | not the shape: a new goal spot is the point |
| people replan, length not compared | `SimRoutingComponent.PlanRouteForPush`, near-goal replan; `HitchingPost`, `ServoBotPedestal` | not the shape (push target, slot placement) |

Leads, not built:

- **Doorway idlers (EA's push rule).** A Sim in any interaction but three, or in a conversation, is never pushed: chatting
  Sims stay in a doorway for the whole chat. `simpass` (portal, at once) and `clipwait` / `simdetour` (after the grace) let
  walkers pass, but the chatter never steps aside. A step-aside would have to interrupt the social or move a social jig;
  not built: immersion question for the maintainer (cut a chat vs. clip through it).
- **The "excuse me" dance.** A pushed Sim steps aside and waits `kMinimumPostPushStandAndWaitDuration`-`kMaximum...`
  (1.5-5 sim-min, random), while its pusher re-checks only at its next wait cycle (~3.7 sim-min): a short random wait sends
  the pushed Sim back into the pusher's way, which then pushes or is pushed again. Code shape verified; no log line shows
  pairs of push rounds (standwaitlog logs only blocked waits; 24 lines with `mutual with`). A fix (the pushed Sim waits for
  its pusher to pass, within EA's 5 sim-min) needs a log first.
- The identical failed replans with no blocker named (12,250, §1) are answered by the memo only when the route has
  `BlockedByPeople`; the rest come from other callers (plain routes) and need their own look.

## 6. Run plan (spool, not run)

Storm A/B as docs/686 §6 (household lot, `STORM_MIN=2`), runs s1880-s1899: off arm `simdetourlog`; on arm `simdetourlog
simblockmemo simblockmemohh simdetour simdetourhh`, 4 + 4 interleaved. Read: counters 6542/6544 (answers, ms saved) and
6552-6560; `simdetour:` lines; `routefail: ... Replan` counts per arm; hitch rows >= 50 ms with a route plan on the stack.
Pass: fewer household Sim-blocked replans and their ms on the on arm, `simdetour:` holds that end `way clear` or
`walked through after the grace` within one cycle, no new stuck Sims, route-fail balloons, `route false` or errors (6547,
6561 = 0), no walk through an object.
