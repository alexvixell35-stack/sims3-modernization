# 10800. The moon and the shift (2026-12-22)

Status: built from code, NOT RUN in game. Source `mods/ts3fixes/src/OccultAtWork.cs`, checks in `OccultAtWorkChecks.cs`. A swap is installed, with an
original stub, only when its switch is on at load. No tuning value changes. All code claims are [verified, decompiled]; values are from the
shipped tuning.

| Switch | Default | Counters (would / fixed / errors) | What it does |
|---|---|---|---|
| `moonatwork` | on | 95000 / 95001 / 95002 | a werewolf in a rabbit hole changes when he has come out |
| `lunacyatwork` | on | 95003 / 95004 / 95005 | the moonlight madness does not make a Sim walk out of work or school |
| `biteatwork` | on | 95006 / 95007 / 95008 | a bitten Sim who turns in a rabbit hole becomes a vampire there |
| `botinitusatwork` | on | 95009 / 95010 / 95011 | a Sim with Botinitus turns into a PlantSim after he has come out, or up from a dive |
| `zombiepickbusy` | on | 95012 / 95013 / 95014 | the full moon does not make a zombie of a Sim who is with somebody, or at work |

95015-95029 are spare.

## moonatwork

- Cause: at moonrise, or when his mood falls below -40, a werewolf leaves work or class in the middle of the shift: paid to that minute, no look at a promotion
- When: A night job (20:00 on) and a full moon: OnFullMoon asks every 5 minutes, ForceTransformation adds the change with critical priority, the queue ends the shift with HigherPriorityNext.
- Fix: while the Sim is in a rabbit hole EA's `ForceTransformation` answers "no", which every caller knows. The full moon asks again every 5 minutes until sunrise, the mood on its next pass. A Sim who has just become a werewolf by a bite is asked for again until he is out.

## lunacyatwork

- Cause: at every full moon an Insane Sim, a Supernatural Fan or a gloomy Sim walks out of his night shift to freak out
- When: CreateLunarEvent gives the moodlet to all of them; BuffLunacy.OnAddition adds the freak-out with critical priority.
- Fix: in a rabbit hole the freak-out is not added. The moodlet stays, and with it the later freak-outs.

## biteatwork

- Cause: a bitten Sim whose time is up at work walks out of the shift to turn into a vampire
- When: The bite runs out 48 hours after it happened, whatever the Sim does; BuffVampireBite.OnRemoval adds the turn with the highest priority. EA has another way for a queue that refuses it.
- Fix: in a rabbit hole the queue refuses the turn, and EA's own other branch gives him the occult at once.

## botinitusatwork

- Cause: a Sim whose Botinitus runs out at work walks out of the shift to turn into a PlantSim
- When: BuffBotinitusMinorous.OnRemoval adds the change with critical priority. Its twin BuffPoisoned asks for the rabbit hole first.
- Fix: in a rabbit hole the change is not added; every 5 minutes it is looked whether he is out, and then he turns. The same for a Sim on the sea bed when the illness ends (1 Jan 2027, proven in game, run multi-03a): EA's queue takes only diving actions there, nobody looks at its answer, and the change was lost. It also waits for a performer on stage during a show and while there is a fire on the lot, where the queue refuses it too; these two have no test of their own. Only this change waits in these cases; the other switches still look at rabbit holes only. This wait is not kept in a save: after a load in that time he stays human, as after EA's poison ivy. Not while the science lab cures him (1 Jan 2027, proven in game, run multi-03a): EA's cure takes the illness away, which adds the change, and then takes the change out of the queue. The fix refused it first, so EA found nothing and the cured Sim turned after all.

## zombiepickbusy

- Cause: the zombie of the full moon can be your date, a guest at your party or a Sim at work: he vanishes and comes out of the ground next to you
- When: PossiblySpawnZombie draws from all homeless townies, 40 percent an hour, and asks IsZombifiable only for age, role and occult.
- Fix: also refused: a Sim in a rabbit hole or at work, on the lot where the selected Sim is, on a visit, in a group (dates too) or at a party.

## Works with

- `moodferalgate` (#1596): it sends its event only on "yes", so a "no" at work sends none.
- `dyingbite` (#1639), #1146 and main also swap `OnRemoval` of both bites. They only decide whether EA's body runs; this fix acts below it. Any order.
- `travelbuffsideeffects` (main) keeps the end of Botinitus away on a trip, before this fix is asked.
- `zombiepickfit` (#1660) and #1179 swap `IsZombifiable`, too. All only refuse. Any order.
- #1754 keeps orders that wait; this keeps the action that runs.
- simler90's core mod replaces none of the methods swapped here (docs/data/mod-method-diff.csv).

## Looked at and left alone

- Birth, death by travel sickness and freezing: meant to interrupt work.
- Coughing up gold and toads: not shown that it ends a shift.
- Active careers on the job: the change ends one task there, not the shift.

## Repros

`<switch>-force` (agent step `<switch>_force`, ops setup, trigger, read, undo), queues `force-<switch>-1222`. Expected: off
`verdict: BROKEN`, on `verdict: FIXED`, errors 0. The NPC does not really go to work: for the one call to EA his posture says that he is in a rabbit hole. `botinitusatwork` has ops dive and surfaced (1 Jan 2027, proven in game, run multi-03a): for the one call his lot counts as a dive
site; 8 game minutes later the test looks whether he turns. A real dive is not made. Ops cure and cured (1 Jan 2027, proven in game, run multi-03a; on arm only, EA has no fault here): the last two calls of EA's cure
are made with the cure as his present action; 8 game minutes later he must still be human.
