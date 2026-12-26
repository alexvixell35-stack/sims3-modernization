# 2087: a cheaper search for a trip to town

2026-12-24. Measured in game on an experimental build (not on this branch's main). Three switches, all default on: `outroom`,
`venuewant`, `worldinst`.

## Problem

When a Sim looks for something to do in town, `Autonomy.ScoreInteractionsForMetaAutonomy` goes through every lot and every
Sim of other towns that could take part. On a big town at ultra speed it took 102 ms
of each real second with the fixes off (see Measurement). Three parts of it did the same work again for each Sim that asked.

## Cause in EA's code

1. `Sim.IsAllowedInRoom(lotId, roomId)` for the outdoors (room 0 or -1) of a lot the Sim is not on makes the game flood that
   lot's whole house (`RecalculateAllowedRooms`), for each Sim and each lot, and again after any change at a door. The flood
   starts outdoors, so the answer depends only on whether the Sim may be outdoors on its own lot and whether the other lot
   restricts its outdoors.
2. `Autonomy.GetDesiredNumSimsForMetaObject` works out how many Sims a venue wants at this hour. The answer is the same for
   whoever asks, yet it was computed for every Sim and every lot of every search.
3. `GameUtils.IsWorldInstalled` is asked for each Sim of another town. For a world made by a player the engine looks through its
   folders. A world does not become installed or uninstalled while the game runs.

## Fix

1. `outroom` (`AutRoomMemo.cs`): in the hook of `Sim.IsAllowedInRoom`, a question about room 0 or -1 of another lot is
   answered as "the game's answer for room 0 of the Sim's own lot, and the lot's `IsRoomRestricted(0, sim)` is false". One
   answer in 64 is also asked of the game and compared.
2. `venuewant` (`VenueMemo.cs`): the venue score keeps the wanted number of Sims for one real second per lot (and while the
   hour moves less than half an hour).
3. `worldinst` (`WorldInst.cs`): `GameUtils.IsWorldInstalled` is answered from a per-session table. The first question for each
   world is asked while the world loads, for the user-created world, the current world and the home world of every known Sim.

## Measurement

Icopolis, ultra speed, one 26 minute run on an experimental build, the switches switched on and off in turn.

- `outroom` and `venuewant` together: the trip search took 79 ms per second on and 102 ms per second off. Game passes per
  second were 53.0 on and 51.4 off, which is inside the spread between runs, so no gain in speed is claimed.
- `worldinst`: in play a first question took up to 102 ms. With the fix, one question of up to 68 ms was still seen.

This branch itself then ran for 26 minutes at ultra speed with the first two switches going on and off (2026-12-24, passed). No
script error and no `FAIL` line. The town's Sims behaved alike in both states: 33.9 % of samples idle in each, and 45 % (on) and
43 % (off) changed the lot between samples (p 0.55). `outroom` answered about 721,000 questions; 5 of the 11,264 compared ones differed from the game's.
Another game ran on the PC at the same time, so this run says nothing about speed.

## Limits

- 22 of 34816 compared outdoor answers of `outroom` differed from the game's. The cause is not known. The answer decides whether one Sim looks at one lot
  for a trip.
- `venuewant` is not exact: the value may lag by one real second. The value moves with the clock.
- `worldinst` still leaves a question of up to 68 ms: some world was first asked after the load. The table never forgets a
  world, so a world installed during a session would not be noticed.
- No forced repro exists for any of the three; each is listed as exempt in `tools/harness/fix-repro-check.ts` with the reason.
- The hooks answer on the simulator thread only; the worker thread of AutShadow runs the game's methods.
