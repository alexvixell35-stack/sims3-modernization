# 5603: chasevoxname, the adult mean-chase voice line plays (2026-12-22)

Built from decompiled code, not yet run in game. Switch `chasevoxname` (tuning `kChaseVoxName`), default ON: it restores EA's intended behavior. Counters 47230-47232. Cosmetic.

## 1. Cause

- [verified, decompiled] `Sim+ChaseBaseClass.PlayVoxCallback` and `Sim+ChaseSocialInteractionB.PlayVoxCallback` are the route callbacks a human's chase registers (`StartRouteSounds`). On a mean chase one `RandomUtil.CoinFlip()` picks `"vo_playchase_meanC"` for a child or `"\tvo_playchase_meanA"` for a teen or older: the adult name starts with a TAB. The other branch (`vo_mean_chasedC/A`) and the play-chase names (`vo_playtag_runC/A`) have none.
- [verified, grep over every decompiled assembly] these two are the only string literals in the game scripts that start with a tab.
- [verified] `Audio.StartObjectSound` hands the name to the engine unchanged.
- [inferred, not checked in the native code] the engine looks the sound up by the exact name, so the TAB name plays nothing: half of the adult mean-chase voice rolls are silent. If the engine trims names, this fix is a no-op.

## 2. Fix

`CvnHook` swaps both callbacks (only when the switch is on at load). Each runs EA's body (the same single coin flip, only on a mean chase; `ChaseSocialInteractionB` still needs its linked chase) with the name `vo_playchase_meanA`. An error falls back to EA's original. No tuning value changes.

## 3. Counters and check

- 47230 fixed: the adult mean-chase line played under its real name.
- 47231 would: switch off (hooks in, flipped at runtime), the TAB name was played.
- 47232 errors.

`Fixes.ChaseVoxNameCheck run|result` (pure rows over every name pick; `result` writes `chasevoxname result (switch on|off): would 47231=, fixed 47230=, errors 47232=`).

## 4. Forced repro

`chasevoxname-force`, queue `tools/harness/queues/force-chasevoxname-1222.json`, agent step `chasevoxname_force`: EA's `ChaseMean` definition makes a mean chase (not queued) for a teen-or-older Sim of the active household; its `PlayVoxCallback` runs 30 times. Off: would >= 1 (BROKEN). On: fixed >= 1, would 0 (FIXED). It proves the name sent; whether the line is heard needs an ear in game.

## 5. Siblings

None: no other string literal starts with a tab. No simler90 core patch on these methods.

## 6. Read and left alone (same chase code)

- `StopRouteSounds` exits the `CatDogRunAroundOverlay` state machine only for cats and dogs, while `StartRouteSounds` enters it for any non-human non-horse (raccoons). Not changed: whether the raccoon rig has those states is not known, and the interaction's own cleanup releases the state machine, so no lasting effect is shown.
- The chase sync wait converts the route ETA difference with `SimClock.ConvertFromTicks`; whether the native ETA is in ticks is not confirmed. Not changed.
