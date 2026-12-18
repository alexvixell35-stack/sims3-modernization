# 2080. Autonomy: a target blocked for good is picked again after every cooldown (`afcsticky`)

2026-12-18. Built from code, not yet run in game. Switch `afcsticky` (tuning `kAfcSticky`), default off; it acts only
through `autonomyfailcooldown` (docs/1024 family), which must be on. Counters 9915-9919 (registry `fixes-9900`).
Code: `mods/ts3fixes/src/AutonomyFailCooldown.cs`, rule `AfcRow.Hold` / `Held` / `PlaceKey` in `AutonomyFailCooldownCore.cs`.

Claim marks: **[verified]** = read in the decompiled game code or the log; **[inferred]** = our reading, not checked in game.

## 1. The bug

- **Player log** (2026-12-17) [verified, log]: NRaas Overwatch StuckCheck stack lines, not exceptions. Two household Sims
  picked `PlayWithSprinkler` on one sprinkler from 1:50 to 6:04 PM sim time; each route ended
  `FailedBecauseNoPathToDestination`, the blocker a `Soil` object on the sprinkler's slot.
- **What autonomyfailcooldown does**: two failed routes of one (Sim, definition, target) within `kAfcWinMin` start a
  cooldown of `kAfcLenMin` sim-minutes, then autonomy may pick the row again. When the way is blocked for good, every
  cooldown ends in the same two failures: the loop is slowed, not ended. (The player's build had no cooldown lines:
  older build; the household was exempt then.)
- EA's own data says when retrying can help [verified]: the target's position and level, and
  `Lot.TimeOfLastBuildBuy` (set in `LotManager.ExitBuildBuyMode`): a soil plot or wall moved in build/buy changes it.

## 2. The fix

When a row's cooldown starts for the second time in a row with no successful run between (`AfcRow.kStickAfter` = 2,
a rule constant, not tuning), the row is held: its autonomous offers are refused (the same scoring hook and verdict
as the cooldown, household included per CLAUDE.md, EA bug fix) with no end time, until:
- the target's place key changes (moved more than ~5 cm, other level, or its lot edited in build/buy) [9917], or
- a run of the row succeeds (`AfcRow.Ok`), e.g. a player-directed one: player picks never pass this scoring call.

No new tuning numbers; no sim-time limit. In memory only, cleared on world quit with the other rows. A held row can
still be dropped by the per-Sim row cap (`kAfcRowsPerSim`, oldest first), which returns it to the plain cooldown.
Switch off: [9918] counts the holds it would start. Counters: [9915] holds started, [9916] offers refused by a hold,
[9917] holds ended by a place change, [9918] would, [9919] errors.

Not done: kObjFailMemo or any other tuning, and no change to `AutOffload`'s `ExitBuildBuyMode` hook.

## 3. Checks

- Self-test `node tools/selftest/autonomyfailcooldown/run.ts` (now also runs on Linux with TS3_CSC): hold after two
  cooldowns, not one; success between resets; release on move, level, build/buy; mutants
  (`node tools/harness/run-mutants.ts mods/ts3fixes/src/AutonomyFailCooldownCore.cs --check "node tools/selftest/autonomyfailcooldown/run.ts"`):
  9 killed, 0 survived.
- Repro `afcsticky-check`: switches and counters read back (`Fixes.AfcStickyCheck`). The live case: a sprinkler with a
  soil plot on its play slot. On: [9915] +1 after the second cooldown, [9916] counts up, no more StuckCheck lines;
  moving the soil plot in build/buy ends the hold ([9917] +1).
