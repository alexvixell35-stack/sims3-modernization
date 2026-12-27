# 3401. Phys Ed extra-credit task never completes (physedsports)

2026-12-22. Built from the decompiled code and the EA data dump, not run in game yet. Switch `physedsports` (tuning `kPhysEdSports`), default ON. Counters 34010-34012 (block 34010-34019). Code: `mods/ts3fixes/src/PhysEdSports.cs`.

## 1. Cause [verified]

- EA data: the University opportunity `EP9_Academics_PhysEd_11` (a Phys Ed extra-credit task) counts `kPlayCollegiateSports`. Its row has `EventListenerInfo1 = kPlayCollegiateSports,1`, target Stadium, a timeout of one Sim day and repeat Always.
- Code: `kPlayCollegiateSports` exists only in `EventTypeId`. `Stadium.PlayCollegiateSport.InRabbitHole` sends `kPlaySportsAtStadium(Actor, Target)` after a completed loop, and nothing anywhere sends `kPlayCollegiateSports`.

Effect: the task always fails after a day (`EP9_ExtraCreditFailure`) and keeps being offered again.

## 2. Fix

A swap of `InRabbitHole`, installed only when the switch is on at load. EA's body runs first. When it returns true (the condition EA uses for `kPlaySportsAtStadium`), the hook also sends `kPlayCollegiateSports` with the same actor and target. EA's own event is still sent. No data or tuning change.

Gameplay change: playing a collegiate sport completes the Phys Ed extra-credit task, as the data intends.

## 3. Counters

| Slot | Meaning |
|---|---|
| 34010 | would: a completed collegiate game, runtime switch off |
| 34011 | `kPlayCollegiateSports` sent |
| 34012 | errors |

## 4. Repro

`physedsports-force` (queue `force-physedsports-1222`), agent step `physed_force`. The step runs the swap's after-game code (`Fixes.PesAfter`) for the active Sim and a stadium, with its own listener on `kPlayCollegiateSports`. The full rabbit-hole visit is not played.

- Off arm: the event is not seen, `verdict: BROKEN`.
- On arm: the event is seen once, `verdict: FIXED`.

## 5. Overlap

No other switch swaps this method. NRaas and simler90 were not checked.
