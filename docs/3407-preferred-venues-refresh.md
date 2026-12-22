# 3407. Preferred venues not rebuilt on scuba level-up or selectability change (prefvenuerefresh)

2026-12-22. Built from the decompiled code, not run in game yet. Switch `prefvenuerefresh` (tuning `kPrefVenueRefresh`), default ON. Counters 34070-34072 (block 34070-34079). Code: `mods/ts3fixes/src/PrefVenueRefresh.cs`.

## 1. Cause [verified, decompiled]

Meta autonomy reads a Sim's preferred venues from `Autonomy.PreferredVenues`. `MetaAutonomyManager.UpdatePreferredVenuesForSim` rebuilds that list, and EA calls it only on:

- `Sim.OnStartup`;
- skill add or remove (`SkillManager.InternalAddElement` and `RemoveElement`);
- trait changes, career changes, seasonal lot markers and character import.

For a diving lot, `Sim.HasReasonToGoToVenue(IMetaObject)` reads two things none of those cover. A selectable Sim (`IsNPC = !IsSelectable`) needs scuba skill at or above the lot's `RequiredDivingLevel`. An NPC needs no level.

This leaves two stale cases:

- A scuba level-up past a lot's required level does not add that lot.
- A Sim that leaves or joins the played household (household switch, move out) keeps the list built under its old selectability. For example, an ex-household Sim without the level never gets the diving lots other NPCs get, until its next startup.

## 2. Fix

Swaps of `ScubaDivingSkill.SkillLeveledUp`, `Sim.OnBecameSelectable` and `Sim.OnBecameUnselectable`, installed only when the switch is on at load. After EA's body, each hook runs EA's `UpdatePreferredVenuesForSim` for that Sim, as EA's skill-add path does. No tuning change, and no player order or lock is touched.

## 3. Counters

| Slot | Meaning |
|---|---|
| 34070 | would: refreshes, runtime switch off |
| 34071 | refreshes run |
| 34072 | errors |

## 4. Repro

`prefvenuerefresh-force` (queue `force-prefvenuerefresh-1222`), agent step `prefvenue_force`. The step empties the active Sim's preferred venues and runs the hooks' after-step (`Fixes.PvrAfter`). It counts the venues, then puts the Sim's own list back.

- Off arm: the list stays empty, `verdict: BROKEN`.
- On arm: the list is rebuilt, `verdict: FIXED`.

## 5. Overlap

`prefvenuememo` (fix/prefvenuememo, docs/3021) speeds up `UpdatePreferredVenuesForSim` inside one call only, so these refreshes go through it and get EA's answer. NRaas and simler90 were not checked.
