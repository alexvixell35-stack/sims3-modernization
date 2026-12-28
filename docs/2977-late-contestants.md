# 2977: Contestants who come late or leave

2026-12-28. Code: `mods/ts3fixes/src/LateContestants.cs`. Switches `eatlate` and `showstagegone`, both on by default. Tests:
`eatlate_force`, `showstagegone_force` (repros `eatlate-force`, `showstagegone-force`).

Two contests of the game reset a Sim with a script error when a contestant is not where the game expects it.

## 1. Eating contest: `eatlate`

**Cause [decompiled]:** `EatingContestStand.ParticipateInContest` gives a contestant the animation of the table in the contest's "get
ready" moment, five minutes before the start. `GetReadyForContest` waits for contestants on their way at most six times five minutes, and
it does not know about one who changes clothes at the table (`Run` does that after the walk). Such a Sim takes its first step (`Loop`) in
a contest that has begun or is over. That step asks for the next animation of a table that the Sim never entered: `mCurrentStateMachine`
is null, and the Sim is reset. In our runs on Icopolis this happened on nearly every day of the festival.

**Fix:** when the first step finds a contest that has begun, the Sim gets ready first, with EA's own calls of the "get ready" moment. When
the contest is over, it leaves.

## 2. SimFest: `showstagegone`

**Cause [decompiled, script error in a run on Icopolis, 2026-12-22]:** the host picks the next contestant, walks to the stage and
introduces that Sim. Then `ShowStage.StartAutonomousShow` puts the show into the queue of the contestant. A Sim that left the world during
the introduction has no queue any more, and the host is reset.

**Fix:** no show is started for such a Sim. EA's `SimFestMonitorPerformance` runs already at that moment. It disqualifies a contestant
without a queue and calls the next one.

## 3. Test

In game (2026-12-28, Bridgeport, simler90's core loaded), with new Sims that are removed at the end:

| Test | Switch off | Switch on |
|---|---|---|
| `eatlate-force`: a Sim comes to a contest that has begun | BROKEN: did not get ready, reset | FIXED: got ready, still at the table 300 ticks later |
| a Sim takes its first step in a contest that is over | `NullReferenceException` | leaves |
| control: the contest ends | leaves | leaves |
| `showstagegone-force`: the contestant left the world during the introduction | BROKEN: `NullReferenceException` | FIXED: no show is started |
| control: the contestant is there | no error | no error |

The reset takes the test Sim out of the world, because it has no home. A Sim with a home only loses what it was doing.

## 4. Saves

Nothing is written.
