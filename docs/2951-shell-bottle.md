# 2951. A message in a bottle counts as a seashell for the collect challenge (shellbottle, 2026-12-22)

Status: built from code, NOT RUN in game. Switch `shellbottle` (tuning `kShellBottle`), default ON because it restores
EA's intended behavior. Source `mods/ts3fixes/src/ShellBottle.cs`, check `Fixes.ShellBottleCheck force|result`
(`ShellBottleChecks.cs`).

**Gameplay change, as EA intended:** picking up a message in a bottle no longer counts toward the Island Paradise
challenge circumstance "Collect a $SeashellType" (25 completions). Real seashells count as before.

## What EA's code does

[verified, decompiled `Sims3.Gameplay.Objects.ChallengeDelegates.ChallengeDelegateFunctions`,
`DynamicChallengeSimCircumstance`, `Collecting`; challenge data from the game's XML]

- Every collected `Seashell` sends `GuidEvent<SeashellTypes>(kShellCollected)` with its shell type. `MessageInABottle`
  is a `Seashell` subclass, so a bottle sends the same event with one of three bottle types.
- Circumstance 4584 (trigger `kShellCollected`, 25 completions) names the start function
  `ForcedMatchSeashellTypeIfNotBottle` and the feedback function `SeashellTypeMatchesSubjectFeedbackFunction`.
- The circumstance calls the start function, sets the node subject to its answer and runs the feedback function, which
  counts the event when its shell type equals the subject.
- The start function is written to answer the event's own type for a shell (a forced match) and subject 0
  (`SeashellTypes.Undefined`) for a bottle. Its test is three `!=` comparisons against the three bottle types joined
  with `||`. No value equals all three, so the test is true for every input and the subject-0 branch never runs.

In play: each bottle picked up counts as one of the 25 seashells. The function's name and its unreachable branch show
the intent: bottles are not seashells for this challenge.

The challenge system also runs offline (`DynamicChallengeManager.SignalCompletedChallenge` stores an offline completion
when the player is not logged in), so this affects every player with Island Paradise.

## Fix

One method-body swap on `ForcedMatchSeashellTypeIfNotBottle`, installed only when the switch is on at load. After EA's
body, when the event is one of the three bottle types and the answer is the bottle's own type, the answer is replaced
by EA's other branch: `ChallengeNodeSubject.Create(SeashellType, 0)`. The feedback function never matches subject 0.

EA binds the function with `Delegate.CreateDelegate` by name when the challenge data loads. The delegate names the
method whose body is swapped, so it reaches the hook (the same way as the existing hooks on
`VisitAHorseRanchSimCheckFunction` and `SimAlreadyLivesInPenthouseCheckFunction`). If the method was already compiled
when the swap is tried, `Patch` refuses it and logs that; EA's behavior then stays.

No EA tuning value changes. All Sims, household included: this is the player's own challenge and EA's intended result.

## Counters (31010-31019)

| Slot | Meaning |
|------|---------|
| 31010 | bottles kept out of the count (switch on) |
| 31011 | would: a bottle counted as EA does (runtime switch off) |
| 31012 | errors |
| 31013-31019 | spare |

The numbers (doc 2951, slots 31010-31019) were picked by hand: the contributor ranges are full.

## Proof

Not run in game yet. Forced repro `shellbottle-force` (queue `tools/harness/queues/force-shellbottle-1222.json`):
`ShellBottleCheck force` binds a delegate to the same static method EA binds by name, calls it for the three bottle types and for a Conch, and
applies EA's equality rule. Off: 3 bottles counted, `verdict: BROKEN`, would 31011 up. On: 0 bottles counted, the Conch
still counted, `verdict: FIXED`, fixed 31010 up. Errors 0. The events are built for the call and never sent.

## Sibling shape

`a != X || a != Y` with the same left side and distinct right sides, run over all decompiled assemblies (2026-12-22,
7 text hits):

- this method: real, fixed here;
- `ActiveDreamNode.GetLocalizedSubjectName(getFullName: true)`: the same always-true shape on the subject type (Sim,
  Pet, SimOrPet), so the full-name form always answers an empty string. Real, not fixed here (own lead);
- `ThrownObjectInfo` and `Passport` (`x != null || x != string.Empty`): always true, harmless (an empty id creates no
  object);
- two more `ActiveDreamNode` hits and one in CAS UI: nested tests that are correct, or UI only.

## On a larger or streamed world

No world scan, no cached state: one comparison per collected shell.
