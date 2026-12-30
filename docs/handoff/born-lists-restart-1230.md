# Born mark lists lost at a restart (bugfix/born-lists-restart-1230, base 7179e1350c)

State 2026-12-30: core edits made, NOT compiled, not tested, not built. Stopped at the agent's context cap.

## Claim (code read, not measured)
- `sCbMarkNoScript` (CloudedBorn.cs) is memory only, filled by the mark (CloudedBorn.cs ~809, CloudedHouseboats.cs ~368). `sCbEnsureBase` (re-cloud) is memory only and cleared at both world resets (~634, ~652).
- `CbWorldLoaded` never marks on a save load (`savedLoad = !GameStates.IsNewGame`, ~528); born rows come back from native's manifest.
- After a restart `CbEnsureBase` answers -1 (`via=none`); `EnsureState` reads that as 0, so a lot with any script-less object is `unbound` and held.
- Changed content: a paged-in lot's row is gone; a later re-cloud writes a new row from a new page-out count, so nothing stale.

## Designs
- A: count stored per row, beside the list. Done here in bits 23-30 of the row's existing `ext` word (skip list, manifests, page rows already carry it): value count+1, 0 = unknown, over 253 = unknown. No native or format change; older builds mask other bits.
- B: derive from the object's script class. No managed read of that found; needs native. Not taken.

## Done
EnsureBits / EnsureBaseOfExt (CloudedCore.cs); written at mark (born, houseboat) and after a re-cloud page-out (PagedExt, which the unit re-cloud now ORs instead of overwriting); read at page-in into `sCbEnsureList`; base order recloud, list, mark, none.

## Left
1. Check: `CbEnsureFromRow` is reached by every page-in path (unit, load-now, CloudedBorn.cs ~1492); `PagedExt` right after the page-out row exists (CloudedRecloud.cs ~2044); no other writer overwrites ext after it (grep PagedExt / MarkExt).
2. bornensure: BornEnsureTest cases (restart with marks, save load, second new game, ext 0 / ~0 = unknown, over 253, lost script still held); run.ts `need` at line 54 anchors `sl.FxSlots = fxSlots;...\n sCbEnsureBase[id]` and now FAILS (one line added between: update the regex); line 73 mutant text now has the list line between; add mutants for the encode, the list branch, the clear and each writer.
3. Build EA 1.69 + Steam ts3fixes, builds.json (lineage), fix-ledger, PLAN.md, docs/51, design doc (pre-mortem, static review), index line.
4. Queue tools/harness/queues/born-lists-restart-1230-ea.json with control arm (see the task brief), dry-run, test-audit base 7179e1350c.

## Not covered
- Rows written by older builds stay unknown (held as before) until re-marked or re-clouded.
- Save-load deferred rows: native zeroes `ext` (clouded.cpp:2088) and staged rows write 0 (~4798); those lots still fall back to memory / none. Needs a native change.

## STOP 2026-12-30: ext bits 23-30 are NOT free [verified, code read]
**Do not build, fold or queue 6b06ac4341.** Its code is left in place unchanged; it was never compiled.

Bits 23-30 are bits 15-22 of the lever 3c pick cost on future-world rows (`kRowCwt` set):
- Layout: `native/ts3native/clouded.cpp:135-142` (`CL_EXT_COST = 0x7FFFFF00`, bits 8-30), disjointness test `clouded-test.h:2320`; managed `CloudedWorldTypesCore.cs:63`.
- Writer: `CloudedWorldTypesCore.cs:68` (`cost << 8`), from `CloudedWorldTypes.cs:264-270` with `cost = lot.Cost` (:254). A cost of 32768 or more sets bit 23 or higher.
- Reader: `CloudedWorldTypesCore.cs:71` `RowCost`, served to EA's pick at `CloudedWorldTypes.cs:441`.

So the WIP (a) ORs the count into the cost at `CloudedBorn.cs:796`, `CloudedHouseboats.cs:365`, `CloudedRecloud.cs:2044` (wrong lot cost), and (b) reads cost bits as a count at `CloudedBorn.cs` `CbEnsureFromRow`, which can LOOSEN the ensure gate.
The whole word is otherwise used too: 0-3 unit, 4-7 lever 3c, 8-30 cost, 31 adventure keys. The flags word has no free bit either (bit 23 is `CL_PAGED`).

Other ext users (none reads 23-30 except `RowCost`): `CloudedHouseboatsCore.cs:13` (unit), `CloudedCore.cs:235` (bit 31), `:299-300` (penthouse bit 8), `CloudedTimeStatueCore.cs:24-25` (bits 5, 8-12). Native copies or prints the whole word (`clouded.cpp:320, 349, 1616, 3963, 3973, 4004, 4014, 4178, 4190`) and zeroes it at `:2088` (save-load deferred) and `:4798` (staged).

### Options (needs a decision; none started)
1. Same word, bits 23-30 only on rows WITHOUT `kRowCwt`: write and read nothing when `ext & 0x10`. No native or file-format change for this; future-world rows with the lever stay unknown (held as today). No reader uses 23-30 on such rows; older builds left 0 there = unknown. Recommended.
2. A new manifest/skip-list column: covers every row, but changes the file format and needs native work.

### Native deferred lots (question 2), not changed
`:2088` and `:4798` would have to keep the count bits instead of writing 0 (under option 1: keep them only when `kRowCwt` is clear). Whether the deferred row's source still holds them, and the file-format effect, were not checked.

## Fixed 2026-12-30 (supersedes the STOP above; option 1 built)
- `CloudedCore.EnsurePack` / `EnsureRead` guard `kRowCwt` at the born, houseboat and re-cloud writers and the page-in reader. Cost writes (`CwtRow`) build the word from scratch at the mark, before the pack, so a count never lands on a cost row.
- Native: deferred (save load) and carried rows keep bits 23-30 of a row without `CL_EXT_CWT` (`ClExtDeferred`), with a selftest.
- [verified] EA 1.69 ts3fixes and ts3native compile; native selftest passed on the second run (first: `p5b-test.h:471 adm2 < adm1` under load). bornensure 34/34 mutants, bornreview, cloudedworldtypes, cloudedhouseboats, recloud and farsimshells green.
- [verified, code read] Unknown because of `kRowCwt`: born-marked lots of the Into the Future world only (`kCloudedWorldTypes` ships on), until re-clouded (the page row starts at ext 0). No lot count measured.
- Left: native `// mutant:` lines not run; Steam build, builds.json, fix-ledger, PLAN, docs/51, design doc, queue, test-audit, selftest-all, gate.

## 2026-12-30 (later): save-load fix after the rule review of ed09610912, WIP
**The "Fixed" section above was wrong about save-load lots:** staged rows were memset and written with `ext` 0, so a lot deferred at a save load never kept the count (`ClExtDeferred` only preserved 0).

Done, NOT compiled, NOT tested:
- `clouded.cpp` DeferStage op 6 sets `ext` (through `ClExtDeferred`) on the row just staged; `CloudedSaveLoad.cs` `CslStageEnsure` passes `EnsurePack(0, n)` with n counted by the gate's own rule (`CbLotIds` + `CbEnsureNoScript`, not `st.NoScript.Count`); a held lot (`sCbEnsureHeld`) stays unknown.
- `CloudedRecloud.cs` PagedExt / Expect after the page-out row have their own try.

Open:
- Replace the injected-ext tests (`clouded-test.h` ~3697, BornEnsureTest.cs "deferred row's kept count") with stage, format, load; prove it fails on ed09610912. Add a case that fails when `clouded.cpp` ~2090 is back to `d.ext = 0`. Add mutants for op 6 and `CslStageEnsure`.
- Run bornensure, bornreview, native selftest, mutants; compile EA 1.69 and Steam.
- Skip-list reuse in a new game with other mods/packs (stored count higher than the real one): NOT checked. Find the existing skip-list match; if it ignores the mod/pack set, the smallest guard is to store a pack+package digest with the list and read the count as unknown on mismatch (report, no large change now).
- Mark path (born, houseboat) still packs `st.NoScript.Count`, which is not the gate's list: verify they count the same.
- Queue has no save-load deferred job yet. Add, per arm: load a save, save again (stages deferred rows), quit; new process loads it, pages the deferred lot in, reads `sCbEnsureList`, re-clouds it.
- Queue `tools/harness/queues/born-lists-restart-1230-ea.json` (commits after ed09610912) pins fix packages not built yet; asi version string stays 0.36.379-clrel1228. Dry run: control jobs 0 FAIL, fix jobs fail only on the missing pins. Minutes (estimate): 12, 10, 12, 10.
- Then: packages + builds.json (pinReason keeps pins; there is no `keepPin` job key), fix-ledger, PLAN, docs/51, design doc, index line, dry-run, test-audit base 7179e1350c, push.

## 2026-12-30 (compile + test agent; stopped at context cap)
- Found and fixed [verified, code read]: `ClDeferFormat` wrote no `ext` column, so the save-load count never reached the defer file. Now column 6. Admit step moved into `ClDeferAdmit` so a selftest covers stage, format, parse, admit (`clouded-test.h`, 4 `// mutant:` lines, not run; not proven on ed09610912).
- Check A: born / houseboat marks counted `NoScript.Count`, which keeps queued start-ups (`GetProxyPreInit`) that the gate excludes. Now `CbLotState.Gate` (the gate's rule), CloudedBorn.cs CbState + writers. Guarded by a run.ts wiring check only. The session-only `mark` list base (`CbEnsureBase`) still uses `NoScript.Count` (not changed).
- Op 6 contract [verified, code read]: older asi falls to `op != 1 && op != 4` = -3, nothing written; older package never calls it, staged ext stays 0 = unknown.
- Test results: see the commit body / agent report.
- Open: check B (skip-list reuse with other mods/packs, not looked at); replace the injected-ext BornEnsureTest case (~168); test "held lot stays unknown" and "PagedExt throw leaves no row beside a loaded lot"; run all mutants incl. the three older ClExtDeferred lines; Steam build.

## Known limit (decided 2026-12-30, no guard built)
The stored script-less count is reused in later sessions without comparing mods or packs. If the old count is higher than the real one for the new content, a truly lost script can stay hidden and EA's step can then make a second mailbox or trash can. A digest guard is not built: it would make the counts unknown, and hold lots, after every package change, which is far more common. Verified by code read, not measured.

## 2026-12-30 (finish agent)
- The session-only `mark` base now uses the gate's count (`sCbMarkGate`, set by the born and houseboat marks), like the stored count; `sCbMarkNoScript` keeps the keys for the diff.
- The re-cloud's store moved into `CbEnsureStore` (same try, same order) so bornensure runs it; the injected-ext case now goes through `CslStageEnsure`; added: held lot stays unknown, PagedExt throw.
- Native (selftest-only.cmd, one line at a time): HEAD green; `clouded-test.h` 3698-3700 and 3710-3712 and 3713 (op 6) all killed by their own assert (7/7). With ed09610912's clouded.cpp (plus a ClDeferAdmit wrapper of its inline lines so it compiles) the test fails at clouded-test.h:3719 (op 6).
- Under load p5b-test.h:460 and played-test.h:201 (nested out folder) fail; neither is this fix.
- Not done: Steam and EA 1.69 packages and asi builds, builds.json, queue dry run, gate papers, save-load queue job, test-audit, selftest-all. The queue pins ts3native and ts3fixes `born-lists-restart-1230-ea169`. EA fixes: `TS3_REF_DIR=game-copy/assemblies-ea169`, absolute `TS3_BUILD_DIR`; EA asi: `/DTS3A_TABLE` (.github/workflows/build.yml line 62).

## 2026-12-30 (package agent; rule review fix, stopped at context cap)
- Rule review MAJOR fixed: a check can still wait at staging [verified, code read: the barrier's "not settled" save goes on with `checks:N`, CloudedSaveBarrier.cs ~795; CbSaveFlush forces replays but leaves them in sCbChecks]. `CslStageEnsure` now stores, for a lot with a pending check, the base that check judges against (`CbEnsureBase`: re-cloud, list, mark), else leaves the row unknown; the held rule is unchanged otherwise.
- MINOR fixed: the stale `// mutant:` line in CloudedRecloud.cs is gone (run.ts "re-cloud count not kept for this session" covers it).
- bornensure 42/42 mutants, bornreview 19 green, recloud 244/244 mutants and wiring green.
- Not done (next agent, all from this head; no package was built): EA 1.69 + Steam ts3native/ts3fixes + native selftest, builds.json, queue pins, the save-load deferred job, gate papers, dry run, test-audit base 7179e1350c, suites waitinglocals/hookbodies/oldframes/savebarrier.
- Build: `TS3_REF_DIR=game-copy/assemblies-ea169`, absolute `TS3_BUILD_DIR`; EA asi `cl ... /DTS3A_TABLE` (.github/workflows/build.yml line 62).
- Queue notes for the deferred job: ts3native.ini has `[Clouded] SaveLoad=1`, but iniBase v037rc3-1226-ea169 has `Born=0` and no SaveLoad, and the four existing jobs set neither in `ini` (stereo-keep-1229-ea sets `"Clouded.Born":1`): check all four jobs and add `Clouded.Born` (+ `Clouded.SaveLoad` for the deferred jobs). Steps: load BornListsFix1230 (ctl: BornListsCtl1230), recloud-in 0x08F3005501B73BF0, save under a new name, quit; new process: `reflect_call Ts3Fixes.Fixes.CslDeferred ["644859536745118704"]` must be True (else the job proves nothing), then the load job's read-backs. Model: repro `clouded-saveload-guarded-sv`. Not verified that this lot is defer-listable.
- Control package game-copy/ts3fixes.package.stereo-keep-1230-ea169 is not in builds.json (sha and source unchecked).

## 2026-12-30 (packages + queue agent; stopped at context cap)
- EA 1.69 and Steam ts3native/ts3fixes built at 328b325bce, native selftest passed first run, builds.json rows added (also control `ts3fixes.package.stereo-keep-1230-ea169`; hash is of the file on disk, its source commit 7179e1350c was taken from the brief, not re-checked). `builds.ts add --lineage`, not `register`: no other queue was repinned.
- Queue: 9 jobs (smoke, then fix born/deferred, control born/deferred), about 92 min (estimate). Born-row jobs Born=1 SaveLoad=0, deferred Born=1 SaveLoad=1 (shipped ini: both 1), read back by logRequire. Dry run: 9 of 9, reach 0 errors; WARNs: preflight forbid `recloud tolerated` and step-5 reflect_call without until in the two born save jobs.
- Deferred jobs use lot 0x08F3005501B73BF0; if it is not deferred or has no script-less object they read HOLLOW. Whether it is defer-listable is not verified: then pick another lot.
- Left: suites waitinglocals, hookbodies, oldframes, savebarrier; fix ledger, PLAN.md, docs/51, design doc (pre-mortem, static review), index line, gameplay-preconditions row, test-audit base 7179e1350c; selftest-all and gate.

## 2026-12-30 (gate papers agent)
- Queue: `recloud tolerated` forbid removed (that line is written only by code on unfolded branches, e.g. 8ae2336750, not by this build); until-wait added to step 5 of `born-lists-restart-save-fix` / `-ctl`; `fix-savematrix` job added (the diff touches the save path). Dry run 0 warn 0 fail; test-audit `--at gate --base 7179e1350c` exit 0.
- Added: docs/12395, fix-ledger row, PLAN line, index line, docs/51 entries. No new agent command, so no preconditions row.
- Suites: waitinglocals green. hookbodies FAILs on `CbVenueTypeHook.UpdateHook` against v0.3.5 and v0.3.7: from base (4db2e532ad; CloudedVenueType.cs not in this branch's diff). savebarrier (90/90) and bornensure (42/42) green. oldframes FAILs on the unused allow line `CbTask.Simulate` (v0.3.5-v0.3.7), 0 differ FAIL: from base (the branch touches neither CbTask.Simulate nor tools/selftest/oldframes).
- Not done: selftest-all and gate.

## 2026-12-30 (suite-fix agent)
- Ported from merge/clouding-final-1229: 6d679460a2 (keeps released CbVenueTypeHook.UpdateHook_v037) and 6e6d0a7498 (drops unused oldframes lines). mods/ changed: ts3fixes rebuilt; queue pins now `born-lists-restart-1230b-ea169` (Steam set `-1230b-steam167`; asi files unchanged, re-registered under the new tag).

## 2026-12-30 (rerun gate-ready agent)
- Rerun `born-lists-restart-1230-rerun1-1230` (5 jobs, about 25 min by history): def-save now pauses, moves the camera 250 m off every lot, saves as `BornListsDef{Fix,Ctl}1230r2`. No visitor guard: no cheap read of the list before the save; def-load fails on `CslDeferred` if the lot was not listed.
- Control reaches the bug [verified in logs of other lanes]: `ensure-held lot=0x08F3005501B73BF0 at=check state=unbound noscript=27 base=-1 via=none` (stereo-keep-1229, pagein-check-stuck-1220). Fix def-load requires the list count >= 1 and `recloud out ... objects>=1`, forbids `via=none`.
- Reach [verified, code read]: releases v0.3.6 and v0.3.7 cannot (Born=0, kCloudedBorn=false). The clouding line can: native/ts3native/ts3native.ini:3250 Born=1, :3285 SaveLoad=1, Instantiator.cs kCloudedBorn :1304, kCloudedSaveLoad :1463, kCloudedRecloudAuto :1465. So it blocks a clouding release, not the released builds.
- chain157 fix-savematrix PASS ran with `Born=0 SaveLoad=0` (its ts3native log), save-barrier paged=0 carried=0: it proves saves work with clouding off only. A matrix job with `Clouded.Born=1`, `Clouded.SaveLoad=1` is still missing (not added).
- Dry run exit 0; test-audit gate base 7179e1350c with both queues exit 0 (one P flake line). With the rerun queue alone it gives V save-matrix.
- BornLists{Fix,Ctl}1230.sims3 are in game-copy/harness-saves (staged by the queue), not in live Saves.
