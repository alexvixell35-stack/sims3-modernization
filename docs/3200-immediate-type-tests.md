# 3200: immediate-interaction type tests that never hold (reactimmediate, neatimmediate)

2026-12-22. Static + decompiled, built, NOT RUN in game. Switches default ON (restore EA's intended behaviour).
Counters 32800-32805 (block `fixes-32800`, 32806-32807 spare). Code: `mods/ts3fixes/src/ReactImmediate.cs`,
check `ReactImmediateChecks.cs`, agent step `reactimmediate_force` (`ForceReactImmediateHandlers.cs`), repro
`reactimmediate-force`, queue `tools/harness/queues/force-reactimmediate-1222.json`.

## 1. The bug shape

EA tests an object for `IImmediateInteraction`, which only interaction *instances* implement
(`ImmediateInteraction<,>`). Definitions implement `IImmediateInteractionDefinition` instead, and
`InteractionObjectPair` implements neither. So a test on a pair or a definition is never true. [verified, decompiled]

A sweep of all decompiled assemblies (game, store, UI) for type tests that cannot hold looked for three cases: a pair
or a definition tested for an interface that only instances implement, an instance tested for a definition-only
interface, and an interface no class implements. After hand triage it found exactly three sites, all of this shape:

| site | tested | effect |
|---|---|---|
| `ReactionBroadcaster.InitInteraction` (enter side) | `InteractionObjectPair is IImmediateInteraction` | `mUseScoring` always true |
| `ReactionBroadcaster.InitInteraction` (exit side) | the same | the same |
| `InteractionDefinitionUtilities.SpecialCaseTooltipTests` | `InteractionDefinition is IImmediateInteraction` | the immediate exemption for Neat Sims never applies |

The sweep's other hits were false positives: the variable held an instance in that method, or the interface is only
implemented by pack content outside the decompiled tree.

## 2. reactimmediate

`RespondToEvent(pair, overlay, exclusive, requiresScoring, flags)` scores the pair only when `requiresScoring` is set.
It pushes the reaction only when the score is above 0. An untuned immediate definition (`[DoesntRequireTuning]`, no
ITUN) has no Tradeoff, so `CalculateScoreForObjectInteraction` returns 0 and the reaction never runs. The confirmed
victim is the Sink sponge-bath disgust broadcaster (`StartDisgustEffect`: `PushDisgusted` on enter, `UnPauseDisgusted`
on exit). Onlookers never get Disgusted, the Repel reaction or the Creepy STC, and the paused buff is never resumed.

With `requiresScoring` false, `ConsiderPerformingReaction` still runs the definition's own Test and the queue duplicate
check. It then sends an immediate instance to `ImmediateInteractionTask`, which interrupts nothing.

**Fix:** a post hook on `InitInteraction` sets `mUseScoring` from the definitions: scoring is needed when a present
side is not an `IImmediateInteractionDefinition`.

**Gameplay change:** broadcasters whose interactions are all immediate now react whenever their own Test passes. In the
shipped code these are only the Sink disgust pair and the Flamingo kick pair (`PushKickReaction`, Test: home lots only).
The Flamingo pair is tuned, so it scored and worked before, but now it fires without the score roll. Every
non-immediate broadcaster keeps EA's scoring.

Broadcasters loaded from a save keep their saved flag. Most are rebuilt at runtime (the sink one per sponge bath).

## 3. neatimmediate

For a Neat actor and a visually dirty target, EA passes definitions that "are `IImmediateInteraction`" or
`INeatUsableWhileObjectIsDirty`, and greys out everything else with `Special_Tooltip_Dirty`. Because the first test
never holds, every immediate pie item on a dirty object is greyed out for Neat Sims. Base `InteractionDefinition.Test`
calls this for every test, so autonomy fails the same way.

**Fix:** a wrapper that changes exactly that answer to Pass when the definition is an
`IImmediateInteractionDefinition`. Every other result is returned unchanged. The hot path costs one enum compare.

## 4. Switches and counters

| switch | tuning | default | counters |
|---|---|---|---|
| `reactimmediate` | `kReactImmediate` | ON | 32800 would (runtime off), 32801 set to no scoring, 32802 errors |
| `neatimmediate` | `kNeatImmediate` | ON | 32803 would (runtime off), 32804 passed, 32805 errors |

Each hook goes in only when its switch is on at load. Turned off at runtime, a hook only counts.

No EA tuning value changes. No routing, teleport, save change or player order is involved. The rules apply to all Sims:
they are EA bug fixes.

Overlap:
- The open `bcastdispose` and `dishbcastend` fixes hook `GameObject.Dispose` / `ServingContainer.Dispose` to end
  broadcasters. This fix hooks `InitInteraction` only, so the three stack in any order.
- `AutOffload` (docs/208) hooks `GetInRadiusSims`, which is also untouched here.
- `[AutShadow]`'s worker does not model these two methods.

## 5. Proof plan

The forced repro `reactimmediate-force` has two parts:
- **Broadcaster:** builds the Sink's own disgust broadcaster with EA's constructor and params, reads `RequiresScoring`,
  then disposes it. The off arm shows True (would 32800), the on arm False (fixed 32801).
- **Neat test:** marks the active Sim Neat (`Autonomy.IsNeat`) and the Sink visually dirty (the state field only), calls
  `SpecialCaseTooltipTests` with `PushDisgusted`'s definition, then restores both. The off arm shows
  `Special_Tooltip_Dirty` (would 32803), the on arm `Pass` (passed 32804).

Errors must stay 0. Not run in game yet.
