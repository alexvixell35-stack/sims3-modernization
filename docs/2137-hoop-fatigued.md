# 2137. Hoop contest lists a Fatigued partner (hoopfatigued, 2026-12-22)

Status: built from code, NOT RUN in game. Switch `hoopfatigued` (tuning `kHoopFatigued`), default ON because it restores
EA's intended behavior. Source `mods/ts3fixes/src/HoopFatigued.cs`, check `Fixes.HoopFatiguedCheck run|result`
(`HoopFatiguedChecks.cs`), forced repro `hoopfatigued-force` (queue `tools/harness/queues/force-hoopfatigued-1222.json`).

Store content: the basketball hoop (`Sims3.Store.Objects.BBallHoop`). The script ships in the game's own
`Sims3StoreObjects.dll`; the fix does nothing for players who do not own the hoop.

**Gameplay change, stated plainly:** with the switch on, a Sim with the Fatigued moodlet is not offered as a partner for
the Dunk or Free-throw contest. Such a contest could never be played anyway.

## What EA's code does

- [verified, decompiled `BBallHoop+ChallengePlayer+Definition.Test`] The contest greys out with the "Fatigued" tooltip when
  the asking Sim has the Fatigued moodlet.
- [verified, `FindPossiblePlayer2s`] The partner list takes the lot's Sims and drops the asker, animals, service Sims,
  Sims in motive distress and Sims whose mood state is stressed, uncomfortable or angry. It does not test Fatigued.
- [verified, `ChallengePlayer.Run`, `PlayTogether`] The contest queues a `PlayTogether` on both Sims. Its Test always
  returns true and its `Run` returns false at once for a Sim with Fatigued.
- [inferred from the guard in `PlayTogether.Run`, not traced through a run] the asker's half then sees its linked
  interaction gone and ends as well.

In play: the contest is offered with a fatigued partner, the player picks it, and both Sims drop it at once with no
tooltip and no reason.

## Fix

A swap of `FindPossiblePlayer2s` (static, does not yield). After EA's list is built, Sims with the Fatigued moodlet are
taken out: the same test EA applies to the asker and in `PlayTogether.Run`. With nobody left, EA's own
"NoOneToPlayWith" tooltip shows. The list feeds the Test, the Sim picker and the random pick in `Run`, so all three
agree. All Sims. The hook goes in only when the switch is on at load; flipped off at run time it keeps EA's list and
counts the case as "would".

The hook holds no enumerator or closure across a game call (`waitinglocals`): the game cannot save one that is asleep at that moment.

## Counters

| slot | meaning |
|---|---|
| 28604 | would: a Fatigued Sim in the list, runtime switch off, EA's list kept |
| 28605 | fixed: lists a Fatigued Sim was taken out of |
| 28606 | errors |
| 28607 | spare |

## Forced repro

`hoopfatigued-force` (agent step `hoopfatigued_force`, `ForceHoopFatiguedHandlers.cs`): setup picks two human Sims on one
lot where EA's own list for A holds B and gives B the Fatigued moodlet with EA's `BuffManager.AddElement`; trigger calls
EA's `FindPossiblePlayer2s(A, lot, free-throw)`, the call the contest makes (no hoop object is needed). Off arm: B listed,
would 28604 up, verdict BROKEN. On arm: B not listed, fixed 28605 up, verdict FIXED. Errors 0. Not run yet.

## Siblings looked at

`BBallArcade` and both pinball machines have their own `FindPossiblePlayer2s`; none of their interactions tests
Fatigued, so there is nothing to line up there.
