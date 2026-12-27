# 2141. Professional bar: Put out snack bowl has no funds test (snackbowlfunds, 2026-12-22)

Status: built from code, NOT RUN in game. Switch `snackbowlfunds` (tuning `kSnackBowlFunds`), default ON because it
restores EA's intended behavior. Source `mods/ts3fixes/src/SnackBowlFunds.cs`, check `Fixes.SnackBowlFundsCheck run|result`
(`SnackBowlFundsChecks.cs`), forced repro `snackbowlfunds-force` (queue
`tools/harness/queues/force-snackbowlfunds-1222.json`).

**Gameplay change, stated plainly:** with the switch on, "Put out snack bowl" on a professional bar is greyed out with
EA's "not enough money" tooltip when the household has less than the bowl costs. Before, it was offered and did nothing.

## What EA's code does

- [verified, decompiled `Sims3.Gameplay.Objects.Counters.BarAdvanced+PlaceSnackBowl`] The Definition's Test asks only that
  the bar has no current snack bowl and stands on the Sim's home lot.
- [verified, same class] `Run` starts with the funds test: household funds below `SnackBowl.kRefillEmptyCost` (9) return
  false. Nothing is shown.
- [verified, decompiled `Bar+PlaceSnackBowl` and `CounterIsland`] EA's sibling Tests ask for the funds first and set the
  `SnackBowl` "NotEnoughMoney" greyed-out tooltip.

In play: with under 9 simoleons the option is offered on the Late Night bars, the Sim does nothing, and there is no
tooltip.

## Fix

A swap of the Definition's Test (no yield). EA's Test runs first; when it passes and the Sim's household funds are below
`SnackBowl.kRefillEmptyCost`, the hook sets the same "NotEnoughMoney" tooltip the sibling bars use and returns false. No
EA value changes; only an option that could not run is greyed out, with EA's own reason. All Sims. The hook goes in only
when the switch is on at load; flipped off at run time it keeps EA's answer and counts the case as "would".

Not changed: the sibling Tests also ask that the bar's snack-bowl slot holds no other object. `BarAdvanced` does not;
that is a different case (an object in the slot) and is left alone.

## Counters

| slot | meaning |
|---|---|
| 28612 | would: offered without the funds, runtime switch off, EA's answer kept |
| 28613 | fixed: greyed out with the tooltip |
| 28614 | errors |
| 28615 | spare |

The Test runs once per snack type and menu, so one pie menu can count several.

## Forced repro

`snackbowlfunds-force` (agent step `snackbowlfunds_force`, `ForceSnackBowlFundsHandlers.cs`): the repro buys a
professional bar on the active household's home lot; setup sets the household funds below the bowl cost with EA's
`Household.SetFamilyFunds` (put back by undo); trigger calls the Test of EA's `PlaceSnackBowl` definition for that Sim
and bar. Off arm: offered, would 28612 up, verdict BROKEN. On arm: not offered, tooltip set, fixed 28613 up, verdict
FIXED. Errors 0. Not run yet.
