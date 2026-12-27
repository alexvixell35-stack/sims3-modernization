# 12543. Known degrees and the known school (2026-12-27)

Status: built from code, NOT RUN in game. Source `mods/ts3fixes/src/KnownDegree.cs`, check in `KnownDegreeChecks.cs`. No tuning value changes.
Code claims are [verified, decompiled] (`InformationLearnedAboutSim`, `MiniSimDescription`, `MiniRelationship`, `HudModel`). Mutation run: skipped (small fix).

| Switch | Default | Counters (would / fixed / errors) | What it does |
|---|---|---|---|
| `degreeonce` | on | 120506 / 120507 / 120508 | a known degree is stored once; the tooltip shows one icon per degree and no empty row |
| `knowntravel` | on | 120509 / 120510 / 120511 | the school and the degrees a Sim knows of another one survive a trip |

`knowntravel` changes what is written for a trip. It needs a test with a real trip before it is merged.

## Cause

- `LearnAboutDegree` adds the degree without a look whether it is known already. The tooltip draws one icon per entry.
- `AddMiniRelationship` writes the entry a Sim keeps for the time in another world. It empties the list of traits of a kept entry first, but not the list of degrees, so every refresh adds all known degrees again.
- `HudModel.GetKnownInfoList` adds the degree row even when none of the known degrees is finished: a row without icon and text.
- `AddMiniRelationship` never writes the flag for the known school, and `UpdateFromMiniRelationship` reads it (always false) and does not read the degrees at all. Whoever is read back from an entry has forgotten both.

A normal trip uses these entries: they are written for all Sims of the world before leaving, and read when a Sim gets a body in a world that is not his own or while the trip is still running. That is the traveller and the people at home after coming home, the traveller and the locals of a world visited before, and a foreign friend who comes to visit. Two travellers of one trip keep their knowledge without the fix (`CopyRelationship`).

## Fix

- `LearnAboutDegree`: a known degree is not added again.
- `GetKnownInfoList` and `MiniRelationship.GetKnownInfo` (Sims of another world): doubles go before EA builds the rows, a degree row without icons is taken out. The unfinished degree stays known and shows once it is finished.
- `AddMiniRelationship` (both switches): after EA's method doubles are taken out and the school flag is written. simler90's core already stores each degree once in this entry; the doubles there are seen only without it.
- `UpdateFromMiniRelationship`: the degrees of the entry are added. What was known before the read stays known, because an entry can be older than the relationship. The school is set in the field, not through the property, so no notices come.

## Not covered

- What was forgotten on earlier trips does not come back. Entries written without the mod have no school flag.
- EA writes finished degrees only, so a known degree that is not finished is still forgotten by a trip.
- Not traced: that the traveller's body is made while the game still counts as travelling. The trip test must show it.

## Test

Repros `degreeonce-force` and `knowntravel-force`, queues `tools/harness/queues/force-degreeonce-1227.json` and `force-knowntravel-1227.json` (Baseline-BP-Spring). University Life must be installed. The other Sim is one of the household, else any human Sim the selected one knows. He gets one finished degree and one just begun; known degrees, school flag and trip entry are scratch data. EA's own methods are called, then everything is put back, all in one command.

| Test | Off (`verdict: BROKEN`) | On (`verdict: FIXED`) |
|---|---|---|
| `degreeonce-force` | learned 2, icons 2, empty rows 1, kept 2 | learned 1, icons 1, empty rows 0, kept 1 |
| `knowntravel-force` | school forgotten, degrees 0 of 1 | school known, degrees 1 of 1 |

Open: a real trip. Before it, the Sim learns the school and a finished degree of a Sim who stays at home; after coming home both must still be in the tooltip.
