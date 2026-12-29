# 2998: the walk style of Sims nobody sees (`walkstylepace`)

Status: proven in game (forced, Bridgeport and Icopolis, 2026-12-29), default on. ts3fixes `WalkStylePace.cs`, tuning `kWalkStylePace`.

## What the player sees

Nothing directly. The game has a little more time for the Sims at high speed in a busy town.

## Cause [verified, decompiled]

`SimWalkStyleRules.GetAdjustedWalkStyleForRoute` decides whether a Sim walks, jogs, runs, limps or burns. It adds up the length of all
parts of the route, then goes through postures, buffs, weather, age, traits and occult rules. The game asks it two to five times for each
part of each route: for the part itself, and for the part after it to see whether the Sim has to stop between them. At ultra speed in
Icopolis these are 270 answers in a second for Sims nobody sees, 21.5 ms of script time.

The answer is partly a dice roll (`RandomWeightedWalkStyle`, clumsy Sims who trip), so it changes between two calls in EA's game too.

## Fix

A Sim who is out of sight and not of the played household keeps its last answer for up to two real seconds. It is asked anew at once when
the Sim's posture changes or when it is told to use another style (`RequestWalkStyle`). Sims in view and the household's get EA's answer
each time. Nothing is saved.

What can differ: an unseen Sim walks on for up to two seconds before it runs from the rain or catches fire.

## Measured

Run of 26 minutes (Icopolis, ultra speed, switch changed every minute together with nine others): script time in this method 21.5 ms per
second off, 8.0 on. 199,568 of 212,992 answers for unseen Sims were kept.

`walkstylepace-force`, EA's own method with the switch off and on, 100 calls for each of 12 Sims far away:

| | off | on |
|---|---|---|
| Bridgeport, one answer | 21.5 us | 2.4 us |
| Icopolis, one answer | 17.8 us | 2.1 us |
| Sims told to run who got another answer than EA's | 0 | 0 |

A household Sim gets EA's answer each time, on and off (16 to 26 us).
