# 2997: a Sim crosses the edge of a big platform (`lanelookup`)

Status: proven in game (forced, Bridgeport and Icopolis, 2026-12-29), default on. ts3fixes `LaneLookup.cs`, tuning `kLaneLookup`.

## What the player sees

A short stutter of all Sims, 50 ms and more, each time a Sim steps onto or off a big platform (a floor raised with the platform tool).
It also makes the big freezes of the script memory clean-up come more often. Small platforms: nothing.

## Cause [verified, decompiled]

A platform has one lane for every tile of its edge. A lane is two routing slots, `RoutingSlot_Platform_Outside<n>` and
`RoutingSlot_Platform_Inside<n>`. `PortalComponent.GetLaneIndexFromSlot` finds the lane of a slot by asking `GetSlotsForLaneIndex` for
lane 0, 1, 2 and so on until one matches, and the platform's version builds both names and hashes them each time.

A Sim who crosses asks for its lane (`LockRoutingLane`, `GetFreeRoutingLane`). `PlatformPortalComponent.GetStartSlotsForApproachingSim`
then calls `GetPairedSlot`, so also the search, once for every open lane on the Sim's side. The number of names grows with the square of
the edge: 122 open lanes of 168 make about 20,000 names. EA keeps the first 32 names in a table already, but uses it elsewhere only.

Pools have the same search (`PoolPortalComponent`), but their question asks for few lanes.

## Fix

`GetLaneIndexFromSlot` is answered from a table, one for platforms and one for pools. The table is filled from EA's own
`GetSlotsForLaneIndex`, lane by lane, up to the biggest platform or pool that asked. The names depend on the number only, so it never
gets old. The answer is the same: the first lane that has the slot, or "none" when this platform has fewer lanes.
Nothing is saved. Other portals (stairs, doors, elevators) keep EA's search.

## Measured

`lanelookup-force`: EA's own methods, switch off then on, the platform and the pool with the most open lanes of the town.

| | off | on |
|---|---|---|
| Icopolis, 168 lanes, 150 open: one crossing, worst of 24 places | 57.6 ms, 7060 KB | 4.3 ms, 688 KB |
| the same platform: find the last lane | 641 us | 4 us |
| Bridgeport, 28 lanes, 8 open: one crossing | 0.7 ms, 56 KB | 0.1 ms, 8 KB |
| Bridgeport, pool with 64 lanes: find the last lane | 248 us | 2 us |

All lanes and paired slots were the same as the names say, on and off (0 wrong answers).

In a 26 minute run (Icopolis, ultra speed, switch changed every minute) an older version of this fix, which kept the names of each lane,
took the stutters of 50 ms or more at platforms from 143 to 2 in 13 minutes each. That run also changed nine other things, one of them in
the same step (the test for a Sim in the way). 65 % of the script samples in those stutters were in building and hashing the names, 5 % in
that test. This version was not timed in a long run.

What is left of a crossing is reading the position of every slot.
