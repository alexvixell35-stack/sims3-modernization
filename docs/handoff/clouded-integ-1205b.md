# Clouded integration round b (2026-12-05)

Branch `gaps/clouded-integ-1205b` (worktree `.claude/worktrees/clouded-integ-1205b`), off `gaps/clouded-integ-1205` (head 1c130b6db).
Not merged into master. Pushed to remote `dev` only.

## What merged
In order: `gaps/clouded-identity-1205`, `gaps/savesafe-a-1205`, `bugfix/recloud-plantdef-1205`, `gaps/rh-live-1205`,
`gaps/maptag-c-1205` (parts 1-3, incl. f3a591fc7), `gaps/rh-household-1205`, `gaps/lots-special-1205`, `gaps/born-script-1205`
(contains `gaps/born-urn-1205`), `gaps/time-statue-1205`, `gaps/holders-r2-1205`; cherry-pick of 5238e8b29
(`bugfix/rewind-smoke-views-1205`, rewind selftest retry).

`agent-merge.cjs finish` ran after each merge: OK for all but **`gaps/rh-household-1205`**: its worktree holds untracked
`.tmp-rhhh-build.log`, `.tmp-rhhh-dry.log`, `.tmp-rhhh-st.log`, so the cleanup refused (exit 1). Not worked around: delete those
three logs (or keep them elsewhere) and rerun `node tools/agent-merge.cjs finish gaps/rh-household-1205`. Worktrees that a running
chain still references (`player1205-clouded-a/-b`) were kept by the cleanup.

## Conflicts resolved (all keep-both unless noted; compiled after each)
- `CloudedBorn.cs`: world-load / world-quit reset lines (UdReset, CbChestReset, ScReset, RhReset, RcWorldQuit, BuReset, BsReset),
  CbStep order (ScStep, RcStep, checks, MtSweep, RhTick, CdStep, CiGhostTick), harness ops of every lane, row ext word
  (`CwtRow | kExtAdvKeys` + holders-r2's shell ext). A stray mid-line CR from the merge was fixed in its own commit (LF again).
- `CloudedCore.cs`: duplicate lag/settle block dropped; integ's reserved `kExtTombKeys` replaced by lots-special's `kExtAdvKeys`
  (ext bit 31); holders-r2's `kExtPenthouse` (ext 8, only without kRowCwt); reason codes keep integ's order.
- `CloudedCensus.cs` hook ctx key; `CloudedBornUrn.cs` UrnDecide args (ghost + ud on); `CloudedProxy.cs` RhReset calls both.
- `native/ts3native/clouded.cpp`: S2 rule kept (manifests never pruned; R5 prune functions and their tests dropped, ClPrunePages
  kept); ClLayerRun + ClStamp/ClPageFile/ClPageInBody both; born-script line in ClPageInBody; manifest reads Rh + Keys; buffer size
  sums every record kind; one lost loop close restored; icall table de-duplicated (ListRow once, RhRec/Rng added);
  `ClReloadTakes(c, &flags, exact)`.
- `tools/clouded-world-scan.ts`: holders-r2's spawner flags renamed `SPW` (lots-special owns `SP`); args of both; LotRow classes.
- `tools/setup/build-fixes.ts`: duplicate tuning line dropped; `--name` honoured.
- `docs/51`: ledger renumbers: time statue I-660-51..53 -> 80..82, born-script I-660-73..75 -> 83..85, an older duplicate
  §42 block I-660-29..33 -> 86..90 (it collided with integ ids); no duplicate ids remain.
- `docs/370`: both sides kept, then a renumber pass: colliding merge sections are now §65-§76 (identity 65, re-cloud gap table 66,
  save-complete 67, rh-live 68, deferred queries 69, special lots 70, born cemeteries 71, time statues 72, rc1k FAIL 73,
  rh household 74, re-cloud on demand 75, rc1e FAIL 76); 74 duplicated lines removed; refs fixed in docs, ledger and comments
  (comments a selftest reads verbatim keep the old number: `CloudedIdentity.cs` "§58.8", `CloudedBorn.cs` "docs/370 §61").
- `repros.json` / `builds.json`: 3-way by id / name, no row conflicts.
- Rewind: the cherry-picked `rewind-selftest.inl` replaces integ's older 3-try worker-factory retry.

## Random-equal pins lifted (Rodney 12-05)
- **Tomb treasure:** new `kCloudedTombTreasure` (default off, needs kCloudedTombs; `kSpTreasure`): `SpecialHold` no longer holds
  `tomb treasure roll`; the page-in after this world's TravelComplete reruns EA's chest / treasure component / spawn point resets
  on that lot (docs/370 §70.7, I-660-91). Selftest cloudedcensus +2 checks, a mutation, 69/69 killed.
- **B1 (vacation ObjectSpawner)** and **lever 3c** spawner pins: already lifted by holders-r2 `kCloudedSpawners` /
  `kCloudedSpawnerCatchUp` (random-equal, docs/370 §63); nothing left to lift.
- lots-special's "treasure-roll tomb lots stay pinned" rule: gone with the switch on.

## Holders after the merge (offline, every lever)
`docs/data/clouded-holders-matrix-integ-1205b.md` (+ .csv), scan with `--atlas` and every lever flag incl. tombs, festivals,
future replays, spawners, small replays: 937 lots, 825 born, 112 held. **Without empty lots (39, not a holder): 73 held:**

| family | lots | note |
|---|--:|---|
| urnstone (IUrnstone) | 39 | kCloudedBornUrns (merged) decides per urn at the mark; the offline scan cannot model it, so this is an upper bound |
| no venue type in record v32 (Sunset Valley community) | 27 | needs a game-side type read |
| purchasable venue type (rule 14) | 3 | lever 1 (Isla Paradiso) |
| time portal | 2 | no owner (travel-return reader) |
| time statue (future world) | 1 | kCloudedTimeStatue (merged) handles it in game; not modelled offline |
| PublicRoomMarker | 1 | no owner (Bridgeport apartment) |

Of the 33 "tomb room / apartment shell (rule 15)" lots of the integ matrix: **25 are freed** (22 of them carry a treasure class,
i.e. were held by the treasure-roll pin until now; offline count from class lists, a TreasureComponent on another object class
is not visible offline); 8 stay held: 7 by an urnstone (China 1, Egypt 2, France 4), 1 Bridgeport apartment by PublicRoomMarker.

## Builds (set `clouded-integ-1205b`, commit 9ee7c588a)
Registered in docs/data/builds.json, staged in game-copy, `builds.ts check` OK for each:
- `native.clouded-integ-1205b`: `game-copy/ts3native.asi.clouded-integ-1205b`, sha256 20773a3d6bf8, `ts3native 0.36.312-c1205b` (`build.cmd out-c1205b`)
- `ts3fixes.clouded-integ-1205b`: `game-copy/ts3fixes.package.clouded-integ-1205b`, sha256 dd54689f3f1e, tuning a1ee0f384953; `--on` every
  kClouded* switch except RecordSkip and KeepObjects (so incl. kCloudedTombTreasure, kCloudedBornScriptState, kCloudedStableIds, kCloudedCensus)
- `ts3agent.package.clouded-integ-1205b`: `game-copy/ts3agent.package.clouded-integ-1205b`, sha256 7704ea35f400
- ini base `game-copy/ts3native.ini.clouded-integ-1205b` = the branch's `native/ts3native/ts3native.ini` (defaults as merged:
  [Clouded] Born=0 Verbose=0 RecordSkip=0 KeepScriptState=0); every job sets Born=1 ReserveIds=1 KeepScriptState=1.

## Selftests
Native: `build.cmd out-c1205b` **selftest ok** (asi sha unchanged, 20773a3d6bf8). **Not finished (agent stopped at its token budget):**
`node tools/selftest-all.ts` was still running (all PASS so far, incl. autonomy-tier2). Rerun before arming:
`node tools/selftest-all.ts` in the worktree. Finished during the
round: ts3fixes builds after every merge, cloudedcensus selftest (69/69 mutations), clouded-world-scan + holders-matrix self-checks.

**selftest-all (finished after the first handoff): 445 PASS, 3 FAIL.** Two are fixed: 'savecomplete` (its shape regex now allows
born-urn's BuSaveDetach line between ScStep and RcStep) and `interaction-sweep-report` (the born-script repros moved before
the 'sweep-*` block). **One is open, a real merge bug: `tools/selftest/rhlive` "role window kept".** Integ's reader-proxy row
layout puts the role window at flag bits 9-15 / 16-22 (`CloudedCore` kStartShift 9, kEndShift 16, CL_PAGED at 23); rh-live
moved it to 10-16 / 17-23 to free bit 9 for `kPxRhMap` (512). The merge kept integ's shifts, so `kPxRhMap` overlaps the window
start, and rh-live's 17-23 would hit CL_PAGED. It needs a layout decision (e.g. a coarser window or another bit for the map) plus a
native check. Until then **do not arm the queue**: the rhhh / maptag-b / integ jobs run with kCloudedRabbitHoleLive on.

**Fixed (2026-12-05, commit 78ccf4cd3):** no free bit in the flags word (0-8 low/kinds, 9-22 window, 23 CL_PAGED, 24-31 venue), and rh-live's
narrow map (24..31) also hit the venue type, its wide map (10..23) CL_PAGED. The map now lives only on rows without kPxRoleGiver,
in the window bits: 512 = map present, 10..22 = 13-bit career hash; role-giver rows carry no map (host every career, fail closed).
Window and paged layout unchanged, native unchanged (it stores bits 6-31 as is). rhlive selftest: non-overlap checks, 11/11
mutants. New build `ts3fixes.clouded-integ-1205b2` (sha 046db2838ba7, tuning a1ee0f384953 = same switches); the queue's 31
`fixesPackage` repinned to `game-copy/ts3fixes.package.clouded-integ-1205b2`, dry-run OK; selftest-all 448 PASS, 0 FAIL. The queue may be armed.

## Queue
`tools/harness/queues/clouded-integ-1205b.json`: 31 jobs, smoke first (`sv-smoke-c1205b`, stopQueueOnFail), then the 8 other
integ worlds, special (IP, Egypt tombs, festival), time statue (OL, OL save, BP), ids (SV, BP), maptag-b (SV, BP), holders-r2
(BP, OL, AP, Egypt), rhhh (SV, BP), born-urn (MF, SV), recloud rc1k (SV), born script (SV, SS, MF; new repros
`clouded-bornscript-*`). Every job: version read-back `^ts3native 0\.36\.312-c1205b `, every clouded switch read back (all on
except RecordSkip / KeepObjects), native `[Clouded] Born=1 ReserveIds=1 KeepScriptState=1` read back. Egypt jobs: the treasure pin
line is now forbidden; a `tomb treasure replay (missing|threw)` line is forbidden. Correctness only, no timing.
`queue.ts --dry-run`: OK (regexCases checked).

**Not armed** (the coordinator arms). Arm command, from the main checkout:

    TS3_NIGHT=1 node tools/harness/chain.ts start clouded-integ-1205b --after player1205-storecensus .claude/worktrees/clouded-integ-1205b:tools/harness/queues/clouded-integ-1205b.json

ETA: 31 jobs at ~10-15 min each, about 6-7 h after `player1205-storecensus` ends (start time + 7 h, in PHT).

## Open work (carried from docs/handoff/clouded-night-1205.md)
- rc1k root cause (`Plant.PlantDef` null after page-in although every name token resolved; plantdef sets it back by name).
- ProSports hold (rh-household): readers -> lend or page-in.
- Houseboat unit lots in re-cloud (native change to carry the unit data).
- Rabbit-hole lots in re-cloud: wire rh-live's refuse/detach into the re-cloud path (both are now on one branch).
- Catch-up after elapsed time: fish tanks, coops, feeders, registers, fishing spots.
- NRaas StoryProgression job finder guard.
- Time portal pin (travel-return arrival reads the portal before a page-in).
- 48 rare rabbit-hole query sites that still page in.
- Re-cloud per-frame recheck cost while waiting on a ghost or Sims (up to 60 s).
- Census lever ranking once census-1205c finishes.
- Urnstone offline model: teach `clouded-world-scan.ts` the per-urn rule of kCloudedBornUrns so the matrix stops counting 39 lots.
- Decisions for Rodney (unchanged): map tag null after 3 failed page-ins; born-script save rule; household home lot unload;
  save-complete cost.
- Branch hygiene: integ head 1c130b6db is a WIP commit that only adds `build-agent-integ/ts3agent.package.built` (a build output);
  drop it before integ goes to master.

## Triage of clouded-integ-1205 bp / ap / ss / su (2026-12-05, commit 8edf71123)
- **bp `hold` left 0: our bug, not the hold.** `hold` blocks background fill only (CloudedBorn.cs sCbHold); all 7 page-ins were
  must-loads (4 rabbit-hole proxies due at 8.00, near a household Sim, untagged venue, pinned). Only 7 lots were born because the
  mark wrote row flag 2 (vacant home) as `Decide(f, false) != kCloudable`, and with unloaddesim (DesimClear, §42) the residential
  rule lifts there too: no row got the flag, native refused every residential row (`born open ... set=7 thunk why [... 6 34, ...
  10 41]`, 48 listed). Fix: `CloudedCore.VacantRow` (vacantLater && Residential && !Occupied). New build
  `ts3fixes.clouded-integ-1205b3` (sha b412323f62f2, tuning a1ee0f384953 = same switches); the 6 `bp-*` jobs repinned.
  Open: occupied NPC homes are marked (§42) but native line `type == 0 && !CL_VACANT` still refuses them: a design call.
  Note: vacant rows page in at Play Flow (CbPageAll "play flow"), so `hold left [1-9]` on bp may still need a non-must row.
- **ap/ss/su round-trip diffs (objects off by 1-3, census equal):** every run has NRaas ErrorTrap ScriptErrors with
  `Destroyed Object Found` (doors, stairs, ClothingPileDry). Not proven per lot. A/B control job `ap-clouded-integ-nocc-c1205b`
  (same build as the ap job, content `no-cc-nraas`: Store repacks + NRaas_ErrorTrap/Overwatch moved out, manifest-first, moved
  back). Note: his CC (`ccmerged.package` and the flat Mods/Packages files) is not under the no-cc include paths, so no-cc
  moves only the 4 Store packages.
