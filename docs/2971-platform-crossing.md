# 2971: Stepping on a platform without a new routing map

2026-12-28. Code: `mods/ts3fixes/src/PlatformFpSkip.cs`. Switch `platformfpskip`, on by default. Test: `platformcross_force`, repro
`platformcross-force`.

## 1. The fault

A platform is a floor one step high. When a Sim steps on or off it, `PlatformPortalComponent.OnPortalStart` switches a footprint on
the lane on, plays the climb, and switches the footprint off. Each switch changes the routing map, so the game builds a part of the
lot's map again, on the script thread. [measured: up to 100 ms for one switch] Every other Sim waits meanwhile, twice per crossing.

The footprint only makes other Sims walk around the one who climbs. EA has two more guards for that, and they stay:

- The lane is locked (`PortalComponent.LockRoutingLane`), so nobody else climbs on it.
- `Platform.GetUp` and `GetDown` push the Sims off both ends first.

Stairs work without such a footprint.

## 2. The fix

The hook is EA's `OnPortalStart` without the two footprint calls. Every check in it is EA's.

What changes for the player: another Sim may walk through the climbing one for about two seconds, as on stairs.

## 3. Results

Icopolis at three speeds, on and off in turn (2026-12-22): steps of 100 ms or more fell by 59 %. At normal speed they fell from 6.2
to 0.6 a minute, at ultra speed from 17.3 to 12.4 a minute. The frame rate stayed the same.

In game, `platformcross_force` (2026-12-28, Bridgeport, simler90's core loaded): one Sim walks up and down a platform. With the switch off the platform's footprint is on for 37 ticks (up) and 39 ticks (down); with it on for 0. The Sim arrives in all four walks. On this lot one footprint switch took 0 to 2.8 ms; the long ones above are from Icopolis. Six minutes of play at the fast speeds with the switches on (2026-12-28): no script error, no stuck Sim, a clean end.

## 4. Saves

Nothing is written. A Sim saved while climbing with the footprint on finishes in EA's body, which switches it off.
