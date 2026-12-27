# 6702. Full-moon nights and zombies (2026-12-22)

Status: `fullmoonresume`, `moonendclean` and `moondialfx` run in game on 2026-12-27 (repros below), the other three not by this change. Source `mods/ts3fixes/src/FullMoonNight.cs`, checks in `FullMoonNightChecks.cs`.
A swap is installed, with an original stub, only when its switch is on at load. No tuning value changes. All code claims are
[verified, decompiled] unless marked otherwise.

| Switch | Tuning | Default | Counters (would / fixed / errors) |
|---|---|---|---|
| `fullmoonresume` | `kFullMoonResume` | on | 56040 / 56041 / 56042 |
| `moonendclean` | `kMoonEndClean` | on | 56043 / 56044 / 56045 |
| `zombiepickfit` | `kZombiePickFit` | on | 56046 / 56047 / 56048 |
| `zombiebiteagain` | `kZombieBiteAgain` | on | 56049 / 56050 / 56051 |
| `zombiedeathsocials` | `kZombieDeathSocials` | on | 56052 / 56053 / 56054 |
| `moondialfx` | `kMoonDialFx` | on | 56055 / 56056 / 56057 |

56058-56059 are spare.

## fullmoonresume

`LunarCycleManager.CreateLunarCycle` runs once per world load (EA's initializer list) and adds alarms for sunset, sunset + 1 h and
sunrise. After a load at 22:00 the next sunset is tomorrow. The hourly zombie alarm is never saved and only the sunset event adds it,
so no more zombies rise that night. `SetLightingValues(FullMoon)` runs only from the sunset + 1 h alarm, so the full-moon light is gone
too [inferred: nothing else sets it].

Fix: five minutes after `CreateLunarCycle` (EA's own first delay of the alarm), when it is night with a full moon and the alarm is not
set, the alarm is added with EA's tuned interval, and the light is set once sunset + 1 h has passed. The first wave, the notice and the `kMoonRise` event
are not repeated. EA does the same for werewolves, who get their night alarm back in `SetupSimHandlers`. Nothing is written to the save.

**Why five minutes later (2026-12-27).** The first version (v0.3.7) decided inside `CreateLunarCycle`. NRaas Overwatch keeps a moon phase
of its own: `HandleLunarCycle` saves an index into its own phase table, moves it on every morning and calls `World.ForceLunarPhase` with
it, one minute after each load and after each OK in the options. The game's native index is saved too. After a change of the cycle length
the two run apart: the native clock starts a new cycle the next morning, Overwatch goes on from the first entry with today's phase. From
then on every load shows EA's phase for a moment and Overwatch's phase after it. A night load on which only EA's phase was full then got
zombies and the full-moon light on a night that is not full. Now Overwatch's phase is in force when the switch decides. With Overwatch's
"disable full moon lighting" (it removes `mLunarEffectsAlarm`) the light is left alone.

## moonendclean

`EndLunarCycle` runs at world exit. It removes three alarms but not `mZombieAlarm`, and leaves the static `sFullMoonZombies` list.
Leaving during a full-moon night keeps that world's Sims reachable until a later sunrise. Both are cleared.

## zombiepickfit

`IsZombifiable` tests species, age, role and a few occults. The Zombie moodlet refuses more Sims (`BuffManager.AddBuff`,
`BuffTransformation.ShouldAdd`, `ShouldBlock`): pregnant, ageing up or down, an outfit still coming, an occult that forbids clothes
changes, a stronger transformation. The sunset wave ignores the refusal and still uses up one of its tuned picks. The hourly spawn moves
the Sim to the player's lot for nothing. The wave leaves out ghosts, the hourly spawn does not.

Fix: a pick must also pass the moodlet's own tests, and ghosts are out for both. EA's loops then pick another Sim, within EA's own
limits on tries. More of the tuned number of zombies really appear.

`moonzombie` (#1179) swaps the same method and adds the "is already a zombie" test. The two swaps chain in either order.

## zombiebiteagain

A bite queues `ApplyZombieEffect` on the target. A second zombie that passed its test before the first bite landed can bite too, and the
effect runs twice. The second time the moodlet is only renewed: no outfit task starts, and the loop that waits for the outfit has no
other end. The interaction cannot be cancelled by the player.

Fix: when the Sim already has the Zombie or PermaZombie moodlet, the interaction ends at once. For a permanent zombie this also stops
the bite from swapping it for a six-hour one. `outfitwaitcap` (#1180) hooks the loop function of the same class, not `Run`: it still
caps waits for an outfit that fails to build. The two work together.

[Not proven] that the second bite's social survives the wait for its target in play. The end of the wait is certain once it does.

## zombiedeathsocials

`Urnstone.KillSim.Run` sets the death style, then `ShowSocialsOnSim = false`, then removes every moodlet. For a zombie,
`BuffTransformation.RemoveEffects` sets the flag back to true (`BlockExistingInteractions` is True for both zombie moodlets in EA's
data). While the reaper comes, others can chat with the dying Sim. The magician's Box of Danger (`BoxOfDanger`, watery grave) has the
same order.

Fix: when a transformation ends on a Sim that has a death style and is no ghost, and its socials were hidden, they stay hidden. EA sets
the flag to true itself when the Sim is reaped, saved or revived.

## moondialfx

`MoonDial.StartLunarFX` stores the new effect and forgets the one it had. EA's callers (`OnStartup`, `OnMoonRiseEvent`) all call
`StopLunarFX` first. NRaas Overwatch does not. Its `HandleLunarCycle` sends EA's moon event, which sets the right picture, and then calls
`StartLunarFX(mLunarFXLookUp[mCurrentPhaseIndex])` on every dial. That is the index into its own table, which starts at the new moon, not
the phase, which starts at the full moon. In a 10-day cycle a new-moon day (index 0) shows the full moon, and the full-moon day (index 5)
shows a waning moon. The right effect has lost its owner, so nothing stops it: each morning adds one more picture.

Fix: a dial that already has an effect keeps it. EA's own calls are not touched, because they arrive without one.

## Read and found clean

- **Death while a zombie:** `KillSim` removes the moodlet (which clears `IsZombie` and the zombie outfit), and `AddBuff` refuses new ones
  on a dying Sim. Resurrection needs nothing more. Only the flag above was wrong.
- **Doors and privacy:** `PrivacySituation`, `Lot.UpdateDoorPrivacy`, `RoomLockedByPrivacy` and `Door` have no zombie case. A zombie waits
  outside an occupied bathroom like anyone else, and its autonomous actions stay below the level that ignores privacy. EA design.
- **Full-moon wishes:** see docs/6705.

## Repros

`<switch>-force`, agent steps `<switch>_force` in `ForceFullMoonNightHandlers.cs`. Nobody dies and no save data is kept: `undo` takes
back the moodlet, the death style, the options and the alarms.
