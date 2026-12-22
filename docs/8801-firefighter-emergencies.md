# 8801. Firefighter emergencies (2026-12-22)

Status: built from code, NOT RUN in game. Source `mods/ts3fixes/src/FireJobs.cs`, checks in `FireJobsChecks.cs`. A swap is installed, with an
original stub, only when its switch is on at load. No tuning value changes. All code claims are [verified, decompiled] unless marked
otherwise.

| Switch | Default | Counters (would / fixed / errors) | What it does |
|---|---|---|---|
| `quaketimeout` | on | 75030 / 75031 / 75032 | the first earthquake emergency ends after its tuned hours, and never replaces a running one |
| `firehandover` | on | 75033 / 75034 / 75035 | an emergency nobody answered ends when the player leaves the household |
| `firejobstay` | on | 75036 / 75037 / 75038 | an emergency goes on while a housemate works there, also without its owner |
| `fireoffduty` | on | 75039 / 75040 / 75041 | housemates on a day off are not called to every emergency |
| `firekeepalarm` | on | 75042 / 75043 / 75044 | a second emergency that is dropped does not silence the first one |
| `quakebutton` | on | 75045 / 75046 / 75047 | the button of an old earthquake message rings no station any more |
| `firepromo` | on | 75048 / 75049 / 75050 | a promotion before the call of the day does not lose the call |
| `smashroute` | on | 75051 / 75052 / 75053 | a firefighter who cannot get there does not smash a burning object from afar |
| `fireleave` | on | 75054 / 75055 / 75056 | quitting works when the borrowed fire engine is gone |
| `quakesub` | on | 75057 / 75058 / 75059 | a series of earthquake calls ends properly when no lot is left for the next one |

75060-75059 are spare.

## quaketimeout

- Cause: the way of the first earthquake call skips the end of the method that sets the time limit, calls the other firefighters of the household and counts the state of the station alarm; it also overwrites a call that came in meanwhile.
- When: The first earthquake call is ignored or given up: it never ends. The station rings, the career panel says On The Job day and night, and every later emergency is dropped, until the game is restarted. The data gives this call four hours.
- Fix: after EA's callback the steps that every other emergency gets are made up for: the time limit from the data, the call to housemates on duty, and the delay for a badly kept station alarm. When a call is running already, the earthquake call is dropped the way EA drops any second call. Old saves: ten sim-minutes after the load an earthquake call that is running without a time limit gets its tuned hours. Nothing is ended at once and no pay or experience is taken.

## firehandover

- Cause: the running emergency is read only for Sims the player controls, so at the moment the owner is not one any more, EA finds nothing to end, and leaves this one job out on purpose at the end of the day.
- When: Play another household while a call is open: its firefighter has the emergency of the other family as his own, and gets none himself.
- Fix: when a firefighter stops being the player's Sim and nobody of the household can answer the running call, it is ended with EA's own reason for this case (kOwnerBecameInactive), without a loss of experience. The same is checked once after a load. A call that a housemate of the player can still answer stays.

## firejobstay

- Cause: the time limit is extended only while the owner of the job is on the lot, but the arrival of any firefighter shortens it to two hours.
- When: Two firefighters in the household: only the one who did not get the call answers it, or the owner goes home first. After two hours the emergency disappears around the one at work, with the message of a failure and loss of experience.
- Fix: while a firefighter of the emergency is on the lot and the owner is not, the time is extended by EA's own extension, as it is for the owner.

## fireoffduty

- Cause: EA asks whether a housemate is on duty after it has made the call the running one, and from then on the answer is always yes.
- When: Two firefighters in the household, one has the day off and is at a place with a station alarm: half an hour later he is sent to the fire.
- Fix: EA's question is asked before the call becomes the running one; housemates off duty are then left alone. The owner of the call is called as before, and a player can still send anybody to the fire.

## firekeepalarm

- Cause: the end of any emergency takes the call away from every firefighter of the household, also when it was only a second call that is dropped because one is running.
- When: Two firefighters in the household, both have a call that day: the first call waits for its firefighter to come to the station, the second one is dropped, and the first one is never heard of again. It runs out as a failure.
- Fix: when an emergency other than the running one ends, the firefighters who were called for the running one stay called.

## quakebutton

- Cause: the message for the next earthquake call is closed only by its own button, and the button does not ask whether the call is still open.
- When: Go to an earthquake call through the map, and click the message later: the station rings again each time this Sim comes in, until the next emergency ends, and an action without content is put into the queue.
- Fix: the message is closed when its emergency ends, and a click for a call that is not the running one only closes the message.

## firepromo

- Cause: a promotion sets up the work days again and removes the alarms of jobs that are made already but not announced yet; the jobs stay, hidden, and block a new one.
- When: A firefighter is promoted in the first hours of the shift, for example by a skill: no emergency comes that day.
- Fix: during a promotion the alarms of calls that are still to come are kept. EA keeps them itself in its other two uses of this method. The new work hours are set up as before.

## smashroute

- Cause: the test after the walk stops only when the way failed and the object is not in use, instead of when either is wrong.
- When: A burning object is in use, or another firefighter smashes it already, and the way to it is blocked: the Sim smashes it from where he stands.
- Fix: the Sim gives up when the way failed, or when another firefighter is smashing the same object or it is gone. An object that is in use for another reason can still be smashed after a walk that worked, as before.

## fireleave

- Cause: quitting gives the borrowed fire engine back without a look whether it still exists.
- When: The fire engine was sold or lost, and the firefighter quits or retires: a script error, and his alarms and the last steps of leaving are left out.
- Fix: a fire engine that no longer exists is forgotten before EA's code tries to give it back.

## quakesub

- Cause: the next call of an earthquake is made without a look whether a lot was found.
- When: A small world, or every house has a job already: a script error at the end of a finished call; the message that the job is done is lost for other systems, and the career stops listening for finished tasks until the next load.
- Fix: the series ends there, with EA's own message that all earthquake calls are done; the event of the finished job is sent.

## Overlap

- `firecount` (on by default) already ends a job whose last open task was a Sim who died, so that lead needed no new fix.
- `fireactivejob` clears a running emergency at a world quit; `firehandover` does it for a change of household. `firedoorkeep` swaps `CleanUpJob` too; the hooks stack. `simalarmstale` and `perfectdayxp` (#1570) touch other methods.
- docs/data/mod-method-diff.csv: simler90's core mod replaces `ActiveFireFighter.LeaveJobNow`; `fireleave` runs before whichever body is installed. None of the other methods is in the list.

## Looked at and left alone

- Gigs set no time limit when they are announced, but have an end time of their own.
- A call whose owner is not the player's Sim at the moment it would come in stays hidden until the end of the day; nobody can see it.
- The driver who waits for passengers without a limit (docs/570): a known lead, no log shows it.

## Repros

`<switch>-force` (agent step `<switch>_force`, ops setup, trigger, read, undo), queues `force-<switch>-1222`. Expected: off
`verdict: BROKEN`, on `verdict: FIXED`, errors 0.
