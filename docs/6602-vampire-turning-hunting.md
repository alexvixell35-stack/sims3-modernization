# 6602. Vampire turning, hunting and the occult lifetime wishes (asktoturnself, occultltwkeep, huntvalidprey, 2026-12-22)

Status: built from code, NOT RUN in game. Source `mods/ts3fixes/src/VampSocial.cs`, checks in `VampSocialChecks.cs`. Each fix has its
own switch. A swap is installed, with an original stub, only when its switch is on at load. No tuning value changes and no player
order is redirected. They apply to all Sims (docs/1024).

| Switch | Tuning | Default | Counters (would / fixed / errors) |
|---|---|---|---|
| `asktoturnself` | `kAskToTurnSelf` | on | 55040 / 55041 / 55042 |
| `occultltwkeep` | `kOccultLtwKeep` | on | 55043 / 55044 / 55045 |
| `huntvalidprey` | `kHuntValidPrey` | on | 55046 / 55047 / 55048 |

55049-55059 are spare. All code claims below are [verified, decompiled].

## asktoturnself

`SocialTest.TestAskToTurn` refuses a genie or a PlantSim, but it tests the vampire who will bite, not the Sim that asks. The twin
`TestVampireOfferToTurn` tests the right one. `CanBecomeVampire` does not know PlantSims, so a PlantSim can ask and is bitten.
`BuffVampireBite.OnRemoval` then turns only a Sim without an occult, so nothing happens, and the vampire gets no credit. Fix: the asking
Sim is tested. A genie sees EA's own text; EA refused it without one.

## occultltwkeep

The lifetime wish of a vampire counts Sims in `mSimsDrunkFrom` and `mSimsTurned`, and the wish of a werewolf counts in
`mConvertedSims`. All three are fields of the occult object. `OccultManager.ExportContent` writes only the occult flags.

| Path | EA |
|---|---|
| Move to another town | The occult object is made again from the flag: progress 0 |
| Trip, on arrival | The counter shows 0 |
| Trip, on return | What was done on the trip is dropped; `MergeOccults` compares flags only |

EA exports the wish node's own count (`ActiveDreamExport`), so progress is meant to travel.

Fix: the export also writes the three counts, under keys of our own in the same block. `PropertyStreamReader` keeps a map of keys and
looks up only the keys it is asked for, so EA's import, or a game without this mod, does not see them [verified, `SimIFace`]. The
import keeps them until EA makes the occult object. The return from a trip joins the lists, each Sim once, and takes the larger werewolf
count, because the trip started from the home count. A second add of the same occult takes the counts of the object it replaces.

A household saved to the library keeps its progress too, as its skills do.

## huntvalidprey

- `VampireHunt.Definition.Test` accepts any Sim with plasma on the lot. `Run` also leaves out the vampire's own household, bartenders,
  the Grim Reaper, genies and Bonehilda. Where only those are present the hunt plays, finds nobody and still sends `kVampireHunted`. Fix: the test
  uses the same filter and shows EA's "no valid Sims" text.
- A hunted Sim that dies or leaves the world keeps "already have a target" on until sunrise. Fix: the test clears such a prey with EA's
  `ClearHuntedSim`, map tag included. A prey that was already drunk from stays, because the wish check reads it after the drink.
- EA's test plans a route before it asks whether the Sim is a vampire, on every ground click. The hook answers for other Sims first,
  with the same result.

## Checked and not built

| Lead | Result |
|---|---|
| A bitten townie that leaves the world never turns | False. `Sim.Dispose` removes every moodlet through `RemoveElement`, so `BuffVampireBite.OnRemoval` runs. It queues `TurnIntoVampire` and sends the wish event, and `InteractionQueue.Dispose` runs the cleanup of the queued interaction, which adds the vampire. The Sim turns early, not never. The werewolf bite adds its occult at once in the same place. EA also turns a bitten Sim at once when it returns from a trip. |
| Fairy counters (`mSimsTricked`, `mObjectsBoobyTrapped`, `mGiftsBestowed`, `mBloomingsPerformed`) | Nothing reads them, so nothing is lost. |
| Other actor and target mix-ups in the vampire tests of `SocialTest` | None found. |
| Route before occult test in `GhostHunter.ScanForSpirits` | Same shape, but only one test per ground click. Not worth a hook of its own. |
| Vampire danger broadcaster runs its checks on every pulse | Radius 3 and one pulse per 5 minutes. `vampiredangeronenter` already hooks it. No measurement shows a cost, so not built. |

## Works with

- `dyingbite` (docs/6100), `curebite` and `vampcuretrait` decide who turns or is cured. A cure still ends the progress, as in EA.
- `passportoccult` avoids a re-add of the same occult; `occultltwkeep` keeps the counts when one happens.
- `vampirehuntglow` swaps `VampireHunt.LoopDel`; this file swaps the hunt's `Test`.
- simler90's core mod also replaces `VampireHunt.LoopDel`, none of the methods here.

## Proof status

Forced repros `<switch>-force`, each with queue `force-<switch>-1222` and agent step `<switch>_force`, on NPCs:

| Repro | What it does | Off | On |
|---|---|---|---|
| `asktoturnself-force` | EA's test with a PlantSim asking a vampire | allowed | refused |
| `occultltwkeep-force` | a vampire with 5 and 3 is exported into memory and imported into a second NPC, which EA then makes a vampire | 0 and 0 | 5 and 3 |
| `huntvalidprey-force` | EA's Hunt test while the prey is dead | prey still set | prey cleared |

The household filter of `huntvalidprey` and the werewolf count are not forced. A real town move and a trip still need a run.

Repro built, not yet run in game.
