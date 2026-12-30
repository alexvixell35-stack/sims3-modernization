# Clouded holder matrix, 2026-12-06

One row per lot in the `--csv` file. Offline scan (`tools/clouded-world-scan.ts`, joined by `tools/clouded-holders-matrix.ts`) over the 14 installed worlds
(Riverview is not installed). **born today** = the hook classifier mark (gap E), no lever flags. **born with all levers** = `--houseboats` (lever 2) + `--world-types` (lever 3) + venue lift
(lever 1) + the de-sim stub (gap F) lifting the occupied-home rules + `--ownables` (kCloudedOwnables, docs/370 §50) + `--lever3b --desim --apartments --reader-proxy` + `--tombs --festivals` (docs/370 §59; adventure keys are not visible offline, §59.4/§59.5 upper bound). Pins that no lever touches still hold. [inferred] offline: pins come from class lists and the hook table, not from a game run;
the world files list NPC households only, so every occupied lot is an NPC home; household lots of a player save stay held by rule.

## Per-world totals

| world | lots | born today | born all levers | still held | NPC homes | held by pins |
|---|---:|---:|---:|---:|---:|---:|
| AppaloosaPlains | 69 | 17 | 63 | 6 | 23 | 0 |
| Bridgeport | 82 | 12 | 78 | 4 | 31 | 0 |
| China | 54 | 21 | 54 | 0 | 13 | 0 |
| Egypt | 51 | 12 | 49 | 2 | 16 | 0 |
| France | 60 | 30 | 60 | 0 | 16 | 0 |
| GPE8_Future | 31 | 0 | 27 | 4 | 7 | 0 |
| IslaParadiso | 119 | 40 | 112 | 7 | 27 | 0 |
| Moonlight Falls | 83 | 22 | 73 | 10 | 23 | 0 |
| Oasis Landing | 65 | 0 | 65 | 0 | 21 | 0 |
| SWE7UniversityTest | 19 | 1 | 17 | 2 | 6 | 0 |
| Sims University | 56 | 12 | 56 | 0 | 20 | 0 |
| Starlight Shores | 73 | 13 | 67 | 6 | 28 | 0 |
| Sunset Valley | 92 | 22 | 63 | 29 | 38 | 0 |
| Twinbrook | 83 | 21 | 83 | 0 | 30 | 0 |
| **total** | 937 | 223 | 867 | 70 | 299 | |

Born today counts only `yes`; `venue?` (venue purchasable flag unknown) lots are not counted as born.

## Holder family ranking, today (the mark names only the first failing rule per lot, so occupied homes hide their pins; a lot counts once per family it carries; "sole holder" = the only family on that lot, so lifting it frees the lot)

| # | holder family | hook | lots held | sole holder | owner | per world |
|--:|---|---|--:|--:|---|---|
| 1 | occupied NPC home (Sim on lot / LotHome / occupied) | - | 299 | 299 | de-sim stub (gap F, docs/370 §42) | Sunset Valley 38, Bridgeport 31, Twinbrook 30, Starlight Shores 28, IslaParadiso 27, AppaloosaPlains 23, Moonlight Falls 23, Oasis Landing 21, Sims University 20, Egypt 16, France 16, China 13, GPE8_Future 7, SWE7UniversityTest 6 |
| 2 | rabbit hole | H7 | 82 | 69 | native per-object skip (planned) | Sunset Valley 14, Twinbrook 14, Starlight Shores 10, IslaParadiso 9, Bridgeport 9, AppaloosaPlains 9, Moonlight Falls 9, Sims University 8 |
| 3 | purchasable venue type (rule 14) | - | 82 | 82 | lever 1 (venues, §43) | Bridgeport 17, IslaParadiso 16, Moonlight Falls 11, Twinbrook 10, AppaloosaPlains 8, Starlight Shores 8, Sims University 5, Egypt 4, France 3 |
| 4 | future world (rule 12) | H8 | 68 | 68 | lever 3b (Oasis Landing, §45) | Oasis Landing 44, GPE8_Future 24 |
| 5 | tomb room / apartment shell (rule 15) | H8 | 29 | 29 | **NO OWNER**  | Egypt 11, China 7, France 5, Bridgeport 5, Starlight Shores 1 |
| 6 | empty lot (nothing to cloud) | - | 25 | 25 | not a holder (nothing to load or unload) | AppaloosaPlains 6, IslaParadiso 4, Bridgeport 4, Starlight Shores 4, Moonlight Falls 3, Egypt 2, Sunset Valley 1, SWE7UniversityTest 1 |
| 7 | untagged venue type (kCommercialUndefined) | - | 22 | 22 | **NO OWNER** (lever 1 §43.4 leaves it: EA counts objects) | SWE7UniversityTest 8, Moonlight Falls 6, Bridgeport 4, Starlight Shores 2, China 1, Sims University 1 |
| 8 | venue purchasable flag unknown | - | 21 | 21 | lever 1 (venues, §43) once the type is classed | China 10, AppaloosaPlains 3, Sims University 3, Twinbrook 2, Moonlight Falls 2, France 1 |
| 9 | role giver (IRoleGiver) | H7 | 19 | 11 | native per-object skip (planned) | Starlight Shores 8, France 4, Sims University 4, Twinbrook 2, Moonlight Falls 1 |
| 10 | pin class BikeRack | H3 | 18 | 6 | kCloudedOwnables (docs/370 §50): replayed at page-in | Sunset Valley 4, Sims University 4, SWE7UniversityTest 3, Moonlight Falls 3, IslaParadiso 1, Bridgeport 1, AppaloosaPlains 1, Starlight Shores 1 |
| 11 | gangway (dock) | H7 | 18 | 8 | lever 2 (houseboats, §44) | IslaParadiso 18 |
| 12 | vehicle | H3 | 14 | 12 | kCloudedOwnables (docs/370 §50): replayed at page-in | Moonlight Falls 5, Sims University 3, Twinbrook 2, Starlight Shores 2, IslaParadiso 1, AppaloosaPlains 1 |
| 13 | no venue type field in record v32 (verified: tail dump of 24 Sunset Valley community lots; the game marks 3, refuses 21) | - | 13 | 13 | lever 1 (venues, §43) needs a game-side type read; offline unknowable | Sunset Valley 13 |
| 14 | houseboat hull | H7 | 10 | 0 | lever 2 (houseboats, §44) | IslaParadiso 10 |
| 15 | ObjectSpawner (vacation pre-spawn) | H6 | 8 | 8 | kCloudedSpawners (docs/370 §63): spawners kept loaded, lot born | Egypt 6, China 2 |
| 16 | urnstone (IUrnstone) | H7 | 6 | 3 | native per-object skip (planned) | Twinbrook 3, Sunset Valley 1, Bridgeport 1, AppaloosaPlains 1 |
| 17 | pin class Crib | H3 | 4 | 4 | kCloudedOwnables (docs/370 §50): replayed at page-in | Sunset Valley 2, France 1, AppaloosaPlains 1 |
| 18 | houseboat lot | H7 | 4 | 4 | lever 2 (houseboats, §44) | IslaParadiso 4 |
| 19 | pin class BuildableShell | H7 | 2 | 0 | native per-object keep (rh-roleskip; docs/370 §50: Lot.BuildableShells read world-wide) | Starlight Shores 1, Sims University 1 |
| 20 | pin class PublicRoomMarker | H3 | 1 | 0 | **NO OWNER**  | Sims University 1 |

## Holder family ranking, after all levers (what is still held; the target list)

| # | holder family | hook | lots held | sole holder | owner | per world |
|--:|---|---|--:|--:|---|---|
| 1 | empty lot (nothing to cloud) | - | 39 | 39 | not a holder (nothing to load or unload) | Moonlight Falls 10, AppaloosaPlains 6, Starlight Shores 6, GPE8_Future 4, IslaParadiso 4, Bridgeport 4, SWE7UniversityTest 2, Egypt 2, Sunset Valley 1 |
| 2 | no venue type field in record v32 (verified: tail dump of 24 Sunset Valley community lots; the game marks 3, refuses 21) | - | 28 | 28 | lever 1 (venues, §43) needs a game-side type read; offline unknowable | Sunset Valley 28 |
| 3 | purchasable venue type (rule 14) | - | 3 | 3 | lever 1 (venues, §43) | IslaParadiso 3 |

## Never, even with all levers (70 lots) by reason family

| family | lots | per world | fix |
|---|--:|---|---|
| empty lot (no objects) | 39 | Moonlight Falls 10, AppaloosaPlains 6, Starlight Shores 6, GPE8_Future 4, IslaParadiso 4, Bridgeport 4, SWE7UniversityTest 2, Egypt 2, Sunset Valley 1 | not a holder: nothing to load or unload |
| untagged venue type (EA counts objects at world load) | 28 | Sunset Valley 28 | OPEN: the mark refuses (rule 20, seen live 12-06: lot 0x090800218A79BDF0 Sunset Valley); the EA object-count rule is mirrored in CloudedCore.CountedVenueType, so an exact mark-time fix looks possible [inferred], not built |
| resort / purchasable venue type kept by rule 14 | 3 | IslaParadiso 3 | OPEN: ResortManager reads resort objects hourly; no fix designed |

## Families with no owner yet (after all levers)


## Planned owners (not built)


## Rules and caveats

- Household lots of a player save are never cloudable by rule; the world files cannot show them, so they are absent here.
- Hook ids are mapped from the pin names (H7 = rabbit hole / role giver / urnstone / vehicle / houseboat, H6 = spawner, H8 = future-world and tomb markers, H3 = replay-list pin classes) [inferred].
- Lever 2 unit rule is offline: a dock and its houseboat lot are born only whole; pairs are capped by count, not decoded (scan tool shortcut).
- With a `--reader-proxy --desim` levers scan, born all levers = its proxy column (rabbit hole hold, proxied readers, de-sim stub) plus the lever 2 unit lift from the venue column.
