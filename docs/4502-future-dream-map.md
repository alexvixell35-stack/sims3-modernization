# 4502. Future skill: the Digital Dreamer map is shared by every Sim (dreammap)

Status: built from code, NOT RUN in game. Switch `dreammap` (tuning `kDreamMap`), default ON because it restores EA's
intended behavior. Source `mods/ts3fixes/src/DreamMap.cs`; counters 40620-40626 (block 40620-40629). Into the Future only.

## Cause [verified, decompiled FutureSkill, BedDreamPod]

- `FutureSkill.DreamsHadMap = new bool[148]` is a field initializer, so the array lives on the Future skill prototype.
  `FutureSkill.Clone` only calls `base.Clone` (`MemberwiseClone`): every Sim's Future skill shares the prototype's array.
- `UpdateUniqueDreamsHad(key)` (called from `BedDreamPod`) counts `mUniqueDigitialDreams` only when the dream/outcome
  pair is not yet marked. A pair any Sim has had is marked for all Sims, including Sims who learn the skill later.
- The Digital Dreamer challenge needs `knumUniqueDigitalDreams` (50, XML) of 48 dreams x 3 outcomes: a second
  Future-skilled Sim may never finish it, and the first Sim's map fills with the others' dreams.
- `MergeTravelData` copies the count back from the travel copy but not the map.

## Fix

- (a) After EA's `FutureSkill.Clone`, the copy gets its own `new bool[148]`.
- (b) Before EA's `FutureSkill.OnLoadFixup`, existing data is migrated per Sim: a Sim with 0 unique dreams gets a fresh
  map (every mark it holds came from another Sim); a Sim with progress gets its own copy of the map it has. Marks from
  several Sims in one shared map cannot be told apart, so none are removed and nobody loses progress; from then on each
  Sim's map only changes with its own dreams.
- (c) After EA's `MergeTravelData`, the map is copied from the travel copy with the count, so they stay in step.
- Applies to all Sims (EA bug fix). Hooks only when the switch is on at load; with the runtime switch off they count
  would-fix and keep EA's behavior.

## Counters

| slot | meaning |
|---|---|
| 40620 | clone fixed: own map |
| 40621 | clone would (switch off: shared map) |
| 40622 | load: own copy given (Sim with progress) |
| 40623 | load: stale map reset (0 dreams, marks from others) |
| 40624 | load would (switch off: 0 dreams with marks from others) |
| 40625 | travel merge copied the map |
| 40626 | errors |

Check: `Ts3Fixes.Fixes.DreamMapCheck("run"|"result")` (rows + live count of Future skills sharing a map).

## Repro

`dreammap-force`, queue `tools/harness/queues/force-dreammap-1222.json`, agent step `dreammap_force`: two human Sims
get the Future skill with EA's `AddElement`; EA's `UpdateUniqueDreamsHad(key)` on Sim A, then the same key on Sim B.
Off: shared map, B's count stays (BROKEN). On: own maps, B's count +1 (FIXED). Errors 0. The skills are removed after.

## Overlap

None known (NRaas, simler90: no patch of these methods).

## Unbounded worlds

Per-Sim state only.
