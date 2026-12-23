# 8803. Architect jobs, the workbench and the time machine (2026-12-22)

Status: built from code, NOT RUN in game. Source `mods/ts3fixes/src/ArchitectBench.cs`, checks in `ArchitectBenchChecks.cs`. A swap is installed, with an
original stub, only when its switch is on at load. No tuning value changes. All code claims are [verified, decompiled] unless marked
otherwise.

**The hook of the wish (12-23, `widgetwish`).** Installed from `Fixes.Apply`, always, with the switch read per call. Before that it was installed at app startup and refused in game ("already compiled"), because EA builds its delegates for the wishes at app startup [the refusal is verified, the reason inferred]. So this part did nothing. `Check run` now says UNEXPECTED when this hook is missing. Not run in game since.

| Switch | Default | Counters (would / fixed / errors) | What it does |
|---|---|---|---|
| `renonoclient` | on | 75090 / 75091 / 75092 | a birthday in a home without parents no longer ends all architect jobs |
| `renojobs` | on | 75093 / 75094 / 75095 | nurseries and rooms for new housemates are offered to architects |
| `renoreserve` | on | 75096 / 75097 / 75098 | things in the family inventory are free again after a renovation |
| `benchmodel` | on | 75099 / 75100 / 75101 | an unfinished invention can be continued after the workbench was moved |
| `widgetwish` | on | 75102 / 75103 / 75104 | a masterful widget counts for the wish for an improved one |
| `timeexit` | on | 75105 / 75106 / 75107 | a child of the time machine steps out with one sound, not two |

75108-75119 are spare.

## renonoclient

- Cause: jobs that follow from a birthday take a parent as the client; with no parent, or none in town any more, the noted job has no client, and the next look at the list ends with a script error.
- When: A child or teen without parents grows up in any house of the town (adopted, orphaned, parents moved away): from the next day on no architect of the household gets a random job any more, because the list is looked through before every choice and the entry never expires. The list is saved.
- Fix: the client is then the first adult of the house, as in EA's own jobs without a special client; the child stays the second client. Entries without a client in old saves are dropped before EA's code reads them. A job whose client is not in town is not offered, and EA tries the next one.

## renojobs

- Cause: the code names two jobs for a toddler birthday and for a new housemate, but the second line overwrites the first; for the toddler the one that is left does not exist in the data.
- When: Nursery jobs never come, and after a Sim has moved in there is only the redesign, never the added room, although both have their text, tasks, pay and tickets in the data of every career level.
- Fix: both jobs are noted, and EA's tickets choose between them as they do for all others. A job that the data does not have is dropped. No odds are invented. The room for a child of school age and the redecoration after a fire are named in the code too, but the data has no such jobs, so they stay out.

## renoreserve

- Cause: during a renovation things that cost more than what is left are marked as in use, and nothing takes the mark away at the end.
- When: Renovate with little money left: valuable things in the family inventory cannot be used, sold or placed afterwards. The Sim's own things, which lie there during the renovation, do not come back to the Sim. The mark is saved.
- Fix: the marks of the renovation are taken away before EA hands things back. A renovation in an old save that still holds marks is cleared ten sim-minutes after the load. Things left over from a renovation that is finished already cannot be told apart with certainty and are left alone.

## benchmodel

- Cause: the piece on the workbench is not kept when a household moves or the bench is packed, but the progress is; every way to go on needs the piece.
- When: Move house with a half-done invention: Continue does nothing at all, the gnome that finishes inventions ends with a script error, and a half-done SimBot is lost with all its ingredients in the last moment. Only Scrap helps.
- Fix: the piece is put back on the bench the way EA's animation does it, before the Sim, or the gnome, goes on. Progress, plan and ingredients are untouched.

## widgetwish

- Cause: the wish asks for the middle one of three qualities only.
- When: A Sim who has finished the Master Inventor challenge builds nothing but masterful widgets, so this wish can never be fulfilled any more.
- Fix: a masterful widget is accepted, too. The event itself and all counts stay as they are.

## timeexit

- Cause: the event at which the Sim appears is given to the method that plays the sound; the method meant for it is there and never used.
- When: Every child who arrives through the time machine: the sound of the exit plays twice.
- Fix: at that event the Sim is shown, as the unused method does, and the sound is left to the event it belongs to.

## Overlap

- Works with #1572 (`renoopdialog`), #1586 (`renolistenend`), #1593 (`renopurchaseflush`) and `renobudgetsign`: other methods, except that `renobudgetsign` changes how often things are marked, and `renoreserve` clears the marks.
- #1151 and `sculpture1222` (#1715) touch the past events of the time machine and the sculpting station.
- docs/data/mod-method-diff.csv lists none of the methods swapped here for simler90's core mod.

## Looked at and left alone

- Read and found clean: the event listeners of architects, stylists and singers (they are cleared at a world quit, by a list in the game data), the budget and the report of a renovation, the drafting table (its experience per level is flat in the shipped data), the consignment part of Born Salesman and Suave Seller, the wishes of the Ambitions careers, sculpting and inventing.
- Jobs over a trip: the home world keeps its Sims and jobs while the household is away, and the copy that travels is thrown away at the return. A firefighter who loses the career in a world without a station loses only that copy.
- "Try for Baby" in a time machine looks for the machine at the mother's home only. With a mother who lives elsewhere the child never comes. What should happen then is not clear from the code, so it is left as a follow-up.
- A household that is saved to the library loses the age at which a job was started (`Occupation.ImportContent` reads the value and stores another one). Only an elder who took the job as an elder notices: he may retire. Follow-up.
- During the visit after a renovation the client looks at every changed thing with the same reaction, because most scores are not noted per thing. It looks unfinished, but which scores belong to a thing is not in the code.

## Repros

`<switch>-force` (agent step `<switch>_force`, ops setup, trigger, read, undo), queues `force-<switch>-1222`. Expected: off
`verdict: BROKEN`, on `verdict: FIXED`, errors 0.
