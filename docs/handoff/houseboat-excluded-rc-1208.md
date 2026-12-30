# Handoff: houseboats excluded from this RC (Rodney 12-08)

Decision: "For this rc, we don't cloud houseboats and ignore them from the count." Parked for the next RC (docs/370 §44). Branch `bugfix/houseboat-excluded-rc-1208` off `merge/clouded-cost-1208` 06b32dad2 (tools only, no game behaviour change).

## 1. The switch is NOT off in the -cost1208 builds [verified, docs/data/builds.json]
`Instantiator.kCloudedHouseboats` defaults to false in source, but the build tuning of every ts3fixes variant of the set has `"kCloudedHouseboats":true` (the 47 merge-set switches include it): `clouded-cost-1208`, `-1208g`, `-1208h` and each of their `-desimfar`, `-s2`, `-sliced`, `-pc`, `-tpq`, `-arrive` variants, plus `clouded-arrive-1208`, `r1f-batch3-1208`, `clouded-1208s1/s2(-pc)`, `n2-lot-journal-1208(-pc)`, `n1-clouded-index-1208`, `s2-scans-1208`, `clouded-tpgate-repro-1208-q`. Off already: `clouded-tpgate-repro-1208`, `clouding-gates-1208`, `flush-settle-perlot-1208`. The chain pins `ts3fixes.package.clouded-cost-1208h*`, so the running chain runs with houseboat clouding ON. No ini sets it (it is a ts3fixes tuning, not a ts3native.ini key).
To make the RC match the decision the next fold must: rebuild the ts3fixes variants with `kCloudedHouseboats` removed from `--on`, then repin, and drop the settings read-back `^ts3fixes: settings on: (.*, )?kCloudedHouseboats(, |$)` from `logRequire` (69 jobs in 20 -cost1208 queues require it ON: bp-treededupe-rerun1, bp-treedrop-ab-rerun2, bp-treewatch-rerun1, desimfar, fxjig-rerun1, hhplan, holdersr2 (4), integ-1205d4-rerun1 (17), integ-rivervue-rerun2, l1 (3), modplaced, n2-journal-smoke, ol-rerun1 (2), preload-ring, sliced-pagein (3), sliced-pagein-p2gc (4), spawngate-repro-rerun6, static-sample (10), tpgate-rerun2 (2), world-census-store (11)), or flip it to a forbid. `kCloudedRecloudUnits` (also required by nearly every job) is the re-cloud side of the units; leave it, it does nothing without houseboat units.

## 2. Counts (done in this branch)
- `tools/clouded-world-scan.ts`: houseboat lots (`World.IsHouseboatLot`), port lots (`kEP10_Port`, docked hull or empty) and docks (Houseboat / Gangway / MooringPost) become rows with reason `excluded: houseboat (next RC)` (`hbExcluded`, `excludeHb`), leave every world summary, KEEP/PROXY/HALVES/DISAGREE/uncovered-class count, and print one `EXCLUDED <world> | ... | lots N (houseboat lots, port lots, docks)` line. The CSV keeps the rows (reason column). `--houseboats` still lifts the exclusion (opt-in for the next RC).
- `tools/clouded-holders-matrix.ts`: drops excluded rows, prints one "excluded: houseboat (next RC)" line with per-world counts; the recipe no longer lists `--houseboats`. Run the base scan WITHOUT `--houseboats`.
- `tools/clouded-static-coverage.ts`: lever set no longer turns houseboats on; excluded lots leave the lot/paging counts, `EXCLUDED` line per world.
- Queue `requires` with an IP lot or born count that includes houseboat or port lots: none found in the -cost1208 queues (IP jobs ip-clouded-createdetect, ip-clouded-lever1c, spawner-ip-s21, ip-static-sample only require `[1-9]` patterns and roundtrip equal).
- In-game census lines (`mark blockers ... houseboat N`, `refused ... pins: Gangway,Houseboat`) are game output and unchanged; read them as excluded, not as holders.

## 3. Jobs that only test houseboats (do not edit the running chain)
All in `clouded-integ-1205d4-rerun1-1207-cost1208.json` (chain job list `clouded-integ-1205d4-rerun1-1207`):
- `ip-recloud-houseboat-laneb-rr1206-c1205d4r1` (IP, requires `recloud refused ... houseboat unit` 2x)
- `hb-unit-recloud-rr1206-c1205d4r1` (requires `recloud unit out unit=N houseboat=.. port=` and `hull detached`)
- `hb-unit-recloud-npc-rr1206-c1205d4r1` (same, NPC variant)
No `lever2` job and no `*-houseboat-*` job is in the other -cost1208 queues or in `probe-out/queue/chain-clouded-cost-1208.sh` (the chain only starts queue sets). `clouded-lever2-1205` is not in the set. The next fold drops these three jobs, or lets them run and ignores the result (their FAIL = excluded, not a miss).
IP jobs that still run but whose houseboat/port lots are excluded from any count read: `ip-clouded-createdetect`, `ip-clouded-lever1c`, `spawner-ip-s21-1206-c1205d4r1`, `ip-static-sample-1208`.
