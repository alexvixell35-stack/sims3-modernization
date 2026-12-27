# 2132. Rabbit hole cooldown statics survive a world quit (cooldownquit, 2026-12-22)

Status: built from code, NOT RUN in game. Switch `cooldownquit` (tuning `kCooldownQuit`), default ON because it
restores EA's intended behavior. Source `mods/ts3fixes/src/CooldownQuit.cs`, check `Fixes.CooldownQuitCheck run|result`.

## EA's defect

[verified, decompiled `ScienceLab`, `CollegeOfArts`, `CollegeOfBusiness`] Three interactions keep their cooldown in a
plain static that holds a time of the running save's clock:

| Static | Holds | Initial |
|--------|-------|---------|
| `ScienceLab.CorrelateScientificData.mLastCorrelationTime` | `SimClock.CurrentTicks` | -1 |
| `CollegeOfArts.FindMakeShiftFurniture.sLastTimeUsed` | elapsed minutes | -1 |
| `CollegeOfBusiness.AttendBudgetClass.sCooldownDict` | Sim id to elapsed hours | empty |

Nothing clears them at world quit. A save loaded next in the same session compares its own clock with the other save's
time. When its clock is behind, "now - last" is negative and stays below the cooldown until its clock has passed the
other save's time: the interaction is refused as "on cooldown" for days or weeks although nobody used it. The business
dictionary is keyed by Sim id, so it hits when the same save, or a copy, is loaded again at an earlier time.

Same shape as `protestlastday`. Not covered here: the cooldown is also lost over a game restart (the statics are not
saved); that would need saved state and is left alone.

## Fix

World quit: the three statics go back to EA's initial values. No hook, no tuning change, nothing saved.

## Counters

| Slot | Meaning |
|------|---------|
| 28850 | would: switch off, a static was set at quit |
| 28851 | statics reset at quit |
| 28852 | errors |

The slots were picked by hand above every reservation: `tools/registry.ts` has no free contributor block left, so they
are not in `registry-reservations.json` and may need renumbering at import.

## Proof status

Not run in game. Offline: Roslyn build, refs-resolve-check, fix-repro-check, queue dry-run.

Forced repro `cooldownquit-force`, queue `tools/harness/queues/force-cooldownquit-1222.json`. `setup` writes a time far
ahead of the save's clock into the three statics; `trigger` runs the quit step; `read`: off 3/3 still set (BROKEN,
would 28850), on 0/3 (FIXED, fixed 28851).
