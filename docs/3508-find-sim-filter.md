# 3508. FindSimOfRelationshipType filters with a remove-and-restart walk (findsimfilter, 2026-12-22)

Status: built from code, NOT RUN in game. Switch `findsimfilter` (tuning `kFindSimFilter`), default ON: exact. Source
`mods/ts3fixes/src/FindSimFilter.cs`, check `Fixes.FindSimFilterCheck run|result`. Counters 34664-34667 (34668-34671
spare).

## What EA's code does

- [verified, decompiled `SocialComponent.FindSimOfRelationshipType` (6 args; the 1- and 3-arg overloads call it)] picks
  opportunity sources and targets. After `FindAllSimsOfRelationshipType` and `list.Remove(disallowedSim)` it walks the
  list; on each reject (pet, non-playable ghost unless the ghost type, non-ghost for the ghost type, service mummy,
  gender, home world) it calls `list.Remove(current)` and starts a new enumerator from the beginning. Each reject costs
  O(n) for the remove plus a re-test of every kept entry before it: O(k * n) in all. Then
  `RandomUtil.GetRandomObjectFromList`.
- `TimeTraveler` has its own path that waits for a situation.

## Fix

A swap of the 6-arg overload (only when on at load): `TimeTraveler` runs EA's body; otherwise EA's
`FindAllSimsOfRelationshipType`, EA's single `Remove(disallowedSim)`, one loop with EA's test (pure reads),
and EA's `GetRandomObjectFromList`. The loop keeps the order, so the list and the draw equal EA's. If the one-pass
part throws (where EA's body would throw too), EA's body runs. No tuning changes.

The hook holds no enumerator or closure across a game call (`waitinglocals`): the game cannot save one that is asleep at that moment.

## Counters

| slot | meaning |
|---|---|
| 34664 | would: a call (runtime switch off) |
| 34665 | one-pass calls |
| 34666 | entries removed |
| 34667 | errors |

## Forced repro

`findsimfilter-force`, queue `tools/harness/queues/force-findsimfilter-1222.json`, agent step `findsimfilter_force`.
It builds EA's kept set for `AcquaintanceOrHigher` for the active Sim and checks that 30 timed answers are in it.
Read-only.

- off arm: `verdict: BROKEN` (would 34664 +30).
- on arm: `verdict: FIXED` (fast 34665 +30, every answer in EA's set). errors 34667 stay 0.

## Overlap

No other ts3fixes switch, simler90 or NRaas patch on this method.
