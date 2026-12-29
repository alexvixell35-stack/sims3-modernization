# 12606. What a Sim loses when packed for a trip or a move (2026-12-29)

Status: built from code, NOT RUN in game. Source `mods/ts3fixes/src/TravelKeep.cs`, checks in `TravelKeepChecks.cs`. No tuning file changes.
Code claims are [verified, decompiled] unless marked. Mutation run: skipped.

| Switch | Default | Counters (would / done / errors) |
|---|---|---|
| `glowbugpack` | on | 120912-120914 |
| `collectionpack` | on | 120915-120917 |
| `needpacepack` | on | 120918-120920 |
| `racingnewpack` | on | 120921-120923 |

A household that is exported (trip, move to another town, library) is not saved like a game: each skill and moodlet writes its values with `ExportContent` and reads them with `ImportContent`. All pairs of the two were compared by script: the type behind each key, and the order and width of values written straight to the stream. These are the pairs that do not match. (The key a value is stored under includes its type, so one key for two types, as in `Fishing`, `Plant` and `VelvetRopes`, is no fault.)

## glowbugpack

`CollectingPropertyStreamWriter.Export(Dictionary<InsectType, GlowBugStats>)` writes the count as `(long)`, `Import` reads it with `ReadInt32`. From the second kind on every value is read four bytes off: wrong kinds, wrong counts. All other lists of the skill write an `int`. Fix: the list is written with the width the reader expects.

## collectionpack

The writers of gems, metals, butterflies, beetles, glow bugs, mushrooms and nanites pack the count only. The most valuable find, the best cut and its name, the number of cuts and ingots, the best quality and the number of reverse engineered nanites are gone. For seashells a writer and a reader exist, but nobody calls them, so the whole collection and its total are gone; `MergeTravelData` does not take them over at home either.

Fix: these values are packed beside EA's data under a key of our own and put back after EA's import. At home the seashells of the trip are taken over when their total is higher.

## needpacepack

`BuffInstanceCommodityDecayModifier` (rewards of opportunities, the vampire's quenched thirst) holds how fast a need falls, as a `float`. It is written as `(int)datum.Value`. The shipped data uses 0.5 beside whole numbers: 0.5 becomes 0, and the need does not fall at all until the moodlet ends. Fix: the real values go beside EA's data when at least one is not whole.

## racingnewpack

`Racing.ExportContent` writes three flags "this challenge is new", `ImportContent` does not read them, so they are true again. Fix: EA's own three keys are read.

## With and without the mod

EA's keys and layout stay as they are. A Sim packed with the mod can be unpacked without it, and the other way round; then he loses what he lost before.
