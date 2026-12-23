# 2088. Transform outfit waits with no exit (`outfitwaitcap`)

**Status:** built 2026-12-18, **on by default** since 2026-12-23, proven in game 2026-12-23 (off BROKEN, on FIXED, errors 0). It was off only because it had not run. Branch `fix/outfitwaitcap-1218`, counters 9991-9995 (reservation `fixes-9991`), selftest `tools/selftest/outfitwaitcap`.

## 1. What players see

A Sim stands idle forever at the start of a transform. The forced feral werewolf change on a full moon and the zombie rises cannot be cancelled by the player, so only a reset ends them.

## 2. Cause [verified, decompiled]

Five interactions add a transform buff with `BuffManager.AddTransformationElement(buff, origin, OutfitIsReadyDelegate)`. They then wait in `DoLoop(ExitReason.Default, IdleUntilOutfitIsReady)` until the delegate sets their ready flag:

| Interaction | Transform | Who waits |
|---|---|---|
| `OccultWerewolf+TransformationBase.Run` | werewolf and back | the werewolf; `ForceTransformation` pushes it `cancellableByPlayer: false` |
| `Sim+ApplyZombieEffect.Run` | zombie | the Sim |
| `Sim+BeReanimatedSolo.Run` | zombie rise (full moon) | the Sim, hidden (opacity 0), not cancellable |
| `Sim+BotFanBase.Run` | robot form | the Sim |
| `MagicWand+CastToadify.AdditionalInteractionPreparation` | toad | the caster, for the target's outfit |

The ready callback comes only from `BuffTransformationInstance.GenerateAndApplyTransformOutfit`. That is a `OneShotFunctionTask` queued by `BuffTransformation.OnAddition`, and it fails to call back in three ways:
- It skips the callback when `GenerateTransformOutfit` returns false: the current outfit or the uniform is not valid, or there is no uniform name.
- It throws when `TargetSim.CreatedSim` is null.
- A buff re-addition never starts the task at all (docs/2087).

Nothing else ends the wait.

## 3. Fix (`outfitwaitcap`, `kOutfitWaitCap`, default on)

There is one shared cap for the five loop functions. Each hook runs EA's loop function first. If that did not end the wait (no `StageComplete`), the shared rule `OwcCore.Decide` compares the loop's lifetime with the cap. The cap needs both:
- 60 sim minutes (`LoopData.mLifeTime`);
- 30 real seconds since the hook first saw the wait.

Using both clocks means neither top game speed nor a paused or slow game cuts a working outfit build, which takes real seconds.

At the cap, the waiter gets `ExitReason.Canceled`. All five interactions already handle Canceled after the loop as their failure path:
- `CancelTransformedOutfitSwap` aborts the pending delayed swap and removes the transform buff. The buff's effects were never applied, so its `OnRemoval` only cancels the swap, and the Sim keeps the outfit it wears.
- The zombie rise had hidden its Sim, so the cut first sets its opacity back to 1.

There is no teleport and no change to save data, and the fix applies to every Sim (an EA bug fix under the CLAUDE.md household rule). A player's transform order ends only the way EA ends it on cancel.

The hooks are swapped at every load (repro-1221: with the switch off they only time the wait and count would, EA's loop is unchanged), and the runtime switch decides each call. The wait table holds at most 32 entries; waits whose interaction is no longer current are pruned.

Counters:
- 9991: waits cut (switch on).
- 9992: waits over the cap with the switch off, counted once per wait.
- 9993: zombie risers made visible at a cut.
- 9994: errors.
- 9995: spare.

## 4. Mod overlap

NRaas Hybrid has a `TransformationToWerewolfEx` (not read). Nothing found for the other four.

## 5. Repro

1. Take an adult werewolf and make `GenerateTransformOutfit` fail. Either set the current outfit index past the category's count, or remove the Supernatural outfit and the uniform name.
2. Call `OccultWerewolf.ForceTransformation`.

Expected results:
- **Switch off:** `TransformationToWerewolf` is still at the head of the queue after 2 sim-hours (9992 = 1).
- **Switch on:** the interaction ends within the cap, the Sim is in its everyday outfit with no Werewolf buff, and 9991 = 1.

The same check works for the zombie rise with a forced `BeReanimatedSolo`. 9993 = 1, and the Sim is visible.

## 6. Proof status

Proven in game 2026-12-23 with `outfitwaitcap-forced` on the zombie rise: off, the zombie still waits after the cap (9992 = 1, BROKEN); on, the wait ends and the Sim is visible (9991 = 1, 9993 = 1, FIXED), errors 0. The other four waits use the same rule and have not been forced. The steps for the werewolf in section 5 have not been run. The offline rule checks (13 rows, 7 mutants) and the wiring checks are in `tools/selftest/outfitwaitcap/run.ts`.

Two earlier runs of `outfitwaitcap-forced` (2026-12-21 and 12-22) showed no wait at all. The likely reason, from the code: `moonzombie` (docs/2087) has been on by default since 12-21 and skips the rise of a Sim who is a zombie already, which is what the repro forces. Both arms now turn it off, and the last step says whether EA's rise got as far as its spot. The run of 2026-12-23 used the changed repro.

The 60 sim minutes and 30 real seconds are our own safety limit, no number of EA. For the player nothing gets smaller: only a wait that would never end is cut, and the Sim then keeps the outfit it wears and the transform does not happen.
