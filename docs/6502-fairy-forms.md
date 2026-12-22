# 6502. Leftovers of interrupted interactions (trueformbind, uniformhelper, 2026-12-22)

Status: built from code, NOT RUN in game. Source `mods/ts3fixes/src/FairyForms.cs`, checks in `FairyFormsChecks.cs`. Each fix has its
own switch, both ON (EA bug fixes). Swaps are installed, with original stubs, only when on at load. No tuning value changes.

| Switch | Tuning | Counters (would / fixed / errors) |
|---|---|---|
| `trueformbind` | `kTrueFormBind` | 54030 / 54031 / 54032 |
| `uniformhelper` | `kUniformHelper` | 54033 / 54034 / 54035 |

54036-54049 are spare. All code claims are [verified, decompiled].

## trueformbind

A fairy's true form is a glowing prop and an effect stored on her `OccultFairy`. `AttachTrueFairyFormToAnimation` creates them and
binds them to the action's state machine. While old ones exist it restarts the effect and returns before `SetActor` and
`SetEffectActor`, so the new action plays without the fairy.

Old ones stay behind when an action is reset half-way: `FairyHouse.GetIn`, `Sim.FairyWerewolfPlayTag` and `TrainSet.FairyRideTrain`
do not remove them in `Cleanup`. Frolic, Bite Strength and the Claw Machine do. `RepairableComponent.FairyRepair` keeps its own prop in
a local variable, so after a reset nothing can find it.

Fix:
- The three Cleanups remove what their own action attached. Getting in keeps it once the fairy is in the house.
- `FairyRepair`'s Cleanup destroys the prop still bound to its state machine.
- A true form met by another state machine is removed first, so EA's code makes and binds a new one. Leaving the fairy house reuses
  the posture's own machine and stays as it is.

A Sim reset already restores the fairy's own visibility, so nothing is needed there.

## uniformhelper

`PutOnUniform.StaticRun` in `Dresser` (also used by `WearSpecialUniform`) and in `FairyHouse` takes its `SwitchOutfitHelper` by value.
The interaction's field stays null and its `Cleanup` has nothing to dispose. The dresser version starts the outfit change before it
walks to the dresser. If the walk fails or is cancelled, the uniform stays the Sim's pending outfit until the next change, and
`IsOutfitPending` blocks transformation moodlets in the meantime.

Fix: after `StaticRun`, a helper it started and did not use is disposed, which is what EA's `Cleanup` is there for.

## Works with

The fairy fixes for tag and wings (`fairytaglink`, `tagjigleak`, `wingswhilehidden`) may swap `FairyWerewolfPlayTag.Cleanup` too. The
swaps chain in either order.

## Proof status

Forced repros `<switch>-force`, each with queue `force-<switch>-1222` and agent step `<switch>_force`: a true form attached to a state
machine that ends and then to a second one, and a real Put On Uniform cancelled on the way. Off must read `verdict: BROKEN` with
`would` up, on `verdict: FIXED` with `fixed` up, errors 0. The four Cleanups are not forced.

Repro built, not yet run in game.
