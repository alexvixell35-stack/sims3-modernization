# 2178: Werewolf bladder decay ignores its multiplier (`wolfbladder`, `wolfbladderhh`)

**Status:** built from code (decompiled + ilspycmd), offline self-check; forced repro proven in game 2026-12-21 (combined build, Moonlight Falls: off step -13.33/h BROKEN, on -10/h = 0.750 of it, FIXED). Default on (EA intent).

## Bug

`Motive.UpdateMotiveWithDecay` sets a werewolf multiplier `num8` for three motives when `Motives.SimIsAWereWolf()`
(Lycanthropy trait or maxed Lycanthropy skill):

| Motive | Tunable (`TraitTuning`) | Shipped XML | Comment in the tuning |
|---|---|---|---|
| Bladder | `kLycanthropyWerewolfSlowingBladderMotives` | 0.75 | "Werewolf Modifier to slow bladder motive loss." |
| Fun | `kLycanthropyWerewolfSlowingFunMotives` | 1.0 | "... to slow fun motive loss." |
| Energy | `kLycanthropyWerewolfSlowingEnergyMotives` | 0.5 | "... to slow energy motive loss." |

Only the Energy line uses it (`currentValue -= num11 * hoursPassed * num7 * num8 * num9`). The decay lines of every
other decay type multiply by `num6 * num7` and drop `num8`, so a werewolf's bladder empties at the full human rate.
`InteractionInstance.AddMotiveDelta` still applies the same 0.75 to bladder gains (the toilet), so a werewolf loses
bladder as fast as anyone but refills it 25 % slower: the opposite of the tuning.

## Fix

In motivemultonce's shared hook of `Motive.UpdateMotiveWithDecay` (`Batch589Logic.cs` `BMmHook.DecayHook`, one patch
per method; no new swap): for a werewolf whose current interaction has no motive delta for Bladder or Fun (the only case
in which EA reaches the decay lines), the hook seeds `Motive.Decay` with NaN and runs EA's body. EA writes `Decay` only
in its decay branch, so a written `Decay` means the step was a decay step; the change is then scaled by EA's multiplier
(Fun only while above zero, where EA's `traitMultiplier` applies). Otherwise, or on any error, EA's result and `Decay`
stand. `wolfbladder` covers NPCs, `wolfbladderhh` household Sims.

Fun ships at 1.0, so only Bladder changes with the shipped tuning. On the one update where EA's clamp (Fun at 0, Bladder
at the tuning minimum) cuts the step, the scaled step is taken from the clamped one: at most one tick's difference.

Counters: 11400 steps scaled, 11401 of them household Sims, 11402 errors. Rule `WolfBladderCore`, checked by
`tools/selftest/wolfbladder` with EA's dropped multiplier as the mutant.

## Repro

Forced repro `wolfbladder-force` (agent step `wolfbladder_force`, `ForceWolfBladderHandlers.cs`), queue
`tools/harness/queues/force-pr1233-1221.json`. `SimIsAWereWolf` is true only in wolf form (the hidden `LycanthropyWerewolf` trait
`BuffWerewolf` adds) or with a maxed Lycanthropy skill, so setup takes a werewolf NPC in wolf form, else a resident
werewolf given that hidden trait as `BuffWerewolf` does (else an NPC made a werewolf first); undo takes back what it added. Each arm sets the Sim's Bladder to 50, runs
EA's `UpdateMotiveWithDecay` for 1 sim hour once (the hooked method, through a bound delegate) and puts Value and Decay
back. Off: EA's unscaled step and counter 11400 unchanged (`verdict: BROKEN`). On: counter 11400 +1 and the step equals
the tuning's multiplier times the off arm's step within 2 % (`verdict: FIXED`): EA's intended werewolf rate. A Bladder
delta on the Sim's current interaction (EA's delta branch) gives NOBUG.
