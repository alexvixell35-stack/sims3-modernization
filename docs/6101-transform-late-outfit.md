# 6101. Transformations with a late outfit (feralcancel, transformlateswap, moodlampwait, 2026-12-22)

Status: built from code, NOT RUN in game. Source `mods/ts3fixes/src/TransformSwap.cs`, checks in `TransformSwapChecks.cs`. Each
fix has its own switch, all default ON (EA bug fixes). A swap is installed, with an original stub, only when its switch is on at
load. No tuning value changes and no player order is touched. They apply to all Sims (docs/1024).

| Switch | Tuning | Counters (would / fixed / errors) |
|---|---|---|
| `feralcancel` | `kFeralCancel` | 50220 / 50221 / 50222 |
| `transformlateswap` | `kTransformLateSwap` | 50223 / 50224 / 50225 |
| `moodlampwait` | `kMoodLampWait` | 50226 / 50227 / 50228 |

50229-50239 are spare. Code claims are [verified, decompiled] unless marked.

## feralcancel

`OccultWerewolf+TransformationBase.Run` returns true on its Canceled path as well. `TransformationToWerewolf.Run` then adds
FeralChange when the change was forced. A forced change that is cancelled while it waits for its outfit (the `outfitwaitcap` cap,
a cure, any script cancel) leaves a Sim in human form with the feral moodlet, and `SocialTest` offers feral socials.

Fix: after the base Run, the feral mark is cleared when the Sim does not have the wolf buff.

## transformlateswap

The werewolf, both zombie rises, the robot form and the toad spell wait for the outfit with `DoLoop(ExitReason.Default)`. After
it they test only Canceled. Any other exit reason, such as a higher-priority push, plays the change before the outfit is ready.

At the swap, `BuffTransformationInstance.ApplyTransformedOutfitSwap` applies the effects and calls `Sim.DoOutfitDelayedSwap`.
`CASUtils.CompleteDelayedModelSwap` drops the engine's ready callback without running it (docs/224). The engine part copies the
new outfit key and skips the visible model while the model handle is still marked as loading [disassembly at `0x5A9FA0`; the
meaning of the mark is inferred]. The Sim is then a wolf by buff and trait but still looks human [inferred, the repro checks it].

Fix, in that one shared method, so all five changes are covered:
- The outfit is late when the interaction's own callback is still open. Then only EA's `ApplyEffects` runs now.
- EA's `DoOutfitDelayedSwap` runs when the engine reports the outfit ready.
- If the buff is gone by then (a cure, a death), the swap is aborted instead.

EA's own swap without an interaction, and a clothes change of another helper, are left alone.

## moodlampwait

After the shock, `MoodLamp.GoToMoodLamp` waits until the fairy wears the Singed outfit, with no other end. A Sim that already has
the Singed moodlet only gets it refreshed (`Buff.OnReAddition`), so no outfit change starts. If she wears something else, the wait
never ends by itself, and she stays hidden in the lamp.

Fix: the wait ends as if ready when no outfit change is pending. EA's shock and exit animations then play. The instant switch EA
uses for Singed has finished before the wait starts, so a normal shock is not affected.

## Works with

- `outfitwaitcap` (docs/2088): its cap ends a wait with Canceled. `feralcancel` cleans up after that end for the werewolf.
  `transformlateswap` does nothing there, because EA's cancel path never reaches the swap. No method is swapped by both.
- `transformbakeonce` (docs/4203) swaps `GenerateTransformOutfit`, an earlier step.

## Proof status

Forced repros `<switch>-force`, each with queue `force-<switch>-1222` and agent step `<switch>_force`:

| Repro | What it does |
|---|---|
| `feralcancel-force` | Queues EA's forced change on an NPC and cancels it by script while it waits. |
| `transformlateswap-force` | Adds the wolf buff with the interaction's callback and calls EA's swap while the outfit is being built. |
| `moodlampwait-force` | Shocks an NPC that has the Singed moodlet but Everyday clothes, and runs EA's lamp wait callback once. |

Off must read `verdict: BROKEN` with `would` up, on `verdict: FIXED` with `fixed` up, errors 0. `undo` takes back the occult, the
buffs and the clothes. In `transformlateswap-force`, BROKEN means the outfit's arrival was lost; whether the Sim also looks human
needs a look at the screen.

Repro built, not yet run in game.

Load of 2026-12-22: `transformlateswap` and `moodlampwait` BROKEN off, FIXED on. `feralcancel` has no verdict: after 25 s the NPC was still human,
without the wolf buff or the feral moodlet, so the transformation had never started, and nothing was cancelled. That says nothing about the bug. In
the code it stands: `TransformationBase.Run` returns true on its cancelled path, and `TransformationToWerewolf.Run` then adds the moodlet. The step now
leaves out Sims at work, stops when EA refuses the interaction, and polls for its end.
