# Save guard: fixes for the review findings (2026-12-13)

Branch `bugfix/save-paged-empty-fix2-1212` from 661e0bb02, worktree of the same name (`game-copy` junction: unlink only). Review: `save-empty-lot-review-1212.md` on `review/save-empty-lot-1212`.

**State: F5, F2 and F7 are built and compiled (2026-12-13), not run in the game, see the marks; the rest is design only.** F8 is answered. Build the design below in order F5, F2, F3, F4, F7, F1, one commit and push each. Never commit on `bugfix/save-paged-empty-1212`.

Lenovo (dev PR #3, read 2026-12-13): no answer and no branch yet for the F1 design.

## F8: answered [verified, read in the decompiled gameplay code]
- `OptionsModel.SaveGameSynchronous` shows EA's error with the code and returns false for every result except 0. Quit to Windows with save, quit to main menu with save and the prompted save all test that bool: **the game does not quit** after a refused save.
- Save As uses the same call. Our 11 comes back before EA's native write, so no partial file is made by us [inferred from `SbRunOnce`]. `LoadFileName` and the metadata stay as they were.
- The result is ignored by: the move to another town (`MovingWorldUtil.SaveGameForWorldMove`: false means the same as "continue without saving", the move goes on), the Passport saves, `LiveModeState.SaveWhenModalExits`, `AutoSave` (soak test), and travel (`SaveTravel`).
- Open: after a refused save the town move goes on and the progress since the last save of the old town is lost. Every EA save error does the same. Idea: stop the move when the player chose Save and it failed. Not built, callers `MovingWorldsModel.TriggerSaveAndTravel` and `InWorldSubState`.

## Design
**F5 (built 2026-12-13)** `SgIsShort`, branch `Source == null` with `st == null`: after `CbStateMk` call `CwtPassAdjust`, `CbPageInTreeMerged`, `CbLeftDuringWait`, as `CbFinish` does. `CwtPassAdjust` removes its delta (`sCwtPassDeltas.Remove`): add a "keep" argument for this look, else a refused save takes the delta from the later `CbFinish`. Do not call `CbSettleKept` (it moves objects); `SgKeptPieces` stays.

**F2 (built 2026-12-13, short lots only; the map for out lots comes with F1)** One setting: `[Tunable] kCloudedSaveRefuseShort = false` in `Instantiator.cs` plus the `TUNING_XML` line in `build-fixes.ts` (`tuning-defaults.ts` checks both) and `PINNED_TUNING` in `release-defaults-check.ts` = False. Test builds: `build-fixes.ts --on kCloudedSaveRefuseShort`. Remove the static `kRefuseWhileShort`.
- Replace `e.Refused` by "asked in an earlier save": a save number that goes up in `SgBegin` unless `sCarryRedo`, and lot -> number of its first refusal. Two maps, one for short and one for out lots: a lot asked as out must still be asked when it is short later.
- false: refuse once per lot, later saves write, log and count every time. Today `SgBegin` drops the entry, so later saves are silent; keep the entry.
- A new verdict for the same lot replaces the old entry. A healthy one clears the entry only when it was already asked, with a log line; objects back clear it always. Reason: loss in play, then re-cloud and an equal page-in would otherwise write the loss without asking.

**F3** Native `ClDoneImpl` drops the row when `now != 0` for every rc. Drop only for rc 0, for -21 with objects, and for a lot that is gone (`now < 0`); else keep the row, so the page is not pruned. All three places that use the condition (defer count, row, imposter).
- **Trap:** with the row kept, `KeepBeside(.., retry)` accepts `objects >= seen`, so the next retry loads the page BESIDE the partial objects = duplicates. Keep a managed set of partial lots (rc -20 or -99 with objects on the lot); `CbPageIn` returns false for them; cleared in `SgShortReset`.
- Add an `SgEntry` with `SgSource` for such a lot so the write names what is missing.
- `clouded-test.h` covers rc 0 and -7 only: add -20 and -21 with objects.

**F4** `SgJudge`: remove the `!sSaveBarrier` return. Outside a save a short lot logs and counts (new counter), the entry stays and the next save asks. Cost: one more `RcCensus` per page-in in play.

**F7 (built 2026-12-13, `SaveGate` in `CloudedSaveBarrier.cs`; cleared in `SbReset`; `DisposeSaveHook` does not thaw while another save runs)** Enter / leave around `SbRun`, with a time stamp refreshed in `SbPass`, `SbPagedNote` and the `SgRetry` loop. Inner normal save: 11 and one line. Inner TRAVEL save: EA ignores 11, so wait with frames for the outer one (ceiling 30 s), then go ahead. A stamp older than 60 s is free: a destroyed task may never run its `finally`, and a plain flag would then refuse every later save. Clear it in `SgShortReset`.

**F1** The kept-row path exists: native `ClManifestWrite` writes a row that is still out ("save kept paged"), keeps its page, and the reload pages it in.
- First save: refused, lots named. Later saves with the setting false: written when every out lot is proven AND was asked; logged and counted (new counter). Else refused.
- Proof in native, new `ClCarryImpl` op before the switch test (12 is free; older natives answer -1 = not proven): needs `ClDir`; paged row: `CoPageReady`, then `ClPageFile` returns NULL; born row or `CL_SAME`: the world file has the recorded size and time and the row is no refill; deferred row: never, `ClManifestWrite` skips it and only the old save holds it.
- Still blocked for good after this: deferred lots, and a game that was never saved if it has no guid before its first write (then no manifest is possible). Not read: when EA makes the guid. Both need the Lenovo design.
- A partial lot written this way can come back with duplicates at the reload (the trap above, the managed set is gone then). Decide: refuse it always, or carry the mark in the row.
- Household-born lot: by rule never born or clouded. `CbClearEnsure` returns -7 for the active household's lot and for the active lot only if a move-in page-in failed first. So possible only after another failure [read in comments and the predicate, `CbLotHook` not read].

## Also needed
- Counters: two (losses in play, lots saved as their page) through `tools/registry.ts reserve fixes 2`. 9333 and 9334 are taken by the guard.
- Selftests that pin the changed text: `saveguard`, `savebarrier`, `savecomplete`, `recloud` (§205), `householdexempt/run.ts:117,121`, `cloudedcensus/run.ts:222`, `unloaddesim/run.ts:138`. Mutant lines for every rule.
- F10 (retry spam and 5 min backoff) was not in this task.

## Second half, built 2026-12-13 (not run in the game)
Points: reload takes every paged row of a live lot; F3; F4 (counter 9335); F1 (refused every time, reason per lot); beside check by id; town move; background saves.
- **The town move is not seen by `TransitionSave` [verified, read]:** EA saves before it sets `MovingWorldName`. `SgSaveKind` reads the call stack (`SaveGameForWorldMove`). The save is not a travel save for the freeze: the game goes on, so it thaws.
- Background = `SaveWhenModalExits` and `AutoSave`. EA shows its error dialog for these too, so the refusal is not fully unseen. Until the player saves, each of them is refused.
- `identity collisions=` stays a native log line: managed code cannot read the count. `doubled=` is a plain line too; neither is in the harness `NEVER_LOG` list yet.
- The beside check hides a loss of a class the page also has (a dropped twin looks the same).

Open:
- Partial lot: every normal save is refused until the world is loaded again. A travel or town-move save writes it with its page AND the partial objects: doubled at the reload.
- Deferred lot still out at a travel or town-move save: no manifest row, so it has no page. Only the earlier save holds it; the log line says so.
- A lot saved whole without this mod after an earlier manifest gets its page beside it (doubled).
- Native rules (`ClReloadTakes`, `ClRowEnds`) have selftest cases but no mutant marker and no mutant run: `clouded.cpp` has no check command besides a full compile.
- Not done: PLAN.md, fix ledger, registry row text for 9335, `selftest-all.ts`, gate-check, build registration.

A game test must show:
1. Return from a trip: `manifest-read ... nearest earlier` with the paged lot in the set and paged in after it.
2. Partial load: `loaded only in part rc=-20`, the page file still there, no second load, r=11 at each save.
3. A loss in play: `kind=play`, 9335 + 1, then the next save refused once.
4. `saveguard-fail`: every save r=11 with the lot and its reason; after `saveguard-on` the save works. With a spawn plus a native-only object beside: no `beside-lost=` / `doubled=`, `identity collisions=0`.
5. Town move: `kind=move save`, not refused, 9334 + 1 with a lot out, the game goes on after it (thawed).
6. Passport or modal save with a short lot: `kind=background save` refused, then the player's first save refused, the next one written.
