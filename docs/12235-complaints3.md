# 12235. Three complaints of players that no fix covered (2026-12-23)

Status: built from code, NOT RUN in game. Source `mods/ts3fixes/src/Complaints3.cs`, checks in `Complaints3Checks.cs`. A swap is installed, with an
original stub, only when its switch is on at load. No tuning value changes. All code claims are [verified, decompiled] unless marked
otherwise.

**The sources.** All three are reports in our own list of player complaints (rows 181, 152 and 176). The causes come from EA's code. Which cause a given player had is not known: the reports hold no log.

**Our numbers.** `newsimvoice` draws the pitch between 0.25 and 0.75. That range is OURS (the middle half of the slider in Create a Sim, which runs from 0 to 1). The draw of the voice type is EA's own line for aliens. The other two fixes use no number of ours.

| Switch | Default | Counters (would / fixed / errors) | What it does |
|---|---|---|---|
| `costumepartydress` | on | 114760 / 114761 / 114762 | a costume is never the wrong dress at a costume party |
| `adoptpetarrive` | on | 114763 / 114764 / 114765 | an adopted pet arrives when the social worker cannot get through, and a promised pet is not given away at midnight |
| `newsimvoice` | off | 114766 / 114767 / 114768 | Sims the game makes get one of the three voices and a pitch of their own |

114769-114799 are spare.

## costumepartydress

- Cause: the game puts host and guests of a costume party into a costume, an outfit of the category Special. The party then calls every category wrong that is not its dress code, and the costume party has no rule of its own.
- When: A costume party whose dress code is not Special: each guest counts as badly dressed, and the others react to his clothes.
- Fix: at a costume party an outfit of the category Special is never wrong. EA's rule still answers first, so sleepwear, swimwear and all other categories stay as wrong as before. The dress code of the invitation stays valid too.

## adoptpetarrive

- Cause: when neither the car nor the walk gets the social worker to the lot, EA ends the visit without a word, and the pet never comes. Second: every midnight one to three pets (shipped kRefreshNumber 1, 3) leave each adoption pool, or all when it is small, and the draw does not ask whether one is promised to a family. EA's own code still brings such a pet if the game is not saved and loaded in between; petpoolorphan of this mod (on by default) and simler90's core dispose of pets that leave the pool, so with them it does not come.
- When: A pet is adopted by phone or computer and the social worker finds no way to the lot; or the adoption is ordered shortly before midnight.
- Fix: when the last walk fails, the visit goes on in the way EA has for a lot without room for the car: the pet moves in and is put on the lot, the family gets EA's message, the fee is charged and the social worker leaves. EA's own questions are asked first (family still played, room for the pet, no fire); if one says no, EA's ending runs. In the nightly change of the pools the promised pet is left out of the draw and put back on the list, so it stays with the pet household until it is brought.

## newsimvoice

- Cause: EA draws a voice for aliens and imaginary friends only. All other Sims the game makes keep the start values: first voice, pitch in the middle.
- When: Every child born in the game and every townie, service Sim and role Sim it makes: all of one age and gender sound the same.
- Fix: a new human Sim whose voice and pitch are still the start values gets one of the three types and a pitch of his own. Aliens, and Sims whose voice is set by EA or by another mod, are not touched. Existing Sims keep their voice, and Create a Sim is not changed. OFF, because EA may have meant one voice for all and the pitch range is ours.

## Overlap

- `costumepartydress`: simler90's core changes the same method and allows the costume itself. Our hook asks the installed body first, so nothing is left to do there and the repro must run without that mod.
- `adoptpetarrive`: `petpoolorphan` and `petpoolghost` (in main) hook `PetPool.RandomRemovePet` / `ClearAllPets`, one level below `RefreshPool`; no method in common. #1855 `stallionrefresh` adds the pool of the studs to the nightly change; a stud cannot be promised for adoption. simler90 changes the two lower methods, not `RefreshPool`.
- `newsimvoice`: simler90's core changes `Genetics.MakeSim`. If its body gives a voice, the Sim no longer has the start values and is left alone; its text for this was not read in full.

## Looked at and left alone

- The faces of new Sims (the other half of the report about voices) are not touched.
- A costume put on a second time is set by its outfit key and not by category (`TrickOrTreatSituation`). Which category the game notes then was not traced.
- An audience in front of an empty SimFest stage: the cause is known, but the fix belongs on top of #1751 (`performerjobs`), which changes how a performer is picked.

## Repros

`<switch>-force` (agent step `<switch>_force`, ops setup, trigger, read, undo), queues `force-<switch>-1223`. Expected: off
`verdict: BROKEN`, on `verdict: FIXED`, errors 0.
