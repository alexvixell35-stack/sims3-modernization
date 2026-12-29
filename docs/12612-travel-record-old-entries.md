# 12612. Old entries in a Sim's travel record (2026-12-29)

Status: built from code, NOT RUN in game. Source `mods/ts3fixes/src/AwayCard.cs`, check in `AwayCardChecks.cs`. No tuning file changes.
Code claims are [verified, decompiled] unless marked. Mutation run: skipped.

| Switch | Default | Counters (would / done / errors) |
|---|---|---|
| `awaycard` | on | 120952-120954 |

Before a trip `MiniSimDescription.AddMiniSims` writes a record for every Sim in town. Tooltips about a Sim who is in another world are made from it (`GetKnownInfoOfSelf`, `MiniRelationship.GetKnownInfo`). The records are saved with the game. A record that exists already is refreshed by `SetMemberFields`:

- Degrees: `AcademicDegreeManager.GetMiniDegrees(mDegrees)` only adds. The list is never emptied, so each trip adds every degree of every Sim once more. `GetKnownInfoOfSelf` draws one icon per entry.
- Job: `JobOrServiceName` and `JobIcon` are written when the Sim has a job. Without one the old text stays, and the Sim is shown with the job they left.
- School: `SchoolName` and `SchoolIconName` are written for children and teenagers. A Sim who grew up keeps the old school.

simler90's core has its own fix for the degrees (`DegreeMiniSimSetMemberFieldsFix` updates the entry that is there, and unfinished degrees are not drawn). It does not take doubled entries out of a record that has them already, and has EA's code for the job and the school.

Fix: right before EA fills these fields, old values are emptied. This happens only where EA fills them: for a Sim who is in their own world. Records with doubled degrees from older saves are put right at the next trip.

Not changed: the partner. `PartnerSimDescriptionId` is also only ever set, but a partner who is in another world is known by nothing else (docs/2545 cleans up after deaths).
