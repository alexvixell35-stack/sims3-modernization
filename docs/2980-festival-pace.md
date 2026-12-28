# 2980: Festivals and venues without long script steps

2026-12-28. Code: `mods/ts3fixes/src/FestivalPace.cs`. Switches `crowdpace`, `stagekeep`, `fightarea`, `rampfence`, `boardonce`, all on by
default. Test: `festivalpace_force`, repro `festivalpace-force`.

Festival lots and venues stop the simulation for a moment again and again: every Sim holds still until the step is over. Five causes, each
of them one long step of the script thread. Measured in natural runs on Icopolis at the highest speed, December 2026. The picture goes on
meanwhile: A/B runs with `crowdpace` showed no change in the number of picture stutters, so the gain is in the steps, not in the frame rate.

| Switch | What EA does | Cost of one time | What happens now |
|---|---|---|---|
| `crowdpace` | makes the whole crowd in front of a stage in one step, and removes it in one step | 93 ms, 172 ms | both go on in the next step of the game after 6 ms |
| `stagekeep` | `ShowStage.PostShowCleanUp` takes every prop off the stage when a venue closes and puts the saved ones back, also when they are the same ones in the same places | 60 to 75 ms | a stage that is as it was saved stays as it is |
| `fightarea` | `SnowWaterFight.TryCreateJig` looks for the large ground of a snowball fight on the whole lot, then for the small one | up to 177 ms | looks 16 m around the Sim that starts the fight; a place where it does not fit is not asked again for two Sim hours |
| `rampfence` | a snowboard ride ends with the two exits of the ramp closed for other Sims, and opens them some seconds later; each change rebuilds the ground plan | 18 ms, 8 times a minute | the exits stay open |
| `boardonce` | a Sim without a snowboard gets a new one for every ride; it is changed to the model for the ground and back, and the whole design is copied each time | 42 ms, up to 121 | the board keeps the model it is made with |

## 1. What stays the same, and what does not

- `crowdpace`: the same members in the same places. During a reset or while the world closes there is no pause.
- `stagekeep`: a stage with a performer, a missing, new or turned prop gets EA's clean-up. The rest of the clean-up (show slaves, trick
  suggestion, footprint) runs in both cases.
- `fightarea`: if the small ground does not fit within 16 m either, a Sim of the player gets EA's search of the whole lot. Other Sims
  choose something else to do.
- `rampfence`: the Sims in the way are pushed aside with the same call as before. A Sim that walks by in those seconds can touch the
  rider.
- `boardonce`: a snowboard that a Sim owns is not touched.

## 2. Test

In game (2026-12-28, Bridgeport, simler90's core loaded), with new objects that are removed at the end:

| Switch | Off (BROKEN) | On (FIXED) | Control |
|---|---|---|---|
| `crowdpace` | a crowd of 34 made and removed without a pause | 4 pauses while made, 3 while removed | nobody left over, both arms |
| `stagekeep` | unchanged stage built again | not built again | a stage with a turned prop is built again, both arms |
| `fightarea` | second search 9362 us | second search 11 us | first search 7848 us off, 8075 us on, same answer |
| `rampfence` | exits closed at the end of a ride | exits left alone | open afterwards, both arms |
| `boardonce` | a borrowed board gets its model 2 times | 1 time | the board is in use at the ride, both arms |

One job, repro `festivalpace-force`, both arms in one session.

## 3. Not tested

The other half of `fightarea` (a Sim that is not the player's gives up when the small ground does not fit) has run in natural play only. A
ride with other Sims standing in the exit was not forced.

## 4. Saves

Nothing is written.
