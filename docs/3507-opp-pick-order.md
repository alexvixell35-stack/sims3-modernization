# 3507. GetRandomOpportunityForSim runs every requirement scan before the cheap filters (opppickorder, 2026-12-22)

Status: built from code, NOT RUN in game. Switch `opppickorder` (tuning `kOppPickOrder`), default ON: same candidates,
order and weights. Source `mods/ts3fixes/src/OppPickOrder.cs`, check `Fixes.OppPickOrderCheck run|result`. Counters
34656-34659 (34660-34663 spare).

## What EA's code does

- [verified, decompiled `OpportunityManager.GetRandomOpportunityForSim(Sim, OpportunityAvailability, List,
  OpportunityCategory)`] picks a table by category (and world for `None`), copies it, and for each entry tests
  `IsAvailable(sim) && (mask & availability) != 0 && !disallowed.Contains(guid)`, then keeps it if
  `ChanceToGetOnPhone * (rejected ? kUserRejectedOpportunityWeightMultiplier : 1) > 0`; finally
  `RandomUtil.GetWeightedIndex`.
- [verified, decompiled `Opportunity.IsAvailable`] repeat check, parent chain walk, every requirement and the
  requirement delegate. It runs on every entry, including the many that the mask or a zero phone chance rule out.
- Callers: household phone calls, PrivateEye cases, celebrity calls, the job board.

## Fix

A swap of that overload (only when on at load): same table (same switch, GhostHunter's extra career table), same order;
the mask, disallowed and `ChanceToGetOnPhone > 0` tests first, then `IsAvailable` on what is left, then EA's weights and
EA's `GetWeightedIndex`. The candidate list is identical; only requirement checks that could not change the answer are
skipped. [inferred] Requirement delegates are pure checks; if one draws a random number, skipping it changes only which
random number the pick sees, not the distribution. No tuning changes.

The hook holds no enumerator or closure across a game call (`waitinglocals`): the game cannot save one that is asleep at that moment.

## Counters

| slot | meaning |
|---|---|
| 34656 | would: a pick (runtime switch off) |
| 34657 | picks done cheap-first |
| 34658 | IsAvailable calls skipped |
| 34659 | errors |

## Forced repro

`opppickorder-force`, queue `tools/harness/queues/force-opppickorder-1222.json`, agent step `opppickorder_force`. It
builds the Skill phone candidate list both ways for the active Sim (must match), then times 50 EA phone picks.
Read-only.

- off arm: `verdict: BROKEN` (would 34656 +50).
- on arm: `verdict: FIXED` (fast 34657 +50, skipped 34658 up, same candidates). errors 34659 stay 0.

## Overlap

oppworldavail (docs/3504) adds a world test inside `IsAvailable`; this calls it, so they compose. No simler90 or NRaas
patch on this method.
