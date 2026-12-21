# 696. The way into straight stairs: what takes long, angle entry, and the approach walked again (`stairkeep`; 2026-12-05)

Branch `post/stairentry-1205` (merges `post/ladder-1205` for `ladderkeep` and the ladder parts of `stairtimelog`).
Question: "why does it take so long for Sims to get to the perfect position to enter the stairs; could they enter at an
angle, more randomly; do they walk around to line up?" Sources: decompiled `PortalAnimateThroughAction.DoPortal`,
`PortalComponent.GetPathToLane` (ilspycmd); every `stairtime:` line in the game logs of 2026-11-25 to 2026-12-05 (4857
straight stair uses); the arms of `s2181-angleentry` (run s2188, split by its four `mem: s2181-begin/end` marks, ABBA)
and `s2230-ladderkeep` (run s2304).

Marks: [verified] = read in the code or counted in the logs; [inferred] = concluded.

## 1. What the game does at a straight stair [verified, code]

`DoPortal` walks path 0 of the route: the last 0.3-2.0 m to the lane start (the route planner cuts the route there),
with the stop animation; then `StairsPortalComponent.OnPortalStart` starts the stair walk, which itself places the Sim on
the lane start and turns it along the lane. There is no separate "fine positioning" walk or idle at the slot: the
stair walk snaps whatever is left. Straight stairs report the planned lane, so `DoPortal` keeps the planner's approach
(`GetPathToLane` only runs for another lane or `ForcePortalPlan`).

## 2. Where the time goes [verified, logs]

| Part | Straight stairs | Ladder up | Ladder down |
|---|---|---|---|
| Walk to the lane start (`DoPortal`'s path 0) | 0.3-2.0 m, about 0.6-0.8 s per metre, fixed part about 0 s (fit over 186 uses, `stairflow` on) | 0.9 m mean, fixed part 1.1-1.2 s whatever the length (s2304, 23 uses) | 1.9 m, 1.8 s, no fixed part |
| Stop / face | stop anim on 1 of 68 (`stairflow` drops it when aligned), under 0.03 s (docs/686 §32.3) | in the fixed part above | - |
| Offset at the first step | 0.00 m mean, 0.13 m max | EA's snap to the foot slot | - |
| Climb | 0.6 s mean on the stairs | 6.05 s | about 5.9 s |

So on straight stairs nothing measurable is spent getting "exactly" onto the slot: the approach is an ordinary walk.

### 2.1 The detour (do Sims walk around to line up?) [verified for the last 2 m; earlier part not logged]

Paired by stair, direction and lane, the same trips with `angleentry` off and on (49 pairs, s2188): the approach the
game plans *with* the slot's facing is 0.02 m longer than the point plan without facing, and the `on` arm was 0.12 s
slower. EA's approach ends 0 deg off the lane, the point plan 61 deg on average (up to 160). So in the last 0.3-2 m
there is no detour to speak of: the facing requirement costs about 2 cm per use.

What the logs cannot show: whether the route *before* that cut swings around to come in straight. `stairtime:` now
logs, at the start of the approach, the straight plan-view distance to the lane start and the Sim's heading against the
lane (`over 1.4 m (straight 1.3 m, arrived 40 deg off the lane)`). A path much longer than the straight distance, or
arrivals always near 0 deg at stairs reached from the side, would show such a swing; job `s2571-angleentry` reads it.

## 3. What `angleentry` saves [verified, logs]

Nothing measurable on straight stairs: paired approach time +0.12 s with it on (above), first step snapped 34 deg on
average (EA's stair start turns the Sim), and with `stairflow` on the bigger end angle brings EA's stop animation back
(42 of 64 approaches against 1 of 68 off: `stairflow` keeps it above `kStairFlowDeg`). Ladders: whole use median 7.36 /
7.16 s on against 7.23 / 7.20 s off. So making entry "more random / angled" would be a visual change, not a time gain;
not built. `angleentry` and `angleentryhh` stay as they are (off).

## 4. What is slow: the approach stopped and walked again (`stairkeep`) [verified, code + logs]

The same shape as docs/992 §3, on straight stairs: a replan request (`ForceReplan(false)`: a footprint near the route
changed, an `ExitReason.Replan`) during the walk to the lane start stops it, `DoPortal` returns `Continue`, the whole
route is planned again (to the same stairs) and the Sim walks to the lane start again.

- 102 of 4857 straight stair uses (2.1%), 55 episodes: 49 once, 3 twice, and three loops of 6, 12 and 29 restarts.
- The 29: Cristobel Collins (s2304), Stairs down lane 1 at the 58 m landing while Rosemarie stood at the stair head:
  each try ended after 0.03 s, for about 100 s of real time (log clock 215699 to 215800 s). That is the "takes so long
  to get onto the stairs" a player sees: the Sim twitches at the top instead of going down.
- Walk thrown away before each restart: 0-1.5 s (median about 0.3 s).

Unlike a ladder, straight stairs are not replanned after the climb, so the request cannot just be dropped.

### `stairkeep`, `stairkeephh` (new)

In `LadderKeep.cs` / `LadderKeepCore.cs` (same swap of `PortalAnimateThroughAction.ForceReplan`, same rules as
`ladderkeep`): for exact `Stairs.StairsPortalComponent`, a `ForceReplan(false)` while the Sim is inside `DoPortal`'s walk
to the lane start (before the first step), within `kClipPortalNear` (1.5 m) of the lane start on its level and not
older than `kLadderKeepMinutes`, does not stop the walk. It is handed back after the stairs: `DoPortal`'s
`ContinueAndPopPath` becomes `ContinueAndPopPathAndReplan` (the result EA itself returns for another lane), so the rest
of the route is planned again from the stair foot. A stop, `Terminate` or the game's own replan result stay as they are.

Nobody is moved, no lane rule or animation changes; what stands in those last steps is walked through (clipping at the
portal, which the stair walk then snaps). A player's cancel or new order does not come through `ForceReplan`.

| Switch | Default | Why |
|---|---|---|
| `stairkeep` | off | new, not yet run in game |
| `stairkeephh` | **on** | portal clipping only, like `ladderkeephh` (docs/992 §4); nothing while `stairkeep` is off |

Counters 7840-7843 (`kCounterSlots` 7880; block 7840-7879): kept / would (off) / handed back as a replan after the stairs
/ decided. Check `LadderKeepCheck result | run`. Selftest `tools/selftest/ladderkeep` (89 checks, stairs cases added).

Proof status: built from code + log evidence (55 episodes, one 100 s loop), compiled (Roslyn), selftest ok, **not yet
run in game**. Expected in a run: no `stairtime:` straight-stair line with `result Continue` in the on arm (counter 7840
about the off arm's 7841), 7842 close to 7840, no `Terminate` increase, errors 0.

Forced repro (2026-12-21): `stairkeep-force`, queue `tools/harness/queues/force-pr956-1221.json`. The agent step
`stairkeep_force` sends a Sim up a straight flight and calls EA's `OnRoutingDataChanged` once, 1.2 m before the lane
start (the portal_replan case of job s2672). Arms: NPC off / on, household with `stairkeephh` off / on.
`LadderKeepCheck "result"` logs `stairkeep result (switch on|off): would 7841=n, fixed 7840=n, errors 7247=n, ...`.
Built from code, not yet run in game.

## 5. Same shape elsewhere

`tools/static/portal-lane-replan.semgrep.yml` (docs/992 §5) finds portals that clear `preferredLaneSelected`; straight
stairs are the remaining portal walked with `UseStopAnim` and a `ForceReplan` stop (`PortalAnimateThroughAction`),
now covered. Doors, gates and pools run through `PortalRouteThroughAction` / their own actions (not this hook): lead.

## 6. Spool jobs (queued, not waited for)

- `s2570-stairkeep`: the s2230 Collins trips (four household Sims crossing stairs and the ladder), `stairkeep` off / on
  ABBA, `stairtimelog` on.
- `s2571-angleentry`: the same trips, `angleentry` + `angleentryhh` off / on ABBA, `stairtimelog` on: reads §2.1's
  straight distance and arrival heading per arm. Arms are told apart by the order of the `mem:` marks (ABBA).

## 7. Checks

`node tools/selftest/ladderkeep/run.ts`, `build-fixes.ts`, `swap-stack-audit.ts` (no new swap), `fix-repro-check.ts`,
`proven-fixes.ts`, `interaction-sweep-report.ts --self-check`, `pr-preflight.ts --base upstream/main`.
