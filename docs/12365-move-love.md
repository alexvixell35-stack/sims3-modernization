# 12365: a couple and a family keep what they know in a move

**Status:** built 2026-12-23 from code, NOT RUN in game. Source `mods/ts3fixes/src/MoveLove.cs`, repro steps `mods/ts3agent/src/plugin/Handlers/ForceMoveLoveHandlers.cs`. No tuning value changes and no number of our own. All three switches are ON by default: EA bug fixes, read per call.

## Cause

A move to another town and the library write the household with `Household.ExportContent` and make new Sims from it. The wedding is not in there, the "first time" marks and the Charisma numbers are written and read only on trips, and of what two Sims know about each other only the partner is written.

## Fixes

| switch | keeps | counters |
|---|---|---|
| `movewedding` | the mark "married in play", how long the couple has been married, the anniversary (season, day, how many so far) with its alarm | 118471-118473 |
| `movefirsts` | first kiss, romance, WooHoo, bachelor party; people known, friends, best friends, jokes told, traits learned | 118474-118476, 118477 repaired |
| `movefamilytraits` | what each member knows about each other member: traits and the rest EA copies on a trip | 118478-118480 |

- **Dates:** the file holds how long ago something was, never a date, so the clock of the new town may start anywhere. Time in the library does not count.
- **First romance:** EA's import makes a couple a couple again and sets this mark for both. So it was lost only for a Sim whose romances were with somebody outside the household, or are over.
- **"My Love":** EA's import starts the marriage anew, so with the mark alone every old couple would be newly married again. The time since the wedding comes along too; the moodlet still ends as many days after the wedding as EA's tuning says.
- **Alarm:** EA makes it at the wedding and at every load. A placed household gets it when EA finishes the import (`PostImport`), a household only shown in the library gets none.
- **Who is who:** ids in the file are the old ones; EA's own table gives the new Sim, and only a member of this very household counts. Anyone else is dropped. Every copy has its own objects.
- **Without the mod:** EA asks for each key by its number and never lists them, so ours are not seen. An export without them loads as before.
- **Trips** are left alone: EA carries the same things there.
- **Families that moved before:** a couple whose own relationship says "has kissed" or "had WooHoo" gets that mark back, when it is placed or when the save is loaded (active household). The wedding date, the numbers and the known traits are gone and are not guessed.

**Downside:** a library or save file holds a few more values. Merging a family into an occupied house still teaches its members a few random traits about each other, as EA does with everybody who moves in.

**Midlife crisis:** EA counts every spouse's marriage age as estimated, with or without the mark, so nothing changes for a married couple. The mark matters there only for a couple that has since split up.

## Repros (queue `movelove-1223`)

- `movewedding-force`, `movefirsts-force`, `movefamilytraits-force`: a married household of the town is copied with EA's export, import and `PostImport`; the copy gets a known state, is exported once and placed twice, and both copies are compared. Controls: the original, the export of the other arm read both ways, the alarms, the times in the file. They work in memory: no package file, no second town, no moodlet and no party on the day itself.
- `movelove-save`: such a copy moves into an empty house with EA's own steps, the game is saved and loaded, and it is compared again.

## Other branches

#1906 hooks `SimDescription.ExportContent` / `ImportContent`, #1420 the merge after a trip, #1861 things and properties; none hooks the three methods of `Household` used here. `fix/movejob1223` works on jobs in the same export with keys of its own. Every hook runs the one below it first, so the merge order does not matter; read in code, not built together. The shared lists will conflict in text: keep all rows and the highest slot count.
