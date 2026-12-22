# 2197. Horse competition: rider and horse motives stay frozen after a reset inside the race (horsecompfreeze, 2026-12-22)

Status: built from code, NOT RUN in game. Switch `horsecompfreeze` (tuning `kHorseCompFreeze`), default ON because it
restores EA's intended behavior; improvement switch `horsecompfreezekinds` (tuning `kHorseCompFreezeKinds`), default ON
because it is a clear improvement (it changes EA's own normal path). Source `mods/ts3fixes/src/HorseCompFreeze.cs`, check
`Fixes.HorseCompFreezeCheck run|result` (`HorseCompFreezeChecks.cs`). Counters 29616-29623.

## What EA's code does

- [verified, decompiled `EquestrianCenter.EnterEquestrianCompetition.InRabbitHole`] after the pre-race wait EA calls
  `FreezeRiderMotives(Actor)` and `FreezeHorseMotives(Horse)`. They freeze, per kind, the kinds in
  `EquestrianCenter.kRiderCommoditiesToFreeze` and `kHorseCommoditiesToFreeze` (both Fun). Then the race loop runs, and after
  it `ResumeMotives(Horse)` and `ResumeMotives(Actor)`.
- [verified, same file] `ResumeMotives` is the blanket `Motives.RestoreDecays()`: it ends every freeze the Sim carries, not
  only the competition's.
- [verified, same file] `Cleanup` only hides the competition panel, calls the base cleanup and clears the rabbit hole flag.
- [verified, decompiled `InteractionQueue.OnReset`] a reset of the Sim runs the interaction's `Cleanup`; the rest of
  `InRabbitHole` does not run. The same holds for an error thrown inside the race loop.
- [verified, `Motive`] the frozen state is one saved bool per motive, shared by every freezer (note N1 of the siblings2 sweep).

In play [inferred]: a reset or error during an equestrian competition leaves the rider's and the horse's Fun frozen until some
other blanket restore.

## Fix (horsecompfreeze, ON)

Four method-body swaps on `EnterEquestrianCompetition`, installed only when the switch is on at load:

- `FreezeRiderMotives` / `FreezeHorseMotives`: around EA's body, the hook remembers for this interaction which (Sim, kind)
  pairs EA's freeze turned off itself. A kind whose decay was already off belongs to another owner; it is not remembered
  (counter 29620).
- `ResumeMotives` (EA's normal path): EA's blanket restore runs as before, and the Sim's remembered pairs are dropped.
- `Cleanup`: before EA's body, every pair still remembered whose decay is still off is restored per kind
  (`Motives.RestoreDecay`). On the normal path nothing is left by then.

`Motives.RestoreDecays()` is never called by the fix. EA's own normal path still calls it (`ResumeMotives`); the fix leaves
that alone unless `horsecompfreezekinds` is on.

- No EA tuning value changes. No player order is blocked; nothing routes, teleports or fakes a result.
- Applies to every rider and horse, household or not: it ends a freeze EA's own path would have ended.
- With the runtime switch off after load the hooks only count the case ("would") and leave the kinds frozen.
- The memory lives with the interaction (no save); the interaction does not survive a load.

## Improvement (horsecompfreezekinds, ON)

EA's normal-path `ResumeMotives` is a blanket restore, so a race also ends a freeze another owner holds on the rider or the
horse (a role, a buff, a service). With `horsecompfreezekinds` on (and `horsecompfreeze` on), `ResumeMotives` restores only
the Sim's remembered kinds, per kind (counter 29619). When nothing is remembered for the Sim, EA's blanket restore runs.

## Counters

| slot | meaning |
|---|---|
| 29616 | would: a Cleanup with remembered kinds still frozen, runtime switch off |
| 29617 | fixed: Cleanups that restored remembered kinds |
| 29618 | kinds restored by Cleanup |
| 29619 | horsecompfreezekinds: normal-path resumes done per kind |
| 29620 | kinds already frozen when the competition froze them (left to their owner) |
| 29621-29622 | spare |
| 29623 | errors |

## Forced repro

`horsecompfreeze-force` (tools/harness/repros.json), queue `tools/harness/queues/force-horsecompfreeze-1222.json`, agent step
`horsecompfreeze_force` (`ForceHorseCompFreezeHandlers.cs`). The step needs no equestrian center: the rider is the active
Sim, the horse a horse of the world (else another Sim stands in). On a new `EnterEquestrianCompetition` it calls EA's
`FreezeRiderMotives` and `FreezeHorseMotives` (the swapped methods), then `Cleanup`, as a reset inside the race does. Without
a rabbit hole EA's `Cleanup` ends with a NullReferenceException on its Target, after the hook ran; the step catches and names
it. Each run puts the touched kinds back per kind.

- off arm: `verdict: BROKEN` (Fun still frozen), would 29616 up.
- on arm: `verdict: FIXED` (Fun back on for both), fixed 29617 up.
- improvement arm (`resume` case, the rider's Hunger frozen first as another owner, EA's `ResumeMotives` by reflection):
  `horsecompfreezekinds` off `SHARED` (the blanket restore ends the Hunger freeze), on `OWN` (Fun back, Hunger kept, 29619 up).
- errors 29623 stay 0. The queue also requires the `settings on` line to name `kHorseCompFreeze`.

Not covered by the repro: a real race reset inside the rabbit hole.

## Overlap

- `horsetraitscore` (docs/572 §13) swaps `EnterEquestrianCompetition.AddScoreForTraits`, a different method.
- Nothing known in simler90's core or other mods patches these methods (docs/data/mod-method-diff.csv has no row).

## Larger worlds

Work is per competition: one or two kinds per Sim.
