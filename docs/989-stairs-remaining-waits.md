# 989. Stairs and portals: what still waits, household variants on, stale lane rows (2026-12-04)

Branch `post/stairs3-1204`. Sources: route-storm logs with `lanewaitlog` / `standwaitlog` on, decompiled
`Sims3.Gameplay.ObjectComponents.PortalComponent` (ilspycmd), docs/686 §8, §32, §49, docs/183 §9, docs/612, docs/871.

Marks: [verified] = read in the decompiled code or counted from logs in this session; [inferred] = concluded.

## 1. What is on

On by default before this branch (Sims the player does not control): `stairflow`, `sharelanes`, `spiralshare`,
`laddershare`, `stairwaitend`, `standwaitfix`, `lanewaitspot`, `ladderfootshoo`, `unseenlanesnap`.
Off: `simpass(hh)`, `angleentry(hh)`, `poolshare(hh)`, and until this branch every household variant.

## 2. Remaining waits with the lane set on [verified, logs]

204 route storms with `sharelanes` + `sharelaneshh` + `lanewaitlog` on (2026-11-21 to 12-02, 2,812 real minutes of
measured phase, 9 worlds; active households Bunch and Collins). Every `lanewait:` line counted. The denominator is
run minutes, not Sim-hours: the logs carry no per-Sim clock, so the last column is sim-minutes per run hour.

| Rank | Wait | Who | Waits | Sim-min | Sim-min per run hour | Covered by |
|---|---|---|---|---|---|---|
| 1 | Elevator doors, gave up or got a lane | NPC | 5,772 | 22,565 | 481 | `elevskip`, open PR #914 `elevhold`; not stairs |
| 2 | Elevator doors | household | 314 | 1,621 | 35 | the same |
| 3 | House door, lane held by a destroyed Sim, every wait gave up after 20 sim-min | NPC | 63 | 1,396 | 30 (2 of 204 storms) | **`lanegone`, §4 (new)** |
| 4 | Velvet ropes | NPC | 52 | 95 | 2 | EA design (bouncer) |
| 5 | Spiral stairs | NPC | 4 | 26 | 0.5 | `spiralshare` (already on; 4 waits in 204 runs) |
| 6 | Pool ladder, gave up | NPC | 11 | 16 | 0.3 | `poolshare` (off) |
| 7 | Straight stairs, ladders | both | 0 | 0 | 0 | none left |

Stand-and-waits in the same runs (`standwait:` lines): `DestinationPortalLocked` household 31 lines, 217 sim-min
(the 8.5 sim-min social cases on the Bunch lot repeat in every storm: the people-free plan fails too, so it is a lock,
not a lane); NPC 4 lines, 89 sim-min. The larger stand-wait rows (`NoPathToDestination`, 1,800 sim-min) are not at
portals.

With the household variants off (upstream defaults), the stair trials of docs/686 §49 (s715 / s716, four household
Sims, autonomy off) show what is left for a household: 45 stair lane waits / 239 sim-min in 124 run minutes (s715)
and 131 / 523 in 204 (s716), plus dropped Go Here orders (9 of 20 basement walks, 2 of 120 at Wagner's Repose).
`sharelaneshh` took the basement case to 0 drops and 28.7 s of stand-wait (51.4 s off).

## 3. Household variants: on by default (player request, 2026-12-04)

The player's decision: household Sims may clip at stairs and portals the way other Sims do. Unchanged rules: clipping
only at portals (or after the 2-3 s grace), no teleport on ordinary walks, a player's order is never redirected, EA's
stair placement test is untouched.

| Switch | Was off because | Evidence for a household | Now |
|---|---|---|---|
| `sharelaneshh` | household rule only | s716 `stair_trial`: drops 9/20 to 0/20, stand-wait 51.4 s to 28.7 s; on in 204 storms, 0 `sharelanes: error` | ON |
| `lanewaitspothh` | household rule only | s716: drops 9/20 to 0/20 and 2/120 to 0/120 (all four Sims household) | ON |
| `standwaitfixhh` | household rule only (the result differs from EA's 50-minute wait) | on in the storms s480-s560 and the 204 above, errors 0; no A/B of its own | ON, household arm not yet run as an A/B |
| `stairflowhh` | forced repro s561 measured no gain (docs/686 §32.3); held at import #737 | s561: no time change, no snap (0 deg, 0.00 m at the first step) | ON, no gain claimed |
| `ladderfootshoohh` | no documented run with household Sims in both roles | forced case lf-r2 (docs/183 §9.6): 4 on arms `retry ok`, errors 0 | ON, household arm not yet run as an A/B |
| `simpasshh`, `angleentryhh` | - | - | stay OFF: `simpass` reaches beyond stairs; `angleentry` shows nothing to gain (§5) |

The NPC versions have been on since: `sharelanes` 2026-11-23, `ladderfootshoo` 2026-11-22, `stairflow` 2026-11-28,
`standwaitfix` 2026-11-29, `lanewaitspot` 2026-12-03. No doc lists a crash, a stuck state or a redirected player order
for any of the five household variants. Open PR #912 (StairFlow prune) touches `StairFlow.cs`; merge order matters
only for the comment lines.

A/B queued, not waited for: spool job `s2180-hhstairs` (Isla Paradiso new game, Collins at Colonial Casa: stairs and
a ladder; four household Sims, autonomy off, up/down and crossing Go Heres plus a ladder trip; arms: the five switches
off / on, ABBA; `lanewaitlog`, `standwaitlog`, `stairtimelog`, `routefaillog` on). Read: `lanewait:` and `standwait:`
sim-minutes per arm, `routefail:` lines, the three check results, errors.

## 4. `lanegone`, `lanegonehh`: a lane held by a destroyed Sim (new, default off)

[verified, ilspycmd `PortalComponent`] `mLockedLaneIndices` is a `Dictionary<Sim, LaneInfo>`. A row is added by
`LockRoutingLane` and removed only by `FreeRoutingLane` (from the Sim's `OnRouteActionsFinished`) or
`FreeAllRoutingLanes` (portal reset). `GetFreeRoutingLane` refuses a lane whose row has another start slot. Nothing
removes the row of a Sim object that is destroyed while it holds the lane.

[verified, logs] `lanewait:` lines whose holder prints `(gone)`: 63, at two house front doors (Sunset Valley storms
of 2026-11-26 and 12-02), 1,396 sim-min, every one `gave up` after the game's 20 sim-minutes. The Sims refused
included the residents going home. The door's unlock hook (`DoorPortalComponent.OnLaneUnlocked`: close the leaf)
never ran either.

Fix (`LaneGone.cs`, rules `LaneGoneCore.cs`): when the game refuses a lane on stairs, a door, a gate, a ladder,
spiral stairs or a pool ladder (exact types, as `sharelanes`) and the table holds rows of Sims whose native object no
longer exists (`Objects.IsValid(ObjectId)`, the test EA's own `ElevatorPortalComponent.OnLaneUnlocked` uses), those
rows are freed in the game's order (`OnLaneUnlocked`, row out, use list) and the game's own search runs once more.
A Sim that EA only calls destroyed by its description link (docs/612 §3) still has its object and keeps its row.
Nobody is moved; no lane rule changes. Scope: every asking Sim, household and selected too
(`ShlScope`, docs/1024: an EA bug fix has no household exemption), so `lanegonehh` has no effect and `exempt` stays 0.
Off = compare mode. Counters 7200-7205 (refusals with stale rows / rows freed / would / exempt / second search ok /
errors), shown at the end of the `ShareLanesCheck result` line. Selftest `tools/selftest/lanegone` (16 checks).

Proof status: built from code + log evidence (2 runs), compiled, selftest ok, **not yet run in game**. How the Sim is
destroyed mid-portal is not known [inferred: a storm cancel or a cleanup of a Sim in the doorway]; a forced repro
needs a Sim destroyed while it holds a door lane.

Same bug shape elsewhere (leads, not fixed here): tables keyed by a Sim and cleaned only by that Sim's own route or
interaction end. Elevators already guard it (`OnLaneUnlocked` with `IsValid`); `Ladder.Line` / `SimQueue` (spiral
stairs) and `ReservedEnterSlotsPerPerson` (rabbit holes, docs/686 §50) are the next ones to read.

## 5. Why Sims already arrive straight at stairs, and what the approach costs

[verified, docs/686 §32.3, forced repro s561, 95 stair uses] The approach is a route to the lane's start slot, so the
planned path already ends on the lane line; `Route.StartStairTraversal` (native) then puts the Sim on the lane start
facing along the lane. Measured at the first step: 0 deg and 0.00 m left, with `stairflow` off and on. The time from
the start of the portal action to the first step is the walk-in alone (0.45-2.85 s for 0.9-2.5 m); dropping the stop
and start flags (`stairflow`) changed it by under 0.03 s. The visible time is the stair animation itself (3.5-3.6 s,
EA's) and, for ladders, the approach and climb (about 7.3 s; ladders always take the slot plan, 7 of 7 uses).
So for straight stairs there is no turn or stop left to remove; the ladder approach is the open lead. `angleentry` /
`angleentryhh` stay off unless spool job `s2181-angleentry` (same lot and trips, `stairtimelog` on) shows a gain in
the ladder approach time.

## 6. Checks

`node tools/selftest/lanegone/run.ts`, `build-fixes.ts` (refs-resolve 0 unresolved), `fix-repro-check.ts`,
`proven-fixes.ts`, `swap-stack-audit.ts` (no new swap: the existing `GetFreeRoutingLane` hook is reused).

## Forced repro (2026-12-21)

- `lanegone-force` (queue `tools/harness/queues/force-pr936-1221.json`). The agent step `lanegone_force` makes a temporary
  Sim lock a door lane with EA's LockRoutingLane, destroys it, then runs EA's GetFreeRoutingLane for a Sim on the other side.
  sharelanes is off in every arm. Three arms: NPC off (BROKEN), NPC on (FIXED),
  household on with lanegonehh off (FIXED: docs/1024). An older version expected BROKEN in the household arm; run r86-low26c showed FIXED.
- `LaneGoneCheck result` logs `lanegone_would`, `_fixed`, `_errors`, `_exempt`. Built from code, not yet run in game.
