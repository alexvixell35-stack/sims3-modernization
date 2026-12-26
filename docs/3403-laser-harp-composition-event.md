# 3403. Laser harp compositions learned by level-up miss their event (harpcomp)

2026-12-22. Built from the decompiled code, not run in game yet. Switch `harpcomp` (tuning `kHarpComp`), default ON. Counters 34030-34032 (block 34030-34039). Code: `mods/ts3fixes/src/HarpComp.cs`.

## 1. Cause [verified, decompiled]

On a band skill level-up, `BandSkill.SkillLeveledUp` adds the level's compositions to `mKnownCompositions` and sends one `BandEvent` per new composition. The id depends on the composition's instrument:

| Instrument | Event id sent |
|---|---|
| Bass | `kLearnedBassComposition` |
| Drums | `kLearnedDrumsComposition` |
| Piano | `kLearnedPianoComposition` |
| anything else | `kLearnedComposition` (the guitar id) |

`SkillNames.LaserHarp` (134) has no case. `LaserHarpSkill` does not override the method. So a laser harp composition learned by level-up is sent with the guitar id.

EA's other path, `BandInstrument.DestroyBook` (learning from sheet music), does map LaserHarp to `kLearnedLaserHarpComposition`. That is the event the laser harp wishes ("Learn a new Laser Harp composition") listen for. So level-ups never count for those wishes.

## 2. Fix

A swap of `BandSkill.SkillLeveledUp`, installed only when the switch is on at load. Other band skills run EA's body only. For a `LaserHarpSkill`, the hook counts the known compositions before EA's body. After it, the hook sends `BandEvent(kLearnedLaserHarpComposition, Sim, null, LaserHarp)` for each laser harp composition EA added, the same event `DestroyBook` sends. EA's own `kLearnedComposition` event is left as EA sends it.

## 3. Counters

| Slot | Meaning |
|---|---|
| 34030 | would: laser harp compositions learned by level-up, runtime switch off |
| 34031 | laser harp events sent |
| 34032 | errors |

## 4. Repro

`harpcomp-force` (queue `force-harpcomp-1222`), agent step `harpcomp_force`. The step appends one unknown laser harp composition to the active Sim's skill, then runs the after-level-up step (`Fixes.HcAfter`) with its own listener. Afterwards it undoes both.

- Off arm: 0 events seen, `verdict: BROKEN`.
- On arm: 1 event seen, `verdict: FIXED`.

## 5. Overlap

No other switch swaps `BandSkill.SkillLeveledUp`. NRaas and simler90 were not checked.
