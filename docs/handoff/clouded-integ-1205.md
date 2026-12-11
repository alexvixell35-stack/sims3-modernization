# Handoff: clouded integration branch (2026-12-05)

Branch `gaps/clouded-integ-1205` (worktree `.claude/worktrees/clouded-integ-1205`, game-copy junction made), base
`gaps/e-classifier-1205` (c19749078). Goal: all clouded-load branches in one build and one collect-all queue. Not merged to
master. Merges 1-9 and integration steps 10-17 done (see below); steps 17-21 below done; next: "Next" at the end.

## Merged so far (each merge commit compiles: `node tools/setup/build-fixes.ts` rc 0; native built from merge 6 on)

1. `gaps/f-desim-stub-1205` (bc8d42a55)
2. `gaps/lever1-venues-1205` (559a67848): world scan joins the hook classifier (gap E) and the venue columns; `CbVenueReplay`
   supersedes the old untagged recount; ledger rows I-660-69..74 kept.
3. `gaps/lever2-houseboat-1205` (92da36b5b): mark = `Decide(f, vacantOn, VnOn())` then `HbMember`; live scan = HbLive for a unit
   member, else UdLive; `HbMember` now passes `VnOn()`.
4. `gaps/lever3-worldtypes-1205` (178000b4b): its docs/51 ids clashed with gape3/desim ids and were renumbered
   (V-660-22..25 -> V-660-27..30, I-660-29..33 -> I-660-37..41) in docs/51, its docs/370 §45-§47 text, handoffs and PLAN.
5. `gaps/holders-epA-1205` (14077eada): BuffetTable/HorseJump moved from PIN to RP next to gape3's Potion/SculptingStation/
   SlidingBookcase; CbFinish runs `CbVenueRecount(lot, k.Flags)` (untagged) then `CbVenueReplay`; tomb B2 step after
   `CbReadKeyed`; CheckLiveMap keeps CbLotHook 2.
6. `gaps/holders-epB-1205` (a177e7f19): PIN list = union of the EP-A and EP-B moves to RP; BuffetTable.OnLoadFixup runs once
   (inside `CbReplayEpB`), HorseJump link kept; `kApiVersion` 16 (ApartmentUnit); live scan keeps HbLive and adds the
   apartment-unit UdLive lift; docs/370 §48 kept (no clash).
7. `gaps/holders-veh-1205` (e15d1db97): Vehicle/BikeRack/Crib leave PIN for veh's RP (lifted only with `kCloudedOwnables`);
   hook cache ctx gains the ownables bit; replay order HorseJump, `CbReplayEpB`, `CbOwnablesReplay`; docs/370 §50 kept;
   holders matrix csv/md taken from veh (regenerate in step 10).
8. `gaps/reader-proxy-1205` (cf9175601): adapted to §55: window shifts 9/16, record in bits 6-22, native `CL_PROXY_REC` dropped,
   managed `kFlagProxy` aliases `CloudedCore.kFlagProxy`, duplicate `kFlagKeeps` removed; §55 selftests cover the proxy masks
   (native mark keeps all proxy bits, managed kPx* == `kFlagProxyKinds`, EncodeWindow inside WStart/WEnd).
   `ClassifyHooks(…, aptUnit, community)` takes both 6th arguments; `kApiVersion` 18. This branch already carried all of
   `gaps/rh-roleskip-1205` (community-only role givers AND the per-object keep, `kCloudedKeepObjects` + native
   `[Clouded] KeepObjects`, default off); its docs/370 §46 clashed with lever 3b §46 and is now **§56** (headings and its
   refs in code, queues, repros, handoffs, PLAN, docs/68). Decide whether the keep stays (step 6 said not to take it).
   Fixed on the way: `clouded-world-scan.ts` used an undefined `extraPins` in the hook path since step 2.
9. `gaps/savesafe-1205` (b719f7bfb): never prune manifests (this line had no `ClPrune`; `CL_KEEP` removed). The reason ids
   `kSelectedNear`..`kPendingRoutes` (20-23) are from the re-cloud line, not savesafe, so `kUntaggedVenue` stays 20 and
   `kReasonCount` 21 here; renumber to 24/25 when re-cloud merges. §53 placed between §52 and §55; `sCbFreezeChecks` gate kept.

10. `gaps/elapsed-catchup-1205` (45a1ffb20): catch-up §54 kept (no clash), placed between §53 and §55; ledger V07..V11 no clash;
    `kCloudedCatchUp` off.
11. `gaps/create-detector-1205` (6358ab6ca, fix 3d9d73c22): `kApiVersion` 19 (both bumped); its `ClPrune` dropped (§53 S2), its
    `ClLedger` on `ClFileLine` + `ClSeenLine` taken; CbStep keeps freeze gate / RhTick / UdTick / sCbSaving and adds sCdOwn + CdStep;
    §49 placed between §48 and §50; its V-660-27, I-660-37/38 -> V-660-31, I-660-42/43. 3d9d73c22: census test brace lost in the merge.
12. `gaps/skip-nocreate-1205` (c168f3fc2): no reader-proxy bits used in its code (nothing to shift); §51 kept (between §50 and §52),
    its record-skip §52 -> **§57**, its §46 (keep) refs -> §56; ids V-660-25..34 -> 32..41, I-660-36..41 -> 44..49; `kCloudedRecordSkip`
    and `[Clouded] RecordSkip` off.
13. `gaps/holders-matrix-1205`, `gaps/scan-decode-1205`: already ancestors of this branch (merged earlier), nothing to merge.
14. 5af29ac67, d713223a5: cherry-picks (-x) of 5d6c7a4c3, 35711136b (rewind-smoke flakes, `bugfix/rewind-smoke-flake-1205`).
15. c333661a2: born-line part of e34add8a0 by hand (first-try page-in lag settles uncounted, `SettleWait` cap 60); its §43 -> **§58**,
    I-666-7 -> I-660-50; no re-cloud / desim parts.
16. 3859e5612: cherry-pick (-x) of 176524c81 (gaps/e-classifier: this save's manifest takes stair-only lots back, Sims out of the
    lot count); its §57 -> **§59**. 7b813a052 not taken.

Steps 10-16: after each commit `build-fixes` rc 0, native `build.cmd <scratch>` rc 0 with `clouded: PASS`, cloudedcensus (48/48
mutants), unloaddesim, cloudedhouseboats, cloudedworldtypes PASS. ts3agent (PatchHandlers names gained cloudedcreatedetect) not rebuilt.
Not merged (by instruction): `gaps/savesafe-a-1205`, `gaps/rh-live-1205`, `gaps/f2-recloud-desim-1205`.

Merges 6-9: after each commit `build-fixes` rc 0, native `build.cmd <scratch>` rc 0 with `clouded: PASS`, cloudedcensus
PASS (all mutants killed), unloaddesim, cloudedhouseboats, cloudedworldtypes PASS, world-scan self-check ok.

`agent-merge.cjs finish` does not apply (it needs the branch merged into master); run it per branch after the master merge.

## Steps 17-21 (2026-12-05, this round)

17. Layout (c5ee13ca9): docs/370 §55 table; flags bit 23 reserved for the re-cloud page row (`CL_PAGED` / `kFlagPaged`,
    names as on `gaps/clouded-identity-1205`), ext bit 31 reserved for the tomb-keys row (`CL_EXT_TOMBKEYS` /
    `CloudedCore.kExtTombKeys`, `gaps/lots-special-1205`); lever 3c cost now bits 8-30 (`kRowCostMax` 0x7FFFFF = 8,388,607
    Simoleons; a dearer lot gets no record and stays refused, EA's path); `RowCost` masks. Overlap selftests: native
    clouded-test.h + managed CloudedCensusTest (each word pairwise disjoint, covers 32 bits), cloudedworldtypes (cost read
    ignores bit 31). The ext word exists and is used (houseboat unit, lever 3c bits). `kApiVersion` 19 = census check 19.
18. Clean-ups (4771bcab2): EP-A holders §47 -> **§60** (§60.1, §60.2, "§60 B2/B3/B4"); docs/51 letter ids -> I-660-51..79
    (A01..A06 = 51..56, B01..B10 = 57..66, L2a/b = 67/68, V01..V11 = 69..79); reversed id ranges fixed; 16 U+FFFD in
    Fixes.cs -> §. Holder matrix + world scan regenerated (c3004c4d0).
19. Builds: `ts3fixes.clouded-integ-1205` (all 11 clouded switches on, RecordSkip off, read back from the tuning),
    `ts3agent.package.clouded-integ-1205` (cloudedcreatedetect in PatchHandlers), both in game-copy + builds.json (9ae60dbce).
    Native: see "Native build" below.
20. Matrix: docs/data/clouded-holders-matrix-integ-1205.md (born all levers 735 of 937; the tool now reads the reader-proxy
    column + lever 2 unit lift). Scan needs `--atlas C:/Users/<user>/IdeaProjects/boundless-atlas` from a worktree.
21. Queue `clouded-integ-1205.json` (3418553f8): 9 jobs, new repros clouded-integ-ap / -ss / -su. Dry-run: only
    "asi missing" until the native build is staged. SU: the `travel_home` wait copies OL's `world_type` Base check;
    look there first if SU hangs.

## Native build

Done: `native.clouded-integ-1205` (asi 940b55b8f8d1, 0.36.311-m1203m) built in a job gap, build.cmd selftest ok, in
game-copy + builds.json, `builds.ts check` OK. Queue dry-run clean (rc 0). selftest-all: 436 PASS, 1 FAIL (clouded-world-scan
calibration: a regenerated base scan agrees with the gape marks fixture on IP 99/103 < 0.97, so the committed
`clouded-world-scan-1205.csv` stays the earlier one; regenerate the fixture from a new mark run first), 3 TIMEOUT
(autonomy-tier2, cleanup, offload3-closure) pass alone.

## Follow-ups (2026-12-05, later)

- repro.ts: cherry-pick of 62eed720b (`untilUnlocked` for `set_speed`, from gaps/create-detector-1205). Queue dry-run clean.
- Scan decoders: key table version 2 (SWE7UniversityTest, 11 lots: count at 2, entries from 6) and the v35 stub lot record of Egypt (119 B, type
  21 bytes from the end [inferred, one lot]) now decode; self-checks added. Sunset Valley record v32 has NO venue sub field (tail dump of all 24
  community lots with an unknown venue; the game marks 3 and refuses 21): offline unknowable, the matrix row says so.
  Matrix regenerated with `--houseboats --lever3b --ownables --desim --apartments --reader-proxy`: born all levers 745 of 937.
- Calibration: the 4 lots under the 0.97 floor on Isla Paradiso were 2 residential homes (a household record names them, the game marked them
  anyway; same 2 + 2 on Sunset Valley since the first calibration, cause not found offline) and 2 community lots (540 / 121 objects) whose only
  pin is StereoCommunity, lifted since the EP-B replay (§48): the fixture was recorded before it. Not a decoder bug. `--calib-rules` scans with
  the EP-B statics still pinned; `clouded-world-scan-1205.csv` is now that scan: IP 101/103, SV 56/58, BP 80/80, floor unchanged.
- swap-stack table: CbSaveHook rows now `yes` (the hook body yields); docs/68 clouded hook list; docs/370 §61 switch list.

## Next (in order)

1. Calibration: record a new marks fixture from the integ run (EP-B on) and drop `--calib-rules`; find why 4 game-marked homes are NPC homes offline.
2. Left over from the clean-ups: swap-stack table recompute in docs/370 (the savesafe save hook DOES yield on a normal
   save: drop "no path to a yield" from its row); docs/68 hook list, proven-fixes and switch lists for the clouded switches
   (incl. `cloudedcreatedetect`, `[Clouded] RecordSkip`); decide whether the per-object keep (`kCloudedKeepObjects`, §56)
   stays.
3. Later merges, not in this round: `gaps/savesafe-a-1205`, `gaps/rh-live-1205`, `gaps/rh-household-1205`;
   `gaps/clouded-identity-1205` (includes the re-cloud line; its `CL_PAGED` / `kFlagPaged` take the reserved bit 23,
   reason ids `kSelectedNear`..`kPendingRoutes` -> 20-23 then `kUntaggedVenue` 24, `kReasonCount` 25);
   `gaps/lots-special-1205` (tomb-keys row -> ext bit 31 `kExtTombKeys`), `gaps/born-urn-1205`, `gaps/time-statue-1205`.
   Their docs/51 ids from I-660-51 up clash with 51..79 here: renumber at merge (80+).
4. Arm `clouded-integ-1205` only on Rodney's go (Bin state apex, ~10 h for 9 jobs incl. OL/SU travel).
5. `agent-merge.cjs finish` per merged branch after the master merge.
