# 2088: Real-time pace for Sim updates and interaction loops

Status: built, default on, measured in game (2026-12-23, Icopolis, ultra speed, about 119 active Sims). Code: `SimPace.cs`,
`NpcLoopExit.cs`.

## 1. Cause [verified, ilspycmd Sims3GameplaySystems.dll; measured]

EA counts its pauses in sim time. A sim minute is a second at normal speed and a tenth of a second at ultra speed, so at ultra
speed every loop comes round about ten times as often in a real second, for every Sim. Nobody can see most of that work.

- `SimUpdate.Simulate` (needs, moodlets, surroundings, look-at) runs a pass every `kSimUpdateSleepTicks` = 5 ticks. At ultra
  speed the game makes about 10 ticks a pass, so each Sim asks on every pass, and a Sim near the camera is updated about seven
  times a second.
- `Interaction.DoLoop` looks at its Sim once a sim minute: event, detail level, callback, exits.
- A Sim with nothing to do that waits for its autonomy looks at its queue every 10 ticks: every pass.

## 2. Switches

| Switch | Change | Not touched |
|---|---|---|
| `simupdatewait` | an update that is not due is asked again after 4 passes, the idle queue look comes every 3rd pass | the controlled Sim |
| `simupdatepace` | fast speeds: 20 passes (half a second) between two updates of a Sim near the camera, at most 6 sim minutes | the controlled Sim, normal speed |
| `looppace` | fast speeds: an NPC waits 16 passes (0.4 s) between two looks of `DoLoop`, at most 5 sim minutes | the household, normal speed |

The time that passed is handed over as before: `SimUpdate` reads its own clock, and `UpdateLoop` is the last step of a pass, so
the callback gets the whole time as `mDeltaTime`. An exit reason ends the wait of `looppace` within four passes.

One part of `SimUpdate` does not look at the time: `Motive.Update` gives a horse on the move a fixed amount of exercise at each update,
and horse and rider a fixed amount of fun and company. Fewer updates mean less of it, so a gallop took longer. These Sims keep the
wait of `simupdatewait`: a horse that is routing, ridden or in `GallopAround`, and a rider. The same goes for a Sim near the
camera that was turned away in this tick (EA updates two a tick): it would have waited the whole pace for nothing.

The pace comes from the game itself: ticks a pass, a running mean over eight passes. Below two ticks a pass (normal speed) the two
fast-speed switches do nothing.

## 3. Result

On/off in one run, ultra speed, 24 minutes, inclusive script time from stack samples:

| | off | on |
|---|---|---|
| `SimUpdate.Simulate`, ms a second | 98.6 | 74.4 |
| `Interaction.DoLoop`, ms a second | 5.9 | 1.2 |
| passes a second, all switches of that run | 40.8 | 47.0 |

The run also switched an autonomy room memo, unseen arrivals and the pace of reaction broadcasters, so the last row is not this change
alone. Behaviour of the town, off and on: idle Sims 30.9 and 30.5 %, activity changes per Sim and minute 0.637 and 0.640, Sims that
changed lots 45.4 and 45.8 %.

### Horses (2027-01-02)

A household horse galloped around near the camera at a fast speed, 450 sim minutes on the move for each row and column, in turns in one game:

| exercise a sim minute on the move | pace off | pace on |
|---|---|---|
| before the exception for horses | 0.48 | 0.33 |
| with it | 0.56 | 0.52 |

Ridden horses, riders and the saving in script time after the exceptions were not measured.
