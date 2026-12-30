# lostsim-repair-1222: repair a broken Sim at a save instead of removing it

Branch `bugfix/lostsim-repair-1222`, base c12459cb1b (merge/clouding-fold-1221). Worktree `.claude/worktrees/lostsim-repair-1222` (has a game-copy junction: remove only with cleanup.ts).

## Done
- Household rule (point 1): `ClearNpcCore.History`, `CnTrace` in ClearNpc.cs, `sPlayedComplete` (mark id 1 in the played sidecar) in PlayedHouseholds.cs. docs/1024 has the decision rows.
- ts3fixes builds; selftest clearnpc ok, source shape 28/28. Mutant lines added, not run. Not run: selftest-all, gate, static review, game.

## To do (point 2 to 4), found by reading, not built
Causes of a failed rebuild (`DsMake`, DesimSave.cs), each needing its repair, one at a time, with a test:
1. Stale body: `d.CreatedSim` set but destroyed, so EA's `Instantiate` hands it back (SimDescription.cs, `if (CreatedSim != null) return CreatedSim`). Repair: null it.
2. Outfit: `Sim.OnStartup` destroys the Sim when the visible outfit is null or invalid. Repair: `d.Instantiate(at, otherValidOutfit.Key)`; change nothing on the description.
3. Spot: a homeless NPC with no `HasAt` returns false before any try; `EntryPoint`/`GetPositionInRandomLot` can throw. Repair: `Service.GetPositionNearLotCorners` of the active home (never a clouded lot).
4. Career/school [inferred]: `Sim.OnCreation` runs `CareerManager.OnLoadFixup` and `AssignSchool`. Set `mJob`/`mSchool` aside for the build, put back unless reading them throws; put back too when the build still fails.
- Not causes: motives (created fresh with each body). Traits, skills, family, relationships: no repair without writing over data. `AssignedRole` in the build path: not read.
- Household members go another way (`HhbSave`, switch `hhbodiless`): repair = DsMake twice, then reset. The new repairs should sit inside `DsMake`, so both ways get them.
- Kinds `kReadThrew`, `kScopeUnreadable`, `kFadeStuck` never reach a repair.
- Also: switch for the repairs (off = today), per-Sim log of what was reset, safe state after (SetObjectToReset, claims and far record as in `SaveMake`'s success path), refuse text already names the Sim, docs/index.md line, builds.json registration if a build ships, registry counters if any.

## Open
- [inferred] `GameStates.IsNewGame` true at world load; `played: add 1` accepted by native (parser takes any u64; not tried).
- Effect of point 1: towns started before this build never lose a Sim.

## Agent 2 (2026-12-22): read only, no code changed

### Point 1: where the played set and mark live
- Sidecar only: `<Documents>\Electronic Arts\The Sims 3\ts3native\played\<key>.txt` (`native/ts3native/played.cpp`). Nothing of ours goes into the save. No move needed.
- Missing or unreadable file: empty set, no mark 1, "history unreadable", never removed. OK.
- **Gap, build first: a stale file reads as complete.** A session without the mod (or [UserDiag] off), or another town saved under the same name by an unmodded game, keeps mark 1 but lacks households. The trace check covers only part. Also unsafe: `PlParse` skipping a bad line, or a full set (kPlMax) dropping an add, still leaves mark 1.
- Fix designed: a save seal, mirroring the `stone` lines. Native: `played: seal <n>` (stored as `# seal <n>`, replaced each time) and `played: sealis <n>`; `PlStoneOf` can take the prefix. Drop id 1 from the set on a bad line or a full set. Managed: seal = SimClock current ticks, sent after a successful non-travel save (`CloudedBorn.cs` line 1920, `if (r == 0 && !travel)`, after `PlayedSyncKey()`), only while `sPlayedComplete`. At load of a town that is not new: complete needs mark 1 AND `sealis(now)`. A stale set is then never sealed again, so it stays incomplete. Every mismatch errs to "never remove". [inferred, not run] the clock at world load equals the clock at the save.
- `SaveGameHook` exists only when `sCbSaveHooked` (CloudedBorn.cs 408); without it no seal, so never remove. Safe.

### Point 2: facts read in the decompiled code
- (a) `Instantiate` returns `CreatedSim` when not null [verified]. `Sim.Dispose` sets `mSimDescription.CreatedSim = null` unconditionally [verified], so a LATE Dispose of the old body would unlink the new one. Repair: only when `DsDoomed(d)`, `Simulator.Sleep(0)` first, then `d.CreatedSim = null` if still doomed; check `DsHasSim` after. The setter assigns before `Household.OnMemberChanged` [verified]: on a throw, put the old reference back.
- (b) `Sim.OnStartup` (Sim.cs ~52998): visible category None (or a transform buff) and `GetOutfit(category, index)` null or invalid: `CreatedSim = null; Destroy()` [verified]. Repair: `d.Instantiate(at, key)` with the key of another valid outfit (Everyday first, not Supernatural, not the default key). Passing a non-default key leaves `mDefaultOutfitKey` alone [verified].
- (c) Spot: `Service.GetPositionNearLotCorners(lot)` of the own home if in the world, else the active home; never a `CbOut` lot.
- (d) `OnCreation` calls `CareerManager.OnLoadFixup()` then `SimDescription.AssignSchool()` [verified]. `Career.OnLoadFixup` indexes `SharedData.CareerLevels[branch][level]` unchecked [verified], so it can throw inside `OnCreation`. NOT yet confirmed that a throwing `OnCreation` fails the rebuild: read `GameObject.cs` ~6161 (the caller's try/catch) and `ScriptProxy.cs`, and `GlobalFunctions.GetInitializedScriptObject` / `CheckForFailure`. If it does not, leave (d) out.
- Placement: inside `DsMake` (DesimSave.cs 264), after the normal try fails, so both the NPC path (SaveMake success path drops the far record and sets `r.Old`) and `HhbSave` get them. After a repair: `SetObjectToReset()`. `CnReal` must not count a try blocked by a stale body as real (it already does not).

## Left
Seal (with native build and test), repairs a, b, c, d, their switch, selftests and mutants (incl. the never-run `History` ones), static review, docs/index.md line, selftest-all, gate. Nothing else was run this session.

## Agent 3 (2026-12-22): steps 1-6 built
- Save stamp: `played: seal|sealis <clock>`, last line of the sidecar; bad, cut or full set loses mark 1 (970d83c5a1). Travel saves are not stamped, so a travelled town counts as incomplete from then on (errs to never remove). [inferred] clock at load equals clock at save.
- Switch `repairlostsim` (`kRepairLostSim`, ON by default since 2026-12-23, Rodney; was OFF when built): Smoke PASS 2026-12-23 in both arms (one never-played NPC, injected fault only, EA Instantiate skipped). Not tested: natural causes; household, selected or played Sims and their copy-first path; travel saves; outfit, home, career and relationships after reload. `DesimSave.cs` `DsRepair`, only on attempt 2 after the normal try. Frame `ClearNpcCore.Repair`. Link, outfit, lot-corner spot, reset; one log line per Sim (84cacafce4 .. 57e4fbfffa).
- Stale body: old Sim disposed before the build, then its private `mSimDescription` cleared by reflection [inferred safe: a second Dispose may throw after skipping the description block]. Needs a static check or game run.
- Career/school repair: left out, unconfirmed.
- Passed: ts3fixes build, clearnpc selftest, source shape 31/31, native selftest (step 1).
- NOT run: all mutants (selftest scope guard denies lane agents; `// mutant:` lines are in ClearNpcCore.cs, for the merger), selftest-all, gate-check, native ASI build and builds.json, registry counters (none added), game.
- Left: static review entry and pre-mortem in a doc, selftest-all, gate, build registration.

## Agent 4 (2026-12-22): findings checked in the code, designs ready, NO code changed
Stopped on the context limit before the first edit. Everything below is from reading our source at 97f1829e3a; nothing was built or run except where stated. EA facts are in `lostsim-static-1222.md` and were not read again. Part A first, as its own commits. `clearnpc` is ON, so A is live whatever `repairlostsim` says.

### A. Stale set trusted: all three are real
1. `PlLine` (played.cpp) leaves `g_plAnswer` alone on an unknown line and on a line whose number does not parse (`sealis 0`). `PlayedWorldLoad` sends `ask 1` just before `sealis`, so the old 1 stays.
   - Native: `g_plAnswer = 0;` as the first statement of `PlLine`. First grep every `DiagSend(6, 0)` reader (PlayedHouseholds, CloudedHouseholdMade, stone lines) for one that reads after `add`, `seal`, `stone` or `ownput`; those lines would now answer 0.
   - Managed, for an old ASI: `sealis <now>` must answer yes AND `sealis <now + 1>` must answer no.
2. `Complete(mark, GameStates.IsNewGame, ...)`: pass `GameStates.IsNewGame && !GameStates.IsTravelling`, as the `add 1` line above it already does.
3. Stamp also needs the save-file mark (`ClSavedMark` / `ClLoadedMark`, clouded.cpp). Traps:
   - Both calls use up their path. At a save, `PlayedSeal` runs BEFORE `HmSave`, whose `ownend` needs `ClSavedMark`. So `seal` must peek with `ClFileMark(g_swDone)` and not empty it. The non-clouded stub (clouded.cpp about 4134) needs the same helper, returning 0.
   - At a load, `HmLoad` (`ownsame`) and `PlayedWorldLoad` (`sealis`) can come in either order. Share it: on either question take `ClLoadedMark()`; when not 0 store it in two slots (own, seal); each question reads and zeroes its own slot. Clear both on `open unsaved_...`.
   - Take the mark for `sealis` only when the clock matches, or the `now + 1` question changes the state.
   - Store as `# sealnhd <mark>` before the `# seal` line, which must stay last. Mark 0 on either side = no match = never removed.
   - Tests in played-test.h: unknown line after a yes, `sealis 0`, same clock with another file, no file noted, `seal` then `ownend` both get the mark, `sealis` then `ownsame` and the reverse.

### Selftest expected to be red already
`tools/selftest/householdexempt/run.ts` lines 125, 213 and 392 look for `PlayedSyncKey(); HmSave();`. Commit 970d83c5a1 put `PlayedSeal();` between them (CloudedBorn.cs 1920). Update the three strings.

### B. DesimSave.cs: all are real by reading, except 5, which rests on the static check
4. Remove `DsCutDescription`, its call and its shape test in clearnpc/run.ts. Use `before.Proxy.Dispose()` (`before.Dispose()` without a proxy), then `d.CreatedSim = null`. Undo puts `before` back only when it was not disposed, else null.
5. One shared helper for a build: Instantiate; on failure let the drain run before the next build; on success let it run once more and test `DsHasSim` again. Use it in `DsMake` and in both builds of `DsRepair`. The failed build leaves `CreatedSim` null, so `DsDoomed` cannot tell that a Dispose is waiting: drain without asking. NOT known: whether `Simulator.Sleep(0)` really yields inside `sNoYield` (`DsMake` sleeps outside it, `CnFinish` inside it), and how the native drain handles an exception.
6. `DsRepair` is called inside `DsMake`, so it runs before `CnPageIn`. Move the call to the `UD.SaveMake` delegate, after `DsMake || (CnPageIn && DsMake)`, attempt 2, and hand `at` / `haveAt` out of `DsMake`. Check `CbOut(LotManager.GetLotAtPoint(at))` and the home always. `CnPageIn` does nothing with `clearnpc` off: then a clouded lot means no repair.
7. The spot step runs before `sNoYield++`: put the whole build delegate inside it.
8. `ShortcutOn("repairlostsim")`; add the name to the "take" row of `sUhSw` (FarTake.cs about 557). Check whether a queue regex pins the end of that line.
9. Log what is swallowed: the Dispose, both Instantiates, the undo (`ClearNpcCore.Repair` hides both its throws; let it hand them back), `SetObjectToReset`. `d.FullName` outside a try: end of `DsRepair`, and also the catch of `DsMake`, `DsHouseholdTick`, `DsHouseholdSave`, the career catch in `DsBeforeSave`. Use `DsName(d)`.
10. clearnpc/run.ts line 43 adds two indexes, so it can only fail when the Dispose comes very late. Compare positions inside the body of `DsRepair`.
11. docs/1024: a `DsRepair` row; note that the stamp is written with `repairlostsim` off and that `clearnpc` needs it.

### C. Scope: Rodney 2026-12-22, "Repair household sims too" (passed on by the main agent)
Replaces the exemption in the brief: no skip guard. `DsRepair` also covers the active household, the selected Sim and Sims of unknown scope. Conditions:
1. Only a Sim with no working body, checked again right before the repair. A live, linked body is never touched.
2. Only after the safety copy of the save succeeded; no copy yet or a failed copy = no repair of that Sim, and a log line. This holds for the active household, the selected Sim, unknown scope and households played earlier.
3. Least change first: its own outfit and own lot; another outfit or a lot-corner spot only when those fail. One log line with the Sim's name per fallback.
4. Removal stays forbidden for all of them.

Build notes:
- One predicate, one place, with a comment naming this decision: needs the copy = `CnScope(d) == kPlayer` (a throw counts as player) or `ClearNpcCore.History(...) != null` with the inputs of `CnBlock`. The copy test is `HhbSave`'s `copied()`; share it.
- (a) `CnSave` sets `sCnName` only with `clearnpc` or `hhbodiless` on: add `repairlostsim`.
- (b) `CnPlan` answers "refuse" for a played or household Sim, so nobody orders the copy. A flag set by `DsRepair`, read after `CnPlan` like `sHhbCopy`, must set `sCnCopy`.
- (c) With that copy made, `sCnAsk` makes `DsRefuse` show `AskText`, which says the Sim WILL BE REMOVED, and calls `sCn.Tell()`. For a Sim waiting for its repair `ask` must be false and the text its own.
- (d) Paths that do not reach `DsMake` today, so moving the call is not enough: with `hhbodiless` off `DsHouseholdSave` builds the member itself, and `UD.SaveMake` skips every Sim whose rule is not `kRsYes` (scope, unreadable).
- (e) In `HhbSave` the repair goes after the two `DsMake` tries and before the reset, and condition 2 must hold there too.

### Not run
No build, no selftest, no gate, no builds.json entry, no mutants (merger), no game.

## Agent 5 (2026-12-22): part A built, code head e3cc03b776
Part A of the Agent 4 section is done, one commit per item. Parts B and C are not started.
- A1: `PlLine` starts with the answer no. `PlayedWorldLoad` also asks `sealis <clock + 1>`, which must get a no (`ClearNpcCore.Stamped`): an older ASI answers yes to both and does not count.
- A2: `ClearNpcCore.Complete` takes `travelling`: a first visit to a travel world needs the stamp.
- A3: `# sealnhd <mark>` next to `# seal`. `seal` peeks at the mark (`ClSavedMarkPeek`), `ownend` still uses it up. `PlLoadedMark` keeps the loaded mark once for `ownsame` and once for `sealis`, in either order. Opening another key or an unsaved game drops what is left.
- A sidecar stamped by an earlier build of this branch has no mark: it does not count until the town is started new. Nobody is removed there.
- householdexempt pins the three calls in order; clearnpc checks the order inside `DsRepair`. B4 removes `DsCutDescription`: drop it from that check then.

Passed: ts3fixes build, ASI build with the native selftest, retail ASI build, clearnpc (source shape 33/33), householdexempt (mutations 139/139).
Not run: the new `// mutant:` lines in played.cpp and ClearNpcCore.cs (merger), selftest-all, gate, game. No builds.json entry: B and C change the build again. [inferred] the save's .nhd is noted before `PlayedWorldLoad` runs; if not, the set never counts as complete (safe, but `clearnpc` then removes nobody in a saved town). Check `sealis` in a game run.

Next agent reads: sections B and C of Agent 4 above, then `DesimSave.cs` (`DsMake`, `DsRepair`). Nothing of part A is needed.

## Agent 6 (2026-12-22): B4 built (b15ed06a07), B5 answered, B5-B10 and C not started
B4 done: `before.Proxy.Dispose()`, then `CreatedSim = null`, undo leaves null once the old body was disposed. A throw is logged with `DsName`.
Passed: ts3fixes build, clearnpc (shape 34/34), householdexempt (mutations 139/139). Not run: ASI build, native selftest, selftest-all, gate, game. No builds.json entry.

### B5, the two questions
- **Does `Sleep(0)` yield inside `sNoYield`?** By code, yes. `sNoYield` is only our own static int: `MayYield` and our route code read it, EA's sleep does not. EA's sleep opcode (case 0x1A6, docs/119) asks only whether the running code is the task's own interpreter state. `CnKillOne` already sleeps inside `sNoYield`. The limit is another one: in a nested native-to-managed call the sleep throws or aborts the game (docs/18), and a try/catch does not catch an abort. [inferred until seen in a game run]
- **What does the drain do with an exception?** [verified, disassembly of the 1.67 exe] `0xD74B20` calls `Dispose` through `mono_runtime_invoke` (`0xEA1090`) with an exception out-pointer. If one is set it goes to the report routine `0xD74100` (read only in part), then `Simulator.DerefObj` still runs and the drain loop goes on. A throw does not stop the drain, and does not come back to us.

### B5, design
One helper, used by `DsMake` and both builds in `DsRepair`:
1. Instantiate; log a throw with `DsName(d)`; `DsHasSim(d)` = good.
2. After a failure: drain once. Drain = `Simulator.Sleep(0)` only when `Simulator.CheckYieldingContext(false) && !sYieldProbe.GetOption2(kNoYield)`, i.e. `MayYield` (RouteBackoff.cs) without its `sNoYield` part. Split that part out, do not copy it. Answer false = could not drain.
3. After a success: drain only when a build failed earlier in this save (a static flag, cleared in `DsBeforeSave`; also set it when `placeholders` > 0, since `sFt4.Flush` can leave a failed build). A drain after every success would cost one game tick per Sim made. Then test `DsHasSim` again.
4. Link gone but the body still valid (`Objects.IsValid(made.ObjectId)`): put `CreatedSim` back. Where the drain cannot run, do the same check in `DsResumeTick`: `sDsResume[id].Old` is that body. It must run before its `s == r.Old` test, and that queue is cleared at the next save.
Open: `CreateObjectWithOverrides` may return the failed Sim. If it does, `Proxy.Dispose()` on it at once needs no drain at all. Not read.

### B6-B10: as in section B above; found while reading
- B6: `DsMake` ends in two places with `DsRepair` (no spot, and after the tries). Both move to the `UD.SaveMake` delegate. `attempt` runs 1 to 3, the repair belongs to 2. `DirectSave.cs:130` and `HhbSave` call `DsMake` too: `HhbSave` uses attempt 2, so today it repairs a household member before any copy check. That call must lose the repair or get the check of C.
- B9: `ClearNpcCore.Repair` has its own test in ClearNpcTest.cs and two mutant lines on the catches: change them together.

### C: design, from the code
- Wait flag `sRpCopy` plus names, reset at the top of `DsBeforeSave` next to `sHhbCopy`. `DsRepair` sets it when the Sim needs the copy and `copied()` is false. After `CnPlan`: `if (sRpCopy && sHhbGame && CnSureNow()) sCnCopy = true;`, exactly as the `sHhbCopy` line.
- `CnCopy` then sets `sCnAsk`, and `DsRefuse` runs again after the copy. There `ask` must be false while the repair waits (no `sCn.Tell()`), and `DsRefuseText` needs its own text BEFORE `sCn.RefuseText`: "save again: the game then tries to repair <names>", with the copy sentence only for `sCn.HasCopy`. If other Sims are lost for good at the same save, do not promise that the next save works.
- `copied()` in `HhbSave` holds the full copy test, `Recheck` included. Lift it to a static method and use it for both.
- `CnSave` returns early without `clearnpc` or `hhbodiless`: add `ShortcutOn("repairlostsim")`, or `sCnName` stays null and no copy is ever made.
- `CnBlock` with `CnTrace` and `HouseholdPlayed` gives the inputs for "never played". Any throw = needs the copy.
- `hhbodiless` OFF (proposal): `DsHouseholdSave` keeps its own build; only for ids in its final `lost` list, with `repairlostsim` ON, call the same repair with the same copy test. A repaired id leaves `lost`. Otherwise the save is refused as today.
- Travel saves and moves: `sHhbGame` is false, so no copy and no repair for those scopes; log it.

Next agent reads: this section, sections B and C of Agent 4, then DesimSave.cs lines 150-400 and 410-560, ClearNpc.cs 48-90 and 236-272. Nothing else is needed before the first edit: not lostsim-static, not UnloadDesimCore beyond `HouseholdFix`, not CloudedSaveBarrier. Build: `node tools/setup/build-fixes.ts`.

## Agent 7 (2026-12-22): B5-B10 built, C not started
- B5 (6d31e241ed): `UD.SaveBuilds.Build` (UnloadDesimCore.cs) holds the rule, `DsBuild` the game part. Every build of a save uses it: `DsMake`, both builds of `DsRepair`, the switched-to member and the `hhbodiless` reset. `DsWait` = `Simulator.Sleep(0)` only when `CanYield()` (`MayYield` without its `sNoYield` part). A good body made after a failure in the same save is kept in `sDsWatch`; `DsWatchTick` links it again right before the write (snapshot step of the save barrier) and once a frame for 60 live frames after it. This works with `repairlostsim` OFF too.
- B6, B7 (db7fc2fb98): `DsRepair` is called once, from the `UD.SaveMake` delegate, attempt 2, after the `CnPageIn` retry. `CbOut` of the spot is always checked. The spot step runs inside `sNoYield`. `HhbSave` no longer reaches the repair, so part C must add that call after its two `DsMake` tries.
- B8-B10 (afca9d1dfe): `ShortcutOn`, `farstate` "take" row, `ClearNpcCore.Repair` hands its throws to a log callback, the undo drops the link in a `finally`, `DsName` everywhere.
- Until C: `DsRepair` refuses everyone but an NPC with `CnPast(d) == null` (household never played). C replaces that block (marked `shortcut:`) with the copy check. `CnPast` was lifted out of `CnBlock`.

Open: the Dispose coming between the write's start and its end is not covered (the write yields or not: not read) [inferred: small]. Whether `CreateObjectWithOverrides` returns the failed Sim is still not read.
Passed: ts3fixes build, clearnpc, householdexempt (139/139), unloaddesim, directsave, farsimt4, desimrefs, deadrefs, belongings, farrepro. The farsimt4 source check of the lost rebuild was already red on this branch; its text is corrected in the B5 commit.
Not run: the new `// mutant:` lines (merger), ASI build (no native change), selftest-all, gate, game. No builds.json entry.

Next agent (part C) reads: this section, "C: design" of Agent 6, section C of Agent 4, then DesimSave.cs `HhbSave`, `DsRepair`, `DsBeforeSave` from `UD.SaveMake` on, `DsRefuseText`, `DsRefuse`, and ClearNpc.cs `CnSave`, `CnPlan`, `CnCopy`.

## Agent 8 (2026-12-22): part C planned, NO code changed (context limit)

Still to do: all of part C, selftest cases and mutant lines (C and B5-B10), fix ledger rows, PLAN.md line, builds.json entry, the checks.

### Read this session
- Copy: `ClearNpc.cs` `CnCopy` -> `ClearNpcCore.CopyRun` -> native `SwKeepCopy` (the same copy `SgKeepWrite` in CloudedSaveGuard.cs uses). It writes `<name>.sims3.keep-<UTC>`, never overwritten, never rotated, and the copy-only save writes nothing. So it is the last saved file. Using it needs NO edit to CloudedSaveGuard.cs (save-audit-fixes-1222 changes `SgKeepWrite` and two other places there).
- Do not use `SgKeepWrite`: it copies during the write, after the repair would already have run.

### Plan (decided, not built)
1. `ClearNpcCore`: `public bool CopyThere(string save, Carry carry)` = `CopyIs(save) && HasCopy && Ask(carry, kKeptOp, 0) == 1`. Stricter than `HhbSave`'s `copied()`: "no old save" (HasCopy false) and a native that cannot say are NOT a copy, so no repair. `CopyRun` already copies again when the answer is not 1.
2. Predicates in Core with tests: needs copy = scope is not NPC, or `CnPast(d) != null`; a throw = needs copy. May repair body = `CreatedSim` null or `!Objects.IsValid`; a throw = unknown = no repair, log. Check right before the repair; a live body is never touched.
3. `DsRepair`: replace the `shortcut:` block. When the copy is needed and `!(sHhbGame && CnSureNow() && CopyThere)`: set `sRpCopy`, add the name to `sRpNames`, log, return false, touch nothing. Travel and move saves (`sHhbGame` false): log, no repair.
4. `DsBeforeSave`: reset both with `sHhbCopy`; after `CnPlan`: `if (sRpCopy && sHhbGame && CnSureNow()) sCnCopy = true;`.
5. `DsRefuseText`: after `Broken`, BEFORE `sHhbNames` (a homeless member is `kHbLost` there, and `HbRefuseText` would say only "quit"): own repair text "save again: the game then tries to repair <names>", copy sentence only with `sCn.HasCopy`, no promise. `DsRefuse`: `ask` false while `sRpNames` is not empty.
6. `ClearNpc.CnSave`: also arm for `ShortcutOn("repairlostsim")`.
7. `HhbSave`: repair delegate = `if (!DsMake(d,1) && !DsMake(d,2, out at, out have)) DsRepair(d, at, have);`. The reset keeps its own `copied()`.
8. `hhbodiless` OFF: in `DsHouseholdSave`, for each id of `HouseholdMake`'s `lost` list, `DsMake(d,2,out..)` then `DsRepair`; a repaired id leaves `lost`.
9. Source shape in clearnpc/run.ts: update 'until part C', 'the repair only after the normal tries' (`ds.split('DsRepair(').length`), the `.Instantiate(` count is unchanged.

### Conflict to settle before turning `repairlostsim` on
Rodney: never remove a broken Sim. `clearnpc` is ON and still removes a never-played NPC after 3 failed saves, also when its repair failed. Proposal: in `CnPlan` pass `on` = false to `sCn.Plan` while `repairlostsim` is ON (not `CnOn()`: it also gates the page-in retry). No default changes. Needs a yes from the main agent.

## Agent 9 (2026-12-22): part C built

Built (`repairlostsim` still OFF):
- `ClearNpcCore`: `NeedsCopy`, `NoBody`, `CopyThere`, `RepairText`.
- `DsRepair`: a never-played NPC is repaired as before; every other Sim (any throw too) only with `sHhbGame && CnSureNow() && CopyThere`; both only with no working body. `sRpWait` / `sRpNames` list who waits; `DsBeforeSave` then asks for `CnCopy`, `DsRefuseText` shows `RepairText`.
- `HhbSave` calls `DsRepair` after its two tries; with `hhbodiless` OFF, `DsHouseholdSave` does the same for its `lost` list.
- `CnSave` arms for `repairlostsim`; `CnPlan` never clears while it is ON (no `OverText`, no `AskText`).

Cases for the test agent (selftest + mutant line each):
1. `NeedsCopy`: NPC with `past` null = false; player scope = true; NPC with a past string = true; scope throws = true; `past` throws = true.
2. `NoBody`: no body = true; working body = false; check throws = false and `threw` gets "body check".
3. `CopyThere`: true only for the same name, `HasCopy`, kept answer 1. False for: other name, null name, no old save (`Copied` res 2), answer 2, answer 0 (older native), carry throws, after `Written`.
4. `RepairText`: copied+only promises "Save again"; copied+not only gives no promise; not copied has no copy sentence and no promise; intact and not intact endings.
5. Source shape: `NeedsCopy` gate comes before `DsWait`, the old-body cleanup and `Repair`, and returns false; `wait` excludes non-game saves and a proven "no old save".
6. Source shape: `sRpWait` and `sRpNames` reset in `DsBeforeSave`; `if (sRpWait.Count > 0 && CnSureNow()) sCnCopy = true;` after `CnPlan`.
7. Source shape: `RepairText` comes before the household text in `DsRefuseText`, `only` = `sRpWait.Count == sCnNamed`.
8. Source shape: `HhbSave` repair delegate = two tries then `DsRepair`; switched-to repair only behind the switch and only for `kHhMake`.
9. Source shape: `CnSave` arms for `repairlostsim`; `sCn.Plan` gets `on` false and `sCnOver` false while it is ON.

Open:
- A failed repair keeps the save refused every time. "Refuse once, then write with a full copy" was NOT applied: the code treats a write without the body as losing the Sim (`StayText`, `WroteText`; desimsave-1211 item 2). Rodney / main agent to decide.
- A repaired switched-to member (`hhbodiless` OFF) keeps any far record; the `HhbSave` path drops it.
- Not tested in game. Not done: new cases, mutant lines, ledger rows, PLAN.md, builds.json.

## Agent 10 (2026-12-22): write re-link and test cases, stopped at the context limit

- fcbf81a00b: every EA write (copy path too) goes through `DsWriteLinked`: `DsWatchTick(false)`, write, log any watched Sim with no link.
- Cases 1-9 and step 1 added (`ClearNpcTest.cs`, `clearnpc/run.ts`): source shape 51/51, wiring mutations 18/18 (run by run.ts), 13 new Core mutant lines killed 13/13 (one-off run). New shape checks are red on cdef412271, 539b69af49 and b2da908b77.
- Point 5 (switched-to repair, `hhbodiless` OFF, far record kept): no duplicate and no loss found by reading. The save flush already wakes every far record before the repair; a record left (kept clouding take) is dropped by `Wake`/`Built` when the description has a Sim, with no rebuild, and every other maker checks `CreatedSim == null` [inferred: not every reader traced]. Left as is. Remainder: the far career gains and the reserved car of such a record are not handed back before that write. Fix if wanted: in the `lost.RemoveAll` of `DsHouseholdSave`, on success `if (sFt4Desc.ContainsKey(id)) { sFt4.Drop(id, sFt4Ops); DsCareer(id, r.D); }` as `HhbSave` does.
- Checks run: ts3fixes build, clearnpc, savebarrier, saveguard, farrhl1, householdexempt (the last four before the test-only commit).

Still to do: fix ledger rows, PLAN.md line, builds.json entry (register the package with a lane tag), checks unloaddesim, directsave, farrepro, farsimt4, desimrefs, belongings, deadrefs, `builds.ts check`, then pr-preflight against c12459cb1b and read every warning (the push of fcbf81a00b printed "pr-preflight warns" again; unread).

## Agent 11 (2026-12-22): records and checks, no code changed
- 8d683a2153: ledger rows for B, C and the write re-link, PLAN.md line, builds.json `ts3fixes.package.lostsim-1222-steam167` (tag lostsim-1222, lineage lostsim, not registered for repin, no queue repinned).
- Selftests passed: unloaddesim (142 shape), directsave (38/38), farrepro, farsimt4, desimrefs (35/35), belongings (21/21), deadrefs; `builds.ts --self-check` ok.
- `pr-preflight --base c12459cb1b --maintainer --no-prs`: no problems; only the report-only log-sinks note over all queues.
- Left: static review, selftest-all, gate, game run, merge.

## Refuse once (2026-12-23, `bugfix/repairlostsim-refuse-once-1223`)

- Answers the "failed repair keeps every save refused" open item for NPCs (Rodney 2026-12-23). An NPC (never played) that cannot be repaired refuses one save with a warning; the next save attempt writes without that Sim after a safety copy of the old save; no copy = stays refused. Household, selected, played and unknown-scope Sims: unchanged.
- Copies pile up: `<save>.sims3.keep-<UTC second>` (savewrite.cpp:505), never deleted or rotated (savewrite.cpp:433), no count limit; same second reuses the file (:507).
- Queue `repairlostsim-once-smoke-1223`, not run. Design: docs/handoff/repairlostsim-refuse-once-1223.md.
