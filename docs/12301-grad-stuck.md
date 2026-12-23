# 12301. One stuck graduate no longer blocks later graduations (2026-12-22)

Status: built from code, NOT RUN in game. Source `mods/ts3fixes/src/GradStuck.cs`, checks in `GradStuckChecks.cs`. A swap is installed, with an
original stub, only when its switch is on at load. No tuning value changes. All code claims are [verified, decompiled] unless marked
otherwise.

**Shipped or code values.** The hour of the message (`kHourToShowGraduationMessage`) is read from the game at run time. No number of ours is used.

| Switch | Default | Counters (would / fixed / errors) | What it does |
|---|---|---|---|
| `gradstuckbatch` | on | 110030 / 110031 / 110032 | a graduate who never gets through no longer blocks every later graduation, also in saves that are blocked already |

110033-110059 are spare.

## gradstuckbatch

- Cause: the two alarms of a graduation (the message and the start) are armed only when the table of graduates is null, and the table goes back to null only when the last Sim in it is through. Nobody takes out a Sim who has died, moved away or lost his interaction on the way.
- When: One such entry stays in the save for good. From then on no Sim who becomes a young adult gets the message, the ceremony, the diploma or the moodlet, unless the player finds "Graduate" at the city hall himself. The table also holds NPCs: all young adults of that day.
- Fix: before the next graduate is entered, and once after a load (home world only), a table without a pending alarm is put in order. A Sim who still has a graduation in his queue is left alone. A Sim who is dead, gone, without a household or graduated already is skipped, with a line in the log. A living NPC gets his diploma status the way EA gives it when no family Sim graduates. A living family Sim stays in the table, and EA's own message alarm is armed for him: he gets the next ceremony. If nobody is left, the table goes back to null and EA's code runs as new. No Sim is removed or moved.

## Overlap

- `graduationtable` (in the mod, docs/508) handles the null table in the waiting loops, the other end of the same table. `hsgradkeep` (in the mod, off) cures one cause: the player's own order fails after the hour of the ceremony.
- `agingsteps` (branch fix/alarmsurvive1222) also hooks `School.GraduateSim`. The hooks stack in any order.
- simler90's core mod has no listed change to `GraduateSim` or the graduation alarms (docs/data/mod-method-diff.csv).

## Looked at and left alone

- University graduation (`Annex`): its clean-up alarm is armed in the step that starts the ceremony, so it cannot get stuck this way.
- A Sim who was skipped by earlier blocked graduations and is not in the table is not graduated afterwards: the save does not tell who was left out on purpose.

## Repros

`<switch>-force` (agent step `<switch>_force`, ops setup, trigger, read, undo), queues `force-<switch>-1222`. Expected: off
`verdict: BROKEN`, on `verdict: FIXED`, errors 0.

`save-gradstuck` (queue `save-gradstuck-1222`) goes through a real save. A dead Sim, an NPC and a family Sim are stuck in the table, the game
is saved once with the switch off, and that same save is loaded with the switch off and then on. The healed game is saved and loaded once
more. Judged are the three Sims, the alarm and the counters. The rest of the town goes on after a load, so Sims who come or leave are printed
and not judged. The two living Sims get a day count for the test: a Sim of the shipped town has none, and EA makes such a Sim a graduate
at every load, which would hide what the switch does. NOT RUN in game in this form.
