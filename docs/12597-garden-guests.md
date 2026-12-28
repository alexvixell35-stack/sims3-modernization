# 12597. Guests in the garden (2026-12-28)

Status: proven in game 2026-12-28 (forced run solo-2252c). Source `mods/ts3fixes/src/GardenGuest.cs`, check in `GardenGuestChecks.cs`. No tuning file changes, no hook, nothing new in a save.
Code claims are [verified, decompiled] unless marked. Mutation run: skipped.

| Switch | Default | Counter |
|---|---|---|
| `gardenguest` | on | 120797 activities opened to guests |
| | | 120798 names not found (pack not installed) |
| | | 120799 errors |

## How EA decides

`Autonomy.CheckAvailabilityOnLot`, on a lot that is not the Sim's home: allowed when the tuning says all lots, or object outdoors and ungreeted allowed, or greeted guests allowed (`AllowGreetedSims`), or public lots allowed. Last line: a Sim who stands indoors on that lot may do anything. So the flags only bite outdoors: garden, terrace, pool side.

## Cause

All 4,128 interaction tunings were compared **[measured]**. Twelve activities are closed to guests while their closest relatives are open to them:

| Closed to guests | Open to guests |
|---|---|
| watch pool | play pool, join a pool game, watch darts, dominoes, shuffleboard, arcade |
| watch karaoke, dance at karaoke | - |
| dance at a wall speaker | dance to a stereo, to drums |
| skee ball: watch the current player | play skee ball, watch skee ball |
| hacky sack: play with somebody | play hacky sack |
| leaf pile: play in it | rake it, clean it up |
| soccer goal: watch, practise, shoot-out (pick, join, challenge) | the shoot-out itself |

The soccer goal is open to strangers in a park, but not to a guest at home. `LeafPile.PlayIn` has an "Ask to Join" of its own (`AskToJoinTest`), which a guest outdoors cannot follow. That EA did not mean this is our reading, not proven.

## Fix

At each world load `AllowGreetedSims` is switched on for the twelve. It goes off again with the switch; an activity a mod already opened is left alone. Sims nobody greeted stay out, and each activity keeps its own tests.

Public lots are docs/12310 `outdoorwatch` (#2121); the two do not touch each other. Watching ping pong has a tuning but no code any more. Love in a leaf pile or haystack stays with the residents.

## Result (solo-2252c, Bridgeport, simler90's core)

EA's own `CheckAvailabilityOnLot` was asked with the loaded tuning of each activity, on the mailbox of a home with a garden.

| | off | on |
|---|---|---|
| greeted guest outdoors, ordered / on their own | 0 / 0 of 12 | 12 / 12 of 12 |
| a Sim nobody greeted | 0 | 0 |
| play in a leaf pile in that garden | not allowed | allowed; the guest played in it, then stopped |
| activities opened / names not found / errors | 0 / 0 / 0 | 12 / 0 / 0 |

The leaf pile was ordered by the test. The other eleven were only asked for, not played, and a guest choosing one alone was not watched.
