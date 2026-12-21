# 2325: chocolate fountain stays "being cleaned" after a reset during Clean (fountainclean)

Status: built from code, default ON since 2026-12-21, **not yet run in game**. Switches `fountainclean` (non-household Sims) and `fountaincleanhh` (household, selected and unknown-scope Sims), tunings `kFountainClean` / `kFountainCleanHousehold`. Counters 12640-12644 (block 12640-12699 reserved by hand, `kCounterSlots` 12700). Found by the angles-D sweep of 2026-12-21 (reset-safety variant of the claim-then-partial-release shape).

## 1. EA code [verified, decompiled]

`ChocolateFountain+CleanOut.Run` (store object):

1. returns false when `Target.mBeingCleaned` is set;
2. routes to the fountain and checks the surface; each early return frees the table slot;
3. sets `Target.mBeingCleaned = true` (the claim), `StandardEntry`, animates the clean, creates a trash bag and carries it to a can (`TrashPile.PutHeldTrashInCan`, a route);
4. normal end: `StandardExit`, `mBeingCleaned = false`, frees the table slot.

`CleanOut.Definition.Test` refuses the fountain while `target.InUse || target.mBeingCleaned`. `CleanOut` has no `Cleanup` override and `ChocolateFountain` has no `DoReset` that clears the flag, so a Sim reset or an exception during step 3 keeps it. `mBeingCleaned` is a saved field of the fountain, so the fountain can never be cleaned again, in this session or after a save.

EA's evident intent: the sibling `ChangeChocolate` clears its own `mIsChanging` flag in `Cleanup` (and in its Test when stale); `CleanOut` releases its flag only on the normal path.

## 2. Fix

`CleanOut.Run` is wrapped (try/finally, no exception caught). When Run ends by any path, the flag is still set and no other Sim is running a `CleanOut` on this fountain (checked on the fountain's use list: EA sets the flag and calls `StandardEntry` with no yield in between), EA's normal-path release runs (`mBeingCleaned = false`). A flag that belongs to another cleaner is left alone (12643). The flag is saved object data and the Sim may be a household Sim, so household, selected and unknown-scope Sims need `fountaincleanhh`; with only `fountainclean` on they are counted (12642) and left to EA.

Counters: 12640 cleared (NPC), 12641 cleared (household), 12642 household left to EA, 12643 left (another Sim cleaning), 12644 errors. Check `FountainCleanCheck run|result` (decision rows with controls, off BROKEN / on FIXED, live count of flagged fountains). Exempt from a forced repro in `fix-repro-check` (needs a Sim reset or exception during the clean).

Not covered: a flag already saved stale before the fix is on (Test refuses the clean, so Run never runs on that fountain; no save/load work).

## 3. Siblings

Angles-D sweep (scripts kept outside the repo): reset-safety scan for `Target.F = true|Actor` written in a Run and not cleared by any Cleanup/Reset/Exit method of the declaring or interaction file, 64 hits. Transient "in progress" flags read by a Test: `BoxStall.mIsBeingCleaned` (EA clears it in a `finally`, safe), `MoodLamp.mFairyUsingLamp` (cleared by the lamp's reset), `InventionWorkbench.mIsMakingFrankensim` (kept on purpose: the invention resumes), `LeafPile.mBeingBurned` (the pile burns), `IceCreamMaker` flags (cleared by the made callback). Only the chocolate fountain is a stale claim.

**Default ON (2026-12-21).** `fountainclean`, `fountaincleanhh` now default to ON (`kFountainClean`, `kFountainCleanHousehold` True in the tuning XML and in `Instantiator.cs`): each restores EA's own intended behaviour (EA's own release, guard or answer path), so it ships on for every Sim. Set the tuning to False to turn it off.
