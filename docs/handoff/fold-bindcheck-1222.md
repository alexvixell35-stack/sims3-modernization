# fold-bindcheck-1222: native review findings of the clouding fold

Branch `bugfix/fold-bindcheck-1222` from `merge/clouding-fold-1221` @452f90531f. All five items are done in the code; nothing was run in the game.

| # | Status | What changed |
|---|---|---|
| 1 | done | `ClBindRows` returns a separate count `*want` (`g_clBoundW`) of the rows that had to bind. `ClLoadNowRc` compares the bound rows with it, never with the capped `g_clBound` list. The log line "bound N of M" now has M = `*want`. |
| 2 | done | `ClSnapApply` ignores a copy job whose source, size or time is not the one of this load. |
| 3 | done, no own test | The defer branch calls `ClLqPub`. |
| 4 | done | `g_clOmitN` is cleared in `ClQuitImpl`. |
| 5 | done | `ClCarryFileRes` reads only through `ClSnapHeld` (snapshot of this load, size and time as pinned). `ClSnapTake` deletes a leftover file first. |

## Item 1: which rows count
- [verified, disassembly 1.67] Bind `0xD7EC50` returns 0 when the id still has a script handle (maps host +0x1658 and +0x1678, tests `0xD7EC97` and `0xD7ECC3`), when managed `BindLoadedObject` throws or returns false, and when the post-load call throws or returns null.
- [verified, decompiled script] `BindLoadedObject` returns false when the saved script is null, for example when the class belongs to a removed mod.
- Counted, so one failure gives -24: a refused row whose id had a handle before the bind. The saved script exists and would be lost.
- Not counted, as EA leaves them unbound too: object gone, no component, component +0x20, saved script null, bind or post-load that throws.
- A lot with objects but 0 counted rows still gives -24, as before. A lot whose only script rows are all null is therefore still refused.
- [inferred] The two map offsets are the same on EA 1.69; other native code already uses +0x1658 there without a build test.

## The caller on -24 (read in code, no change needed)
- `ClRowEnds(-24)` is false: `ClDoneImpl` keeps the row, its defer mark and its reserved ids. The save's .nhd is only read, never rewritten or dropped.
- `CslLoadNowLeft` finds saved objects on the lot and calls `SgNoScript`: the lot is not loaded a second time, the next save is refused once, and later saves go on after a full copy.

## Page-ins later in play (was open, now fixed)
[verified in code] The managed side did not catch a partly bound lot before its row ended. `CbPageIn` (CloudedBorn.cs) calls `SgLoaded` (CloudedSaveGuard.cs), which for a deferred lot only counts object ids (`SgRowLost`) and compares a census only for re-clouded lots. Then native `Done` ends the row; `CbJudge` runs after that. An object whose script bind was refused still has its id on the lot, so it passed.

Only deferred rows (source: the save's .nhd copy) bind in native. Page rows and born rows are not touched by this check.
- `ClPageInEnd` uses `ClLoadNowRc` with the same counts, so the one-call, sliced and load-now paths all end in -24. Managed code never slices a deferred lot today.
- -24 keeps the row, its defer mark, its reserved ids and its .nhd source (`ClRowEnds`). The row gets `CL_UNBOUND` (session only, never written): `ClPageInPrep` answers -24 without loading, because a second load would double the objects.
- `SgPageInEnd` sends -24 to the existing path `SgNoScript`: `SgHold` stops every second load, the next save is refused once, and later saves go on after a full copy. This is the outcome load-now already had.
- `ClExportPageIn` returns -24 instead of 0. Its caller has no managed step; the next managed page-in of the lot, also the save's retry, gets -24 and reaches `SgNoScript`.
- A deferred page-in without a reader binds nothing, so it now ends in -24 too. Before, its row ended and `CslBlindIn` marked it; both end in `SgNoScript`.

Not verified in the game.

## What a save after the one refusal writes (traced in code, OPEN: needs a decision)
The new save does not hold the lot's original data. Same answer for a later page-in and for load-now: both end in `SgNoScript` with the row kept.
- [verified in code] The second save is let through (`SgNoScriptRefuse`, `NoScriptRefuses`), and `SgKeepWrite` calls EA's write. No code of ours puts the .nhd copy into the save: the only writer that does is `ClCarryWrite`, off in the shipped ini (`CarrySaveArmed=0`), and with it on `CarryTouched` refuses a lot with live objects.
- So EA writes the live lot: its objects are there, the refused saved script is not. [inferred] For that object EA writes the script that holds its id now, or -1 / -1 without one.
- Fixed: the lot was listed as a normal deferred lot of the new save, so the next load took the partial lot as whole. `CslStage` now leaves out every `sSgNoScript` lot (log: `without saved scripts N`). A carried lot stays listed: its record is the original one. A lot that is not listed is not deferred: the next load loads it whole, as EA does (the same path as re-clouded and household-target lots). This does not bring the lost scripts back. The kept row itself is session only and is not written (`ClManifestWrite` skips it).
- The original stays only in the full copy `<name>.sims3.keep-<time>` made before the first such write (`SwKeepCopy`).
- Gap, OPEN, not fixed: a Save As over another existing save replaces it without a copy. Tracking the copy per save name does not close it:
  - [verified, decompiled script] `OptionsModel.SaveGameSynchronous` calls `GameUtils.DeleteSaveFile(name)` right after the player's yes, before `LoadSaveManager.SaveGame`. `LiveModeState` (forced save of a town move) and `PassportWizardModel` do the same.
  - `SwKeepCopy` runs in the info step of `SaveGame`. The old save is gone by then, so it answers 2 (no old save of that name), with or without a mark for the lot. [inferred] The native delete removes the folder; its code was not read.
  - A save without that dialog goes to the name in use, so a mark per name only adds copies of saves that are partial already.
  - A fix has to copy before the delete: hook those three `DeleteSaveFile` calls (not the delete button of the main menu, `MainMenu`), and when `sSgNoScript` or `sSgShort` has a lot, copy `<name>.sims3` first. It needs a native call that copies a save by name, and a decision on what happens when that copy fails (skip the delete, or go on with a warning).
- A trip or a town move is never refused; it writes the live lot too.

Options, not chosen here: (1) keep this rule and close the Save As gap (copy before EA's delete, see above); (2) refuse every save until the world is loaded again, which changes how often a save is refused; (3) write the original record through the carry writer: no refusal, but changes made on the lot since the load are lost, and that writer is not proven in the game.

## Checks
Page-in fix: ts3fixes compiled with `build-fixes.ts` (TS3_REF_DIR set to the main checkout), `bornensure/native-check.ts` (native selftest build, --clouded, one-call, export and sliced begin), `saveguard/run.ts` and `hook-sites --check`. The sliced last step is covered only through the shared `ClPageInEnd`, not by a whole sliced load. `cslreader` and `recloud` were not run: both run their own mutants, which are waived until 12-25.

Left out of the list: `saveguard/run.ts` has a source shape check that fails without the fix; `CslStage` itself runs in no offline test.

Earlier items:
Native selftest-only build with all five items: ok. `hook-sites --check`: exit 0. The commits were split afterwards, so the states between them were not built. Not run: full selftest, gate, mutants, game. No counter used, no build registered.

## Left
- `g_clBound` holds 8192 indexes. Of a larger lot the rest gets no `PersistPostLoad` from ts3fixes (`CslAfterPageIn`).
- PLAN.md, docs/51 and the fix ledger are not updated; the fold has to do that.

## Pre-mortem
- A bind that throws for our own reason (a wrong index) counts as "EA leaves it" and only the later managed checks can see it.
- A stale snapshot job leaves its file on disk until the next snapshot; nothing reads it.

## Selftests savecomplete and cloudedcensus
Both failed since 407f53ed1d (not 6b1a2f609e): it gave `DvRecheck` an argument, and both source shape checks looked for `DvRecheck()`. The barrier order is unchanged, so only the two patterns were updated. The savecomplete check no longer accepts a write without the recheck. By hand: the write placed before the snapshot, and the write removed, each fail savecomplete with the barrier line; both reverted.
