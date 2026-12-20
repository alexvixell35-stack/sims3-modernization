# 2238. boattripskip: an unseen NPC's failed boat-trip start takes the skip-walk (2026-12-20)

Switch `boattripskip` (ts3fixes, default off; needs `boattrip` and `unseenfbteleport`, both on by default). Counters
[12362] skip-walks taken, [12363] refused (the old steps then run). Code: `BoatTrip.cs` `BtSkipWalk`, called from `BtStart`.

## 1. Problem (12-19/20 Isla Paradiso soak logs)

`boattrip` (docs in `BoatTrip.cs`) answers a failed walking Plan of a townie on a real lot (a lot whose only way out is
water) with up to three more plans: from the open-water cell as a boat, the same Plan on foot only, and, for an unseen
Sim, the Plan again after placing it on another shore. Those calls go to EA's Plan directly (`PlanOrig` /
`PlanFromPointOrig`), so no async START is sent and each one runs on the sim thread (`route async: sync plan ... reason
NoStart, entry nojob`).

- The worst ON hitch of the soak (761 ms) is two such plans back to back (277 ms on foot, 273 ms from the shore), then
  `boattrip: start: unseen Sim ... placed ... on the shore ..., plan FailedBecauseNoPathToDestination`. A 699 ms hitch is
  the same sequence with the boat-cell plan in front.
- In four Isla loads (ON and OFF; boattrip is on by default) the unseen shore step ran 8 times and its plan failed 8
  times; no `walks` or `boards` line appeared, so the extra plans bought nothing there.

## 2. Fix

With the switch on, an unseen NPC (`UfWhy` 0) on its own task, not routing, whose walking Plan failed as above, takes
the approved unseen skip-walk first: `UfTeleport` with the walk-time hold (the NPC stands still, unseen, for the walking
time of the straight line; then it is placed at the goal and a short plan runs there). `UfTeleport` keeps all its own
gates (Sim and goal unseen, goal routable, no tomb, hidden, locked or doorless room, hold broken when seen or moved).
When it refuses, the three steps run exactly as before. Household, selected and unknown-scope Sims never reach it
(`UfWhy` is not 0 for them, and `UfTeleport` asks `TownieUnseen` again). No EA tuning changes; the Sim still takes as long
as the walk would.

## 3. Not changed

- Seen NPCs and household Sims keep the boat-cell, on-foot and shore plans (the shore step was already unseen-only).
- The first walking Plan (the one that fails) is unchanged.

## 4. Proof status

Built from logs and code; A/B game run on the soak save in the PR body.
