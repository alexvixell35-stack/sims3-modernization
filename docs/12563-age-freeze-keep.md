# 12563. The Age Freeze potion is lost when a Sim is saved from death (2026-12-27)

Status: built from code, NOT RUN in game. Source `mods/ts3fixes/src/AgeFreezeKeep.cs`, check in `AgeFreezeKeepChecks.cs`. No tuning value changes, nothing new is saved.
Code claims are [verified, decompiled] (`AgeFreezePotion`, `Urnstone`, `SimDescription`, `HudModel`, `Cake`). Mutation run: skipped (small fix).

| Switch | Default | Counters (would / fixed / errors) | What it does |
|---|---|---|---|
| `agefreezekeep` | on | 120550 / 120551 / 120552 | a living human Sim with the potion's trait is frozen again after EA's way back from death |

## Cause

- The potion does two things: `AgingEnabled` off and the trait `ForeverYoung`. Only the flag stops aging.
- Every way back to life switches the flag on and leaves out bots only: `SimDescription.SetDeathStyle(None)`, `Urnstone.KillSim.Cleanup` (a death that was cancelled) and `Urnstone.GhostToSim` (Death Flower, Unlucky, ambrosia and the others).
- The Sim ages and can die of old age, while the trait is still shown.

## Fix

- One new hook, on `KillSim.Cleanup`; `GhostToSim` is looked at in the hook of docs/2037. Both act after EA's code, which includes `SetDeathStyle(None)`.
- After EA's code, a living human with the trait and aging on gets aging off, and the household panel is told, as the potion does.
- The trait is enough to tell: buying the reward puts the potion in the inventory and does not add the trait (`HudModel.AddRewardTraits`). Only when the potion cannot be put there does EA add the trait instead. A ghost from an older save is therefore covered.

## Not changed

- Ghosts (also playable ones), bots, genies, imaginary friends, time travellers, pets.
- Sims who lost the freeze before this fix: they are not looked for at load. They are frozen again when they are saved from death again.
- Birthdays. `Cake.CanSimAgeUp` lets a Sim with the trait blow out the candles although his aging is off (the trait skips the tests for aging and for the day since the last birthday).
- The debug command that raises a Sim from a grave when he has no body in the world.
- A Sim with the trait whose aging another mod switched on is frozen again after a revival.

## Test

Repro `agefreezekeep-force`, queue `tools/harness/queues/force-agefreezekeep-1227.json` (Baseline-BP-Spring). `make_sim` adds a second Sim first. He gets the potion's two effects and a death style, then EA's `KillSim.Cleanup`; the same again as a ghost with a grave and `GhostToSim`; then both without the potion as control. All is put back in the same command.

- off: with the potion he ages after both, without it too: `verdict: BROKEN`
- on: with the potion he does not age after both, without it he does: `verdict: FIXED`
