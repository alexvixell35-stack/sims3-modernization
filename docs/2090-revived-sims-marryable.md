# 2090. Revived Sims can marry again (`revivemarry`)

2026-12-18. Built from code, not yet run in game. Switch `revivemarry` (tuning `kReviveMarry`), default off.
Counters 9970-9972 (registry `fixes-9970`). Code: `mods/ts3fixes/src/ReviveMarry.cs`, rule `ReviveMarryCore.cs`.

Claim marks: **[verified]** = read in the decompiled game code; **[inferred]** = our reading, not checked in game.

## 1. The bug

- **Death clears two flags** [verified]: `Urnstone.FinalizeSimDeath` sets `deadSim.Contactable = false` and
  `deadSim.Marryable = false` (with the job, band and partner clean-up).
- **Revival restores one** [verified]: `Urnstone.GhostToSim(Sim, bool, bool)` undoes the death. It clears the ghost
  state, the death style and the never-selectable flag, turns aging back on and sets `Contactable = true`. It never
  touches `Marryable`.
  - Callers: the grave's resurrect interaction, `SimDescription` (line ~7225, ghost to Sim), `OccultGenie` (the "bring
    back to life" wish), `MagicWand`, `TimeMachine` and `GrimReaperSituation.EventCallbackResurrectSim`.
- **Why it matters** [verified]: `SocialTest` (lines ~1347 and ~3395) refuses the engagement and marriage socials while
  either Sim has `!Marryable`. A revived Sim therefore never gets "Propose" or "Get Married" again, whatever the
  relationship.
- **EA's intent** [verified]: EA's other revival path, `Urnstone.GhostToPlayableGhost`, sets `Marryable = true` together
  with `Contactable = true`.
- **Not affected**: the Grim Reaper "plead" path runs before `FinalizeDeath`, so its Sim never lost the flag (the hook then
  sees `Marryable` true and does nothing).

## 2. The fix

- A postfix on `Urnstone.GhostToSim`. It runs after EA's body, and only when the Sim is a human, alive again (no death
  style), not already marryable, and not a genie still bound to its lamp. `OccultGenie` keeps lamp genies unmarryable
  until they are freed.
- In that case it sets `Marryable = true`. Nothing is pushed, moved or cancelled.
- Every Sim: this is an EA bug fix that restores the flag EA's own revival path restores.
- Rule and self-check: `ReviveMarryCore.Decide`, `tools/selftest/revivemarry`.
- Counters: [9970] restored, [9971] would restore (switch off), [9972] errors.

## 3. Test

1. Repro `revivemarry-check` (any world) arms the switch and reads the hook and counters back.
2. Live case:
   1. Kill a human NPC who is in a romance with a household Sim (`Urnstone.KillSim`).
   2. Bring the ghost back with the grave's resurrect, or with Ambrosia.
   3. Must: `SimDescription.Marryable` is false with the switch off and true with it on (`restored` +1).
   4. Must: "Propose" is offered between the two only with the switch on.
