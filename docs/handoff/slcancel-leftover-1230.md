# Handoff: slcancel-leftover-1230

Branch `bugfix/slcancel-leftover-1230`, worktree `C:\ts3wt\slcancel-leftover-1230`, base bb1c255654. Design: docs/384 §17.

## Open
1. DONE: native selftest green (`out-slc\ts3native.asi`, build.cmd); mutant without `ClSlReap` in `ClSlCancel` fails at clouded-sliced-test.h:303.
2. EA set (ts3fixes, agent, ts3native.asi from one build), builds.json row (branch, commit, lineage), PLAN.md, fix-ledger row.
3. Forced repro queue (not written): start a sliced page-in, quit to menu mid-slice, new load of the same world in the same process, page the lot in, require `leftovers .. destroyed=[1-9]` and `owned-elsewhere=0`, forbid `identity collisions=[1-9]`, all objects, save and reload. HOLLOW without `cancelled lot=.* why=quit slices=[1-9]`. Needs audit before any run.
4. selftest-all, gate-check, push: not allowed for this lane.

## Answers
- v0.3.7 has no sliced page-in (`clouded-sliced.inl` not in the tag): not affected. Release base bb1c255654 is.
- Other cancel reasons: only quit calls `ClSlCancel`; `ClSlDrop` (lot left the world tree, pending quit) had the same leftovers, fixed too. Faulted fiber still leaves them.
- References/save [inferred]: the lot's objects take fresh ids; managed `CiResPageIn` remaps only released references and held urns. Outside references by old id (inventory, ownership, Sim state) point at the hidden orphan, then at nothing after a restart if saved.

## State 2026-12-30, second agent (stopped at context cap)
Committed, NOT verified (no build result, no mutant, no dry run):
- `SlicedPageInCheck`: `quitwant:<n>` holds after n slices (plain `quitwant` = 1), `quitid` (decimal lot id), `quithex` (X16).
- clouded-sliced-test.h: `ClSlDrop` (lot gone) leftover asserts. Mutant still to run: remove `ClSlReap` in `ClSlDrop`. This replaces a second live job.
- precheck.ts need `quitMidSlice`.
- A native build (`build.cmd out-slc`, log `C:\ts3wt\_selftest-logs\slcancel-leftover-1230-build.log`) was running at commit time: check it.

## Review verdict: SAFE TO RUN. Do these BEFORE building the EA set
1. `ClSlReap` (clouded-sliced-ops.inl ~l.90): `__try` inside the loop, count faults in the `leftovers` line. Rerun native selftest and mutant.
2. Repro covers two quit moments: (a) mid-create, (b) the slice right after the script drain (`CL_SL_END`, clouded-sliced.inl:153). If (b) needs a trigger, make it test-only and inert in player settings.
3. Both require: destroyed = made (zero-record skips logged separately), owned-elsewhere=0, 0 faults, 0 collisions after loading the world again, no managed exception.
4. Check whether ts3fixes still reads remap pairs naming destroyed ids after a mid-session drop. Report; fix only if small and proven.
5. docs/51 lines: 0x935760 (1.67) has only two direct callers, 0xC7135D add and 0xC701C6 remove, so objects still in the loader have no owner [verified 1.67]; 0xD745A0 queues only ids known to the script host [verified 1.67]; quit right after the drain queues managed Dispose [inferred].

## Repro design (not written)
- Base: repros.json `quit-sliced-ip` (IP, hold fill, `quitwant:20` instead of `quitwant`; 1 slice may make 0 objects). New entry above the `sweep-*` block.
- Before the quit: `quithex` and `quitid` with `"keep": {"q": ""}` / `{"qd": ""}` (empty path keeps the whole answer).
- After quit and new load, `log_match` steps: `cancelled lot=0x{{q}} why=quit slices=[1-9]` and `leftovers lot=0x{{q}} made=[1-9]` (preNeed `quitMidSlice` = HOLLOW); `owned-elsewhere=0`; `destroyed=[1-9]`.
- Page in: `SlicedPageInCheck want:{{q}}`; require `born pagein-native lot=0x{{q}} rc=0 objects=\d+ vanilla=\d+ census=ok`; `identity collisions=[1-9]\d* .*page-in lot=0x{{q}}` must answer `^log_match: none$`.
- Pause, `lot_objects {lot: {{qd}}}` keep `n: "objects"`; `save_game Repro-slcancel-leftover` (name in no repro today); `load_save reload`; `want:{{q}}` again (REFUSED not clouded = loaded from the save); `lot_objects` must show `"objects":{{n}}`; repeat the collision check.
- Queue: copy shape from queues/quit-reload-join-1229-reload-ea-rerun3-1230.json; `gateBranch` this branch; iniBase game-copy/ts3native.ini.release-queues-1230-ea169 (main checkout); logRequire / logForbid; regexCases for every regex.
- Then: EA set (ts3fixes via tools/setup/build-fixes.ts, agent, asi), builds.json (tools/builds.ts), fix-ledger row, docs/384 §17 note, check-docs-code, test-audit, dry run.

## Note (same day, after 183a4cf4ce)
- `build.cmd out-slc` ended `selftest ok`, but someone else edited clouded-sliced{-ops.inl,.inl,-test.h} during the run (review items 1 and 2: per-object `__try`, `quitwant:drain` native hold bit). Those edits are uncommitted and not mine; the build result does not prove them. Rebuild.

## State 2026-12-30, third agent (stopped at context cap, ~115k)
Committed here, build result NOT read, mutants NOT run: `ClSlReap` per-object `__try` + counts, drain hold, selftest asserts, `quitwant:drain`.

To do, in order:
1. Read `C:\ts3wt\_selftest-logs\slcancel-leftover-1230-build.log` (`build.cmd out-slc` on these sources): want `selftest ok`, `built`.
2. Mutants, one at a time, each must fail the selftest, then restore: (i) remove `ClSlReap(L.ls.lot)` in `ClSlCancel`; (ii) the same in `ClSlDrop`. Rebuild clean.
3. Remap pairs (checked by reading, not fixed): after a drop, `CiLotIn` skips `CiResPageIn` (rc not in), so pairs stay in native `g_clRemapOld/New` until the next page-in's `CiResPageIn`, which remaps released refs and urns to the destroyed id. Needs an identity collision (expected 0) and no quit (check `CiReset` at CloudedIdentity.cs ~l.191 does not already drain). Proposed fix: save `g_clRemapN` in `ClSlBeginImpl`, restore it in `ClSlReap`, one selftest assert.
4. docs/51 lines (review item 5 above), docs/384 §17 (log lines below, `quitwant:drain`), check-docs-code.
5. EA set from one build (ts3fixes, agent, asi), builds.json (branch, commit, lineage), fix-ledger row. Player settings: game-copy/ts3native.ini.release-queues-1230-ea169.

### Repro interface (`Ts3Fixes.Fixes.SlicedPageInCheck`, harness only)
- Ops: `quitwant:<n>` (hold after n slices, mid-create), `quitwant:drain` (hold right after the script drain), `quithex`, `quitid`, `quitstate`. Without a `quitwant` call nothing is held and no flag bit is passed to native.
- Before quitting: (a) `quitstate` shows `ticks=<n> hold=1`; (b) log `sliced-pagein: holding after drain lot=0x<X16> slices=<n>`.
- Quit line (replaces the old `leftovers` line): `sliced-pagein: cancelled lot=0x<X16> why=quit slices=N made=N destroyed=N zero-record-skips=N owned-elsewhere=N faults=N when=mid-create|after-drain|before-create (fiber dropped: no post, no creates; freed N)`. Lot gone: `sliced-pagein: dropped lot=0x<X16> why=.. slices=N made=.. (same fields) (lot not touched)`.
- Require destroyed = made, owned-elsewhere=0, faults=0; HOLLOW on `made=0` or `when=before-create`, and (b) without `when=after-drain`.

## State 2026-12-30, fourth agent (replaces the open items above)
- Native selftest ok at 9806fb9ad9 (`build.cmd out-slc`). Mutants without `ClSlReap`: `ClSlCancel` fails clouded-sliced-test.h:305, `ClSlDrop` fails :333.
- EA set `slcancel-leftover-1230-ea169` (commit 9806fb9ad9, lineage `slcancel-leftover-1230`): `ts3native.asi.`, `ts3fixes.package.`, `ts3agent.package.` + set name, parked in the main checkout's game-copy, registered. Ini base: game-copy/ts3native.ini.release-queues-1230-ea169. Refs: game-copy/assemblies-ea169; asi: `cl /DTS3A_TABLE` as in .github/workflows/build.yml job native-ea169.
- Repro ops and log lines: "Repro interface" above (`Ts3Fixes.Fixes.SlicedPageInCheck`: `quitwant:<n>`, `quitwant:drain`, `quithex`, `quitid`, `quitstate`). Lines to require: `sliced-pagein: holding after drain lot=0x<X16> slices=<n>`, `sliced-pagein: cancelled lot=0x<X16> why=quit ... destroyed=N ... owned-elsewhere=0 faults=0 when=..`.
- Open: repro and queue (not written), audit, gate, push; remap pairs after a mid-session drop (docs/384 §17).

## State 2026-12-30, fifth agent (session closed early; repro and queue NOT written, nothing built or changed)
Plan, built on repros.json `quit-sliced-ip` (IslaParadiso.world, EA), new entry(ies) above `sweep-*`:
1. Test-only harness ops needed (rebuild ts3fixes of set slcancel-leftover-1230-ea169 and re-register):
   - `quitwant:<n|drain>@0x<lot>` (CloudedSliced.cs ~l.676): hold a chosen lot, not only the biggest venue.
   - `RtCounts` (CloudedRecloudTrigger.cs ~l.740-779) compares count and class histogram only. Add ids lost/new over the id:class lines, print each difference with loose=1 for cars, food, litter; require fixed lost=0 new=0.
2. Flow: game 1 (all lots load) `CloudedBornCheck recloud-auto:counts-snap:0x<lot>` right after picker_play (statics survive the quit [inferred]); main_menu; game 2 born-skipped, `recloud-instate` line must show clouded=1 (else report: a Sim or camera loaded it), quitwant, `quitstate` ticks>=20 hold=1 (job b: log_match `holding after drain lot=`); main_menu; game 3 `want:`, wait for clouded=0, loading=0, check=none at normal speed, counts-diff, collision line 0; save_game under a new name, load_save reload, `want:`, counts-diff, collisions again.
3. Log checks and HOLLOW rules: "Repro interface" above; precheck need `quitMidSlice` (made=0 or when=before-create).
4. Lots: primary IP library 0x08F30052956C2A90 (original fault; object and slice count not checked). Fallback 0xF59000345CBEAE40 (97 objects): residential, Bridgeport.world, so swap the world; `quitwant` today takes community lots only.
5. Old build: no control job, set clouding-final-prep2-1230-ea169 lacks `quitwant:<n>`/`drain`/`quithex`/`quitid`. By log pattern it would fail: old cancel line has no `destroyed=`.
6. Queue: tools/harness/queues/, shape of quit-reload-join-1229-reload-ea-rerun3-1230.json; gateBranch bugfix/slcancel-leftover-1230; iniBase game-copy/ts3native.ini.release-queues-1230-ea169; regexCases; then dry run, repro-wiring, test-audit --at gate, check-docs-code.

## State 2026-12-30, sixth agent (stopped at context cap; replaces the fifth agent's plan where they differ)
Written: the two harness ops and their selftest cases. NOT written: repros, queue. NOT done: compile of ts3fixes with these edits, new EA set (the registered set slcancel-leftover-1230-ea169 at 9806fb9ad9 lacks the ops), dry run, audit, gate, push.

Ops (reflect_call, test only; no new agent command, so no gameplay-preconditions row):
- `Ts3Fixes.Fixes.SlicedPageInCheck quitwant:<n|drain>@0x<lot>`: that lot, homes too. Answers `sliced-pagein: quitwant lot=0x<X16> objects=N` or `sliced-pagein: quitwant HOLLOW lot=0x<X16> not out|household scope or unknown|busy or backed off|no objects`.
- `Ts3Fixes.Fixes.CloudedBornCheck recloud-auto:ids-diff:0x<lot>`: compares by id with the last `recloud-auto:counts-snap:0x<lot>`. Answers `recloud-auto: ids lot=0x<X16> PASS|FAIL matched=a/b lost=N new=N loose=N` or `... HOLLOW <reason>`; each difference is a log line. Cars, food, litter, Sims, native-only objects are loose: printed, not judged.
- Offline proof of FAIL: RecloudTest.cs "id diff" cases (same classes, fresh ids must FAIL; the class compare calls that case equal). Native mutants without `ClSlReap` already fail (fourth agent).

Lot changed, with reason: `0x6C11001CC6D05A30`, Papyrus Memorial Library, Sunset Valley.world: normal community lot, 227 objects, 95-143 slices on EA set fix2l (repro clouded-sliced-nested-flush-sv, docs/51 l.9489). The Isla Paradiso library was never checked for object or slice count. It departs from the IP / SV split between EA and Steam tests.

Two repros above `sweep-*` in tools/harness/repros.json: `slcancel-leftover-mid-sv` (`quitwant:30@..`) and `slcancel-leftover-drain-sv` (`quitwant:drain@..`). Copy steps 0-11 of `clouded-sliced-nested-flush-sv`, then (LOT = the 16 hex digits):
1. Game 1, after picker_play: `counts-snap:0xLOT`, mustMatch `counts snap objects=[1-9]`, preNeed `targetLotIn`.
2. Game 2, after `hold`, Play, normal speed: soft `CloudedBornCheck recloud:0xLOT` (refused = already out), waitS 8; then quitwant, mustMatch `quitwant lot=0xLOT objects=[1-9]`, preNeed `targetLotClouded`.
3. Wait for `quitstate lot=0xLOT ticks=([3-9]\d|\d{3,}) hold=1$` (until with `hollow`); drain repro: log_match `holding after drain lot=0xLOT` instead. Then main_menu.
4. log_match `cancelled lot=0xLOT why=quit`: first mustMatch, preNeed `quitMidSlice`: `why=quit slices=[1-9]\d* (?!made=0 |.*when=before-create)` (an old build's line passes this one, so it reaches the FAIL below). Drain repro also needs `when=after-drain|\(fiber dropped`. Then, a plain mustMatch (FAIL): `made=([1-9]\d*) destroyed=\1 zero-record-skips=\d+ owned-elsewhere=0 faults=0 when=(mid-create|after-drain)`.
5. Game 3: load, `hold`, Play, normal speed, soft recloud, then `want:0xLOT`. log_match `cancelled lot=0xLOT [^]*identity collisions=\d+ .*page-in lot=0xLOT` (the order rules out an older page-in line): none = HOLLOW, mustMatch `identity collisions=0 `. That count is per page-in; never use the `session=` value.
6. `ids-diff:0xLOT`, until the answer is not `lot not loaded` (maxS 180, `hollow`); mustMatch ` PASS `; ` HOLLOW ` must end as hollow, not FAIL: use a first step with preNeed.
7. Mid repro only: save_game `{task:true,name:"Repro-slcancel-leftover-1230"}`, load_save `reload:true`, soft `want:`, steps 5 and 6 again. The name was in no repro and not in this machine's Saves; check the EA laptop too. A rerun needs a new name: nothing in the harness was found that refuses an existing one [search only].
[inferred] the snapshot survives the quit (ts3fixes statics); if not, ids-diff answers `HOLLOW no snapshot`.

Queue `tools/harness/queues/slcancel-leftover-1230-ea.json`: shape of quit-reload-join-1229-reload-ea-rerun3-1230.json; `save: "menu"`, `run: {repro}` as job ip-quit-sliced-1208w-ea169 (archive/ea-1208w-proof-1210.json); edition ea; iniBase game-copy/ts3native.ini.release-queues-1230-ea169, no feature switch off; logForbid `identity collisions=[1-9]\d* .*page-in lot=0xLOT`; scriptErrorsMax 0; regexCases for each regex.
Then: build the set from one commit (recipe used last time: `C:\ts3wt\_selftest-logs\slcancel-leftover-1230-ea.cmd`), register, dry run, repro-wiring, test-audit --at gate, check-docs-code, docs/384 §17 (check that pre-mortem and static review are there), PLAN.md, ledger.

## State 2026-12-30, seventh agent (stopped at context cap; replaces the sixth agent's open list)
Done:
- Both repros are in tools/harness/repros.json above `sweep-*`: `slcancel-leftover-mid-sv` (quit after 30 slices, then save as `Repro-slcancel-leftover-1230` and reload) and `slcancel-leftover-drain-sv` (quit after the script drain). Offline: `reproRegexErrors` none, repro-wiring-selftest ok (33 cases). Not run in game.
- Two changes to the plan. Game 1 asks for the lot and polls `counts-snap`, so a lot left out by an old mark is no failure. The drain repro has a control in game 2: a full page-in after a clean quit must keep the ids, else HOLLOW. Run the drain job first: without that control passing, a FAIL of `ids-diff` in the mid job may only mean that EA gives fresh ids.
- The mid repro has no second collision check after the save reload (the lot may load with the save, then no page-in line exists): the queue's `logForbid` covers it.
- Snapshot over the quit [read in code]: `sRtSnap*` are plain ts3fixes statics, written only by `RtCounts`, no reset at world quit. [measured, other statics] `sRcSaved` of the same class was read back after a save reload in the same process (docs/370 "recloud reload ... census=differs objects=4/22", l.4169). NOT proven: that `load_save reload` and `main_menu` + `load_world` treat the script domain alike. If they do not, `ids-diff` answers `HOLLOW no snapshot`.
- Ids over a save reload: one live line with `ids=same` (92/92, docs/370 l.9034), one with `ids=changed` on a lot that also lost objects (l.4169).
- ts3fixes compiles against EA 1.69 (0 unresolved refs). That package (`build/ts3fixes.package`) is NOT the set: build all three from one commit.
- Selftests: recloud 439 + 63 checks, the 253 older mutants caught before the last `ids-diff` edit; after it 5 new `ids-diff` mutants caught. recloudtrigger 109 shape checks, 252 mutants killed, 5 of them new (`ids-diff` guard, `quitwant`). The guards are pinned by source text only, not executed.

To do, in order:
1. EA set `slcancel-leftover2-1230-ea169` from one commit: ts3fixes with `TS3_REF_DIR=<main checkout>/game-copy/assemblies-ea169 node tools/setup/build-fixes.ts --tag slcancel-leftover2-1230-ea169`; asi with `C:\ts3wt\_selftest-logs\slcancel-leftover-1230-ea.cmd`; agent as for the first set. Park in the main checkout's game-copy, register (branch, commit, lineage `slcancel-leftover-1230`).
2. Queue `tools/harness/queues/slcancel-leftover-1230-ea.json`, drain job first. Copy the job shape of archive/sv-sliced-nested-flush-1210-ea.json: `save: "menu"`, `run: {repro}`, `clearUserDirs: ["ts3native/lw/clouded/skip"]`, `scriptErrorsMax: 0`. Its `ini` keys are old: iniBase game-copy/ts3native.ini.release-queues-1230-ea169, read which of them that ini already sets, add only the missing ones and explain each. logRequire: `^OK   clouded: sliced page-in SlicedPageIn=1 `. logForbid: `identity collisions=[1-9]\d* .*page-in lot=0x6C11001CC6D05A30`. regexCases for each regex, gateBranch this branch.
3. Save name: free on this machine. The EA laptop was not checked; a rerun needs a new name.
4. Dry run, preflight, test-audit --at gate, docs/384 §17 (pre-mortem and static review present?), docs/51 line for the snapshot claim, PLAN.md, fix-ledger, check-docs-code, `gate-check.ts --record-mutation`. No gameplay-preconditions row: the ops are `reflect_call`, not agent commands (check that test-audit agrees).

## State 2026-12-30, eighth agent (replaces the seventh agent's to-do)
- Set `slcancel-leftover2-1230-ea169` (commit c533e62b3f) built, parked, registered. Queue `tools/harness/queues/slcancel-leftover-1230-ea.json`: dry run exit 0, test-audit `--at write` exit 0. Repro waits now have progress guards (repro-wiring-selftest rerun).
- Save name `Repro-slcancel-leftover-1230`: not in this laptop's Saves. The harness does not refuse an existing name [search only]; a rerun needs a new one.
- Missing for the gate: selftest-all, gate-check (with `--record-mutation`), test-audit `--at gate`, push; live run.
