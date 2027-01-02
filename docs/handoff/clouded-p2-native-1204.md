# Handoff: clouded load P2 native core, P3, Atlas handshake (2026-12-04)

Branch `feature/clouded-load-1204`, worktree `.claude/worktrees/clouded-load-1204`. Design: docs/370 (§3 architecture,
§4 saves, §8 decisions, §9 state). Managed half done (CloudedCore API 2, self-test `tools/selftest/cloudedcensus`).
Everything below is NOT built.

## Why it stopped

The Atlas reference (boundless-atlas origin/main 6b0f02f) is one native unit: `native/atlas/pagedlots.cpp` (918 lines)
includes `loadera.inl` (569) and `born.inl` (621). Born uses P1's `In()` page-in (world file opened read-only as the
page: key table group 0xF0B54D, lot vtable +0x24, transform fix-up 0xAB5130), `OpenPackage` / `ClosePackage`,
`ScriptCtx`, `FindLot`, `Root()` (ts3native\lw\), `GUARDED`, the probe's internal-call table, and the save gate. The
managed half is `mods/atlas/src/Born.cs` (462) + parts of `PagedLots.cs` (1337, Dist, Refusal). "One implementation,
never a copy" means moving this, not reimplementing it: ~2,100 native lines plus ~600 managed. That is one lane on its
own (estimate 4-6 h agent work, docs/370 §6), so it was not started half-way.

## Order for the next lane (each default OFF, self-test first)

1. **ts3native `[Clouded]` unit** (`native/ts3native/clouded.cpp` + `clouded-test.h`): move from Atlas, in this order,
   the pure parts with their self-checks first (`BornParseList`, `BornFormat` / `BornParse` manifest, `BornSwap`,
   `BornListHead`, ledger, prune), then the thunk on slot `0x0106528C` (EA `0x00C70320`) with the same refusal list
   (`kBornWhy`), then the world-file page-in (P1 `In` with the world file as page). Keys `[Clouded] Born=0`,
   `Verbose=0`. Internal calls registered the ts3native way (`mono_add_internal_call`, pattern
   `autshadow.cpp` / `AutShadow.cs` `[MethodImpl(InternalCall)]`), names `Ts3Fixes.CloudedNative::*`.
2. **ts3fixes `cloudedborn`** (`CloudedBorn.cs`): the born mark (skip list per world file, written with
   `CloudedCore.Decide(f, vacantLater)`), page-in requests, household / selected-Sim / unknown-scope page-in at once
   (Atlas Born.cs rules), vacant-home force-load on real estate, move-in and Edit Town (hook points to find:
   `RealEstateManager` buy/sell, `Household.MoveIn` / `MovingSituation`, Edit Town open), and the reload path with
   `CloudedCore.ReloadPlan` (refill from the current world file when size/time changed; never empty).
3. **Saves**: manifest sidecar `ts3native\lw\<save key>\<world key>\born.<clock>.txt` (Pre temp, Post commit, newest 5,
   ledger), save gate refuses a normal save while a page-in is in flight. Nothing in the .sims3.
4. **Export** `ts3native_clouded { Version, Abi=1, Enabled, RegisterPageSource, RegisterPolicy, PageIn }` (pattern
   `caps.h` `ts3native_caps`), and `CloudedApi.Register` managed entry.
5. **P3 hook**: loader A per-tick budget (`CloudedBudgetMs`) + decode-ahead worker from `loadera.inl`; nearest lot
   first via `CloudedCore.RectDist`.
6. **Atlas PR** (boundless-atlas, rebase onto main first; other agents active in Rd statics / gaps / shadow catch-up /
   straddling objects / self-check leaks): Atlas `oop.cpp:313-315` already `GetProcAddress`es `ts3native_caps`; add
   `ts3native_clouded` the same way. Export present, `Abi == 1`, `Enabled` set: `born.inl` stands down (does not write
   the slot; one log line). Export absent: today's behaviour unchanged (deletion only after the first Modernization
   release with the API, docs/370 §3). Managed: Atlas Born / PagedLots bind `Ts3Fixes.CloudedCore.kApiVersion >= 2`
   by reflection and call `Decide` / `RectDist` instead of their own copies; `LotFootprint.RectDist` forwards.
   Atlas self-tests must pass; commit author noreply, "Assisted with AI" only.
7. **Queue** `tools/harness/queues/clouded-p2-1204.json` (SV + BP, Bin state apex, BP 10 min, read-back
   `[Clouded] Born=1` + `kCloudedBorn`, `scriptErrorsMax 0`, household untouched): load with born on, must-load lots
   present (census lines), born lots fill in and verify (counts match), save mid-fill then reload (manifest read,
   counts match), vacant-home move-in forces a load (forced repro), world-file-changed refill: MANUAL unless the
   harness can swap a world file safely ([inferred] it cannot today: world files live in the EA install, no queue key swaps them).
