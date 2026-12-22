# 9100. The way to a firefighter emergency and back (2026-12-22)

Status: built from code, NOT RUN in game. Source `mods/ts3fixes/src/FireResponse.cs`, checks in `FireResponseChecks.cs`. A swap is installed, with an
original stub, only when its switch is on at load. No tuning value changes. All code claims are [verified, decompiled] unless marked
otherwise.

| Switch | Default | Counters (would / fixed / errors) | What it does |
|---|---|---|---|
| `ownenginedone` | on | 78000 / 78001 / 78002 | after an emergency in the family's own fire engine the Sim uses the usual car again |
| `firewalkcrew` | on | 78003 / 78004 / 78005 | when the emergency is near enough to walk, the whole crew goes |
| `fireretnobusy` | on | 78006 / 78007 / 78008 | the way back to the station does not pull the crew off the next emergency |
| `fireresend` | on | 78009 / 78010 / 78011 | a firefighter can still be sent to a job whose fires are out |
| `quakereturn` | on | 78012 / 78013 / 78014 | after the last earthquake job the crew goes back to the station |
| `firecrewalarms` | on | 78015 / 78016 / 78017 | the way back, the thank-you call and the automatic answer survive a new Sim object |
| `fireretry` | on | 78018 / 78019 / 78020 | the automatic answer to a call tries again while nobody has answered |
| `fireboardwait` | on | 78021 / 78022 / 78023 | the driver does not wait for ever for a firefighter who cannot come |
| `firestray` | on | 78024 / 78025 / 78026 | fire engines that were left on the road go back to the station |

78027-78029 are spare.

## ownenginedone

- Cause: the career remembers the fire engine of the emergency and hands it out before every other car; it is forgotten when a station engine has parked, but never when the engine belongs to the family.
- When: The family owns a fire engine (the reward of level 10, or bought). After one emergency this Sim drives it everywhere, also when it is in use by somebody else, and is never picked up as a passenger on the way back to the station.
- Fix: the engine is forgotten when the emergency and the way back are over and the Sim is at home or at the station, when it no longer exists, or when somebody else uses it. An engine parked at the station is still driven home once, because it stands there; after that the Sim uses the car from before again. A new call finds the engine again by EA's own search (inventory, home, station). Works for old saves at the first trip.

## firewalkcrew

- Cause: when there is no road part in the way the first firefighter walks, and the method ends before it tells the others to get in the engine; their own automatic answer skips them because they are on the list of those who were told.
- When: Several firefighters of the household at the station and a fire next door: one goes, the others stay.
- Fix: when the way has no road part, every firefighter who was told to come gets the same action as the first one, at the same place in the queue as EA's Get In. Each walks, or takes an engine when his own way needs one. A Sim who is on the way already is left alone, and the player can cancel it.

## fireretnobusy

- Cause: the alarm for the way back runs up to 22 minutes after a job, and neither the next answer nor the alarm itself looks whether a new emergency has begun.
- When: Two firefighters in the household, so two calls a day: the second one comes in right after the first, and in the middle of it the crew is sent back to the station.
- Fix: answering a call ends the old alarm, and the alarm does nothing while the Sim is at an emergency or on the way to one. The end of the new job starts it again. A firefighter who is not answering is sent back as before.

## fireresend

- Cause: Respond To Emergency on a job that has been set up asks only whether a tile burns; trapped Sims, rubble, gas leaks and burning windows do not count.
- When: A firefighter leaves the lot, or a second one is to help, after the fires are out and before the last Sim is free: the action is gone from the map tag, the alarm and the engine. The time runs out and the job counts as failed.
- Fix: the action is offered while the job is set up and has open tasks, also when nothing burns. All of EA's other tests stay.

## quakereturn

- Cause: the way back is started after every emergency except the earthquake ones, because another one follows; after the last of the series none does.
- When: Every earthquake: when the third job is done the crew stays on the lot of strangers.
- Fix: after the last job of the series, also when it ends early because no lot is left (`quakesub`, docs/8801), each firefighter of the crew gets EA's alarm, with EA's own times (20 minutes, or 1 when nobody is at home).

## firecrewalarms

- Cause: the three alarms belong to the Sim object and are deleted with it, but the career keeps their numbers and starts a new one only when it has none.
- When: The Sim object is made again while one of them runs, for example on a trip. From then on this firefighter never goes back to the station by himself, gets no thank-you call or no automatic answer, and the career panel says On The Job all the time.
- Fix: before EA starts one of the three alarms, a number whose alarm no longer exists is cleared. The same is done once, ten sim-minutes after a load, for the firefighters of the played household. A running alarm is never touched.

## fireretry

- Cause: thirty minutes after the call EA sends the Sim, but looks at this one moment only: a Sim on the road or at a place without an alarm is not sent any more.
- When: The Sim is on the way to the station, or at lunch, when the half hour is over. Back at the station he hears the alarm but never goes; the player has to click.
- Fix: when EA gives up because of the place, its own alarm is started again with its own waiting time (30 minutes), as long as nobody has begun the job. It ends with the call. The answer is added to the end of the queue as before, only once, so it never replaces an order, and a cancelled answer does not come again.

## fireboardwait

- Cause: the driver waits in the engine as long as the action to get in is in the queue of anybody of the crew, without a limit.
- When: One of the crew sleeps, is stuck behind something or dies before he gets in: the engine never leaves and the emergency runs out.
- Fix: after 30 sim-minutes (EA's own time after which it sends a firefighter who has not reacted) the action to get in is taken from everybody who has not got in, and the engine leaves. They get the action to answer the call themselves, at the end of their queue, and follow when they can. A Sim who is dying is left alone.

## firestray

- Cause: an engine of the station goes back only at the end of a drive, and is the one car that EA does not remove when it is empty; a drive that is broken off has no end.
- When: The driver is reset on the way, dies, moves out or quits: the engine stands on the road for good, and is in every save. Players report fire engines all over the town.
- Fix: an empty engine of the station that stands on the road, and that no firefighter is out with, gets EA's own end of a drive: it parks at a station, or is removed when all places are taken. This is checked when a call is answered and once after a load. The family's own engine and the cars of the fire service are never touched.

## Overlap

- `fix/firejobs1222` (docs/8801, another branch of the same day) swaps `StartAlarms`, `CleanUpJob`, `OnJobTimeout`, `LeaveJobNow` and others; no method is swapped by both. `quakesub` there and `quakereturn` here work together. Suggested order: docs/8801 first.
- `FireNre` (main) swaps `FireFightingJob.OnCompletion` too; the hooks stack. `pialarmstale` (#1588) is the same fault in the investigator career.
- docs/data/mod-method-diff.csv: simler90's core mod replaces `FireFightingJob`/`ActiveFireFighter.StartGratefulSimAlarm` and `LeaveJobNow`; `firecrewalarms` runs before whichever body is installed.

## Looked at and left alone

- Deaths during the drive: EA lets a passenger who dies out of the engine, handles a driver who loses the career, and drops the seat of a Sim who is removed. What was left open is the engine (`firestray`) and the driver who waits for a dead or stuck Sim (`fireboardwait`).
- The placing of residents on the street in a large fire (`i > posResults.Length`) is fixed by `fireplacesim` in #1064.
- Which emergency comes, and the rule that the call is heard only at a place with a station alarm: EA's design.

## Repros

`<switch>-force` (agent step `<switch>_force`, ops setup, trigger, read, undo), queues `force-<switch>-1222`. Expected: off
`verdict: BROKEN`, on `verdict: FIXED`, errors 0.
