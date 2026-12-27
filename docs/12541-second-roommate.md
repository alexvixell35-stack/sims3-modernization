# 12541. The second friend asked to be a roommate does not move in (2026-12-27)

Status: built from code, NOT RUN in game. Source `mods/ts3fixes/src/SecondRoommate.cs`, check in `SecondRoommateChecks.cs`. No tuning value changes.
Code claims are [verified, decompiled] (`SocialCallback`, `SocialTest`, `RoommateManager`). Mutation run: skipped (small fix).

| Switch | Default | Counters (would / fixed / errors) | What it does |
|---|---|---|---|
| `secondroommate` | on | 120500 / 120501 / 120502 | a friend who says yes to "Ask to be Roommate" moves in when the household has room, also when the service's maximum is reached |

## Cause

- The first yes starts the roommate service with a maximum of 1 (`OnAskToBeRoommateAccepted`).
- For the next friend the service is on already, so the maximum stays 1. `AddRoommate` refuses at the maximum and the callback ignores its answer: he said yes, nothing happens, no message.
- The social is offered all the same: `TestAskToBeRoommate` looks at the room in the household, not at the maximum.

## Fix

- One hook on `SocialCallback.OnAskToBeRoommateAccepted`. When the service is on, the maximum is reached and the household has room by EA's own check (`CanAddSimDescriptionToHousehold`, unborn babies counted), the maximum becomes the number of roommates plus one. Then EA's code runs.
- The maximum goes back when EA still does not add the Sim (counted under errors).
- No room by EA's check: EA's behaviour. The household limit is never raised.
- Only for the played household and an ask that is not autonomous. Nobody moves in without the player's ask.
- This also passes a maximum the player set by phone: the personal ask is the later order.

## Not covered

- The higher maximum stays, as EA's own 1 does after the first ask. When a roommate leaves later, the service looks for a new one up to that number. The phone's "max number of roommates" lowers it.

## Test

Repro `secondroommate-force`, queue `tools/harness/queues/force-secondroommate-1227.json` (Baseline-BP-Spring: played household with a home, room for two more, roommate service off). Two test Sims are made, EA's callback runs for one and then the other, and both are removed and the service put back, all in one command. The social itself is not played.

- off: first in, second not in, maximum 1: `verdict: BROKEN`
- on: both in, maximum 2: `verdict: FIXED`
