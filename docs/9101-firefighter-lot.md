# 9101. Firefighter emergencies on the lot (2026-12-22)

Status: built from code, NOT RUN in game. Source `mods/ts3fixes/src/FireRescue.cs`, checks in `FireRescueChecks.cs`. A swap is installed, with an
original stub, only when its switch is on at load. No tuning value changes. All code claims are [verified, decompiled] unless marked
otherwise.

| Switch | Default | Counters (would / fixed / errors) | What it does |
|---|---|---|---|
| `windowtask` | on | 78030 / 78031 / 78032 | the job panel lists the burning windows of a large fire |
| `firereach` | on | 78033 / 78034 / 78035 | fires start only where the firefighter can get to |
| `fireuniform` | on | 78036 / 78037 / 78038 | a firefighter hired at an even level gets the turnout gear |
| `gnomeplace` | on | 78039 / 78040 / 78041 | an angry gnome that finds no place does not stop the whole job from starting |
| `jobstars` | on | 78042 / 78043 / 78044 | the stars after a job show how good the experience was, not always five |

78045-78059 are spare.

## windowtask

- Cause: the data gives this task the label WindowFIres, with a capital I, and the table of labels has WindowFires; labels that are not found are left out of the panel without a word.
- When: Every large fire has this task. All listed tasks are ticked, but the doors stay locked and the job goes on, and nothing says what is left to do.
- Fix: the label is looked up without regard to capitals once per career, and the missing name is added to the table of labels. The data file is not changed. All 107 task rows of all careers were compared: this is the only mismatch.

## firereach

- Cause: the way to a place for a fire is tested only when a better spot was found close by; a place inside furniture or a hedge has no better spot and is taken without a test.
- When: A fire burns behind or inside something. A fire of an emergency never goes out by itself, so the job cannot be finished. Small fires, large fires and earthquakes.
- Fix: the place EA chose is tested with EA's own route test (0.5 m). When nobody can walk there, EA's method is asked again, at most five times, which is how often EA tries for one fire. When nothing can be reached (the firefighter cannot get to the lot at all) EA's first place is used as before. An outdoor fire is possible as before.

## fireuniform

- Cause: only the levels 1, 3, 5, 7 and 9 have gear of their own in the data, because the others keep what they have; a Sim who starts at an even level has nothing to keep.
- When: Quit and join again: the new level is half of the old one, so levels 3-4 come back at 2 and levels 7-8 at 4. The Sim fights fires without gear until the next promotion. The same after growing up at an even level.
- Fix: the gear of the nearest lower level is used, and only for a Sim without any. A Sim who has gear keeps it, also at a promotion, as before. Works for existing firefighters at the next response.

## gnomeplace

- Cause: the gnome is used without a look whether it could be placed on the lot.
- When: A gnome invasion on a very full lot: a script error, and the emergency never starts.
- Fix: the gnome is left out, as EA does with every other task that finds no place; the job starts with the others.

## jobstars

- Cause: the whole experience of a job is divided by the difference between the highest and the lowest value of the level, instead of the part above the lowest value.
- When: Every finished job of every active career: 200 of a range of 200 to 250 counts as 4, and everything above 0.8 is five stars.
- Fix: the part above the lowest value is given to EA's method; the four steps (0.2 to 0.8) are EA's. Only the effect over the head changes, not the experience and not the pay. The five stars become rare: most jobs now show one to four.

## Overlap

- `firerescuecount`, `fireplacesim`, `firerubblereuse`, `firejobgoal` (#1064) work on the same emergencies; `SetupTask` is swapped by `firerescuecount` and `gnomeplace`, and the hooks stack in either order.
- `fix/firejobs1222` (docs/8801) and `fix/fireresponse1222` (docs/9100) swap other methods.
- docs/data/mod-method-diff.csv: simler90's core mod replaces `FireFightingJob.FindIsolatedFirePosition` and `SetupTasks`; `firereach` calls whichever body is installed and only checks its answer.

## Looked at and left alone

- Residents who are not moved to the street and trapped Sims who do not panic in a large fire: fixed by `fireplacesim` in #1064.
- Carrying a child or toddler out on a lot without a mailbox: EA puts a mailbox on every residential lot by itself (`Lot.EnsureLotObjects`), and the search around it covers the whole neighbourhood of the box. The case cannot be reached without deleting the mailbox by a cheat in the middle of the job.
- The extinguisher upgrade reads the Handiness skill without adding it: the action needs Handiness 3 in the data, so the skill is always there.

## Repros

`<switch>-force` (agent step `<switch>_force`, ops setup, trigger, read, undo), queues `force-<switch>-1222`. Expected: off
`verdict: BROKEN`, on `verdict: FIXED`, errors 0.
