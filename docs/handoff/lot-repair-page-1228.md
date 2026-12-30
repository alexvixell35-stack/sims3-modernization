# Handoff: lot repair from an older page (step 6a, 2026-12-28)

Branch `feature/lot-repair-page-1228` from 573ab5d52. WIP: native part only, NOT built, NOT tested.

## Done
- Native hunk of 5995ee896 applied; Mark op 20 is now 26. A load from an older page never clears the bad mark
  (`!p.swapGen` at ClBadProve), so the damaged page is never pruned. `TestClSource` came with the hunk.
- Reserved `fixes-9998` (counter: lots repaired; record of op 26). `kCounterSlots` still has to cover 9999.
- `native/ts3native/clouded.cpp.rej` (untracked, not committed): only the ClQuitImpl hunk, applied by hand. Ignore it.

## Coordinator change 2026-12-28
- No `.keep` entry point: a `.keep` holds only the .sims3, not page files. Another lane
  (`feature/lot-page-copy-1228`) adds a second page copy that native page-in tries before marking bad. This repair is
  the fallback after it. Keep the clouded.cpp part small so both merge.

## Older page after prune (read in code, ClPruneRun / ClPageKept)
A page stays if the live set or any born manifest names that lot + generation; manifests are never pruned; a bad-marked
lot keeps all pages. So an older page exists when the lot was re-clouded at least twice with a save after an earlier
re-cloud. First re-cloud only, or re-clouds never saved: no older page. Frequency in real saves not measured.

## Managed part (written 2026-12-28)
- `kCloudedLotRepair` (Instantiator, ON); `SgRepair*` in CloudedSaveGuard.cs, `RepairGate` / `RepairRetry` / texts in CloudedSaveGuardCore.cs;
  `SgRepairScan` in CbScanBody, `SgRepairSwitch` in CbPageIn (before the `int pre` line, a source shape check needs PageIn right after it).
- Only a current page native reads as damaged (op 26 ask 0 = -3) is passed over; unreadable or missing is not.
- Exemption is judged by `RkHouseholdLot` / `RkExemptSimOn` / null lot / held urns, in the scan and again before the switch.
- Counter 9998 = lots repaired. saveguard 438/438, sepsave 1001, 39 shape checks. Mutant lines added but not run (merger).
- Builds: EA 1.69 compile-only via `probe-out/build-ea2.cmd` (`/DTS3A_TABLE`), 1.67 via build.cmd (output in
  `native/ts3native/probe-out/n167`, log `probe-out/n167.log`). The `vswhere.exe is not recognized` line is harmless.

## Still to do
Native `selftest.exe --clouded` PASS. Full native selftest aborts in treedrop-test.h:166 (`TdCallers` stack walk, file not touched; rerun log `probe-out/st.log`), `node tools/selftest-all.ts`, ts3fixes package
build, docs/1074 design with pre-mortem and static review, docs/index.md, PLAN.md, fix-ledger.jsonl, builds.json rows,
repros above the sweep-* block, queues for Steam 1.67 and EA 1.69 (damage step: see `test/damaged-page-repro-1228`), push.

## Update 2026-12-28 09:11 (second agent, stopped at context limit)
- Merged fcc0bc3a8. Game jobs written: queues `lot-repair-page-1228-{steam167,ea169}.json`, repro `clouded-lot-repair-older-sv`
  (page_files steps from 18b832a16). NOT dry-run, NOT run. They name `game-copy/ts3native.{asi,ini}.lot-repair-page-1228[-ea169]`
  and `ts3fixes.package.lot-repair-page-1228[-ea169]`, none staged yet (ini: copy of damaged-page-repro-1228's).
- With `feature/lot-page-copy-1228` merged: the jobs set `Clouded.PageCopy=0` (no copy made or read), so the damaged newest
  page reaches `rc -4` and the older-page repair. Keep that key when repinning.
- `TUNING_XML` now has `kCloudedLotRepair` (build-fixes.ts refused without it). Package build not rerun.
- New mutants NOT run: run-mutants and the scope guard refuse lanes; merger runs them on
  `CloudedSaveGuard.cs` (household kept lot, older page judged, no older page said, readable page passed over),
  `CloudedSaveGuardCore.cs` (household lot repaired unasked) and the two in `clouded.cpp`. "Damaged page kept" is the
  native mutant "an older page clears the damaged mark".
- Native selftest (`probe-out/n167.log`, started 08:58) still running at 09:11 (pid 25380), no verdict yet.
- Still to do: that verdict, package builds (Steam, `TS3_REF_DIR=game-copy/assemblies-ea169` for EA), staging, builds.json
  rows, queue dry-runs, docs/1074 (pre-mortem, static review), index line, PLAN.md, fix-ledger.jsonl.

## Update 2026-12-28 09:20 (stopped at context limit)
- BLOCKER: the ts3fixes package does not compile (Steam and EA): `CloudedSaveGuard.cs(476)` CS0103 `Household` not in
  context. The saveguard test missed it because it stubs `Household` in namespace Ts3Fixes. Fix: resolve
  `Household.ActiveHousehold` to `Sims3.Gameplay.CAS.Household` without breaking that stub (e.g. `using Sims3.Gameplay.CAS;`
  plus an empty stub namespace in SaveGuardTest.cs), then rerun `node tools/selftest/saveguard/run.ts` and both builds
  (`probe-out/pkg-steam.log`, `pkg-ea.log`). Later errors may be hidden behind this one.
- Native full selftest: PASS (rc=0, `probe-out/n167-rerun.log`, same exe as the failed run). The one failure
  (`n167.log`, treedrop-test.h:166) did not repeat: intermittent; cause [inferred] stale stack values, `TdCallers` scans
  128 words above an 8-word fake stack. Not shown to be load.
- ASIs compiled, not staged or registered: `native/ts3native/probe-out/n167/ts3native.asi` (Steam),
  `probe-out/ea/ts3native-ea169.asi` (EA; `EA app 1.69.47` host string present, absent from the Steam one).
- Still to do: packages, staging, builds.json rows (`refs-resolve-check.ts` on the packages), queue dry-runs.
- Doc is docs/1074 (1062 was taken); design, index, PLAN, ledger committed in aa451d29c.

## Update 2026-12-28 09:43 (third agent)
- Packages compile (2106cd6b3). ASIs, packages and inis staged in `game-copy/` and registered (lineage `lot-repair-page`).
  refs-resolve-check 0 unresolved: Steam against `game-copy/assemblies`, EA DLL against `game-copy/assemblies-ea169`.
- Dry-runs of both queues: 8 ok, 0 warn, 0 fail.
- selftest-all started 09:42:58, stopped 09:43:22 on request (another lane's gate was running): no verdict, no output.
  It belongs to this lane's own gate row. Still to do: selftest-all, gate-check, mutants (merger), live runs.

## Update 2026-12-28 (rule review fixes; stopped at context cap)
- Done: older-page load skips records of objects live off the lot and drops their children's parent rows
  (clouded.cpp `ClBesideSkip` / `ClBesideVet`, `g_clElse`, `g_clOlderOk`), also with BesideSkip off (EA); notice only after
  op 26 says damaged; -21 and failed older loads are told; busy drops the switch; -25 accepted; 1062 renamed to 1074.
- saveguard 441/441 (the three `repair:` notice cases included).
- Native NOT verified: compile of `probe-out/st-c.cmd` linked (before the busy assert was added to clouded-test.h),
  `selftest.exe --clouded` gave no verdict in about 10 min and was stopped. Rerun `probe-out/st-c.cmd` (log st-c.log).
- Not done: game case in the queues (object moved to a Sim's inventory, repair, one copy), version and kCloudedLotRepair
  read-backs, builds.json `commit`, rebuild of ASI and packages, docs/1074 text on the skip.
- Residual: an object moved to another lot that is clouded or not loaded is not live, so it is still doubled later.
  Sims: pages are made only for lots with no Sim (docs/370 s.951); any record with a live saved id is skipped anyway.

## Update 2026-12-28 10:05 (native verification and review)
- `selftest.exe --clouded` PASS on a64b2b460 and with the changes below (compile plus run 73 s). The earlier missing
  verdict was no hang [inferred: machine load].
- Review of `ClBesideSkip` / `ClBesideVet` [verified by reading]: only the object made by this record's own create call is
  destroyed (`live != obj` is required; the destroyed id is read from `obj`); child rows into a skipped id are dropped at
  the context end. [inferred] destroying it before fix-up and bind changes nothing on the live object, household or money.
- New `ClElseSkip`: an older-page record named in the id line of a lot that is still save-load deferred is skipped too.
- Left: a re-cloud page lists no object ids (header has `objectCount` and `censusHash` only; the born `k` list holds
  born-cloud world records), so an object moved onto a re-clouded lot still loads twice. Missing: an id list per page
  (written at re-cloud from `ClLotObjectsInto`, read at an older-page load). Not built.
- Left: queue read-backs, builds.json `commit`, game case, docs/1074 text (both skips), docs/51 entry for the inference
  above, ASI/package rebuild and staging, selftest-all, gate-check, mutants (merger), push.

## Update 2026-12-28: object id list per page (moved onto a re-clouded lot)
- Sidecar `page.<lot>.<gen>.pkg.ids` beside the page (`ClIdsHdr` 32 bytes + u64 ids; lot, generation, page CRC, two
  CRCs; at most 8192). Written at re-cloud before the row, pruned with its page. Not in the save; older builds ignore it
  (their prune leaves the small file behind).
- Older-page load (`ClNewerBuild`): ids of other clouded lots whose page file was written later than the older page
  (last write time: generations are per lot and the sim clock goes back with an older save). Records found there are
  skipped through `ClElseSkip`. Earlier pages do not count (one summary log line). No list, damaged list or missing
  page: one log line names the lot, repair goes on.
- [inferred] cost at re-cloud, not measured: 734 ids = 5.9 KB, one small write (flush on the worker with Offload, else
  one synchronous flush, a few ms).
- [inferred] A file copy that does not keep write times breaks the order rule.
- `selftest.exe --clouded` PASS (`probe-out/st-c.cmd`). Two new mutant lines not run (merger).
- Merger, with `feature/lot-page-copy-1228`: the copy does not need its own id list (same bytes, same CRC). But the list,
  `.hdr` and write time are read from the primary page only: a lot whose primary is lost or damaged counts as unknown.
  If that lane adds a page delete or prune path, the `.ids` must go with the primary page, and `ClPruneRun` edits
  may conflict.
- Left: queue read-backs, builds.json `commit`, game case, docs/1074 text (both skips and the list), docs/51 entry,
  ASI/package rebuild and staging, selftest-all, gate-check, mutants, push.


## Update 2026-12-28 (game case, docs; stopped at context limit)
- Done: moved-to-inventory case in repro `clouded-lot-repair-older-sv` (guitar; lot count and `Inventory.Contains` after
  reload), `kCloudedLotRepair` read-back, queue lines for the skip and native version `0.36.376-lotrepair1228`, docs/1074,
  docs/51 (I-1074-1), PLAN, ledger, index. EA ini already equals the eacrash ini (sha 90e21027). FvcRoad d7e43c7a6 is
  already in HEAD (cherry-pick came out empty).
- Not built: second case (moved onto a re-clouded lot), no verified vacant second lot; selftest cover only.
- [inferred] unchecked in game: a guitar goes into an inventory by `Inventory.TryToAdd` (a refusal fails the job).
- Mutants: the two id-list lines of `clouded.cpp` run with a throwaway apply/`probe-out/st-c.cmd`/restore script. Verdict
  in the lane report; check `git diff -- native` is empty.
- Left: EA and Steam ASI + package rebuild (the registered ones are older than the id list and version bump), staging,
  builds.json rows with `commit`, queue pins, dry-run and test-audit, selftest-all, gate-check, push.
- Mutant run result: NO verdict for either line. "a list older than the older page counts" is INVALID (does not compile,
  C2220 at clouded.cpp:2298: the replacement leaves `t` unused; rewrite the `to` text). "the object list outlives its page"
  hit the script's 500 s timeout (rc=null), so it is not counted as killed. Source restored, `git status` clean.

## Update 2026-12-28 10:35 (mutants done; second review of a5870aea is FAIL; stopped at context cap)
- Both `clouded.cpp` mutants KILLED (compile + `--clouded`, 78 s and 83 s; the earlier timeout did not repeat,
  [inferred] machine load). Mutant 1 text rewritten so it compiles.
- DO NOT build, stage or pin before the findings below are fixed (coordinator). One commit each, each with an offline
  test and a mutant. None of them is fixed yet. Single selftests only, no push, no game run.

1. BLOCKER, `ClOlderPage` (clouded.cpp ~3198) and `ClNewerBuild`: any lower generation counts as older, so a page from
   another history (later save S2, or an abandoned unsaved session) can be picked and duplicates objects. Read in code
   [verified]: confirmed. Only pages the loaded save's history named or this session wrote may be used; else
   `CL_SRC_NONE` (player gets the existing `NoOlderNotice`, pages kept).
   Design (not written): the manifest alone names only the CURRENT generation, so without a new sidecar a repair works
   only in the session that wrote the newer page. Keep `g_clHist` (lot, gen, page crc): loaded from the manifest rows
   read in `ClOpenImpl` plus `born.<ticks>.hist` of that same manifest, appended where the page row is added (~2742),
   written beside the manifest at `ClManifestWrite` commit, cleared in `ClQuitImpl`. The crc matters: `ClNextGen` can
   reuse the number of a pruned page. `born.*.hist` is ignored by `ClNameTicks` and by the prune [verified].
   `TestClSource` (clouded-test.h:446-515) needs history entries.
2. `ClNewerBuild` (~2306): a missing or damaged id list only logs. Repair goes on; the notice must say some objects
   may appear twice. Needs a way to managed (op 26 is a free op, clouded.cpp ~3267; new ask value) and a text in
   `CloudedSaveGuardCore.RepairedNotice`.
3. (~3867, ~3889) Sold or destroyed objects come back; data-only objects (de-instantiated or travelling Sim inventory,
   contents of a fridge or chest on another re-clouded lot; family inventory to check) can appear twice. Cover those
   with a cheap id at repair time [not checked which; `ClLotObjectsInto` reads only the lot's object vector]. Rest:
   plain words in the notice and a known-limit list in docs/1074.
4. (~3887) Log line when the 1024 skip cap is reached.
5. `CloudedSaveGuard.cs:502` `SgRepairSwitch` returns unless `why == "repair"`; a houseboat unit (CloudedHouseboats.cs:403,
   `why + " (unit N)"`), a deferred page-in (CloudedBorn.cs:2922, `why + " (after flush)"`) or the -7 second page-in
   loads the damaged page and `SgRepairEnd` re-arms only on -4/-25 once, so check the retry per pass. Page-in call sites:
   CloudedBorn.cs:1677-1738. The clouding merge also edits this file: keep it small and name the lines in the report.
6. Both queues: `kCloudedLotRepair` read-back. The handoff says it was added (759cd5feb); neither queue's `logRequire`
   shows it, the repro may: check, add to the queues if the queue read-back is what is meant.

Then: rebuild EA 1.69 + Steam 1.67 ASI and package, stage, builds.json rows with `commit` + lineage, queue pins,
dry-run + test-audit (700 s limit each, background), gate row (selftest-all, gate-check, mutants by merger, push).
Guitar check (static): `buy_object` returns `id` as decimal (Util.cs:30) and `@obj:` parses that; `TryToAdd`/`Contains`
steps are guarded by a hollow `until`, so a refusal cannot pass; docs/668 shows a guitar made and added to a Sim
inventory [verified by reading]. NOT confirmed: which catalog product `"name": "guitar"` matches first (substring of
`CatalogName`, no other repro uses it); a non-instrument match would end as a visible FAIL, not a false PASS.

## Update 2026-12-28 (finding 1 fixed)
- Page history built (docs/1074 "Which older pages may be used"): `g_clHist`, `born.<ticks>.<crc>.hist`, filter in
  `ClOlderPage`. `ClNewerBuild` needed no change: it reads the loaded manifest's rows, and a history page is an ancestor.
- Tests in `TestClSource`; mutant "any lower generation counts as older".
- Findings 2 to 6 and the builds are still open. Registered builds predate this fix.
- `--clouded` PASS; history mutant KILLED (assert `older(0x100, 3, 3) == 1`), source restored.

## Update 2026-12-28 (findings 2 to 4 fixed; stopped at context cap)
- 2: `bc14753e8` (op 26 ask 4, `kRepairTwice`); both mutants killed. 3: `3d3857504` (notice words + docs/1074 limit; no
  ids cheaply at hand [inferred]). 4: the commit after it (`ClElseAdd`); mutant killed. `--clouded` PASS, saveguard 442.
- 5, not edited. Confirmed by reading: `SgRepairSwitch` needs `why == "repair"`, so "repair (unit N)" / "(after flush)"
  load the damaged page and the entry stays false, so the scan retries each pass. -7: `CbClearEnsure` calls
  `CloudedIc.PageIn` again (CloudedBorn.cs:1387) after the switch was taken. Design: drop `why`; in `SgRepairSwitch`
  (CloudedSaveGuard.cs:499-507) switch only if `sSgFromOlder` has the id or `sSgRepair[id] == false`, gate is Go and
  `Mark(26, ..., 0, 0, ...) == -3` (healthy houseboat members stay untouched); call it at CloudedBorn.cs:1736 and
  before :1387. `sSgFromOlder` is removed at the judge (CloudedSaveGuard.cs:818), no leak there.
- 6, not checked: `grep kCloudedLotRepair tools/harness/queues/*lot-repair*` (or the queue folder) and add the read-back.
- 7, not edited. Cause [inferred from code]: `ClOpenImpl` (clouded.cpp:3139) reads history only for an exact manifest;
  the return home uses the fallback one. Design: at a travel commit (`ClSaveInfo` travel=true) keep {home manifest dir,
  ticks T0, manifest crc} in statics that survive `ClQuitImpl`; at open, ticks < T0 forgets it; same dir, `use == T0`
  and same crc reads `born.T0.<crc>.hist`; a managed non-travel world load (CloudedBorn.cs:513, `!IsTravelling`)
  forgets it through a new op 26 ask. Another session: unchanged behaviour. Not certain in game: `IsTravelling` at that
  event. Vacation-world lots keep losing history (limit).
- `probe-out/mut.py <file> <old> <new> st|sg` applies a mutant, runs the check and restores.

## Update 2026-12-28 (findings 5 and 6 fixed; 7 designed, not edited; stopped at context cap)
- 5: 045b66a48. `SgRepairSwitch(id)` no longer looks at `why`; also called before the -7 second page-in in `CbClearEnsure`.
  saveguard 445/445 + 40 shape checks, three throwaway mutants killed. Clouding merge: CloudedSaveGuard.cs
  `SgRepairSwitch` (~499-510), CloudedBorn.cs one added line before `CbClearEnsure`'s `PageIn` (~1386) and the call at ~1737.
- 6: 464b5ff68. Both queues require `^ts3fixes: settings on: (.*, )?kCloudedLotRepair(, |$)` (format of UserDiag.cs:97; same as
  other queues; `DiagList` body not read). Not dry-run.

### Finding 7: IL facts [verified by reading, il-ea169 Sims3GameplaySystems.il]
- `IsTravelling` = `GameStates.sIsChangingWorlds`, not PersistableStatic.
- Set true: `TravelToVacationWorld` (~2972888), `ReturnFromVacationWorld` (~2973359), before `SwitchWorlds`.
- Set false: `ClearTravelStatics`, `SwitchWorlds` load-file failure path (~2973860), `PostTravelingFixUp` (~2977111),
  `OnArrivalAtVacationWorld` (~2977368). `InWorldState.Startup` reads it (import household), runs PostWorldInitializers,
  then `PostTravelingFixUp`. Main menu return clears too (~2972431).
- With the order already noted at CloudedBorn.cs ~508 (world-load event before Startup, docs/370 s.28): true at
  `CbWorldLoaded` on a trip or return load, false on a save load from the menu.

### Finding 7: design (native opens before the managed event, so carry only on an affirmative call)
- `ClManifestPrepare` keeps the crc of the manifest bytes; `ClSaveInfo(travel=true)` with `g_clPend == 1` records
  {`ClDir`, `g_clTicks`, crc} in a small table keyed by dir (8 entries; a vacation-world travel save must not replace the
  home entry). The table survives `ClQuitImpl`.
- `ClOpenImpl` stores its `use` ticks in a static; it reads no carried history itself.
- New op 26 ask 5 (`census` = travel), dispatched at clouded.cpp ~3356. travel=0: clear the table. travel=1: entry for this
  dir with `g_clTicks >= T0`, `use == T0` and same crc of `born.<use>.txt`: `ClHistRead(dir, use, bytes, len)`; ticks < T0:
  drop the entry. Log one line either way.
- Managed, in `CbWorldLoaded` after `RcWorldLoaded()` under `CbLive()`:
  `bool trip = GameStates.IsTravelling && !GameStates.IsNewGame; CloudedIc.Mark(26, 0, 0, 5, trip ? 1 : 0, 0, 0);`
  plus `DiagLine("cloudedborn: world load travelling=yes|no")` (the in-game proof).
- Test in `TestClSource` (clouded-test.h ~534, helper `save(ticks, gen)`); mutants: crc ignored, travel=0 keeps the table.
- Limits: a save loaded mid-vacation, or a restart, loses history (conservative).

## Update 2026-12-28 (finding 7 built; stopped at context cap)
- 7 done as designed (`ClTripSaved` / `ClTripLoaded`, op 26 ask 5, call after `CloudedIc.Open`). Game proof lines:
  `cloudedborn: world load travelling=yes|no` and `clouded: page history carried over the trip pages=N clock=...`
  (else `... not carried ...`). `--clouded` PASS, saveguard 445. Two new mutants KILLED (A needed the replacement
  manifest to have its own `.hist`). `probe-out/mut.py` needs a match that is not also in the mutant comment.
- The queues do not require either log line yet (no trip step in the repro).
- Item 3 checked: `DiagList` (UserDiag.cs) wraps between items only and repeats `settings on: `; no change.
- Not started: ASI + package builds (EA 1.69, Steam 1.67), staging, builds.json rows with `commit`, queue pins, FvcRoad
  d7e43c7a6 source compare, dry-run, test-audit. Version stays 0.36.376-lotrepair1228 (no registered build carries it).

## Update 2026-12-28 (builds, trip docs, trip queue; ready for third review)
- 0c9a6fa03: the package had not compiled since finding 7 (`Mark` uint argument). Fixed. No offline check compiles
  CloudedBorn.cs, so only a package build catches this.
- EA 1.69 + Steam 1.67 ASI and package rebuilt, staged, builds.json rows replaced (commit 0c9a6fa0, version
  0.36.376-lotrepair1228). refs-resolve-check 0 unresolved on EA; Steam run by default refs. inis unchanged.
  ASIs compiled alone (`probe-out/build-ea2.cmd`, `build-asi167.cmd`), not through build.cmd (no full native selftest).
- docs/1074 trip carry text, docs/51 I-1074-2.
- Both queues: second job `lot-repair-trip-*` (repro `clouded-lot-repair-trip-sv`). Dry-runs 11 + 13 ok, 0 warn, 0 fail.
  Not run in game. saveguard ok (40 shape checks) on the fixed source.
- Left: selftest-all, gate-check, mutants (merger), push, live runs.

## Update 2026-12-28 (third review fixes; stopped at context limit)
- All 4 findings confirmed by reading and fixed, one commit each: -7/-6 retried (scan keeps to the page-in backoff
  only for those); `IsTravelling` alone for the trip-history carry (`savedTravel` unchanged); no older-page switch while
  `sSaveBarrier`; an existing 0-byte current page reads as BAD.
- saveguard 449/449, 41 shape checks. Finding 2 is covered by a source shape check only (CloudedBorn.cs has no offline
  compile). 0-byte: assert added in clouded-test.h; selftest.exe compiles (`probe-out/st-cc.cmd`), NOT run.
- Still to do: run `probe-out/st-c.cmd`; rebuild EA and Steam (ASI and packages, both changed), stage, builds.json
  (branch, commit, lineage), repin and dry-run the queues, refs-resolve-check, docs/1074 text for the four changes
  and the static review, check the repro `clouded-lot-repair-older-sv` expectations against the no-switch-in-save rule.
- Possible follow-up, not changed: rc -4 on the older page right after the switch (file locked) is still final.

## Update 2026-12-28 12:25 (locked older page; stopped at context limit)
- 6dcd119d7: a locked or unreadable older page (switch or load) is retried on the page-in backoff, at most 6 times; a bad
  one is passed over. saveguard 453/453, 41 shape checks. New mutant lines not run (merger).
- `probe-out/st-c.cmd`: `selftest.exe --clouded` PASS. 0c3d8083b: docs/1074 (four review fixes, static review).
- Queue and repro expectations read against the no-switch-in-save rule (older repro; trip repro has the same steps):
  nothing to change. They already require the full-copy and "lots still out" lines and the repair line.
- ASIs recompiled from the fixed source, NOT staged or registered: `probe-out/s167/ts3native.asi`,
  `probe-out/ea/ts3native-ea169.asi`.
- Left: both ts3fixes packages (EA with `TS3_REF_DIR=game-copy/assemblies-ea169`, output `build/ea169/`), staging the four
  files under `game-copy/*.lot-repair-page-1228[-ea169]`, builds.json rows (commit, sha256, lineage `lot-repair-page`),
  refs-resolve-check on both, repin and dry-run both queues, PLAN.md / fix-ledger if the gate asks. Then selftest-all,
  gate-check, push, mutants (merger), live runs.

## Update 2026-12-28 (fourth review, 4 minors fixed; stopped at context cap before builds)
- cccac4591, eff0a76e4, 66b382c71, a5267620b. saveguard 461/461, sepsave 1001, 41 shape checks, `selftest.exe --clouded`
  PASS (`selftest-only.cmd out-1074`). New mutant lines not run (merger).
- LEFT: all four builds are stale (registered at 5a3a9c7a, before these fixes). ASIs: `probe-out/build-ea2.cmd` and
  `build-asi167.cmd` (outputs `probe-out/ea`, `probe-out/s167`). Packages: the ts3fixes build, EA with absolute
  `TS3_REF_DIR` (game-copy/assemblies-ea169) and `TS3_BUILD_DIR`. Then stage `game-copy/*.lot-repair-page-1228[-ea169]`,
  replace builds.json rows, refs-resolve-check both, builds self-check, check-docs-code, dry-run both queues. One build
  at a time (measuring runs active).

## Update 2026-12-28 (builds from 53a4a456)
- EA 1.69 + Steam 1.67 ASI and package rebuilt, staged, builds.json rows replaced (commit 53a4a456, version unchanged).
  refs-resolve-check 0 unresolved on both; dry-runs 11 + 13 ok per queue. Left: gate row, mutants (merger), live runs.
