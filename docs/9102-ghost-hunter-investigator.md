# 9102. Ghost hunter and private investigator (2026-12-22)

Status: built from code, NOT RUN in game. Source `mods/ts3fixes/src/GhostInvestigator.cs`, checks in `GhostInvestigatorChecks.cs`. A swap is installed, with an
original stub, only when its switch is on at load. No tuning value changes. All code claims are [verified, decompiled] unless marked
otherwise.

| Switch | Default | Counters (would / fixed / errors) | What it does |
|---|---|---|---|
| `pitoolsback` | on | 78060 / 78061 / 78062 | an investigator who lost the magnifying glass or the dusting kit gets it back |
| `pistationpay` | on | 78063 / 78064 / 78065 | Work Hard at the police station pays EA's tuned bonus per hour, not per minute |
| `spiritrelease` | on | 78066 / 78067 / 78068 | releasing a spirit gives the graveyard experience at a graveyard only |
| `spiritinside` | on | 78069 / 78070 / 78071 | during a job most spirits stay in the house, as EA's tuned chance says |
| `ghostretry` | on | 78072 / 78073 / 78074 | a hidden ghost that finds no place is looked for again, instead of a script error for good |
| `ghostdrive` | on | 78075 / 78076 / 78077 | the end of one job does not take the drive to work from the hunter's other job |
| `spiritstay` | on | 78078 / 78079 / 78080 | spirits do not jump away from places where they can be captured |
| `investigatebar` | on | 78081 / 78082 / 78083 | the bar of an investigation goes on where it stopped |
| `pifamily` | on | 78084 / 78085 / 78086 | the investigator's own family does not break up a search |
| `tonepartners` | on | 78087 / 78088 / 78089 | who a Sim talks to at work changes every two hours, not later each time |

78090-78104 are spare.

## pitoolsback

- Cause: leaving the career takes both tools away, and coming back returns them only above level 2 and above level 4, while the glass comes with level 2 and the kit with level 4.
- When: Quit and join again: the new level is half of the old one, rounded up, so everybody who left at level 3-4 comes back at 2 without the glass, and everybody who left at 7-8 comes back at 4 without the kit. No later level gives them again. Snoop For Clues and Dust For Prints need them, so many cases cannot be solved any more.
- Fix: the test is made for level 2 and level 4 themselves. An investigator of the played household who lacks a tool gets it back too: ten sim-minutes after a load and at the start of each work day. A tool in the family inventory or standing at home does not count as lost, so nobody gets a second one.

## pistationpay

- Cause: the bonus is added for every minute, but the tuning says that it is extra money per hour; the neighbour Pretend To Be Psychic has the same description and divides by 60.
- When: An investigator works hard at the police station for eight hours: 1,440 extra on top of the base pay of 80, instead of 24.
- Fix: the bonus of each step is divided by 60, as in the neighbouring action. The base pay of 10 per hour, the stress and the experience stay as they are.

## spiritrelease

- Cause: the experience is tuned for a spirit that is released at a graveyard, and the action knows whether it is one, but uses that for the text and the effect only.
- When: A ghost hunter opens his jars at home: 10 to 200 experience for each, everywhere.
- Fix: away from a graveyard this one amount of experience is left out. The text, the effect and the release itself are the same everywhere, and any other experience the Sim earns meanwhile counts.

## spiritinside

- Cause: EA rolls the chance (0.2) that a spirit is allowed to go outside when it moves, and then forgets the result; the place is always looked for indoors and outdoors.
- When: Every spirit invasion: the spirits leave the house again and again, and the hunter runs around the garden.
- Fix: the result of EA's roll is used: when it fails, the new place is looked for in the rooms, with EA's own test and number of tries. When the house has no free room, EA's way is used. The first places of a job are unchanged.

## ghostretry

- Cause: the scan uses the new ghost without a look whether it could be placed; after the error the marker of the ghost stays in the list with all others of this room.
- When: Ghostly Presence in a crowded room: the scan ends with a script error, and every later scan of the same room too. The job cannot be finished.
- Fix: a ghost that could not be placed keeps its marker and is tried again at the next scan; the others of the room appear and count as before.

## ghostdrive

- Cause: the hidden need that lets the hunter capture and exorcise on his own is made for each job, but it is one need, and the end of any job removes it.
- When: A ghost hunter has two or three jobs a day. The first one runs out while he works at the second: from then on he stands there and every spirit needs a click.
- Fix: the need is made again when another job of this Sim has begun and is not over.

## spiritstay

- Cause: every ten minutes EA moves a spirit when the hunter cannot stand exactly 3 m away from it, but the capture takes any place between 0.7 and 4 m.
- When: Small rooms, bathrooms and corridors: the spirit disappears while the hunter is on the way to it.
- Fix: when the place at 3 m cannot be reached, EA's own test is asked again with the range of the capture. A spirit nobody can reach still moves.

## investigatebar

- Cause: the progress of the investigation is kept, but the bar is always made with the whole time.
- When: Send the hunter away for lunch and back: the bar starts at zero and the work ends when it is half full.
- Fix: the bar is made with the time that is left. How long the work takes is unchanged.

## pifamily

- Cause: everybody who comes near a search of trash, mail or a door protests and ends it; nobody asks who it is.
- When: Two Sims of the family are at the same place: one searches the trash for a case, the other one is shocked and ends it. The case step starts again from zero.
- Fix: Sims of the investigator's own household do not react to searching trash, mail or a door. Everybody else does as before.

## tonepartners

- Cause: the time starts again at every change and is also divided by the number of changes, so the wait grows by two hours each time.
- When: A whole shift with Hang With Coworkers (all careers, school too) or Hang With Cops: the partners change after 2, 6 and 12 hours. The tuning says 120 minutes.
- Fix: the counter that stretches the wait is put back after each change, so the tuned 120 minutes count every time. This covers Hang With Coworkers and its variants (partner, band, orchestra), school, and Hang With Cops. How fast the relationships grow is unchanged.

## Overlap

- `fix/ghosthunter1222` (docs/8800): `ghostgone` and `ghostdrive` both swap `GhostHunterJob.ShutDown`; they do different things and stack in either order. `ghostjoblot` and `spiritspeed` swap the actions themselves, which this branch does not touch. Suggested order: docs/8800 first, then this one.
- `ghostspawnargs` (main) and #1153 make a ghost without a place rarer; `ghostretry` covers what is left.
- `pialarmstale` (#1588) and `privateeyecase` (main) touch other methods of the investigator.
- docs/data/mod-method-diff.csv lists none of these methods for simler90's core mod.

## Looked at and left alone

- The tired idle of the fairy moodlet Starving For Moonlight has the same shape (a roll whose result is thrown away), but EA's code does not say which idle was meant. Nothing to restore.
- A notice when a ghost hunter job runs out: EA has no text for it.

## Repros

`<switch>-force` (agent step `<switch>_force`, ops setup, trigger, read, undo), queues `force-<switch>-1222`. Expected: off
`verdict: BROKEN`, on `verdict: FIXED`, errors 0.
