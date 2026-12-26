# 12535: people at work (`exbosstown`, `hangswitch`)

Built 2026-12-26 from decompiled code, NOT RUN in game. Two switches, both default ON (EA bugs), read per call. `WorkPeople.cs`. No tuning value changes, nothing new is saved.

## `exbosstown`: former bosses and colleagues are ordinary townspeople again

**Bug.** The town story leaves the boss and the colleagues of a played Sim alone: they do not move away and do not die by story. It asks `CareerManager.IsBoss` / `IsCoworker`, which say yes while any job names the Sim. When the played Sim quits, is fired or changes the career, nobody takes that entry out. So with every job he has had, more townspeople stay protected for good.

**Fix.** An entry counts only while its owner still has that job, or still goes to that school (classmates are colleagues too). The entries themselves stay: "Beg For Job Back" and the leaving of the boss use them.

**What changes in a long game.** More former bosses and colleagues may now move away or die by story, at the game's own rates. The present boss and colleagues stay protected.

## `hangswitch`: work chats change partners on time

**Bug.** With the tone "Hang With Coworkers" a Sim should turn to other colleagues every 120 minutes. `OnTimePassed` divides the time by the number of changes, but every change has already set that time back to 0. So the pauses grow: 120, 240, 360 minutes, and in one shift he mostly talks to the first ones only. `PrivateEyeHangWithCopsTone` (the Private Eye with the police) has the same code.

**Fix.** The number of changes, used for nothing else, goes back to 1 before EA's test. It is seen when a played Sim uses the tone.

## Household

No separate household switch, as for `townmatch`: `exbosstown` is about NPCs the household used to work with, `hangswitch` about a tone the player picks. No order of the player is touched.

## Counters

| Slots | Switch |
|---|---|
| 120470 would, 120471 fixed, 120472 errors | `exbosstown` (one per question about a Sim who is protected only by jobs that are over) |
| 120473 would, 120474 fixed, 120475 errors | `hangswitch` ("would" counts ticks, not changes, so it is much higher in the off arm) |

"would" counts in both arms.

## Test

Repros `exbosstown-force`, `hangswitch-force`; one agent command each (`ForceWorkPeopleHandlers.cs`) that sets up, plays the controls and the case, reads and takes the jobs away again. If no boss, worker or police officer fits, a townsperson without a job gets one through EA's own hiring. Check: `WorkPeopleCheck` (`run`, or a switch name for its counters).

| Repro | Off | On | Control, same in both arms |
|---|---|---|---|
| `exbosstown-force` | after he quit: boss and colleague still protected | both free | a classmate, the job while he has it, and a second worker who stays: protected; he can still beg for the job back |
| `hangswitch-force` | changes after intervals 1 and 3 | after 1, 2, 3 and 4 | the first change comes after one interval |

`exbosstown-force` needs up to four adult NPCs without a job, `hangswitch-force` a police station; if they are missing, the setup error gives the counts.
