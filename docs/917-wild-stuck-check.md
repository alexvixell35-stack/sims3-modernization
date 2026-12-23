# 917: Wild animals' stuck check floods the route graph (wildstuck)

Status: built 2026-12-03 on branch `post/wildhorse-1203`, default off. Switches `wildstuck`, `wildstucklog`; counters 97900-97904.
Proof: measured in one Sunset Valley load (forced rounds, off and on alternating); not a repros.json repro.

## 1. What the combined test saw [measured]

Sunset Valley, 30 min, combo set of 2026-12-03 (def arm `phase-20261203-1048`): all four ~1 s hitches of the arm were
`ufplan ... src stuckcheck Wild Horse` plans of 1.0-1.6 s (NoPathToDestination, 967 door asks, 491 locked), the sim thread
waiting on the route job ("sim waited 848 ms", `kd exempt: would cut`). Each time a wild horse stood with its herd on
Landgraab Industries Science Facility, where the camera follows a household Sim at work.

## 2. Cause [decompiled 1.67, measured]

- `LotManager.RunStuckCheckHelper` (armed for every actor at the 3 AM venue cleanup, re-armed 20-60 sim-minutes apart for
  3 rounds) runs `RunStuckCheck`: a Sim that has not moved plans to up to `Sim.kNumberOfPlanAttemptsForStuckSim` (10) random
  points of its lot (`GetRandomPosition(false, true, WorldTerrain | WorldSea | LotTerrain)`) until one succeeds.
- ts3fixes `unseenfbstuck` (default on) only re-arms an unseen Sim's check, so the check runs whenever the Sim is seen.
  That is why the wild horse's checks ran in the morning.
- A wild horse idles with its herd, so it "has not moved". `Stairs.IsAllowedThrough` refuses horses and wild animals, and
  `CommonDoor` refuses horses (except some gates). Many random lot points are out of its reach. A point out of reach in the
  open fails NoPath only after the planner floods the horse's whole reachable world.
- `wildlotskip` (GoToLot picks) does not touch these plans. Neither does NoPathMemo (#671: exact repeats of one plan,
  and each probe goal is a new random point; it is also not in the current asi). One SV arm with `wildlotskip` on
  (`phase-20261203-1445`) still had a 953 ms wild-horse stuck-check plan; it placed 40 wild horses (def: 49, new arm: 52).

## 3. Fix (WildStuck.cs)

`wildstuck`: in `StuckCheckRun` (FewerPlans.cs), before EA's body, for a wild horse or NPC animal (raccoon, deer; not a
unicorn; never a household, selected or unknown-scope animal, `WlsExempt`) on a real lot, with EA's own early returns
first, the check plans EA's world-lot probes: 2 m in the four directions around the animal's facing (the world-lot branch
of `RunStuckCheck`). One success ends the check the way EA's success does (no re-arm). If all four fail, EA's full lot check
runs unchanged: same points, same reset after round 3. In the open a 2 m probe succeeds in about 30 ms; in a pocket it
fails fast, because the flood stays inside the pocket.

Difference from EA: an animal in a pocket wider than 2 m counts as not stuck, so EA's round-3 reset does not move it. Wild
animals keep walking off by EA's herd and role picks (and `wildlotskip`'s walk guard), so in practice this only skips the
check. `wildstucklog`: one line per wild-animal check (path, plans, ms, round), with either state of `wildstuck`.
Test entry `Fixes.WildStuckNow(attempt)` arms the check for every wild animal on a real lot, due in 1 sim-minute.

## 4. Measurement (s1202, Sunset Valley, one load, `phase-20261203-1855`)

Every 2 min the driver turned `unseenfbstuck` off for 60 s and called `WildStuckNow(1)`, with `wildstuck` alternating off
and on (13 rounds, 57 checks; horses on Science Facility, Old Pier Beach, Pinochle Pond, Community School, unnamed lots).

| wildstuck | checks | plans | total ms | mean ms | max ms | checks >= 300 ms |
|---|---|---|---|---|---|---|
| off (EA's lot check) | 29 | 69 | 3914 | 135 | 668 | 5 |
| on (2 m probe first) | 28 | 40 | 1941 | 69 | 697 | 1 |

The one slow "on" check was a deer at Crystal Springs: two 2 m probes failed (flooded) before the third succeeded. No
check in this load reached the 1.0-1.6 s of the def arm, and there was no hitchwatch line of 800 ms or more.

## 5. Open

- The 1-1.6 s floods of the def arm were not reproduced on demand. A forced case needs a horse placed by hand on a lot
  whose random points are out of its reach.
- The petlonghome placements of wild horses (40-52 per 30 min) are EA's herd hopping lots, with each herd move placed
  while unseen. Not a bug on its own; not changed here.
