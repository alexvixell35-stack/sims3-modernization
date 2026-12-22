# 8800. Ghost hunter jobs (2026-12-22)

Status: built from code, NOT RUN in game. Source `mods/ts3fixes/src/GhostJobs.cs`, checks in `GhostJobsChecks.cs`. A swap is installed, with an
original stub, only when its switch is on at load. No tuning value changes. All code claims are [verified, decompiled] unless marked
otherwise.

| Switch | Default | Counters (would / fixed / errors) | What it does |
|---|---|---|---|
| `ghostjoblot` | on | 75000 / 75001 / 75002 | work at a job lot counts for the job of that lot, also when another job is the current one |
| `spiritspeed` | on | 75003 / 75004 / 75005 | capturing spirits takes EA's tuned time every time, instead of less with every capture |
| `ghoststory` | on | 75006 / 75007 / 75008 | investigations in rabbit holes show the messages EA wrote for them |
| `ghostlamps` | on | 75009 / 75010 / 75011 | lamps get their own colour and brightness back after a ghost hunter job |
| `ghostgone` | on | 75012 / 75013 / 75014 | ghosts of a job that ran out leave no relationships behind |
| `ghostreactlist` | on | 75015 / 75016 / 75017 | the list of Sims who saw an angry ghost drops entries that are too old to matter |

75018-75029 are spare.

## ghostjoblot

- Cause: the actions of the ghost hunter test only that he has a job at the lot, but the result goes to the current job, and only Go To Job makes a job the current one.
- When: A ghost hunter gets two or three jobs a day. He walks back to one with Go Here or Visit, or the day ends and starts again: a banished ghost turns invisible but stays on the lot and is not counted, captured spirits and exorcised objects are not counted, Scan for Ghosts reads the list of another job and can end in a script error, and an investigation in a rabbit hole ends at once. The job can never be finished. Players report exactly this.
- Fix: when work begins at a lot where this Sim has a job that was set up, that job is made the current one with EA's own method (SetCurrentJobLocation), as Go To Job does. It covers Banish, Exorcise, Capture Spirit, Scan for Ghosts and Investigate. EA's own test of Scan for Ghosts already allows for this case. No order of the player is changed.

## spiritspeed

- Cause: the length of a capture is worked out with *= on the tuning value itself, so the shorter time of a good hunter is kept as the new tuning value.
- When: With a hunter of level 10 the first capture takes a quarter of the tuned time, the next one a sixteenth, and so on, for every hunter, until the game is closed.
- Fix: the tuning value is kept as EA wrote it: it is read before the first capture and put back right after EA's code has changed it. The length itself still depends on the level as EA tuned it (15 sim-minutes at level 1, a quarter of that at level 10).
**What players will notice:** captures no longer get faster and faster within a session. EA's tuned length counts every time, so a high level hunter who captured many spirits in a row takes longer than before.

## ghoststory

- Cause: the test asks for the text without its path, so it never finds one, although the text is there.
- When: Investigate a rabbit hole as a ghost hunter: the messages for the hospital, the science lab, the city hall and others never come.
- Fix: where EA's test fails for that reason, the message is shown with EA's own text, picture and sender.

## ghostlamps

- Cause: the end of a job sets every lamp of the lot to white and normal, although the job had not touched the stored colour and brightness.
- When: Any ghost hunter job on a lot ends, also one that was never begun and ran out: coloured, dimmed and bright lamps are white and normal from then on, and lamps that were switched off by hand stay on.
- Fix: after EA's method each lamp gets the colour and brightness it had stored, and lamps that somebody had switched off by hand before the job are switched off again (that part is remembered within a session, not over a load). Lamps that never had a colour stay as EA leaves them.

## ghostgone

- Cause: when a job ends early only the bodies of its ghosts are removed; the Sims behind them stay, with their relationships to the hunter and to everybody who lives on the lot.
- When: A Ghost Invasion runs out or is given up: each ghost stays in the list of relationships for good, and in the save. A banished ghost is disposed of properly.
- Fix: after EA has removed the bodies, the ghosts are disposed of with the same call EA uses for a banished ghost. Only the ghosts that this job had made are touched.

## ghostreactlist

- Cause: every Sim who ever saw an angry ghost keeps an entry in a saved list that serves a pause of ten sim-minutes.
- When: The list grows with every job and is written into every save.
- Fix: when a new entry is written, entries older than EA's pause are dropped; for EA's test they count the same as no entry.

## Overlap

- `ghostjobload` (#1571) gives jobs that are not the current one their actions back after a load; `ghostjoblot` makes the work there count. They need each other, and touch different methods.
- `perfectdayxp` (#1570) and `rhjobnext` (#1585) are not affected. #1153 swaps `SetupTasks`, `ghostspawnargs` the birth of the angry ghosts.
- docs/data/mod-method-diff.csv lists none of the methods swapped here for simler90's core mod.

## Looked at and left alone

- Other tuning values that code changes at run time: every write to a [Tunable] field in the game assemblies was listed.
- Stylist and architect jobs: their actions get the job handed over, so the current job does not matter there. Firefighters share one job.
- Relationships with ghosts that are in old saves already: such a Sim cannot be told apart with certainty from other ghosts without a grave, so they are left alone.

## Repros

`<switch>-force` (agent step `<switch>_force`, ops setup, trigger, read, undo), queues `force-<switch>-1222`. Expected: off
`verdict: BROKEN`, on `verdict: FIXED`, errors 0.
