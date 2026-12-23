# 375. Store-world holder census (clouded load/unload, 2026-12-05)

Goal (Rodney, 12-05): every lot on every world can be clouded and uncloud. This doc checks the 11 EA store worlds Rodney installed on 12-05 (Aurora Skies, Barnacle Bay, Dragon Valley, Hidden Springs, Lucky Palms, Lunar Lakes, Midnight Hollow, Monte Vista, Riverview, Roaring Heights, Sunlit Tides) against what the clouded holder matrix (`docs/data/clouded-holders-matrix-1205.*` on `gaps/clouded-integ-1205`, docs/370 §43-§64) already covers. The question is "did we forget something".

Status: static only, nothing built. The live census queue `world-census-store-1205` is written and dry-run clean (11 jobs, 0 WARN), but it is NOT ARMED. It waits for the player-baseline harness smoke (`docs/handoff/player-baseline-1205.md` did not exist at the end of this session). Handoff: `docs/handoff/world-census-store-1205.md`. Ledger: docs/51 §668. Data: `docs/data/clouded-holders-store-1205.csv` (990 rows, one per lot).

## 1. Method

- **Scan:** `tools/clouded-world-scan.ts` and `tools/clouded-holders-matrix.ts`, both from `gaps/clouded-integ-1205` (head 1c130b6db, not on master), run read-only over the store `.world` files. The worlds stayed in `Documents/Electronic Arts/The Sims 3/InstalledWorlds`, untouched. The scan reads worlds only from `<game>/GameData/Shared/NonPackaged/Worlds`, so the run used a scratch "game" folder of junctions: the real `GameData/Shared/Packages` and `EPn/SPn` package folders, plus `Worlds` pointing at InstalledWorlds. EA worlds were left out of that folder. `--atlas ../boundless-atlas` is required: without it, every lot reads "occupancy unknown" and nothing is born.
- **Store products:** the scan resolves an object's script class from the OBJK resources in the game packages only. Store objects (Sims3Packs) live in `DCCache/dcdb*.dbc`, which are plain DBPF v2 files (header verified on all four files). A scratch copy of the scan added those four files to `productClasses`; the change is lane L1 below. Without them, 267 product ids stayed `?product <id>` and fell under hook `unknown`. With them, 238 resolve and 29 stay unknown.
- **Store script assemblies:** `extract-assemblies.ts` (`s3saImages`, `moduleName`) over the dbc files: 21 distinct store assemblies (23 S3SA resources).
- **Compared against:** the same scan over the 14 installed EA worlds (`ea-hooks.csv`), the holder families of the master matrix, and the live mark rules (`CloudedCensus.cs` `kCldGameplay`, `CloudedCore.cs` hook table).

Tags: [verified] = read in the file or code; [inferred] = from class lists and rules, needs the live census.

## 2. Per-world totals (all levers = venues + houseboats + world types + de-sim stub + ownables + apartments + reader proxy)

| world | lots | kinds (res / community / rabbit hole / empty) | born today | born all levers | still held (all levers) | NPC homes | new gaps (§3) |
|---|---:|---|---:|---:|---:|---:|---:|
| Aurora Skies | 85 | 53 / 20 / 11 / 1 | 33 | 83 | 2 (empty 1, urnstone 1) | 23 | 3 |
| Barnacle Bay | 98 | 56 / 19 / 16 / 7 | 22 | 84 | 14 (urnstone 7, empty 7) | 31 | 2 |
| Dragon Valley | 82 | 54 / 13 / 14 / 1 | 32 | 80 | 2 | 24 | 5 |
| Hidden Springs | 85 | 53 / 16 / 16 / 0 | 27 | 83 | 2 (urnstone 2) | 26 | 4 |
| Lucky Palms | 96 | 56 / 19 / 16 / 5 | 34 | 90 | 6 | 26 | 5 |
| Lunar Lakes | 87 | 48 / 21 / 16 / 2 | 33 | 84 | 3 | 26 | 3 |
| Midnight Hollow | 92 | 55 / 19 / 13 / 5 | 31 | 85 | 7 | 27 | 4 |
| Monte Vista | 85 | 52 / 16 / 12 / 5 | 26 | 79 | 6 | 28 | 5 |
| Riverview | 95 | 65 / 14 / 16 / 0 | 28 | 63 | 32 (record v32 venue 29, urnstone 3) | 33 | 4 |
| Roaring Heights | 97 | 57 / 19 / 16 / 5 | 25 | 90 | 7 (empty 5, shell 1, urnstone 1) | 28 | 4 |
| Sunlit Tides | 88 | 45 / 22 / 16 / 5 | 21 | 82 | 6 | 25 | 4 |
| **total** | **990** | | **312** | **903** | **87** | **297** | |

"Born all levers" is the offline count [inferred]. It is too high by the store-assembly lots of §3 G1, because the offline rules do not model the live "class of unknown scope" pin. "New gaps" counts the §3 gaps that hit the world, excluding the shared tool gaps G6/G7. Empty lots (36) are not holders.

## 3. Gaps against current coverage

| # | gap | worlds (lots) | why current code misses it | confidence |
|---|---|---|---|---|
| G1 | **Store-assembly classes pin the lot live.** `CloudedCensus.kCldGameplay` accepts only `Sims3GameplaySystems`, `Sims3GameplayObjects` and `Sims3StoreObjects`. Every object whose type comes from a store S3SA (`StoreObjectsGalleryShopBase.dll`, `StoreObjectsGalleryShopDoor.dll`, `StoreObjectsBabyDragon.dll`, `StoreObjectsWoodFireOven.dll`, `StoreObjectsWishingWell.dll`, `StoreObjectsSaunaClassic.dll`, ... 21 assemblies) hits "class of unknown scope", which holds the lot. | Midnight Hollow 5 (GalleryShop door/register/shelf/rug/pedestal, 176 objects); Dragon Valley 7 (`BabyDragon+DragonEgg`); Monte Vista 1 (WoodFireOven); Lucky Palms 1 (WishingWell); Sunlit Tides 1 (SaunaClassic) | Offline the GalleryShop types are hook `unknown` (not in the decompiled sources); BabyDragon / Sauna / WeddingCake exist in decompiled `Sims3StoreObjects` and in a store DLL of the same namespace, so offline calls them H4 and born. Which assembly the type binds to at run time is open. | assembly list [verified]; live pin [inferred] |
| G2 | **Store rabbit holes and objects hidden from the offline scan.** 238 store products resolve only through DCCache: 31 rabbit holes (Bookstore, CityHall, DaySpa, Diner, Grocery, Hospital, MilitaryBase, PoliceStation, School, ScienceLab, Stadium, Theatre, BusinessAndJournalism), 10 Mailboxes, street lights, trash cans, spiral stairs, doors, windows, 160+ Mimics. Without DCCache, the scan reports 82 fewer rabbit-hole lots (80 instead of 162) and 60 more born lots (372 instead of 312). | all 11 (rabbit-hole lots: Lunar Lakes 1->16, Sunlit Tides 1->16, Roaring Heights 2->16, Dragon Valley 5->14, Midnight Hollow 5->13, Monte Vista 5->12, Aurora Skies 5->11, Riverview 9->16, Barnacle Bay 15->16) | `productClasses` reads only `FullBuild*`/`DeltaBuild*` packages. The live mark sees the real class, so live coverage is right and only the offline matrix was wrong. | [verified] (scan with and without DCCache) |
| G3 | **Venue type `kHangout` not classed.** Neither `PURCHASABLE` nor `NOT_PURCHASABLE` lists it, so these lots stay "venue purchasable flag unknown". Lever 1 can't lift them until the type is classed. | Midnight Hollow 6, Hidden Springs 5, Sunlit Tides 3, Lucky Palms 2, Monte Vista 2, Roaring Heights 2 (20) | The 12-05 class sets came from SV/BP/IP marks only. | [verified] offline; class [inferred] until a mark line names it |
| G4 | **Riverview lot record v32 has no venue type** (as in Sunset Valley). 13 lots are held today; 29 stay held after all levers, the biggest store-world remainder. | Riverview 29 | Same as master matrix family #4 (venue type not decoded in record v32); lever 1 needs a game-side type read. | [verified] (record version) |
| G5 | **Dragon Valley dragon eggs carry a hatch timer.** `BabyDragon+DragonEgg` sits on 7 lots (Dragon Valley only). An egg's hatch and growth state is script state that runs while the lot is clouded, so it needs catch-up at page-in, like the open "catch-up after elapsed time" lane (fish tanks, coops, feeders). The WishingWell (fishing pond, Lucky Palms) and WoodFireOven (Monte Vista) have timed state too. | Dragon Valley 7, Lucky Palms 1, Monte Vista 1 | Not in the `kCloudedCatchUp` class list; store classes were never scanned. | [inferred] (class names and store DLL strings only) |
| G6 | **29 product ids still unresolved** (`b85`-`b89`, `e4c`, `c1f`, `3cb`-`3cf`, `99a`, `98d7cc`/`cd`, `98d93d`-`f`, `98af9d`, `f53bb`, `f5976`/`7`). 22 of them sit on 51 store lots under hook `unknown` ("pin until resolved"). Most (`b85`-`b89`, `e4c`, `c1f`, `98af9d`, `98d7cd`) are also unresolved on the EA worlds, so this is a shared tool gap: probably products with no OBJK `scriptClass` (OBJD-only build items) or ones from non-FullBuild packages. | 10 of 11 worlds | Shared scan gap. | [inferred] |
| G7 | **Offline proxy column ignores hook `unknown`.** `--reader-proxy` counts G1/G6 lots as born, so "born all levers" is too high by up to ~60 lots on these worlds (and by the 31 EA-world lots of the master matrix). | all | Scan rule, not game behaviour. | [verified] (scan code) |
| G8 | **New FishingSpawner variants** (`FishingSpawner1/2/3/4/11/14`, H4+H6 spawn-beside) and new gate/door/fence-gate classes (H2+H4 replayed). These are known families: spawners are random-equal in holders-r2, and gates/doors replay. Fishing spots are already on the catch-up list. | Riverview 5, Lunar Lakes 1, Dragon Valley 1, Aurora Skies 1, Hidden Springs 2 | Covered by existing families; listed so the live census confirms it. | [inferred] |
| G9 | **Roaring Heights holds a TombRoomMarker lot** (rule 15, no owner), on a world with no tomb EP content. | Roaring Heights 1 | Same family as master #7 (31 lots), no owner yet. | [verified] (class) |
| G10 | **Store content as a page-in dependency.** Clouded lots of store worlds page in objects whose products live in DCCache, not in the game packages. If the player removes store content between save and page-in, EA's missing-content skip runs at page-in, not at load. That matches vanilla, but the census compare then reads "differs". | all 11 | Not covered by the roundtrip rule (it assumes the world file is the only source). | [inferred] |

Checked and found no new gap (offline):
- Houseboats: none on store worlds (IP only).
- Apartments: none.
- Future-world types and time statue: none.
- NPC homes (297): the existing de-sim stub family.
- Urnstones (21 after levers): the existing native per-object skip lane.
- BikeRack, Crib, Vehicle: kCloudedOwnables.
- Purchasable venues: lever 1.
- Midnight Hollow vampires/zombies, Lunar Lakes aliens and Dragon Valley's Sims are household Sims of NPC homes, so they come under the de-sim stub. No world-specific script assembly ships with the world files; world-specific behaviour comes only from the store assemblies of G1.

Keying [verified in code, live check pending]:
- The native skip list is keyed by the `.world` file name (`ClListPath`/`ClKey`).
- The manifest directory is keyed by `GameUtils.GetCurrentWorld().ToString()` plus the game GUID. Store worlds have their own `WorldName` hash (`RiverView`, `DOT06`-`DOT15`, or a number for worlds missing from the enum), so they do not collide [inferred].
- The native skip runs only when the lot's source is a DBPF or PackedStream whose path ends in `.world`. Whether an InstalledWorlds path goes through the same stream classes as a game-folder world is checked by the live census (`clouded: born list` line).

## 4. Candidate lanes

See the handoff for sizes and order: L1 (DCCache in the scan, G2/G6), L2 (store assemblies in `kCldGameplay` plus a per-class hook verdict, G1), L3 (`kHangout` class, G3), L4 (Riverview v32 venue read, shared with SV, G4), L5 (store timed-state catch-up, G5), L6 (offline proxy honours hook `unknown`, G7), L7 (DCCache dependency in the roundtrip rule, G10).

## 5. Live census queue

`tools/harness/queues/world-census-store-1205.json` has 11 jobs, one per world, with repros `clouded-store-census-<as|bb|dv|hs|lp|ll|mh|mv|rv|rh|st>`. Each repro is a copy of `clouded-integ-ss` steps 0-11 and 18-20: new game 1 marks (the `mark blockers` line is the holder census), new game 2 is born, then the NPC move-in pick, fill to left 0, and roundtrip. The save/reload steps are dropped, because this is a census, not the save gate.

- **Build:** the integrated clouded build, pinned from game-copy: `ts3native.asi.clouded-integ-1205`, `ts3fixes.package.clouded-integ-1205`, `ts3agent.package.clouded-integ-1205`. Every clouded switch is on except RecordSkip. Bin state apex.
- **Dry-run:** master `queue.ts`, 11 of 11 OK, 46 checks each. Two WARN lines: the agent package is not in master's builds.json (it is registered on integ), and the save guard notes that `ApexTest-Town.sims3` is missing on the new player baseline.
- **No `clearUserDirs`:** master `queue.ts` does not know the key. A first visit to these worlds has no skip list. A rerun must first delete `ts3native/lw/clouded/skip/<world>.txt` for the 11 worlds, or run on the integ harness after the merge round.
- **Time:** about 25-40 min per world, 11 game runs, so ~5-7 h in total.
