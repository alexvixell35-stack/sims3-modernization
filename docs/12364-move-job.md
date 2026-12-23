# 12364: job and school after a move to another town (`movepension` `movehiredate` `moveschool`)

2026-12-23. Built from code, not run in game. Source: `mods/ts3fixes/src/MoveJob.cs`, slots 118441-118449. All three ON (EA bug fixes).

A move to another town and the library write a household with `Household.ExportContent` and read it back with `ImportContent`. [verified, decompiled]

| Switch | Cause | Fix |
|---|---|---|
| `movepension` | `ActiveCareer.PensionAmount` divides the earnings of the career by the days in it. Neither the earnings nor the day the Sim left is exported, so the pension is 0. `Occupation.ImportContent` reads the age at hire and then stores the id of the former boss in its place; a job in a building does not export the age at all. | Earnings, leaving day and age are exported under keys of ours. EA's own key for the age is read again. |
| `movehiredate` | Hire date and start of the level are exported in ticks of the old town's clock, the new town has its own. Hired on day 200, new clock at day 1: weekly pay asks for 24 hours since the hire date and stays away for about 200 days; a pension by days is negative. | The household export tells its clock. Every date is shifted to be as long ago as it was. Also: last term at university, last photo of a subject, a blogger's last day to post. The state of a relationship inside the family: EA writes and reads its date, but the reader then changes the state from "undefined" and that sets the date to now; it is set again from EA's own value in the file. |
| `moveschool` | `School.ExportContent` writes the days in a row with an A, not the grade. | Grade and finished recitals are exported. After-school classes are joined again with EA's `AddNewActivity`, if EA's own conditions hold in the new town. |

## Rules

- The clock of the new town is never assumed: shift = clock at the import minus clock at the export. A library family placed in an older save is right as well.
- An export without our clock (made earlier or without the mod): only a date in the future is certainly wrong. It becomes the moment of the import; if hire day and leaving day are known, their distance stays.
- Families that moved before: one Sim minute after a load a date in the future becomes the start of the town's clock, because nobody can have arrived earlier. Lost earnings, grades and ages are not invented.
- A date before the town's first day is a negative number. EA has no weekday for it, but asks only within one day of now, so such a date is put one full day back. An hour or two can be lost there.
- The earnings of a Sim who still works come along only if the dates do (clock in the file and `movehiredate` on). Otherwise 200 days of earnings would be divided by one day or by a negative number; they stay at 0 as EA has them. A retired Sim has both days, so the pension is right in any clock.
- `movewedding` (docs/12365) sets the state date of a married couple too, as "how long ago". Both compute the same day from the file and neither shifts what the other wrote, so the merge order does not matter.
- The pass for old dates runs after every load and finds nothing the second time. No date it looks at may rightly be in the future; the blogger's day to post may, and is left out.
- Trips: the dates and classes are left alone; a trip runs on the clock of home.
- A class waits for its Sim: tried one Sim minute after the import, then once an hour, 24 times (numbers of our own). A save in that first minute loses it, the pupil can sign up again.
- EA ends the job of a stylist or firefighter at the import if the new town has no salon with a styling station or no fire station (`RepairLocation`), and keeps it as a former job with its level. [verified, decompiled] That stays. Its leaving day is already in the new clock and is not shifted; only the hire date is.
- Not carried on purpose: the job performance bar. A new boss is a fresh start.
- #1765 (`jobpension`) keeps the days of an earlier stay as a negative leaving date. Such a number is not a date: it goes into the hire date at the import, as #1765 does when the Sim leaves. It does not cover the move, and nothing is done twice.

## Without the mod

EA's readers look every value up by key and take a default when it is missing. They never ask for ours, so a game without the mod reads our exports as before, and we read old ones as EA does. The repros read the export of the other arm to show both.

## Test

Queue `tools/harness/queues/movejob-1223.json`: `movepension-force`, `movehiredate-force`, `moveschool-force` (off, on, controls), then alone `movejob-save`. The old town's clock is simulated (200 days ahead, 30 days behind); the output names both clocks. A real move to a new town is still to be played once.
