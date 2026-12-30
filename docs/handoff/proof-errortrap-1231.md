# proof-errortrap-1231: prove kCloudedErrorTrap on EA 1.69 (BUILT, not run in game)

Branch `test/proof-errortrap-1231`, worktree `C:\ts3wt\proof-errortrap-1231`, from e46ba25294. `game-copy` is a junction to the main checkout. Code, repro, queue and build are committed; the "Edit points" and "Job plan" sections are the pre-build design.

Paths below: `mods/ts3fixes/src/`.

## Built (2026-12-31)
Flag and ops `etctest-arm` / `etctest-state` (`ErrorTrapCloud.cs` `EtcTestAdd`, `EtcTestPick`, `EtcTestOp`; dispatch in `CloudedBorn.cs` before the born-live gate). Repro `clouded-errortrap-sv`, queue `tools/harness/queues/proof-errortrap-1231-ea.json`, build `ts3fixes.package.proof-errortrap-1231`. Differences from the design below: the test counts lots out itself (none: nothing added, HOLLOW; a veto that misses them FAILs), and the trap's kept line for the test object is written past the 200 line cap (`kept=1` in the state). Open: not run in game; `reflect_call` works at the main menu [verified in source: `ts3agent` `loader/Instantiator.cs:68` keeps polling there, `ReflectCall` has no world gate]; the flag survives the load [verified in source: plain statics, not reset in `EtcWorldLoaded`; `sEtcTried` relies on the same]. Both are also checked live by the arm step and `scan=1`. The "Not verified" section below is from before the build.

## Audit fixes (2026-12-31)
Stress test with a synthetic queued object. Where this differs from "Job plan" below, this wins.
- `hold` after the pause that follows the first load (HOLLOW when no born lot is left); `unhold` before save 2. It stops the background fill only: preload (`kCloudedPreload`, on) and other page-ins still run, and the fill runs between load and pause. Too few lots left = `lots=0`, HOLLOW.
- Page-in and round trip steps removed (`clouded-saveload-sv` covers them).
- Born-marks step polls; scan wait `maxS` 600, `sameMaxS` 570.
- Test pick skips lots the household holds a deed for (yes when unknown).
- The test object's `kept` line ends in ` test=1`; `logRequire` needs it. The dry run warns that the regex matches only through a computed value (expected).
- A test op fault logs `errortrapcloud: test op failed X` (HOLLOW, not a product FAIL).
- Rebuilt with `TS3_REF_DIR=game-copy/assemblies-ea169`, sha256 `53f7cf5f...`, from 508acda535.
- After the born-marks step: `vacate_home count=12 force` (HOLLOW if no home becomes vacant), then pause and save 1, so the save holds the vacant homes (same order as the other clouded save-load repros) [inferred: that this leaves lots out on the load].
- First load polls every 1 s; `dialog_expect` armed again before the load of `CloudedET-sv2`. A stale `holds` regexCases entry was removed (`fix-repro-check` failed on it).
- After these edits: `fix-repro-check`, `test-audit` write and start, queue dry run all exit 0; not run in game.

## What the trap protects [verified, code read]
`Instantiator.cs:1411` `kCloudedErrorTrap = true`. NRaas ErrorTrap, one sim-minute after a load, deletes objects that no reported holder keeps. A holder on a lot that is out is never reported. So while any lot is out, or came in since the load, the trap deletes nothing (`ErrorTrapCloud.cs:12-17`):
- delete lists: hook on `ErrorTrap.ProcessToBeDeleted` (`ErrorTrapCloud.cs:58`, `EtcDeleteHook.ProcessHook` :149);
- reference clearing through `EtcKeep`; load-scan lists during page-in reads.
The veto is global (`EtcVeto` :93, `ErrorTrapCloudCore.cs` `Veto`). It does not depend on the object's own lot.

## Does the design reach the trap: yes [inferred from code]
`ProcessHook(List<GameObject> list, bool log)` runs `ProcessOrig` (deletes) when `EtcVeto()` is null, else `EtcKeepAll` (keeps, logs, clears). An object added to `list` before the veto goes down exactly that path. With the switch off it is deleted, so the job can FAIL.
Limit, say it in the report: this shows a queued delete is kept while lots are out. It does not show that the object's holder was on an out lot.

## Timing (the main trap) [inferred]
The scan runs 1 sim-minute after a load. A flag set after the load can miss it (`repros.json` has a 2026-10-21 note: the scan ran before the steps). So arm at the main menu, between `main_menu` and `load_save`. The flag is a static, so it should survive the reload [not verified].
A new game has nothing born (masterpush repro, step 2 note). Lots are out only on the load after a save.
Consequence: the object is picked at fire time from what is loaded then, not from a lot paged in by an op.

## Edit points
1. `ErrorTrapCloud.cs`, `ProcessHook`: after the `sEtcScanDone` line, before `EtcVeto()`: `if (!log && sEtcTestArm) EtcTestAdd(list);`. Keep the loop in a separate method (comment at :141: the hook's frame can sleep).
2. New statics: `sEtcTestArm` (bool), `sEtcTestId`, `sEtcTestLot` (ulong), `sEtcTestVeto` (string). No `[PersistableStatic]`, so never saved. Do not reset them in `EtcWorldLoaded` / `EtcWorldQuit`. Disarm on first fire, also when no object is found.
3. Ops in `CloudedBorn.cs`, placed BEFORE `int n = CbCount();` at :3166 (that gate refuses when born is not live, e.g. maybe at the main menu): `etctest-arm`, `etctest-state`. They go through `reflect_call` of `Ts3Fixes.Fixes.CloudedBornCheck`, so no new agent command and no gameplay-preconditions.csv row.
4. `EtcTestAdd` picks via `Sims3.Gameplay.Queries.GetObjects<GameObject>()`, preference: community lot with `Household == null`; else NPC home; else world lot. Require:
   - not `Sim`, `Parent == null`, not `InUse`, not in an inventory, not destroyed, `LotCurrent != null`;
   - `CbScopeHousehold(out known)` (`CloudedBorn.cs:1194`) with `known` true;
   - `LotCurrent.Household` not the active household, lot not `LotManager.ActiveLot`;
   - `GetOwnerLot()` does not throw (unknown scope, skip) and its household is not the active one (stricter: skip any owner lot with a household unless it is the object's own NPC lot). `CbForeignOwned` (:1222) is the existing helper.
5. `etctest-state` answers: `etctest: armed=0 fired=1 id=0x.. type=.. lot=0x.. veto=lot-out alive=1 samelot=1`. Look up with `RcObj(id)` (`CloudedRecloud.cs:446`, null when gone). If `CslDeferred(lot)` (`CloudedSaveLoad.cs:69`), call `CbPageIn(lot, "harness etctest")` (`CloudedBorn.cs:1809`) and answer `pending`; poll with `until`. Object ids surviving save/reload is [inferred].

## Log lines
- New: `errortrapcloud: test fired id=0x{X} type={name} lot=0x{X16} veto={lot-out|none}`; `errortrapcloud: test armed, no plain object`.
- Existing: `errortrapcloud: ErrorTrap found version=100[ (not the version read, same members)] guard=on (delete lists, reference clearing, load scan lists) lots-out=N`
- Existing, the prevention line: `errortrapcloud: kept <FullTypeName> id=0x<X> lot=0x<X16> reason=lot-out` (`EtcKept` :100; lot may be `none`/`unreadable`; capped at 200 per load, then ` (last line of this load)`).
- Existing: `errortrapcloud: load scan done, kept=N objects=N sims=N listeners=N reason=lot-out`
- Real failures, forbid: `errortrapcloud: ErrorTrap version N has other members, nothing guarded`; `... delete step not hooked ...`; `... install threw ...`; `errortrapcloud: .* threw`.

## Job plan
Template: repro `clouded-masterpush-sv` in `tools/harness/repros.json` (add the new repro above the `sweep-*` block). Sunset Valley, EA, ErrorTrap from `game-copy/mod-sets/proof-j5-1231-errortrap/` (local, set.json present; queue key for a mod set not looked up).
Steps: accept dialog, `load_world`, `picker_play`, status (born marks), `set_speed pause`, `save_game CloudedET-sv`, `main_menu`, `etctest-arm` (must answer armed=1), `load_save`, `set_speed normal`, until `etctest-state` matches `fired=1` (with `until.hollow`), pause, `etctest-state` hard `veto=lot-out alive=1 samelot=1` (FAIL), `saveload-pageone`, `saveload-pageone-result` (`in yes equal yes`), `save_game CloudedET-sv2`, `saveload-roundtrip` (`listed (N) equal \1 differs 0 pending 0`), `main_menu`, `load_save CloudedET-sv2`, until `etctest-state` is not pending, then hard `alive=1 samelot=1`. No `hold`.
Queue: copy the header of `tools/harness/queues/proof-j5-1231-ea.json` (`releaseDefaults`, `scriptErrorsMax: 0`, `Clouded.Born: 1`), `gateBranch` = this branch, own `ts3fixes.package.proof-errortrap-1231` (other pins stay clfinal1231d-ea169).
`logRequire`: `^ts3fixes: settings on: (.*, )?kCloudedErrorTrap(, |$)`, the `guard=on` line, the `kept ... reason=lot-out` line.
HOLLOW vs FAIL: not fired = HOLLOW (`until.hollow`). Fired and gone = FAIL (hard state step). Hook not installed would otherwise look like not fired, hence the `logForbid` lines. Check in `verdict.ts` that a failed state step outranks a missing `logRequire` line, and that the `kept` line can be another object's (the state's `veto=` covers that).

## Not verified
Agent `reflect_call` works at the main menu; ErrorTrap's silent call always happens (queue logs show `load scan done` lines, so likely); a candidate object exists at scan time; `regexCases`, build, selftests, test-audit, dry run: none done. Expected run time about 12 min [inferred from the sibling jobs' 8-14 min].
