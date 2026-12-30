# Family switch onto a clouded home (2026-12-27)

**Ships only with copy-first-save-1227** (see "Open review findings").

Rodney: when the picked family's house does not load, wait up to 20 s, then ask "Switch anyway?". Base: `bugfix/clouded-home-movein-1227`.
State: code, offline test and EA 1.69 package (not registered). No game run, gate, full selftest, mutant run record or push.

## Behaviour (behind `cloudedborn`, no new switch)
| Case | Result |
|---|---|
| Home not clouded | unchanged |
| Loads within 20 s | switch goes on, no dialog |
| Still out, Yes | family is played, lot still out |
| Still out, No, Edit Town | ExitEditTown returns false: EA shows the panel again, current family stays |
| Still out, No, picker | Play not run, arrows back on |
| World quitting | no dialog, no switch |
| Save started during the wait (Edit Town) | waited out; stuck 10 min: copy of the loaded save, warning, switch |
| Caller that cannot sleep | moved to a task; if that fails, a body is placed and the switch goes on, unasked |
| Question dialog fails | warning, switch goes on |
| Our step throws | a body is placed, copy if the lot is out, warning, switch goes on (not after a No) |
| No member can be given a Sim (all dead, never selectable or unbuildable) | notification, current family stays |

Paths: Edit Town `SwitchToClick` + `EditTownModel.ExitEditTown` (CloudedFamilySwitch.cs); picker `PlayExisting` (CloudedPlayPick.cs,
ceiling was 60 s then play, now 20 s then ask). Decisions: CloudedPlayPickCore.cs, test `tools/selftest/playpick/run.ts`.
The Edit Town wait reuses `CmiLotIn`: it also ends early after two counted page-in refusals.
Log line: `cloudedborn: family switch lot=0x<16 hex> picker=0|1 result=switch|stay|drop`.

## After Yes (all [inferred] from source, none run)
- Sims stand on an empty plot; no new code deletes anything.
- Retry: the once-a-second must-load scan keeps paging the household's home, with its backoff. With objects on the lot native
  answers -7 for an active household's home until a reload.
- Save: with `kCloudedSaveComplete` every clouded row still out counts in `SgOut`, so the existing guard refuses the first normal
  save and names the lot; a later one is written after a full copy of the old save (Rodney 2026-12-24), possibly without the house.
  The dialog says so. Travel saves follow the guard's trip rules, not checked here.

## Pre-mortem
- The active home is not counted out, so a normal save is written without it (repro step 3 is the check).
- The picker dialog does not show from the LoopTask, or the picker stays in a half-pressed state after No.
- A patch is refused (`ts3fixes.applied`): the switch then behaves as before.

## Repro plan
Needs `saveguard-keepout:<lot>` (refuses every page-in of one lot) on a test save copy, `backup-docs.ts` first.
1. Keep out family B's home, Edit Town, switch to B: dialog after at most 20 s; No: still family A, panel back.
2. Same, Yes: B is active, `result=switch`; lot empty, page-in retries logged.
3. Save: goes through; full copy of the old save made first, one warning naming the lot. Reload the old copy: house there.
4. `saveguard-on`: the lot loads with B on it (empty plot, no objects placed).
5. Picker: same with Play; No leaves the arrows usable and Play works again.
6. Control: lot not kept out: no dialog on either path.
The test agent has no step that presses a dialog button or SwitchToClick as far as checked: add test-only ones or run by hand.

## Review fixes (bugfix/family-switch-fix-1227, 2026-12-27)
Replaces "After Yes" and the Repro cases 3-4 where they differ. No game run.

**Must not ship before every save made with the house still out makes its full copy first.**

Done:
- A throw in the Edit Town wait returns "did not leave"; `CmiLotIn` closes the progress dialog in `finally`.
- Picker: after the question, play only on Yes.
- Yes with the house out: both paths run `PpMake` with the lot taken as in. No Yes when nobody can get a body (player told why).
- Rule (Rodney 2026-12-27): let the player act, warn. An accepted lot no longer refuses the first save: full copy, then write.
  A game save whose copy cannot be made is still refused.
- Save As / first save under a name with no file: the loaded save is copied too (native op 19); a failure warns, never refuses.
- Dialog: "<lot> could not be loaded, so the family would arrive on an empty lot. Loading the house keeps being retried. Saves
  made before it has loaded may have it empty; a full copy of your save is made first. Switch anyway?"
- bugfix/clouding-separate-save-1227 not merged (it refuses such saves; being reworked).

For the separate-save rework (writes without a sure copy, or that still refuse):
- Trips and town moves EA cannot stop: written with a warning when the copy cannot be armed or fails.
- Save As over an existing name and the Passport: EA deletes the target before the save; only a warning. Save As over the
  loaded save's own name leaves nothing to copy.
- A new game never saved has nothing to copy.
- The accepted lot list is per world session: after a reload a lot still out refuses once again, as do other lots that are out.
- Short lots and lots without saved scripts still refuse once. Travel hold, `BuSaveRefuse` and the clear-NPC copy run unchecked.

Open:
- Closing the dialog without a button returns No [verified in IL, ildasm, UI.dll of 1.67 and 1.69]:
  `Sims3.UI.TwoButtonDialog::Show` returns `mResult`, false unless `OnButtonClick` (button id 2) or `OnTriggerOk` sets it
  true; the constructor does not. `OnTriggerCancel` (Escape) sets false. A dialog disposed any other way, or with
  `ModalDialog::EnableModalDialogs` off, returns false. These method bodies are identical in both versions.
  `FsAsk` returns that bool (a throw: false), and both callers treat false as No. Note: the dialog starts with OK selected,
  so the OK trigger (controller accept) answers Yes: that is a press, not a close.
- Objects placed on the empty lot (not fixed). The count hint is safe (`KeptHint` voids on any extra object; one-shot). But
  `CbClearEnsure` on a retry accepts `objects >= seen` (`KeepBeside`), so the house loads beside player-placed objects
  [verified in source]. Smallest fix: on a retry refuse script-visible objects outside placeholders, ponds, spawns and kept
  ones; needs the kept set by identity and a run, or the house may never load.
- Offline: playpick cases pass (mutants not run); ts3fixes builds against `assemblies` and `assemblies-ea169`.
  `waitinglocals/run.ts` timed out at 115 s: not passed. selftest-all not run.
- `game-copy` in this worktree is a junction: remove the worktree only with `tools/worktree-clean.ts`.


## Repro: picker path written, not run (2026-12-27)
- Agent: `auto_dialog {expect|key}` presses only that dialog; kDialogRules answers ours with No; self-check
  `tools/selftest/switchdialog/run.ts`. `list_households {name}` answers `home_id` (decimal) and `home_id_hex`.
- Repros `family-switch-picker-{loads,no,yes,yes-save}-sv` (household Goth); queue
  `tools/harness/queues/family-switch-1227-ea169.json`, dry run preflight ok. Packages `*.family-switch-1227-ea169` registered.
- The picker path logs `picker=1` (`picker=0` is Edit Town). Case loads logs no `family switch` line: proof is RcIsOut true
  then `play pick ... paged=1`.
- No EA confirm dialog is accepted on the picker path: none expected from the existing picker repros [inferred]. If one shows,
  the wait for our dialog fails and nothing is pressed.
- yes-save (case d), changed for the warn-do-not-refuse rule: one save before the keepout makes the old file, then one save that must go through (`full copy first` warning exactly once, no refusal). Not run.
- Not done: `et_switch` (Edit Town, cases No and Yes), its gameplay-preconditions.csv row. Design: command takes
  `{action: switch, name}` in Edit Town (`et_move_lot {action:"enter"}`), sets `EditTownInfoPanel.sInstance.mInfo` =
  `BinModel.GetLotInfo(lot)`, calls `SwitchToClick` via RunAsync; accept EA's two dialogs with `auto_dialog {key, accept:true,
  rules:false}`: `Ui/Caption/GameEntry/EditTown:ChangeActiveHousehold`, then `...:LoseDescendantWarning` or `...:LoseWPWarning`.
- Before a gate row: et_switch cases, a game run, mutation record, PLAN.md and fix ledger, push.
- Unknown until run: recloud on an occupied NPC home; Play pressed again after No (picker flow state); object count stable.

## Objects placed on the empty lot: design (not built, 2026-12-27)
Replaces the "Smallest fix" in Open (refuse on retry): that is not needed and could keep the house out for good.
- `CbSpawns` (CloudedBorn.cs) lists every script object that is no Sim, PlumbBob, ensure object, pond or kept object, so
  player-placed objects are already in `sp`. `KeepBeside` then passes on the first try (`objects == seen`), not only on a retry;
  the `>=` covers only objects script does not see [verified in source].
- So the house loads beside the player's objects and both stay. `CbClearEnsure` destroys ensure placeholders only.
  Proposal: change nothing in the load condition. Do not add a refusal.
- Not proven, check by run before any code: (1) native's page-in beside player objects of build/buy kinds (walls, floors: not in
  the object list at all, the lot's page may overwrite them); (2) what the after-load re-place does to a player object the house
  now overlaps (expected: moved, not deleted [inferred from the §17 comment]); (3) a player object with the same resource key,
  level and spot (0.05) as a layer one pairs as a twin (`SpotTwins`): read which copy goes; (4) a half loaded lot
  (`SgSpawns` returns none there, so placed objects make the count differ).
- Smallest follow-up if (2) or (3) loses something: put that player object in the family inventory with one notification.
- Repro: yes case, then buy one object on the empty lot, lift the keepout, check object and house are both there.

## State at the end of this session (2026-12-27)
- `waitinglocals/run.ts`: passed, 201 s (2610 methods, limit 900 s).
- ts3agent builds against `assemblies-ea169` (not registered again); `switchdialog` self-check OK. No game run, push, gate.
- `repro-loop.ts` self-check passes; queue dry-run rc=0 (WARNs only: pending-ledger rows of other branches, hollow-risk notes,
  search budget). Two waits got `sameMaxS`.
- Before a run: `ts3fixes.package.family-switch-1227-ea169` is older than this branch's ts3fixes source (the review fixes are
  not in it). Rebuild, register and repin it, or the yes-save job fails on the old refusal.

## Edit Town cases and gate papers (2026-12-27, later; replaces "Not done: et_switch" and "Before a gate row")
- Test-only: `et_switch {name}` (SwitchToClick by delegate), `lot_objects {tiles, near, above}`. Repros `family-switch-et-{no,yes}-sv`;
  queue jobs `sv-famswitch-et-{no,yes}`; packages `*.family-switch2-1227-ea169`. Compiles for 1.67 and 1.69. Queue dry-run rc=0. Not run.
- et-yes: Goth has Sims on the lot, one chair bought on the empty lot, save (full copy first, one warning), lift the keepout, house loads:
  chair still there and more objects than before. Overlaps, floor tiles and wall edges are logged only.
- Unknown until run: `picker_state` / `auto_dialog` answering EA's confirm dialogs in Edit Town; buy_object on the empty lot.

### Is the accepted lot remembered after save and reload? No.
`sFsAccepted` (CloudedFamilySwitch.cs) is an in-memory list, read by `CloudedSaveGuard.cs` [verified in source]. After a reload a lot
still out is counted again, so the first normal save is refused once, naming the lot, then a later one is written after a full copy.
So it is not a silent empty save [inferred: needs the clouded row to survive the reload; a lost skip-list sidecar was not checked].
It does go against "warn, don't refuse". Smallest fix (not built): write accepted lot ids to a sidecar file beside the save (no mod data
in saves), read it at load into `sFsAccepted`, drop an id when its lot loads. A missing or unreadable file keeps today's refusal.

### Static review (diff against this doc)
- Shipped behaviour unchanged by this step: only ts3agent, repros, queue, csv and builds.json changed.
- `et_switch` sets the panel's `mInfo` without showing the panel; it refuses if the bin info does not name the household.
- `lot_objects` without the new arguments answers as before.

### Pre-mortem
- The delegate call cannot sleep, so our dialog never shows: et-no fails waiting for it (not a fix fault).
- The Edit Town panel is not up after entering: `et_switch` says so.
- `near` misses the chair because it went to the inventory: `must_place` fails the buy instead.
- The house does not load beside the chair: `above` or the RcIsOut wait fails; that is the finding the check is for.

### Mutation record (other machine)
- Mutant file: `mods/ts3fixes/src/CloudedPlayPickCore.cs` (mutants listed in `tools/selftest/playpick/run.ts`).
- `node tools/selftest/playpick/run.ts`, then
  `node tools/harness/gate-check.ts --record-mutation mods/ts3fixes/src/CloudedPlayPickCore.cs --killed N [--survived N --equivalent a,b]`.
- Missing for a gate row: that record, selftest-all, push, a game run.

## Second review fixes (2026-12-27)
Replaces the "No Yes when nobody can get a body" rule and the second dialog above. No game run.
- A throw after the question never plays; the wait pages through `CmiPage`.
- The switch goes through. Lot in: no body check. Lot out and nobody at home: one eligible member is placed at the lot front or a
  loaded community lot [inferred: not run]. Only if that fails too the old family stays, with a notification.
- The lot is accepted for the save guard (`FsNote`) only after the body check.
- Full copy: each file's size is compared with its source before the rename (`SameSize`, native `0.36.376-famswitch1227`).
- Loads repro: `log_match` requires Goth's own `play pick ... paged=1` line (the queue regex alone is met by the new-game Play).
- [verified, IL] `SwitchToClick`: a false `ExitEditTown` shows the panel again, `UpdateBackButton(false)`, clears `IsSwitchingHouseholds`.
- [verified, source] the pinned asi's commit 55455d714c has `ClIcCarry` op 19 (`clouded-carry.inl`).
- To do before a queue run: register new asi, fixes and agent packages with their real commit and repin the queue (the
  `ts3agent.package.family-switch2-1227-ea169` row has no `commit` and cannot be edited).

## Resumed run, end state
- Native change committed (fd3916cca); native build and native selftest ok, rc=0, ts3native.asi sha256 3eff8cdfbd6cc1ac98191b7948e2dcb1830a5b44113f2916e76a4be6657e7ff0 (scratch-fs/native, not registered in builds.json).
- d42c81e40 is picked: case (b), No on "Switch anyway?" counts as staying in the picker.
- `realism.ts --self-check` failed here; fixed at 6ead0d9e44 (next section). It passes.
- An earlier `selftest-all` (incremental) hit `--max-hours 1` with exit 3: not green. Its one FAIL seen was the realism mode
  model after No.
- Left: a full `selftest-all` run on this head is still missing; gate not run.

## Realism self-check fix (2026-12-27)
- `realism.ts --self-check` failed on the two `et` repros: the `et_switch` CSV row said `Map` (the family picker), but the command runs only in Edit Town (`StartPathHandlers.cs`, EtSwitch).
- Row is now `EditTown`. The mode model: `et_switch` ends in live mode; No to "Switch anyway?" returns to Edit Town (picker: to the map view). Self-check covers both. No repro or other command row changed.
- Self-check rc 0; `queue.ts ... family-switch-1227-ea169.json --dry-run` rc 0. No game run.

## Third review (at 0820700ff; fixed 2026-12-27, no game run)
- No switch without a Sim: the body check no longer skips a loaded lot, and the inline picker path has it too (born lots only).
  A baby never counts and is never placed; order: teen or older human, child, toddler or pet [inferred: not run].
- A throw once the switch is going ahead keeps the old family and says so. Every family switch notice waits for live mode
  (whether StyledNotification shows in the picker or Edit Town is unknown).
- The question no longer promises a save copy. Save keep logs a size mismatch as such.
- Waits, unchanged (Rodney's "up to 20 s"): Edit Town `CmiLotIn` (CloudedMoveIn.cs, `kCmiCeilingMs`) yields under a "Processing"
  dialog; the picker (`kCeilingMs`, CloudedPlayPickCore.cs) yields with the arrows greyed and no progress text. No frozen frame
  is expected [inferred].

## Open review findings
- A save after "Switch anyway?" can still write the house empty on trips, town moves, Save As and Passport until the copy-first
  save work (C:\ts3wt\copy-first-save-1227) is in.
- (closed) A caller that cannot sleep: no player action gets there, see "For the fourth review".
- (fixed) A throw on a clouded picker play keeps the old family.
- A held notice is lost if the player leaves the game before reaching live mode.

**Left (context cap, 2026-12-27): item 10, builds.** Queue family-switch-1227-ea169 still pins old asi/fixes/agent, so a run
proves nothing. Build the EA 1.69 asi (native/ts3native/build.cmd scratch-fs/native; savewrite.cpp changed, native selftest not
run since), ts3fixes and ts3agent against game-copy/assemblies-ea169 from this head, register each with its real commit and a
new name, repin the queue (6 asi, 6 fixes, 1 agent; ini stays unless the build writes a new one), dry run.

## For the fourth review (2026-12-27, no game run)
- Picker: a throw on a clouded pick (inline, or in the wait task before or after the question) keeps the old family, gives the
  arrows back and says so. A lot not clouded keeps EA's Play on a throw (nothing to check there).
- Compiled: ts3fixes and ts3agent against 1.67 and 1.69, native asi.

### A caller that cannot sleep: no player action gets there
`FsMayLeave` falls back to EA's switch when `Simulator.CheckYieldingContext(false)` is false. Proof that a player never does:
- [verified, IL of UI.dll 1.67 and 1.69] `ExitHook` acts only with `sFsHousehold != 0`, which only `ClickHook` sets (around
  `EditTownInfoPanel::SwitchToClick`).
- [verified, IL both] `SwitchToClick` is referenced once: `OnSwitchToClick` (the button click) passes it to
  `new OneShotFunctionTask` and `Simulator.AddObject`. So it always runs inside a `Sims3.SimIFace.Task`.
- [verified, IL both] the two other `ExitEditTown` callers do not go through `SwitchToClick`.
- [inferred] a `Task` is a yielding context (EA shows modal `AcceptCancelDialog`s in that same method, which need it).
The test step `et_switch` runs it through `RunAsync`. A third-party mod calling `SwitchToClick` directly from a non-yielding
caller would get EA's switch; no body check is added for that.

### Builds, queue and tests at the end of this session
- Set `family-switch3-1227-ea169` (lineage family-switch-ea169): asi (`0.36.376-famswitch1227`), ts3fixes (`--tag family-switch3-1227`)
  and ts3agent built at dac7715df; ini is the same bytes as the follow-up-fold ea169 ini (ini source unchanged).
- Queue family-switch-1227-ea169 repinned (6 jobs, no old pin left), dry run rc=0, preflight ok. Not armed.
- PASS: playpick (mutants 24/24), switchdialog, saveaudit, `realism.ts --self-check`, `queue.ts --self-check`, native selftest
  (first run hit the load-sensitive assert at p5c-test.h:391; one rerun passed).
- Left before review: selftest-all, gate-check (mutation record), push; a game run for anything marked [inferred].

## Fourth review minors (2026-12-27)
- Inline Play pick rethrows `ResetException` and does not play.
- The held notice has a 10 minute wall-clock ceiling; at it one log line, no notification.
- A `SwitchToClick` caller that cannot sleep, on a clouded home, is moved into a `OneShotFunctionTask` (made from EA's patched
  method with `Delegate.CreateDelegate`); a second call while it waits is dropped. [inferred: not run in game]
- The registered set `family-switch3-1227-ea169` (built at dac7715df) is now older than the source. The next set is built when
  this lane is stacked on copy-first-save-1227. Nothing registered, queue untouched.
- PASS: playpick (mutants 27/27), switchdialog, ts3fixes compile against 1.67 and 1.69.
