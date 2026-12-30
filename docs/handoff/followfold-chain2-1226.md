# followfold chain 2 (2026-12-26)

Queues repinned to build set `follow-up-fold-1224` (built 55455d714c; `mods`/`native` differ from 955fc05bdd only in mutant comments). Steam, Apex + bridge. Branch `feature/followfold-chain2-1226`. Nothing here has run yet.

State: all 8 repinned queues pass `queue.ts --dry-run`; `test-audit.ts --at write` exit 0, no V/J lines (only P pending-ledger rows). `pet-recreate-dog-off` has an older PASS (`docs/data/results/2026-12-23-queue-pet-recreate-rerun4-1223.md`, build 834e79415e). It stays in: its repro line is unchanged, but the code it runs (`Instantiator.cs`, `PetStock.cs`, `DesimSave.cs`, `Fixes.cs`) changed beyond comments up to 955fc05bdd. No other older PASS was found for these job ids.

Minutes are estimates (queue `est` where present, else 8-15 min per job), not the timeouts.

## First chain followfold-owed-1226 (ended 21:39 PHT)

Job 1 FAIL; the other three queues exited 2 within minutes (probably did not run). Find the cause before arming chain 2: it could stop it too.

pet-recreate-rerun7-1224, household-leftovers-1224, save-pagein-first-1224, recloud-cancel-npc-1224. All four pin `follow-up-fold-1224`. Its STALE-PIN alert was only the `TS3_PROPAGATE=0` notice (acknowledged).

## Chain 2 (~95 min)

| Queue | Jobs | Min | Why a PASS is not hollow (required log lines) |
|---|---|---|---|
| recloud-boats-1224 | 3 | 45 | 2x `recloud unit out` / `hull ... detached`, `rebind ... id=same`, `census=equal` |
| recloud-scripttask-1222 | 1 | 12 | `recloud refused lot=... runs a script task` and `recloud out lot=` |
| lot-retry-refs-1224 | 1 | 10 | `retry-refs ... short, table kept`, `seeded objects=[1-9]`, `whole, table freed` |
| clouding-recskip-count-1224 | 1 | 10 | `recskip: player skipped=` above 0, 2x `recskip open rows ... skipped-bytes=` |
| clouding-recskip-gates-1224 | 1 | 10 | `recskip: gates reported=1`, `skipped-bytes=`; `gate ... block` forbidden |
| pet-recreate-1223 (dog-off only) | 1 | 8 | repro save_result / pet_state expectations; control arm of the rebuild switch |

Far-Sim fault (238b01c4c, pending on the Lenovo) judged not able to spoil these: no Sim counts in the checks, or household pet only (inferred from check lists, not from a run).

## After the far-Sim fix

NRaas Overwatch is in the live Mods folder and these jobs run with clouding + desim return on by default, so an NPC can be destroyed by NRaas (inferred; unclear counts as yes).

| Queue | Jobs | Min | Note |
|---|---|---|---|
| lostsim-census-smoke-1224 | 5 | 97 | counts lost / rebuilt NPC Sims |
| save-trip-hold-1222 | 1 | 20 | trip with clouded Sims' urns; ownerless urn case not staged |
| rc1219d2-fpidle-rerun1-1220 | 1 | 15 | not repinned |
| recloud-homes-1224 | 2 | 25 | not repinned |
| farsim-live act-packs, cars, yard (BP Steam) | 3 | 45 | not repinned |
| Lenovo: save-audit-1222 | 1 | 15 | |
| Lenovo: fsbempty-riders-1224 | 2 | 25 | |
| Lenovo: farsim-live bus, walk, yard (SV EA) | 3 | 45 | |

Left out: recloud-slice-savecomplete-1222 (timing, not asked), all other EA queues.

## Start chain 2 (not started)

From this worktree (Git Bash). `--after` makes it wait for the running chain.

```
TS3_PROPAGATE=0 TS3_NO_PUBLISH=1 node tools/harness/chain.ts start followfold-chain2-1226 --after followfold-owed-1226 \
  tools/harness/queues/lot-retry-refs-1224.json \
  tools/harness/queues/clouding-recskip-count-1224.json \
  tools/harness/queues/clouding-recskip-gates-1224.json \
  "tools/harness/queues/pet-recreate-1223.json?--only=pet-recreate-dog-off" \
  tools/harness/queues/recloud-scripttask-1222.json \
  tools/harness/queues/recloud-boats-1224.json
```

It raises the same `TS3_PROPAGATE=0` STALE-PIN notice; acknowledge it.

## Repin notes

- `"repin": false` removed from lot-retry-refs and both recskip queues; their lane commits are ancestors of 955fc05bdd.
- `pinReason` dropped (`--include-pinned`); recloud-boats edited by script (repin.ts cannot rewrite its format).
- recskip-gates version read-back `0.36.\d+-recskip` changed to `0.36.376-followfold1224b`.
- save-trip-hold: `edition` ea changed to steam.
- Chain 2 jobs use the shipped `ts3fixes.package.follow-up-fold-1224` (`kCloudedRecordSkip` on). `-ea169-arrive` has it off and is for the save-audit test queue only; `lostsim-census-smoke-1224` (not in chain 2) still pins it, check before arming it.
