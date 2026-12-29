# 2999: Overwatch's nightly elevator cleanup throws out Sims on their way (`owelevride`)

Status: proven in game (forced, Bridgeport and Icopolis, 2026-12-29), default on. ts3fixes `OwElevIdle.cs`, tuning `kOwElevRide`. Only for
players with NRaas Overwatch and a town with elevators. Follows docs/655 (`owelevidle`).

## What the player sees

Once a night (03:00, in a town like Bridgeport 05:00) Sims who ride an elevator, wait at one or are on their way to one stop, drop what
they were doing and stand somewhere else. In a town with many towers all Sims stutter at that moment.

## Cause [verified, NRaas source + decompiled]

Overwatch's `CleanupElevators` frees Sims who are stuck in an elevator. It cannot tell a stuck one from one who rides, so it sends every
Sim with a ride home, and then calls `SetObjectToReset` on every elevator door in town. EA's `GameObject.DoReset` resets each Sim who uses
the door, has an action with it or has it on the way (`ActorsUsingMe`, `ReferenceList`, `RoutingReferenceList`).

A Sim that is reset loses its actions and looks for a safe place to stand, which plans a route in one step.

`owelevidle` (docs/655) keeps Sims at home out of this: their old rides are dropped before Overwatch looks. Real riders and the Sims at
the doors were still reset.

## Fix

A rider who hangs is freed by the ride itself after 30 minutes (`elevatorridertimeout`). So the pass at night looks at each elevator:

- A ride that the pass of the night before saw as well is stuck: Overwatch cleans everything, as before.
- Else riders ride on.
- A door with a Sim at it is left alone, unless the same Sim was at the same door the night before.
- Every other door is reset, as Overwatch wants.

A cleanup that the player starts from Overwatch's menu is not changed. Nothing is saved: after a load the first pass knows of no earlier
one.

## Measured

`owelevride-force` puts a Sim of the town on the way through one door, leaves another door half open and runs Overwatch's own cleanup
twice:

| | off | on |
|---|---|---|
| first night, the Sim on its way | reset | goes on |
| first night, the free door | reset | reset |
| second night, the same Sim still at the same door | reset | reset |

Bridgeport has 79 elevator doors in the test town, Icopolis 101.

How often it happens: in a 26 minute run (Icopolis, ultra speed, 13 nights) 104 of the first 200 resets of Sims came from this cleanup,
with a version that already let riders ride on. The 200 resets took 6.2 seconds together, 25 of them 50 ms or more in one step.