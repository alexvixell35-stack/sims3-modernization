# 12543. Known degrees and the known school (2026-12-27)

Status: both switches proven by forced runs (27 December 2026, off BROKEN, on FIXED), and `knowntravel` by two real trips. Source `mods/ts3fixes/src/KnownDegree.cs`, check in `KnownDegreeChecks.cs`. No tuning value changes.
Code claims are [verified, decompiled] (`InformationLearnedAboutSim`, `MiniSimDescription`, `MiniRelationship`, `HudModel`). Mutation run: skipped (small fix).

| Switch | Default | Counters (would / fixed / errors) | What it does |
|---|---|---|---|
| `degreeonce` | on | 120506 / 120507 / 120508 | a known degree is stored once; the tooltip shows one icon per degree and no empty row |
| `knowntravel` | on | 120509 / 120510 / 120511 | abroad the relationship panel shows the known school of those left at home; a Sim met in another world who comes to town keeps what is known of the school and degrees |

`knowntravel` changes what is written for a trip; the real trips (`knowntravel-trip`, 27 December 2026) passed.

## Cause

- `LearnAboutDegree` adds the degree without a look whether it is known already. The tooltip draws one icon per entry.
- `AddMiniRelationship` writes the entry a Sim keeps for the time in another world. It empties the list of traits of a kept entry first, but not the list of degrees, so every refresh adds all known degrees again.
- `HudModel.GetKnownInfoList` adds the degree row even when none of the known degrees is finished: a row without icon and text.
- `AddMiniRelationship` never writes the flag for the known school, and `UpdateFromMiniRelationship` reads it (always false) and does not read the degrees at all. Whoever is read back from an entry has forgotten both.

The entries are written for all Sims of the world before leaving. They are read in two places. Abroad the relationship panel shows those left at home from them (`GetKnownInfo`): the school is missing. And a Sim of another world who comes to town, as a guest from abroad, for a role or to move in, gets the relationship from them (`UnpackSimAndUpdateRel`): school and degrees are forgotten. **Coming home itself loses nothing**: in a real trip to France and back with the switch off the traveller still knew both of somebody who had stayed at home.

## Fix

- `LearnAboutDegree`: a known degree is not added again.
- `GetKnownInfoList` and `MiniRelationship.GetKnownInfo` (Sims of another world): doubles go before EA builds the rows, a degree row without icons is taken out. The unfinished degree stays known and shows once it is finished.
- `AddMiniRelationship` (both switches): after EA's method doubles are taken out and the school flag is written. simler90's core already stores each degree once in this entry; the doubles there are seen only without it.
- `UpdateFromMiniRelationship`: the degrees of the entry are added. What was known before the read stays known, because an entry can be older than the relationship. The school is set in the field, not through the property, so no notices come.

## Not covered

- What was forgotten on earlier trips does not come back. Entries written without the mod have no school flag.
- EA writes finished degrees only, so a known degree that is not finished is still forgotten in both places.

## Test

Repros `degreeonce-force` and `knowntravel-force`, queues `tools/harness/queues/force-degreeonce-1227.json` and `force-knowntravel-1227.json` (Baseline-BP-Spring). University Life must be installed. The other Sim is one of the household, else any human Sim the selected one knows. He gets one finished degree and one just begun; known degrees, school flag and trip entry are scratch data. EA's own methods are called, then everything is put back, all in one command.

| Test | Off (`verdict: BROKEN`) | On (`verdict: FIXED`) |
|---|---|---|
| `degreeonce-force` | learned 2, icons 2, empty rows 1, kept 1 with simler90's core (2 without) | learned 1, icons 1, empty rows 0, kept 1 |
| `knowntravel-force` | school forgotten, degrees 0 of 1 | school known, degrees 1 of 1 |

`knowntravel-trip`: two real trips to France, switch off and on. Abroad it reads the panel's rows of somebody left at home; at home it unpacks somebody met in France, as EA does for a guest, and reads what the traveller knows of them.
