# 877. Chained stairs: one flight's top next to the next flight's bottom (2026-12-05)

Player request (2026-12-05): "Also stair to stair routing, so stairs next to another stair on next floor." This covers trips
over several levels where the top of one flight (L0 -> L1) lies right next to the bottom of the next one (L1 -> L2), or a
basement flight's top lies next to the ground flight's bottom. Branch `post/stairchain-1205`, from upstream/main. It is
independent of #953 / #955 / #936 / #939 and does not depend on them. Status: **built from code, not yet run in game**
(offline selftest 18/18, stairflow selftest 13/13, ts3fixes compiles with Roslyn).

Doc number: docs 900-999 is full. 877 is free on upstream/main and on every origin branch, inside the shared block
500-899 (as docs/876).

Sources:
- decompiled `Stairs.StairsPortalComponent`, `PortalComponent` (+ `AcquireLaneRouteAction`), `PortalAction`,
  `PortalAnimateThroughAction`, `RoutingComponent` (the route-action factory), `FollowRouteAction.GetDefaultRouteStartFlags`,
  `SimSteeringAdaptor`, `SimRoutingComponent` (ilspycmd output);
- Ghidra `0xB199A0` / `0xB16B80` / `0x68BA60` (the stair-against-stair test, docs/999 §2);
- `stairtime:` lines of 33 run logs (11,278 lines), mined with a pair script. Pairs are counted as chained when the same
  Sim uses two different straight flights in a row, in the same direction, the second approach is under 3 m, and the
  ends lie one level apart and less than 8 m apart.

Marks: [verified] = read in the code or counted in logs; [inferred] = concluded.

## 1. What happens between two flights

[verified] A route over chained flights has no plain walk between them:
- path 0 is the approach to flight 1, a `PortalPath`. `PortalAnimateThroughAction.DoPortal` walks it, then `OnPortalStart`
  climbs;
- path 1 is already the approach to flight 2 (`PortalPath`, object = flight 2).

So the Sim's sequence is: climb -> stand -> start animation -> walk to flight 2's lane start -> stop animation (and a
turn) -> climb.

| Question from the brief | Answer |
|---|---|
| EA's exit-landing push fights the next flight's entry? | No. `OnPortalStart` pushes only Sims within 0.6 m of the exit slot that have **no** interaction (`GetPushRelevantInteractionForSim != null` are skipped) [verified], and a Sim on a route is always in one. The Terminates seen on landings come from the steering head-on push (`SimSteeringAdaptor` -> `RequestMidRoutePush`, Sims meeting on the landing, e.g. Collins lot, phase-20261204-2149, "exit MidRoutePushRequested"). That is `simpass` near portals, with `sharelaneshh` ON in #936. Not specific to chains. |
| Flight 2's lane picked from the Sim's position before it is off flight 1? | No. `PortalAction.PerformAction` locks flight 2's lane with the planned `PortalStartPos`, after flight 1 has ended. The Sim's own position is used only in the lane-wait branch (`AcquireLaneRouteAction`). There the Sim stands on the L1 landing, next to flight 2's bottom: the 3D pick is right. Any wrong-level case is `stairend` (#953), which needs no chain case. |
| A replan after flight 1 costs a stop? | Only when flight 1's lane was not the planned one (`!preferredLaneSelected` -> `ContinueAndPopPathAndReplan`). That was 0 of 148 chained first flights, and 16 of 3,393 other uses. Ladders: "walk stopped by a replan request near the foot" is `ladderkeep` (#939). The Collins lot (stairs L0->L1 with a ladder L1->L2 1.1 m away) shows exactly those lines. |
| The planner picks a far staircase on L1? | No evidence. Chained trips' second approach has a median of 1.8 m (same as single flights). [inferred] Portal tunnel footprints block only when locked (docs/92 §3.3). Lead only. |
| Placement refuses touching chained flights (2.5 m test)? | No, per Ghidra [verified static]: step 1 compares only flights whose boxes overlap. Each existing flight's box (`0xB16B80`) is shrunk by 0.01 m (`0x106AD14`) in x and z, and the overlap test (`0x68BA60`) is strict. Flights that only touch along an edge (side by side, or end to end) are never compared. Any refusal of a chained layout comes from the landing steps. docs/999's `[StairStack] Log=1` names the step. |

### Measured (163 chained pairs; stairflow-on runs, 148 pairs with flight 1 climbed)

| | n | approach median / mean | stop anim kept | results |
|---|---|---|---|---|
| chained second flight | 148 | 1.07 / 1.20 s over 1.8 m | 98 (all household or selected, `stairflowhh` off then) | 141 ok, 6 Terminate (harness `HigherPriorityNext`, a head-on push), 1 replan |
| all other straight-stair uses, end heading <= 30 deg | 3393 | 1.07 / 1.26 s | 698 | 3277 ok, 38 Terminate, 16 replans, 62 Continue |

The gap between flights is the second approach itself (1.07 s median). The logs show no extra stop, replan or wait that
belongs to chains. In the logged layouts, flight 1's exit heading is within 11 deg of the next walk in 145 of 148 pairs:
in-line chains, which `stairflow` already covers. The cost that is left is in turned chains (90 deg, switchbacks), and
in our own bug below. Sim-clock resolution is 0.27 s, so the start / stop animation's share is below one tick on average.

## 2. Bug (ours): stairflow's exit decision is lost when another portal follows (`stairchain`)

[verified, code] Flight 2's `DoPortal` computes its walk's start flags (`GetDefaultRouteStartFlags`), which read the
**previous** action's `UseStartAnimWhenExitingPortal`: flight 1's. StairFlow's DoPortal hook (`SflBefore`, PortalAdaptorLeak.cs)
runs before the game body and replaces the Sim's use record with flight 2's. `SflExitHook` then compared flight 1's action
with flight 2's record, and the start animation stayed.

So stairflow's "exit without the start animation" never applied when a stair, ladder or spiral approach came right after
a flight. Its stairtime line still said "start anim no" (the decision, not the effect).

Fix: the decision is carried in its own per-Sim record (`sSchExitOf`) until the game reads it, once. This is under
`stairchain` (default off), so the default-on stairflow keeps today's behaviour until a game check.

Sibling rule `tools/static/last-use-identity.semgrep.yml` looks for a per-key record that is read back and matched against
`this`:
- over `mods/`: 1 hit, this site (fixed);
- over the decompiled game: 0 hits.

## 3. Relaxation: chained flights walked one into the next (`stairchain`)

stairflow keeps EA's stop-and-face when the heading is more than `kStairFlowDeg` (30 deg) off the lane. Between chained
flights, `stairchain` drops it at any angle:
- When the route's path after flight 1 is the approach to **another straight flight**, at most `kStairChainLen` (3 m)
  long, flight 1's start animation is dropped.
- When a straight-stairs approach starts within 0.5 sim-minutes of such a flight's end (no walk, wait or replan between),
  its stop animation is dropped.

The Sim walks off one flight into the next. The native stair walk places the Sim at the lane start facing along the lane,
so a turned chain shows a quick turn at the first step. That is a visual glitch at stairs, which the player allowed.

Not changed:
- lanes, lane locks, the route and the walk path;
- nobody is moved, no player order is redirected, nothing teleports;
- ladders and spiral stairs (their climbs place the Sim themselves).

The planned-lane condition of stairflow stays: a replanned approach (not the planned lane, or `ForcePortalPlan`) keeps
EA's animation.

## 4. Switches, counters, check

| Switch | Default | Scope |
|---|---|---|
| `stairchain` | off | NPCs |
| `stairchainhh` | on | household and selected Sims, acts only with `stairchain` |
| `kStairChainLen` | 3 m | the longest approach that counts as chained |

Counters 7800-7807 (docs/registry.md), `kCounterSlots` 7840:
- exits / would;
- stop anims / would;
- exempt;
- carried exit decisions applied / would;
- errors.

With `stairtimelog` on, chained uses add "next flight adjacent" (flight 1) and "chained from the flight before" (flight 2)
to their `stairtime:` lines.

Check `StairChainCheck "run"` (rules + switches) / `"result"` (counters + stairflow's). Repro `stairchain-check`, selftest
`tools/selftest/stairchain` (18 checks).

## 5. Test steps (player, other PC)

1. Install the branch's ts3fixes package. Turn on `stairtimelog` (and `stairflow`; `stairflowhh` for household Sims if
   #936 is not merged).
2. Build two layouts on an empty lot, three levels (ground, first, second):
   - **In-line chain:** a ground->first flight running north. One free tile north of its top, a first->second flight
     also running north.
   - **Switchback:** a ground->first flight running north. On the first floor, a first->second flight in the column right
     beside it, running south, so its bottom step is beside the first flight's top step.
   - Optional: a basement flight whose top lands beside the ground->first flight's bottom.
3. Off arm (`stairchain` off): send a household Sim from the ground floor to the second floor and back, 5 times per
   layout. Do the same with an NPC visitor (or via the agent).
4. On arm: switch `stairchain` on (tuning `kStairChain`, or agent `patches {stairchain: true}`); `stairchainhh` is already
   on. Repeat step 3.
5. Expected on: the Sim steps off the first flight and walks straight onto the next, with no stop-and-stand on the landing.
   In the switchback it turns quickly at the next flight's first step (allowed glitch). Lines read "start anim no ... next
   flight adjacent", then "stop anim no ... chained from the flight before". Off: "start anim yes / stop anim yes" in the
   switchback.
6. Send `StairChainCheck result` and the `stairtime:` lines. The errors counter (7807) must stay 0. A chained layout that
   build mode refuses: set docs/999's `[StairStack] Log=1` and send the `stairstack: refused by` line.

## 6. Leads (not built)

- Head-on pushes on a shared landing (Sims meeting between flights): `simpass` / `sharelaneshh` (#936) cover them. Re-check
  the Collins-style lot (stairs + ladder 1.1 m apart) with those on.
- The planner choosing a far staircase: no log evidence; it needs a lot where the near flight is skipped (gohere path
  length against the straight distance).
- Placement of a flight whose bottom landing is the previous flight's top landing tile: the landing steps (docs/999 §2,
  `0xCB4570` / `0xCB0860`) decide. Not read.
