# fold-clear-npc-1222: clear a lost NPC from the save

Status: **the clear is wired, `kClearLostNpc` (shortcut `clearnpc`) default ON.** Nothing was run in the game. First refused save: copy and a message. Next save: EA's `KillSimExecute` (cached reflection delegate), description disposed, save written. A clear that stops halfway sets `Broken`: every later save EA can refuse is refused until a load. Not covered: trips, the town move and holds, where EA ignores a refusal.

## Review fixes 2026-12-22: findings 1, 2 and 4 built, not run in the game
**Do not release before the game test: the switch is ON.** Findings 1, 2 and 4 are built and compiled (selftest clearnpc has their cases); 3 and 5 to 9 are as written below, except the tests of 8, which are in.

1. BLOCKER, confirmed [read]. `DsMake`, homeless branch: `FrbAt(ownFirst=false)` goes to `FrbFind`, which has no candidate without a home, so it answers false; `if (lotOut) return false` (and `!c.HasAt`) then leaves before `Instantiate` on all three tries. `why` is kMakeFailed, `CnBlock` passes, `CnHomeIn(null)` passes. The same hole is wider:
   - with a home, a throw in `EntryPoint()` or `GetPositionInRandomLot` also skips `Instantiate`;
   - `kReadThrew` never reaches `DsMake` at all, and `Blocked` lets it through;
   - with a home that is out, `CnHomeIn` can page the home in right before the kill, although the tries failed while it was out.
   Edit: `ClearNpcCore` gets a per-save count of failed real calls (cleared at the start of `DsBeforeSave`). `DsMake` counts a try only after `d.Instantiate(at)` was reached and gave no Sim, and only if neither the home nor the lot at `at` is out after the call. `Blocked` refuses below `UD.kSaveTries`. `CnPlan` gives `Note` only the ids with all tries, so the copying save and the clearing save both had real tries. Also `CnBlock`: `DsHome(d) == null` and no `HasAt`, or `CbOut(lot at c.At)`, blocks. `CnHomeIn` must not page in and then kill: a home that is out blocks.
   Page-in: in `DsMake`, when `lotOut`, call `CbFirst(lot, "save lost rebuild")` on every try and read `lotOut` again (it is the call the homes already use; it swallows its own errors and leaves the lot out on failure). On every try, not only the later ones, or three real tries are never reached.
   Corrected 2026-12-22: an NPC whose data read throws (`kReadThrew`) MAY be cleared (Rodney's "stays unreadable"). Its lot is paged in first, then the read must throw on 3 tries, at both saves, with the copy present; one throw is not enough. A homeless NPC with no `HasAt` stays refused: open.
   Built: `ClearNpcCore.Tried/Tries/Note`, `CnReal`, `CnPageIn`, `CnReadAgain`. A try made while the lot was out is not counted; the lot is paged in and the try is made again.
2. MAJOR, confirmed [read]. `HeldSaveScan` fills `sHeldNeeded` earlier in the same `DsBeforeSave`, and nothing empties it before `CnPlan`. But the scan swallows a throw halfway, and `HeldDads` returns early when its reflection fields are missing: the list can be incomplete without a sign. Edit: the "still needed" line in `CnBlock`, plus a "scan complete" flag that blocks when it is false. Built: `ClearNpcCore.Needed`, `sHeldScanned`.
3. Stays ON. Basis: Rodney 2026-12-21, all clouding ON after v0.3.6, fix issues found. **A game test is required before any release.** PLAN.md has the row (top of the log).
4. MINOR, confirmed [read]: `CnClear` checks and kills one id at a time. Edit: first a loop over all ids with scope, `CnBlock` and `CnHomeIn`; any reason = nobody is cleared; the check inside `sCn.Clear` stays. Built: `ClearNpcCore.ClearAll`. A homeless household's teen or older that is lost too no longer counts as the one who stays with the children (`sCnLost`), or the second kill would be blocked after the first.
5. A cap on Sims cleared at once: not to be built, waits for a decision.
6. Counters (copies, clears, Broken): not reserved. `node tools/registry.ts reserve fixes 3 --by <who> --what <text>`.
7. clouding-fold-1221.md updated. The PLAN.md row is in.
8. Tests to add: put the new decisions in `ClearNpcCore` so ClearNpcTest.cs can run them: too few real tries, needed Sim, incomplete scan, second id blocked = first not killed.
9. Repro queue: not written. A search found no harness switch that makes one rebuild fail; `desim_save` (ts3agent DesimSaveHandlers.cs) only fades NPCs that have a home. Two test-only arms are needed (homeless NPC claimed as lost with its last spot on a clouded lot; `Instantiate` failing for one chosen NPC), refusing household, selected and unknown scope. Then `node tools/harness/test-audit.ts --at write <queue.json>`.

Run: ts3fixes compile, selftests clearnpc, deadrefs, directsave, unloaddesim, farrepro, farsimt4, desimrefs, belongings, saveguard. Not run: gate, selftest-all, game.

Second review 2026-12-22, built, not run in the game: a pet no longer counts as the one who stays with a homeless household, whoever is cleared (`ClearNpcCore.Abandons`, EA's `Urnstone.CheckForAbandonedChildren` [read]; its stray-pet household is left out, as EA does); a failed read counts only with the lot in (`CnRealRead`); a failed make does not count with a leftover body or while another build of the Sim runs (`ClearNpcCore.RealMake`, `sFi.Building`).

## A game test must show
1. Save 1 with one NPC forced unreadable: log `clearnpc: copy lost=1`, `clearnpc: copy ok`, the message, old save unchanged, copy present.
2. Save 2: `clearnpc: cleared`, save written; after a load the NPC is not in the town, no urn, family tree shows it dead, relatives and household fine.
3. The same for: an NPC the player knows (mausoleum: the urn ends within 3 ticks; and a town without one), the last member of a clouded home, a co-worker or boss, an NPC with a car.
4. Household or selected Sim unreadable: never cleared, save refused. Forced throw in the kill: `BROKEN`, saves refused until a load.
5. `scriptErrorsMax: 0`; household save data untouched.

## Left and unverified
- [inferred] `CreateDelegate` on the internal class works in the game's Mono; the urn's Dispose runs inside the 3 ticks; the page-in of the home works at this point of a save; an attached far career (`sFc`) drops itself because the description is invalid.
- A car away from home is destroyed, one at home stays.
- Static review, gate, full selftest, queues, build registration: not done. Mutant-running selftests (directsave, savebarrier, deadrefs, householdexempt and others) skipped, so their source-shape checks are unknown.

Decided 2026-12-22: copy at the first refusal, clear at the next save of the player (`kLimit` = 2, counted per Sim: a Sim lost for the first time is not cleared on another Sim's copy). "No old save" (13 answers 2) counts only when the file was also missing at the save before.

Choices made while wiring: any medical job blocks while `medalarmnull` is off (the alarm itself is not read); a missing Genealogy, SkillManager, TraitManager or CareerManager blocks; CelebrityManager is not looked at.

Mutants: tools/selftest/householdexempt/run.ts runs its own (139 of 139 killed); it was run once here without knowing that. No other mutant run.

The text below is the older plan; steps 1 to 4 and the block list of step 6 are done.
Branch `feature/fold-clear-npc-1222` from 59e4d53e15, with 78c0ea59ac merged in. Rule: "Rodney's decision on a Sim that stays unreadable" in clouding-fold-1221.md. EA's side: `.claude/ea-bodiless-removal-1222.md` in the main checkout (uncommitted).

Done: `mods/ts3fixes/src/ClearNpcCore.cs` and `tools/selftest/clearnpc` (passing error, permanent failure, household and selected as one scope answer, unknown scope, copy failed, pregnant, throw midway, early return). "Selected" is only a scope answer there: the game-side scope test still has to be written and pinned.

## Order of the safety copy (chosen, not built)
Refuse the save, make the copy, clear at the next attempt.
- [read] The path of the old save is known only in native `SaveInfoHook` (savewrite.cpp), and no call makes the copy earlier. A save refused in managed code never gets there, and today's strict arm goes on to write after a good copy. So **either order needs a small native change**: a copy-only arm.
- Not both in one attempt [inferred]: the copy run should come after the settle (ClSavePre logs an error when it finds open work), and the clear belongs before the settle.

## To build, in this order
1. Done: native copy only, see the next section.
2. `DsDecide(d, out why)`: scope read throws = kScopeUnreadable; `DsFades` = kFadeStuck; any later throw = kReadThrew; `n.Lost` with kRsYes after `SaveMake` = kMakeFailed. Four callers: SaveMake, `DvBeforeSave`, `DvRecheck`, `DvTick`.
3. `DsBeforeSave`, after `SaveMake`: `Note(attempt, lost)`, `Blocked` per id, `Plan`. The answer kClear: clear, leave the id out of `names`. kCopy: return null with a flag set; `HeldSaveEnd` must NOT run (nothing is written). kRefuse: as today. A household member in `hhLost` counts as blocked. Household half: at "household" in `Blocked`.
4. The attempt number and the save name come from `CbSaveHook.SaveGameHook` (CloudedBorn.cs, `LoadSaveFileInfo info`; the name field was not read). `SbRunRedo` runs `DsBeforeSave` a second time inside one attempt.
5. `SbRunOnce`, the `write` delegate: with the copy flag, after `SgRefuse`: arm (not armed = return 11, never call `ea`), `ea()`, op 13, `Copied`, tell the player that the next save removes the named Sims. Set `carried = 0`, or `SbRunRedo` writes again at once. `Written()` after every write with result 0.
6. `Broken`: checked first in `DsBeforeSave`, refuses every game save, own text ("go back to your last save"). `Reset(GameStates.IsTravelling)` from `DsReset`; `Good(id)` from `DsBuilt`.
7. Scope test for the clear: household if `DsScope(d)`, `PlayerDescRead(d)`, or `PlumbBob.SelectedActor`'s description is d. `PlayerDescRead` also answers household when no household is active; `DsScope` does not.
8. Block list and call order: section 5 of the EA note ("Preconditions", "Refuse instead", "Call order"). Also refuse while `CreatedSim` is not null.
9. Own claims, right before the kill: take the car from `sUdCar` and `sFt4Car` first (`Ft4Ops.Forget` forgets it when there is no body), then `sFt4.Drop`, `sDs`, `sDsResume`. Stashed items already lie in the family inventory of the NPC's household; for its last member they end with it. StashBook has no call that forgets one id.
10. EA's early return for a known Sim: with an urn the damaged description stays in the save, so end the urn; its Dispose may run only in the next tick (as the drain loop in `DsBeforeSave`).
11. Switch: own `[Tunable]` in Instantiator.cs, `ShortcutOn` case in Fixes.cs, list in FarTake.cs `sUhSw`. The feature (`kCloudedDesimStub`) is ON by default, so this one follows. Off = today's refusal.

## Wiring plan (static reading done 2026-12-22, no game code written)
**Telling the saves apart is possible** [read: OptionsModel.SaveGameSynchronous, LiveModeState, PassportWizardModel, Passport]:
- Trip, town move and hold: `travel` and `kind`. The Passport and forced town saves run through `SaveWhenModalExits`, autosave through `AutoSave`: all are `kBackground`. So only `kind == kGame`, `!travel` and `!sCarryRedo` may copy or clear.
- Save As over a name is `kGame` too, but EA has called `GameUtils.DeleteSaveFile` before our hook, so the file is missing. A new name looks the same. `ClearNpcCore.Sure(name, exists)` allows a missing file only when it was missing at the player's save before too: the first such save is refused as today. `exists`: loop over `new WorldFileSearch(1u)`, strip `.sims3`, compare in lower case (as EA's `SaveFileNameExists`); a throw = name null = refuse.
- Name: `info.ID` in `CbSaveHook.SaveGameHook`. Not `OptionsModel.SaveName`: a plain save writes under the ID of the loaded save.

Steps:
1. `SaveGameHook`, before `SbRun` and only when `!SbBusy()` (a second save may come in while the first sleeps): store the name and add 1 to an own attempt counter. `sSgSave` does not work: `SgBegin` adds to it after `DsBeforeSave`, so a refused save never counts.
2. `DsDecide(d, out why)`, with `DsDecide(d)` kept as a wrapper: directsave/run.ts pins that text in `DvBeforeSave`. Only `SaveMake` in `DsBeforeSave` needs `why`. A Lost id whose last rule was kRsYes = kMakeFailed.
3. `DsBeforeSave`, after `SaveMake`: any name from the household pass, or `hhLost`, blocks. Sets `sCnCopy`; reset it at the start of the method.
4. `SbRunOnce`: `bool copy = noSim != null && sCnCopy` as a local; with it skip the early `DsRefuse` return and let the settle run. In the `write` delegate, after the `SgRefuse` line and whatever `CbLive` says: `if (copy) return sCn.CopyRun(name, CloudedIc.Carry, ea, out done);`. It must never fall through to `SgKeepWrite`: that would write the save without the Sim. After the `finally`: `if (copy) carried = 0;`, then the dialog. `r == 0`: `Written()`. `kThDry` is not 0, so a hold does not count.
5. Dialog when `done`, title "Save not written": "The game could not restore these townspeople: NAMES. A backup copy of your last save was made. Save again and the game will save normally, but they will be gone from the town, as if they had died." Not done: today's `DsRefuse` text. **Show it only once the clear exists; until then it is not true.**
6. The block list can use `d.IsPregnant`, `d.AssignedRole` (Roles.Bouncer, Pianist, KissingBoothAttendant), `d.Occupation as Medical` with `ShortcutOn("medalarmnull")`, `Urnstone.FindGhostsGrave(d)`, `Relationship.GetRelationships(d)`, `d.TeenOrAbove`. EA's kill: `Sims3.Gameplay.StoryProgression.KillSim` is an **internal** class, so our code cannot name it as things are. `PUB_REF` in tools/setup/build-fixes.ts makes one type of the reference copy public (`Lot.IObjectCache` today, a nested type); whether tools/setup/publicize.ts also handles a top-level type was not read. `Urnstone.KillSim` is another class.

With `kLimit` = 2 save 1 is refused and copies, save 2 clears.

## Native copy only: the call
The existing `Ts3Fixes.CloudedNative::Carry` (`CloudedIc.Carry(op, lo, hi)`); no new export, version or counter. The handshake is the answer to op 12.

| Call | Answer |
|---|---|
| `Carry(12, 2, 0)`, right before `ea()` | **2** = armed as copy only. 1 = an older native took it as the plain arm and would WRITE. 0 = the save hooks are not in. Anything but 2: do not call `ea()`; after a 1, the plain arm stays for the next save (one extra copy) |
| `ea()` | not 0. 11 (`SW_KEEP_REFUSED`) from native after the copy step, whatever the copy gave; another code when EA's info step failed itself |
| `Carry(13, 0, 0)`, in a `finally` | 1 = copied. 2 = nothing to copy, no old save of that name. -1 = the copy failed. 0 = not reached, no copy. It also ends a copy-only request that no save has used |

- Only 1 and 2 let the next attempt clear, and only with a write result that is not 0 (`ClearNpcCore.Copied` does this).
- One request is for one save. It ends at the info step, at the end of `SaveGameHook`, at op 13, or when op 12 arms something else. It has no time limit: a request that ran out would let the save be written. So a managed path that arms, never saves and skips op 13 costs the next save one refusal; that is why op 13 belongs in a `finally`.
- **Use it only for a save EA can refuse** (`!CloudedSaveGuardCore.Written(travel, kind)`). EA ignores the result of a trip and of the town move, and the info step of a trip names the working copy, not the old save (docs/51).
- **Do not use it for Save As over an existing name or for the Passport save**: by the comment in `SgKeepWrite`, EA has deleted that old save before the info step. Op 13 then answers 2 and the refusal leaves no save of that name [the comment was read, EA's code not].
- A failed copy also counts in op 14 and logs "REFUSED, the full copy failed", as the strict arm does.
- Two cases of the shared copy no longer read as fine, for the strict arm too: Windows cannot look at the old save (was 2, now -1), and the listing of a folder breaks off (was a whole copy, now a failure; this one also covers the backup copy).

## Limits found
- [inferred] A Sim whose scope or listed preconditions cannot be read stays refused. The clear helps mostly where the rebuild fails or a read outside that list throws.
- A stuck fade is told apart but never cleared: EA's kill destroys the same body and would probably stop halfway [inferred].
- One Sim that may not be cleared keeps the save refused, so then no other is cleared either.
- `CbLotHook.MoveOutHook` (CloudedBorn.cs:3374) handles a move-out of a lot that is out; whether it covers the last member's death was not read.

## Checks
After `CopyRun` and `Sure`: selftests clearnpc, saveguard, unloaddesim green, ts3fixes compile rc 0, `hook-sites --check` rc 0. No mutants, gate or game run.

Before that:
Green: selftests clearnpc, saveguard, unloaddesim. The native step: `build.cmd` with its selftest and `hook-sites --check` green (cases in clouded-test.h after the strict ones: copied, no old save, copy failed, next normal save, unused request). Not run: directsave, savebarrier and deadrefs (their run.ts always runs its mutants, and mutation runs are waived; no file with existing code was changed by that commit; the native step changed savewrite.cpp, its new `// mutant:` lines were not run), the ts3fixes package compile, full selftest, gate, game. These also were not run on the merge of 78c0ea59ac. No build, counter or switch registered. Nothing is running.

## Pre-mortem
- savewrite.cpp is also edited on bugfix/fold-bindcheck-1222 (copy tracked per save name): merge `SwKeep`, `SwKeepCopy` and `SaveInfoHook` by hand, and keep the copy-only return after the strict one.
- Another mod displaces our info hook: a copy-only save is then really written, without the Sim and without a copy. `Copied` answers false, but the file is written.
- The kill is not atomic. A trip after a kill that stopped halfway still writes the working copy, because EA cannot be refused there.
