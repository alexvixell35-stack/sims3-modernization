# Handoff: store-world holder census, 2026-12-05

Branch `feature/world-census-store-1205`. The commit holds docs, data and the queue; no code or build changed. Details are in docs/375; the ledger is docs/51 §668.

## State

- **Static census done:** 11 store worlds, 990 lots. Offline, 312 lots are born today and 903 with all levers. Ten gaps (docs/375 §3, G1-G10); 8 of them hit one or more worlds, and G6/G7 are scan-tool gaps shared with the EA worlds.
- **Live queue written but NOT ARMED:** `tools/harness/queues/world-census-store-1205.json`, 11 jobs, repros `clouded-store-census-*`, dry-run 11/11 OK. Reason: `docs/handoff/player-baseline-1205.md`, with its green smoke and chain names, did not exist at the end of this session.
- **To arm** once that handoff lists a green smoke (use its last chain as `--after`):
  `TS3_NIGHT=1 node tools/harness/chain.ts start player1205-storecensus --after player1205-clouded-b tools/harness/queues/world-census-store-1205.json`
  (`player1205-clouded-b` is the last chain the player-baseline handoff names, ETA ~22:00 PHT; it did not exist yet at 15:24 PHT, so check `chain.ts status player1205-clouded-b` first. Smoke `player1205-smoke` PASS 15:08 PHT.)
  (from the main checkout after the merge to master; before it, prefix the queue with `<repo>/.claude/worktrees/world-census-store-1205:`). Run time is ~5-7 h (11 game runs, 25-40 min each).
- **Before arming, check:**
  1. The player-baseline harness stages `ts3agent.package` and test content per job, and leaves Rodney's InstalledWorlds, Mods, Saves and settings untouched.
  2. `load_world {"file":"<Store World>.world"}` finds a world in InstalledWorlds. This is unproven; job 1 (Aurora Skies) tells.
  3. No `ts3native/lw/clouded/skip/<world>.txt` exists for the 11 worlds. Master `queue.ts` has no `clearUserDirs`, so a stale skip list turns game 1 into a born game.
- **Read the results with:** `node tools/harness/clouded-digest.ts probe-out/queue --prefix world-census-store-1205`. For each world, take the `mark blockers ... | sole blocker:` line and the `cloudedhooks: type=` lines, and fill the live column of docs/375 §2 plus the ledger rows I-668-1..6.

## Candidate fix lanes (docs/375 §4)

| lane | gap | what | size | owner hint |
|---|---|---|---|---|
| L1 | G2, G6 | `clouded-world-scan.ts`: read `DCCache/dcdb*.dbc` in `productClasses` (opt-in `--dccache <dir>`, or the default Documents path). Add `--world-dir` so InstalledWorlds work without the junction trick. Resolve OBJD-only products (G6). Self-check fixture. | 30-60 min | Sonnet, on integ (or after the merge round) |
| L2 | G1 | Store assemblies: decide per class (GalleryShop*, BabyDragon/DragonEgg, WoodFireOven, WishingWell, SaunaClassic, plus 16 more store DLLs found in DCCache): add the assembly names to `kCldGameplay`, with a hook verdict per class from its decompiled S3SA (`extract-assemblies.ts` already decrypts them). GalleryShop has a register and shopping-venue state, so its readers are probably like the reader proxy. Wait for the live census to show which types really bind to a store assembly. | 2-4 h static + 1 game run | Opus (RE) |
| L3 | G3 | `kHangout`: class it as purchasable or not from the first live mark line (`refused ... purchasable venue type` or not) and add it to `PURCHASABLE` / `NOT_PURCHASABLE`. | 10-20 min after the live census | Sonnet |
| L4 | G4 | Riverview (and Sunset Valley) record v32 venue type: a game-side type read for lever 1 (already a known family; Riverview adds 29 lots). | 1-2 h | existing lever 1 owner |
| L5 | G5 | Store timed state at page-in: dragon egg hatch and dragon growth, wishing-well fish stock, wood-fire oven. Add these to the `kCloudedCatchUp` list, or replay their elapsed time. Static read of the store DLLs first. | 1-3 h static + 1 run (Dragon Valley) | with the open catch-up lane (fish tanks, coops, feeders) |
| L6 | G7 | Offline `--reader-proxy` / `born all levers` must count hook `unknown` as held, so the matrix stops overstating. | 15-30 min | Sonnet |
| L7 | G10 | Roundtrip and census compare: tell "store content missing" (EA missing-content skip) apart from "differs", so a player without a store set never reads as our bug. | 1-2 h | after L2 |

Existing lanes that also cover the store worlds, with no new work:
- de-sim stub: 297 NPC homes.
- rabbit-hole skip / proxy: 146 lots.
- lever 1: 125 venues.
- kCloudedOwnables: BikeRack 29, Crib 15, Vehicle 13.
- urnstone skip: 21.
- tomb/shell no-owner family: Roaring Heights 1.

## Notes

- The scan tools used here live only on `gaps/clouded-integ-1205`. This branch commits the output CSV, not the tools. The scratch copy with the DCCache patch was not committed (see L1).
- World files were read in place, never copied or moved. No EA content is committed: the CSV holds lot ids, class names and counts only.
- Doc number 375 and ledger §668 were reserved through `tools/registry.ts`.
