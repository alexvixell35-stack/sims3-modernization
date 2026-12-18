# 2087. Full-moon zombie rise: invisible or stuck townies (`moonzombie`)

**Status:** built from code 2026-12-18, default off, NOT RUN in game. Branch `fix/moonzombie-1218`. Counters 9985-9990 (reservation `fixes-9985`). Selftest: `tools/selftest/moonzombie`.

docs/571 parked this lead as "Full-moon zombie spawn left invisible (inferred)". This doc traces the cause in the decompiled code.

## 1. What players see

On a full-moon night, the hourly zombie spawner raises a townie near the selected Sim. Two things can go wrong:
- The townie stays invisible but keeps walking, using objects and blocking routes.
- The townie sits invisible in a loop that cannot be cancelled until it is reset.

## 2. Cause [verified, decompiled]

- `LunarCycleManager.PossiblySpawnZombie` picks a townie with `IsZombifiable`. That test checks age, species, active role, occult type and the static `sFullMoonZombies` list. It does not check `IsZombie`, although EA's own full-moon wave `TriggerLunarEvents` does (`!...IsZombie`). The list is static and never saved, so after a load during the night it is empty. A Sim that is already a zombie can then be picked again.
- `Sim+BeReanimatedSolo.Run` places the Sim on a jig near the selected Sim, calls `Actor.SetOpacity(0f, 0f)`, then calls `BuffManager.AddTransformationElement(BuffNames.Zombie, …, OutfitIsReadyDelegate)`. The opacity goes back to 1 only in `ShowZombie` (script event 201 of the climb-out). This leads to two failures:
  - **The add returns false.** Possible reasons: `BuffTransformation.ShouldAdd` (pregnant, AgeUp or AgeDown queued, Grim Reaper, `DisallowClothesChange`, an outfit pending), or a higher-priority transform buff blocking it (`ShouldBlockByPriority`). `Run` then returns true and the Sim stays invisible. `Cleanup` destroys only the jig and the smoke effect.
  - **The Sim already has the Zombie buff.** The add returns true because `BuffManager.AddBuff` takes `Buff.OnReAddition`, which returns true for an equal effect value. `BuffTransformation.OnAddition` never runs, so the outfit task (`GenerateAndApplyTransformOutfit`) never runs and `OutfitIsReadyDelegate` never fires. `DoLoop(ExitReason.Default, IdleUntilOutfitIsReady)` then never ends. The interaction is CriticalNPCBehavior and `cancellableByPlayer: false`, so the Sim stays invisible and stuck until it is reset.

## 3. Fix (`moonzombie`, `kMoonZombie`, default off)

The fix has three parts. All follow EA's intent: no teleport, no change to save data, and they apply to every Sim (an EA bug fix under the CLAUDE.md household rule).
1. `IsZombifiable` (hook `MzPickHook`) refuses a Sim that is already a zombie, as `TriggerLunarEvents` does.
2. `BeReanimatedSolo.Run` (hook `MzRiseHook`) returns false, without hiding the Sim, when the Sim already has the Zombie buff. This gives the endless outfit wait of section 2 an exit for any caller that part 1 does not cover. Nothing is left to reanimate.
3. After EA's `Run` ends, by any exit including a throw (in `finally`), a Sim whose reveal never ran gets opacity 1 back. "Revealed" means that the buff instance `Run` kept had its effects applied (`ShowZombie` → `ApplyTransformedOutfitSwap` → `EffectsApplied`).

One case is left out: an outfit that never arrives after a successful first add, for example a failed outfit build. It is capped by `outfitwaitcap` (docs/2088), the shared cap for the five transform-outfit waits.

The hooks install only when `kMoonZombie` is True at load. The runtime switch decides each call, so with the switch off the hooks only count.

Counters:
- 9985: picks refused, switch on.
- 9986: rises skipped, switch on.
- 9987: Sims made visible again, switch on.
- 9988: would-act counts, switch off.
- 9989: errors.
- 9990: spare.

## 4. Mod overlap

None found. NRaas Overwatch `HandleLunarCycle` strips the Zombie buff from homeless Sims at load outside a full moon. It does not touch the rise.

## 5. Repro (not run)

1. Lunar cycle option set to full moon, 22:00.
2. Make one adult townie the only zombifiable Sim. Make it pregnant (case 1), or give it the Zombie buff (case 2).
3. Call `LunarCycleManager.PossiblySpawnZombie` through reflection without the 20% roll. The ts3agent `zombies {spawn}` handler (docs/117 §2.15) does the same pick and push.

Expected results:
- **Switch off:** case 1 ends with the Sim invisible (counter 9988 rises). In case 2, `BeReanimatedSolo` is still at the head of the queue after 2 sim-hours.
- **Switch on:** case 2 is never picked (9985). A forced push returns at once with the Sim visible (9986). Case 1 ends visible (9987).

## 6. Proof status

Built from code, not run in game. The rules (`MzCore`) are checked offline (12 rows, 6 mutants), and the wiring is checked by source text in `tools/selftest/moonzombie/run.ts`.
