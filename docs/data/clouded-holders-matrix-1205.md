# Clouded holder matrix, 2026-12-05

One row per lot in `clouded-holders-matrix-1205.csv`. Offline scan (`tools/clouded-world-scan.ts`, joined by `tools/clouded-holders-matrix.ts`) over the 14 installed worlds
(Riverview is not installed). **born today** = the hook classifier mark (gap E), no lever flags. **born with all levers** = `--houseboats` (lever 2) + `--world-types` (lever 3) + venue lift
(lever 1) + the de-sim stub (gap F) lifting the occupied-home rules + `--ownables` (kCloudedOwnables, docs/370 §50) + `--lever3b --desim --apartments --reader-proxy` + `--tombs --festivals` (docs/370 §59; adventure keys are not visible offline, §59.4/§59.5 upper bound). Pins that no lever touches still hold. [inferred] offline: pins come from class lists and the hook table, not from a game run;
the world files list NPC households only, so every occupied lot is an NPC home; household lots of a player save stay held by rule.

## Per-world totals

| world | lots | born today | born all levers | still held | NPC homes | held by pins |
|---|---:|---:|---:|---:|---:|---:|
| AppaloosaPlains | 69 | 17 | 31 | 38 | 23 | 7 |
| Bridgeport | 82 | 11 | 23 | 59 | 31 | 20 |
| China | 54 | 21 | 50 | 4 | 13 | 0 |
| Egypt | 51 | 12 | 31 | 20 | 16 | 0 |
| France | 60 | 30 | 49 | 11 | 16 | 0 |
| GPE8_Future | 31 | 0 | 10 | 21 | 7 | 0 |
| IslaParadiso | 119 | 40 | 73 | 46 | 27 | 0 |
| Moonlight Falls | 83 | 22 | 41 | 42 | 23 | 2 |
| Oasis Landing | 65 | 0 | 20 | 45 | 21 | 21 |
| SWE7UniversityTest | 19 | 0 | 3 | 16 | 0 | 0 |
| Sims University | 56 | 12 | 22 | 34 | 20 | 0 |
| Starlight Shores | 73 | 13 | 26 | 47 | 28 | 0 |
| Sunset Valley | 92 | 22 | 46 | 46 | 38 | 0 |
| Twinbrook | 83 | 21 | 40 | 43 | 30 | 2 |
| **total** | 937 | 221 | 465 | 472 | 293 | |

Born today counts only `yes`; `venue?` (venue purchasable flag unknown) lots are not counted as born.

## Holder family ranking, today (the mark names only the first failing rule per lot, so occupied homes hide their pins; a lot counts once per family it carries; "sole holder" = the only family on that lot, so lifting it frees the lot)

| # | holder family | hook | lots held | sole holder | owner | per world |
|--:|---|---|--:|--:|---|---|
| 1 | occupied NPC home (Sim on lot / LotHome / occupied) | - | 293 | 293 | de-sim stub (gap F, docs/370 §42) | Sunset Valley 38, Bridgeport 31, Twinbrook 30, Starlight Shores 28, IslaParadiso 27, AppaloosaPlains 23, Moonlight Falls 23, Oasis Landing 21, Sims University 20, Egypt 16, France 16, China 13, GPE8_Future 7 |
| 2 | rabbit hole | H7 | 82 | 69 | native per-object skip (planned) | Sunset Valley 14, Twinbrook 14, Starlight Shores 10, IslaParadiso 9, Bridgeport 9, AppaloosaPlains 9, Moonlight Falls 9, Sims University 8 |
| 3 | purchasable venue type (rule 14) | - | 82 | 82 | lever 1 (venues, §43) | Bridgeport 17, IslaParadiso 16, Moonlight Falls 11, Twinbrook 10, AppaloosaPlains 8, Starlight Shores 8, Sims University 5, Egypt 4, France 3 |
| 4 | future world (rule 12) | H8 | 68 | 68 | lever 3b (Oasis Landing, §45) | Oasis Landing 44, GPE8_Future 24 |
| 5 | tomb room / apartment shell (rule 15) | H8 | 29 | 29 | **NO OWNER**  | Egypt 11, China 7, France 5, Bridgeport 5, Starlight Shores 1 |
| 6 | empty lot (nothing to cloud) | - | 24 | 24 | not a holder (nothing to load or unload) | AppaloosaPlains 6, IslaParadiso 4, Bridgeport 4, Starlight Shores 4, Moonlight Falls 3, Sunset Valley 1, SWE7UniversityTest 1, Egypt 1 |
| 7 | venue purchasable flag unknown | - | 20 | 20 | lever 1 (venues, §43) once the type is classed | China 10, Sims University 3, Twinbrook 2, AppaloosaPlains 2, Moonlight Falls 2, France 1 |
| 8 | role giver (IRoleGiver) | H7 | 19 | 11 | native per-object skip (planned) | Starlight Shores 8, France 4, Sims University 4, Twinbrook 2, Moonlight Falls 1 |
| 9 | pin class BikeRack | H3 | 18 | 6 | kCloudedOwnables (docs/370 §50): replayed at page-in | Sunset Valley 4, Sims University 4, SWE7UniversityTest 3, Moonlight Falls 3, IslaParadiso 1, Bridgeport 1, AppaloosaPlains 1, Starlight Shores 1 |
| 10 | untagged venue type (kCommercialUndefined) | - | 18 | 18 | **NO OWNER** (lever 1 §43.4 leaves it: EA counts objects) | Moonlight Falls 6, SWE7UniversityTest 4, Bridgeport 4, Starlight Shores 2, China 1, Sims University 1 |
| 11 | gangway (dock) | H7 | 18 | 8 | lever 2 (houseboats, §44) | IslaParadiso 18 |
| 12 | vehicle | H3 | 14 | 11 | kCloudedOwnables (docs/370 §50): replayed at page-in | Moonlight Falls 5, Sims University 3, Twinbrook 2, Starlight Shores 2, IslaParadiso 1, AppaloosaPlains 1 |
| 13 | venue type not decoded in this record version | - | 13 | 13 | lever 1 (venues, §43) once the type is read | Sunset Valley 13 |
| 14 | object list not decoded (tool gap) | - | 11 | 11 | **NO OWNER** (scan tool gap) | SWE7UniversityTest 11 |
| 15 | houseboat hull | H7 | 10 | 0 | lever 2 (houseboats, §44) | IslaParadiso 10 |
| 16 | ObjectSpawner | H6 | 8 | 8 | **NO OWNER**  | Egypt 6, China 2 |
| 17 | urnstone (IUrnstone) | H7 | 6 | 3 | native per-object skip (planned) | Twinbrook 3, Sunset Valley 1, Bridgeport 1, AppaloosaPlains 1 |
| 18 | pin class Crib | H3 | 4 | 4 | kCloudedOwnables (docs/370 §50): replayed at page-in | Sunset Valley 2, France 1, AppaloosaPlains 1 |
| 19 | houseboat lot | H7 | 4 | 4 | lever 2 (houseboats, §44) | IslaParadiso 4 |
| 20 | pin class HorseJump | H3 | 2 | 1 | **NO OWNER**  | AppaloosaPlains 2 |
| 21 | pin class BuildableShell | H7 | 2 | 0 | native per-object keep (rh-roleskip; docs/370 §50: Lot.BuildableShells read world-wide) | Starlight Shores 1, Sims University 1 |
| 22 | lot type not decoded (tool gap) | - | 1 | 1 | **NO OWNER** (scan tool gap) | Egypt 1 |
| 23 | pin class Piano | H3 | 1 | 1 | **NO OWNER**  | Bridgeport 1 |
| 24 | pin class PublicRoomMarker | H3 | 1 | 0 | **NO OWNER**  | Sims University 1 |

## Holder family ranking, after all levers (what is still held; the target list)

| # | holder family | hook | lots held | sole holder | owner | per world |
|--:|---|---|--:|--:|---|---|
| 1 | vehicle of a resident household (read from other lots) | H7 | 155 | 120 | native per-object keep (rh-roleskip; docs/370 §50) | Starlight Shores 23, Oasis Landing 20, Twinbrook 20, Moonlight Falls 20, Sims University 20, Sunset Valley 17, AppaloosaPlains 17, IslaParadiso 9, Bridgeport 8, Egypt 1 |
| 2 | rabbit hole | H7 | 134 | 111 | native per-object skip (planned) | Bridgeport 19, GPE8_Future 16, Twinbrook 15, Sunset Valley 14, Oasis Landing 12, Starlight Shores 11, Moonlight Falls 11, IslaParadiso 10, AppaloosaPlains 10, Sims University 9, SWE7UniversityTest 4, China 1, Egypt 1, France 1 |
| 3 | role giver (IRoleGiver) | H7 | 63 | 25 | native per-object skip (planned) | Oasis Landing 22, Bridgeport 15, Starlight Shores 10, France 5, Sims University 5, Twinbrook 2, China 1, Egypt 1, IslaParadiso 1, Moonlight Falls 1 |
| 4 | urnstone (IUrnstone) | H7 | 39 | 12 | native per-object skip (planned) | Twinbrook 8, AppaloosaPlains 6, France 4, Moonlight Falls 4, Sunset Valley 3, Egypt 3, IslaParadiso 3, Bridgeport 3, China 2, GPE8_Future 1, Oasis Landing 1, Starlight Shores 1 |
| 5 | empty lot (nothing to cloud) | - | 37 | 37 | not a holder (nothing to load or unload) | Moonlight Falls 10, AppaloosaPlains 6, Starlight Shores 6, GPE8_Future 4, IslaParadiso 4, Bridgeport 4, Sunset Valley 1, SWE7UniversityTest 1, Egypt 1 |
| 6 | tomb room / apartment shell (rule 15) | H8 | 23 | 10 | **NO OWNER**  | Bridgeport 23 |
| 7 | ObjectSpawner | H6 | 20 | 17 | **NO OWNER**  | Egypt 15, France 3, China 2 |
| 8 | gangway (dock) | H7 | 18 | 8 | lever 2 (houseboats, §44) | IslaParadiso 18 |
| 9 | pin class Piano | H3 | 17 | 2 | **NO OWNER**  | Bridgeport 17 |
| 10 | pin class HoloGraphicPlantObject | H3 | 15 | 1 | **NO OWNER**  | Oasis Landing 15 |
| 11 | venue type not decoded in this record version | - | 14 | 14 | lever 1 (venues, §43) once the type is read | Sunset Valley 14 |
| 12 | pin class TubeElevator | H3 | 12 | 1 | **NO OWNER**  | Oasis Landing 12 |
| 13 | object list not decoded (tool gap) | - | 11 | 11 | **NO OWNER** (scan tool gap) | SWE7UniversityTest 11 |
| 14 | houseboat hull | H7 | 10 | 0 | lever 2 (houseboats, §44) | IslaParadiso 10 |
| 15 | pin class HorseJump | H3 | 6 | 2 | **NO OWNER**  | AppaloosaPlains 6 |
| 16 | purchasable venue type (rule 14) | - | 3 | 3 | lever 1 (venues, §43) | IslaParadiso 3 |
| 17 | class DigitalFishTank | ? | 3 | 0 | **NO OWNER**  | Bridgeport 3 |
| 18 | time portal | H8 | 2 | 1 | **NO OWNER**  | GPE8_Future 1, Oasis Landing 1 |
| 19 | class SculptingStation | ? | 2 | 2 | **NO OWNER**  | Twinbrook 2 |
| 20 | class SlidingBookcase | ? | 2 | 0 | **NO OWNER**  | Moonlight Falls 2 |
| 21 | lot type not decoded (tool gap) | - | 1 | 1 | **NO OWNER** (scan tool gap) | Egypt 1 |
| 22 | time statue (future worlds) | H8 | 1 | 1 | **NO OWNER**  | Oasis Landing 1 |
| 23 | pin class ClothingPedestal | H3 | 1 | 0 | **NO OWNER**  | Oasis Landing 1 |
| 24 | pin class PublicRoomMarker | H3 | 1 | 1 | **NO OWNER**  | Bridgeport 1 |
| 25 | class MinorPetBirdLarge | ? | 1 | 0 | **NO OWNER**  | AppaloosaPlains 1 |

## Families with no owner yet (after all levers)

- **tomb room / apartment shell (rule 15)** (H8): 23 lots, 10 sole
- **ObjectSpawner** (H6): 20 lots, 17 sole
- **pin class Piano** (H3): 17 lots, 2 sole
- **pin class HoloGraphicPlantObject** (H3): 15 lots, 1 sole
- **pin class TubeElevator** (H3): 12 lots, 1 sole
- **object list not decoded (tool gap)** (-): 11 lots, 11 sole (scan tool gap)
- **pin class HorseJump** (H3): 6 lots, 2 sole
- **class DigitalFishTank** (?): 3 lots, 0 sole
- **time portal** (H8): 2 lots, 1 sole
- **class SculptingStation** (?): 2 lots, 2 sole
- **class SlidingBookcase** (?): 2 lots, 0 sole
- **lot type not decoded (tool gap)** (-): 1 lots, 1 sole (scan tool gap)
- **time statue (future worlds)** (H8): 1 lots, 1 sole
- **pin class ClothingPedestal** (H3): 1 lots, 0 sole
- **pin class PublicRoomMarker** (H3): 1 lots, 1 sole
- **class MinorPetBirdLarge** (?): 1 lots, 0 sole

## Planned owners (not built)

- rabbit hole: 134 lots, 111 sole, native per-object skip (planned)
- urnstone (IUrnstone): 39 lots, 12 sole, native per-object skip (planned)
- role giver (IRoleGiver): 63 lots, 25 sole, native per-object skip (planned)

## Rules and caveats

- Household lots of a player save are never cloudable by rule; the world files cannot show them, so they are absent here.
- Hook ids are mapped from the pin names (H7 = rabbit hole / role giver / urnstone / vehicle / houseboat, H6 = spawner, H8 = future-world and tomb markers, H3 = replay-list pin classes) [inferred].
- Lever 2 unit rule is offline: a dock and its houseboat lot are born only whole; pairs are capped by count, not decoded (scan tool shortcut).
- The merge of lever 2 / lever 3 branches was too conflicted in code; only their scan-tool changes were ported (3-way) into this branch. Venue columns come from lever 1, the stub counts from gap F.
