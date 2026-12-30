# Handoff: family moved onto a clouded home lot (2026-12-27)

Status: WIP. The Move dialog refusal is written and compiles for EA 1.69; it has a selftest (below) and no game run. Base 955fc05bd.

## Built: Move dialog onto a clouded lot
- `CloudedMoveIn.cs`: `CmiModelHook.ApplyHook` runs before `GameplayMovingModel.Apply`, outside MoveFix's hook. It pages the target lot in
  and waits up to 20 s (a try every 250 ms; ends early on the second counted refusal in one wait) behind EA's "Processing" dialog. Lot still out: `OnCanceled`, log line `cloudedborn: move refused lot=`,
  notice with the lot name, and EA's Apply does not run.
- `CloudedBorn.cs` `MovingShowHook` returns false for that model (`CmiShown`). `MovingShowHook_v035` keeps the released body (docs/1021).
- No new switch: without clouded lots both hooks only call EA.
- `OnCanceled` (IL 1621463) only clears and destroys `mTempHousehold`. All six callers of `MovingDialog.Show` discard its result, so a
  refused move acts like a cancelled one there. [verified]
- `ChangeHouseboatSize` can swap the target lot inside EA's Apply, after our wait; the new hull lot is not clouded. [inferred]

## Selftest (2026-12-27): done
`tools/selftest/cloudedmovein/run.ts`, listed in `selftest-pure.txt` and `selftest-all.ts`. Shipped `CloudedMoveIn.cs` and `MovingShowHook`
against stubs with a fake clock. Exit 0: cases pass, the control without the hook fails, mutants 23/23 caught. [verified]
Also exit 0: `waitinglocals` (its earlier exit 1 was only the missing `game-copy`), `playpick` 14/14, `movefix` 44/44, `hookbodies`,
`refs-resolve-check.ts build/selftest-waitinglocals/real/Ts3Fixes.dll` (0 unresolved; without the path it skips).
**`game-copy` in this worktree is a junction to the main checkout's** (made 2026-12-27, the same link queue.ts preflight makes). Remove the
worktree only with `tools/worktree-clean.ts`; a forced removal can wipe the real `game-copy` through it.

## Can the lot load while "Processing" is open?
Yes, by reading; not seen in a game.
- The wait drives the page-in itself: `HlPage` > `CbFirst` > `CbPageIn` > `CloudedIc.PageIn`, a synchronous call on the dialog's own task.
  It needs neither the game clock nor `CbStep`. [verified in our source]
- What can answer "not yet": the 1 s flush settle (real time, fits in 20 s), another load or a sliced one in flight (our next call finishes
  or retries it), the native-event gate (only inside `LotManager.OnWorldEvent`). [verified in our source]
- `CbStep` (the deferred queue) is its own `Simulator.Sleep(0)` task, and EA's `Apply` sleeps in this dialog, so tasks keep running. [inferred]
- Refused however long we wait: target is the active lot or the active household's lot and has a household, with objects on it (-7); a half
  loaded or script-less lot the save guard holds. A half loaded lot in a backoff over 20 s is refused too. A normal vacant target is none of these.
  [verified in our source] No design change.

## Left
Family switch, Edit Town merge and split, Bin.PlaceHousehold, repro queue (needs a test switch that refuses one lot outside a save), package,
builds.json / registry / ledger rows, docs entry with pre-mortem, index line, the gate (`selftest-all.ts`), a game run.

The lists below are the original analysis; its step 1 and the Apply part of step 2 are done.
Marks: [verified] = read in our source or in the EA 1.69 IL. [inferred] = not checked.
Our files are in `mods/ts3fixes/src/`. IL line numbers are for the local EA 1.69 disassembly of Sims3GameplaySystems and UI.

## Fault: reachable in the code, not seen in a game
1. `CbLotHook.MoveInHook` (CloudedBorn.cs:3426) calls `CbFirst` once, or `HlPageSync` (three tries in the same frame) with
   `kCloudedHomesAtLoad` on (source default false). Neither result stops the move: `MoveInOrig` always runs. [verified]
2. `CbPageIn` can return false for a transient reason: flush settle, nested load, native event, lag. No frame passes before the move. [verified]
3. Later page-ins call native first. Only on -7 (objects stand on the lot) does `CbClearEnsure` decide (CloudedBorn.cs:1321). For the active
   household's lot or the active lot, not half loaded, it logs `household-born lot=` and returns -7 every time. The backoff is 5 s doubling to 5 min. [verified]
4. That EA's mailbox and trash can are what stands there after a move is [inferred]. An empty native list would still let the lot load.
5. Play on a picked family: `PlayPickPageIn` (CloudedPlayPick.cs) ignores the backoff, waits up to 60 s, then plays anyway. [verified]
   A live switch goes through `PlumbBob.ForceSelectActor` / `DoSelectActor`; no page-in hook of ours was found there. [verified by grep of the patch sites only]

## Finding that changes the fix: MoveInHook is too late to refuse
`GameplayMovingModel.Apply` (IL 1620064) runs destructive steps before `Lot.MoveIn` (IL 1620392 and 1620481): it clears and destroys
`mTempHousehold`, can pack the furniture, calls `Household.MoveOut`, sets the family funds, and renames the household. [verified]
Skipping only `MoveInOrig` would leave a family without a home and with changed funds. Refuse at the start of `Apply`.
- `MoveDialog.DialogTask` (UI IL 370299) calls `Apply` from a OneShotFunctionTask, and `Apply` itself calls `Simulator.Sleep`. Waiting there is possible. [verified]
- After `Apply` the dialog always sets result 1 and closes, so `MovingDialog.Show` can report true for a refused move. Its callers are Phone,
  Computer (two calls), NPCAskToMoveIn and SocialCallback (two calls). [verified] What they do on true was not read.
- `ChooseLotHook` is no model for this: it calls `CbFirst` once per candidate and ignores the result too. [verified]
- About 20 other EA sites call `Lot.MoveIn` (Bin.PlaceHousehold, BinCommon, story progression, travel, roommates). NPC homes may page in
  later (`BornHouseholdPageIn`), so they need no refusal. `GameEntryMovingModel` (Edit Town merge and split) and Bin still need a look.

## Next steps
1. Read `GameplayMovingModel.OnCanceled`, the method at IL 1619104, the target lot field, and what the `MovingDialog.Show` callers do on true.
2. Patch `GameplayMovingModel.Apply`: if the target lot is born, retry `CbFirst` with `Simulator.Sleep(0)` between tries, as `PpWaitThenPlay`
   does (20 ms step, with a time limit). Still out: undo as the cancel path does, notice with the lot name, no `ApplyOrig`, and make
   `MovingDialog.Show` return false through the existing `MovingShowHook`. Close EA's progress dialog before the notice if one is open.
3. Family switch: at the active-household change, clear `sCbBackoff` and `sCbFails` for the new home and load it before the household becomes
   active, because `CbClearEnsure` refuses only the active household. Decide what Play does past the 60 s limit.
4. Selftest with mutants, a control that fails without the fix, EA 1.69 package, builds.json row, ledger row, docs entry with pre-mortem,
   index line. Queue: `sSgFailIn` (CbPageIn, test only) already refuses page-ins, but only while `sSaveBarrier` is set, so the repro
   needs a test switch or agent command that refuses one lot outside a save.

## Second line: open question, not to be built as it stands
For a whole page (not half loaded), loading beside what stands on the family's lot brings the page's own objects next to them: a second mailbox
or trash can, and overlap with things the family placed [inferred]. Removing the newer mailbox is not safe, it can hold the family's mail [inferred].
The `half` path is different: native skips objects that are already in, so it does not prove the whole-page case safe.

Review of 8b228c53c (passed): findings applied (250 ms, early stop, notice text, virtual `OnCanceled`). Not changed: `PlayPickPageIn`'s wait retries every `kStepMs` and ignores backoff too.

## Other ways into a clouded house (2026-12-27, static only; EA 1.69, method shapes matched in 1.67)
| Path | Can the family end up on a lot that is out? | What is lost | Built |
|---|---|---|---|
| Edit Town merge and split | Yes, if page-in keeps failing. `CbStep` pages every lot in while in Edit Town, but skips backed-off ones [verified, our source]. `GameEntryMovingModel.Apply` calls neither `Lot.MoveIn` nor `MoveOut` itself [verified, 1.67 and 1.69], so no move-in hook sees it | Nothing is deleted by EA's Apply [inferred, callees not read]; the house stays empty while out | Yes: `EditTownHook`, same wait and refusal, before EA's first change. Apply runs in a `OneShotFunctionTask`, so it may sleep [verified] |
| Bin.PlaceHousehold | Yes: onto a vacant lot, `Lot.MoveIn` goes through `MoveInHook`, which ignores the page-in result [verified] | Nothing: the placed household is not the active one, so a later page-in is not refused as household-born [inferred] | No |
| Family switch | Yes, if the target's home was clouded and keeps failing (Edit Town pages all lots first) | Nothing deleted [inferred]. Risk: it becomes the active household, then a page-in with objects standing returns -7 for good (`CbClearEnsure`) [inferred] | No, proposal below |

Family switch proposal (not built; a refusal could lock the player out of a family): wait up to 20 s as for a move, with the lot's backoff cleared;
if it is still out, ask "Switch anyway? The house may stay empty until you reload" and switch only on yes. EA's live-switch method in 1.69 is not
located yet (no `SelectActor` call for it in `EditTownModel`); the load-time picker is already covered by `PlayPickPageIn` (waits 60 s, plays anyway).

Left: family switch (decision), the repro test switch (keep one named lot out outside a save), package, builds.json / registry / ledger rows,
pre-mortem, gate, game run. Selftest: 27/27 mutants, both controls fail without their hook.

## Test switch and EA build (2026-12-27, second session)
- Step 1 rerun after `EditTownHook` [verified]: hookbodies PASS (also after the switch), waitinglocals ok (needs more than 200 s),
  `tools/static/refs-resolve-check.ts` 0 unresolved (on the build before the switch).
- Switch (ed89169b5): `Ts3Fixes.Fixes.CloudedBornCheck` op `saveguard-keepout:<hex lot id>` refuses every page-in of that lot, in a
  save or not. Default off (`sKoLot` 0), cleared by `saveguard-on`, not cleared by a world quit (like `saveguard-fail`).
  Notice shown now logs `cloudedborn: move notice shown`. saveguard 393/393, cloudedmovein 27/27.
- EA 1.69 package built, NOT registered: `build/ea169/ts3fixes.package` in this worktree
  (`TS3_REF_DIR=<wt>/game-copy/assemblies-ea169 TS3_BUILD_DIR=<wt>/build/ea169 node tools/setup/build-fixes.ts --tag clouded-home-movein-1227-ea169`).

### Left: repro and queue (design, not written)
1. Repro `clouded-movein-refused-sv`, above the `sweep-*` block. Start as `recloud-sv-move` does (new game SV for the mark, new game
   again, wait `CloudedBornLeft` 0), then `recloud:0x6C11001AFEEEF710` (vacant SV lot used by the recloud repros; residential and
   affordable for the first family: not checked), `recloud-poll` until `recloud out`, `saveguard-keepout:0x6C11001AFEEEF710`.
2. Refused leg: `look` (household, funds, members); `move_active_household {lot:"0x6C11001AFEEEF710"}`; status `state` applied,
   `home_is_target` false, `modal` false; `look` again with the same funds and members; `RcIsOut 7787005346646521616` true.
   Without the hook the family moves, so `home_is_target` false fails.
3. Allowed leg: `saveguard-on`, the same move, `home_is_target` true, `RcIsOut` false.
4. Job: `logRequire` `move refused lot=`, `page-in refused by keepout`, `move notice shown`; `logForbid` `move notice threw`;
   `scriptErrorsMax: 0`; household-save-untouched check; unique save names; `regexCases`; `gateBranch`.
5. Edit Town merge/split: no agent step drives it (`move_active_household` builds only `GameplayMovingModel`). Missing: an agent
   command that builds EA's Edit Town merge model, picks the target lot and calls `Apply`. Offline selftest only until then.
6. Register the package (`builds.ts add`, lineage = lane) with its ea169 asi / ini / agent set (newest seen:
   `follow-up-fold-1224-ea169`, commit 55455d714c, an ancestor of this head). The queue pins `game-copy/...`, which here is the
   junction to the main checkout: staging the file there writes into the main checkout, so it needs the main agent's OK.
7. Dry run, test audit, ledger row, PLAN.md, pre-mortem, index line, gate, game run.

## Repro written (2026-12-27, third session; stopped at the context limit)
- Target lot 0x6C11001AFEEEF710 (decimal 7787005346646521616): Sunset Valley, residential, vacant in the EA 1.69 world file (no
  Household record points at it) [verified, read of `Sunset Valley.world`]. Price not read: the repro sets the family funds to 500000
  first, so EA's validity check cannot refuse before `Apply`.
- Repro `clouded-movein-refused-sv` in `tools/harness/repros.json`, above `sweep-ep1`: legs (a) refused and (b) allowed, `{{home}}` kept
  from the status before the move, `regexCases` inside. It saves nothing, so there is no save name. Parses; NOT dry run or linted.

### Left
1. Control package: head with `CmiModelHook.ApplyHook` passing straight to EA (temporary edit, not committed), built with
   `TS3_BUILD_DIR=<wt>/build/ea169-control` and `--tag clouded-movein-control-1227-ea169`. An older package will not do: it has no
   `saveguard-keepout`, so it would fail on the switch step instead of on leg (a).
2. Stage into `game-copy/` (junction into the main checkout; only add new files): `ts3fixes.package.clouded-movein-1227-ea169`
   (from `build/ea169/ts3fixes.package`, sha256 b92215210d7b...) and the control package.
3. `builds.json` rows (`node tools/builds.ts`, lineage clouded-movein-ea169).
4. Queue (EA edition): `ts3native.asi|ini.follow-up-fold-1224-ea169` and `ts3agent.package.follow-up-fold-1224-ea169` (present in
   `game-copy/`; `native/` and `mods/ts3agent` unchanged between 55455d714c and this head [verified, git diff]). `gateBranch` this
   branch, `rewind` off. Two jobs with `run.repro` `clouded-movein-refused-sv`, `save` menu, `releaseDefaults`, `gameArgs`
   `-disablestoryprogression`, `scriptErrorsMax` 0, ini `Clouded.Born=1`, `Startup.DxDiagCache=1`, `Clouded.Verbose=0`.
   Candidate: `logRequire` `move refused lot=0x6C11001AFEEEF710`, `page-in refused by keepout lot=0x6C11001AFEEEF710`,
   `move notice shown`, `settings on: .*kCloudedRecloud`; `logForbid` `move notice threw`, `cloudedborn: .* threw`, `census=differs`.
   Control: control package, `expectFail: true`, `expectFailSeen` on a `logRequire` of `page-in refused by keepout` (confirm the
   control logs it: EA's move runs and `MoveInHook` calls the page-in).
5. Dry run, `test-audit.ts`, ledger row, PLAN.md, pre-mortem, index line, gate, game run. Household-save-untouched check: confirm how
   the queue gets it. Edit Town merge/split has no agent step (gap).

## Packages and queue (2026-12-27, fourth session)
- Builds registered (lineage `clouded-movein-ea169`): `ts3fixes.package.clouded-movein-1227-ea169` (sha256 b92215210d7b) and
  `ts3fixes.package.clouded-movein-control-1227-ea169` (5a4ab9cf2649). The control is the same source with the condition in
  `CmiModelHook.ApplyHook` made never true (uncommitted edit), so the move goes straight to EA with the test switch present.
  `EditTownHook` is unchanged in the control.
- Queue `tools/harness/queues/clouded-movein-1227-ea169.json`: control (`expectFail`, proof line `page-in refused by keepout`), then fix
  (requires `move refused lot=0x6C11001AFEEEF710`). NOT ARMED. `queue.ts --dry-run` exit 0, `test-audit.ts --at write` exit 0 (pending-ledger
  lines of other branches remain), `interaction-sweep-report.ts --self-check` exit 0.
- Saves: the repro saves nothing. queue.ts hashes the guarded saves before and after each job and fails the job on a change.
- Gap: Edit Town merge and split has no agent step, so only the selftest covers it.

## Static review and pre-mortem
Moved to `docs/1065-clouded-movein.md`.
