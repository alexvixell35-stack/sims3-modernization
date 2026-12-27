# 4401. Top-level interaction definitions crash the name guess (shortnameguard, 2026-12-22)

Status: built from code, NOT RUN in game. Switch `shortnameguard` (tuning `kShortNameGuard`), default ON (crash guard, no
tuning change). Source `mods/ts3fixes/src/ShortNameGuard.cs`, check `Fixes.ShortNameGuardCheck run|result`.

## Bug

- [verified, decompiled `Sims3.Gameplay.Interactions.InteractionDefinitionUtilities.GuessShortInteractionNameFromType`]
  the helper cuts the definition type's full name after the last `.`, then calls `Substring(0, LastIndexOf('+'))`. A
  definition class that is not nested inside its interaction class has no `+`, so this is `Substring(0, -1)` and throws
  `ArgumentOutOfRangeException`.
- [verified] callers: the base `InteractionDefinition<,,>.GetInteractionName(actor, target, iop)` when the pair has no
  tuning, and `GetInteractionLocalizationKey` when the tuning's `ShortInteractionName` is empty. Both run for the pie
  menu, the queue thumbnails and telemetry.
- [inferred] every EA definition is a nested `Definition` class, so the trigger is a mod that ships a top-level definition
  class. The player sees a script error naming the interaction and the item does not show.

## Fix

`GuessShortInteractionNameFromType` is wrapped (original stub, installed only when the switch is on at load). For a
top-level definition type it returns the type's own short name, the counterpart of the outer class name EA returns for a
nested one. Nested definitions run EA's body unchanged, so every EA name is the same as before.

Scope: name strings only; no gameplay or save change. Unbounded worlds: no world-size dependency.

## Counters

| Slot | Meaning |
|------|---------|
| 40010 | top-level definition named (switch on) |
| 40011 | spare |
| 40012 | errors |
| 40013 | would: switch off, a top-level definition reached EA's body (it throws) |

## Proof status

Forced repro `shortnameguard-force`, queue `tools/harness/queues/force-shortnameguard-1222.json`. The agent defines a
top-level definition class (`Ts3Agent.SngProbeDefinition`, a subclass of `SocialInteractionA.Definition`) and calls EA's
helper on a pair of it by reflection, off then on. Off: it throws and `would` 40013 rises (BROKEN). On: it returns
`SngProbeDefinition` and `fixed` 40010 rises (FIXED). Errors 40012 at 0. Built from code, not yet run in game.
