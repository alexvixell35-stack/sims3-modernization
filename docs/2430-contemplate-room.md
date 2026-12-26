# 2430: autonomous Contemplate loops when no candidate is in the Sim's room (contemplateroom)

Status: **on by default** since 2026-12-23, proven in game 2026-12-22 (off BROKEN, on FIXED, errors 0). It was off only because it had not run yet. Switches `contemplateroom` (NPCs) and `contemplateroomhh` (household and selected Sims, only with the base switch on); tunings `kContemplateRoom`, `kContemplateRoomHh`. Counters 12960-12963, in the log-mining block 12960-13019 reserved by hand (`kCounterSlots` 13020). Found by the 2026-12-21 log-mining sweep (route-fail streaks per Sim and interaction over all harness runs).

## 1. Log evidence

Over the harness runs on this machine, `Terrain.Contemplate` failed 1,144 route plans with `NoDestinationSpecified` in 188 runs. One Sim failed up to 28 plans in a row, and 49 runs had a streak of 5 or more. docs/546 §15 row 6 saw the same: the goal is the Sim's own spot.

## 2. EA code [verified, decompiled]

- A Genius Sim's autonomous Contemplate is `ContemplateSomethingAutonomous`. Its Run pushes `Terrain.Contemplate` with the Sim's own position as the destination.
- `Terrain.Contemplate.Run` takes the objects within `kGeniusTraitContemplateDistance` that `CanBeRepossessed` and are not a `Jig`. For a random one it plans a 0.3-1 m ring around the destination, limited to **that object's room**. It tries objects until a route works, else plays Bored and fails.
- An object in another room (behind a wall, or indoors while the Sim stands outside) can never give a goal there. Each one costs a plan that fails with `NoDestinationSpecified`.
- The autonomous Test only counts GameObjects near the Sim (the Sim itself, other Sims and jigs included). With no candidate in the Sim's room it keeps passing, so autonomy picks Contemplate again and again.

EA's evident intent: the Sim contemplates something it stands next to. Run can only succeed with a candidate in the Sim's room.

## 3. Fix

A hook wraps `ContemplateSomethingAutonomous+Definition.Test`. After EA's true, for an autonomous test only, it looks for one of Run's own candidates (same filter, same distance) in the Sim's room. If there is none, the test answers false. A player order (Contemplate from the terrain pie menu) is not touched, and Run is unchanged.

Counters:

- 12960 refused (NPC);
- 12961 refused (household or selected Sim);
- 12962 would refuse with the switch off;
- 12963 errors.

Check: `ContemplateRoomCheck run|result` gives the decision rows and a live count of Genius Sims with no candidate in their room. `ContemplateRoomCheck result` logs one line (would 12962, fixed 12960 / 12961, errors 12963) to ts3native.log.

Forced repro `contemplateroom-force`, queue `tools/harness/queues/force-pr1273-1221.json`. The agent step `contemplateroom_force` adds Genius to the active Sim when missing, sets it down on an outdoor spot of its home lot with objects near but no candidate in its room, and calls EA's `ContemplateSomethingAutonomous+Definition.Test` once per arm, switch off then on (hh too). Run in the game 2026-12-22 with the active Sim (12961): off BROKEN, on FIXED, errors 0. The NPC side (12960) is the same test with the other counter and has not been forced.

For the player: a Genius Sim no longer picks Contemplate by itself where nothing to look at is in its room, and does something else instead. Orders by the player are unchanged. Nothing else gets smaller.

## 4. Where results differ from EA

A Sim standing within 1 m of a doorway could, in EA, sometimes reach a ring point in the next room. With the switch on, autonomy does not offer Contemplate there unless a candidate is also in the Sim's own room. That is rare, and the Sim picks another action instead of failing.

## 5. Overlap

No NRaas, zoezoe or other third-party code was used. No known mod changes this test.
