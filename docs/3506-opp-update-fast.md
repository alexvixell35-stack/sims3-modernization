# 3506. UpdateOpportunities makes 7 lists per Sim update for nothing (oppupdatefast, 2026-12-22)

Status: built from code, NOT RUN in game. Switch `oppupdatefast` (tuning `kOppUpdateFast`), default ON: exact.
Source `mods/ts3fixes/src/OppUpdateFast.cs`, check `Fixes.OppUpdateFastCheck run|result`. Counters 34648-34650
(34651-34655 spare).

## What EA's code does

- [verified, decompiled `Autonomy` simulation update, Autonomy.cs ~1014] every instantiated Sim with an opportunity
  manager calls `OpportunityManager.UpdateOpportunities` on its simulation update (the active Sim every update).
- [verified, decompiled `UpdateOpportunities`] it allocates 7 `List<>`s, drains
  `mOppsRemovedDuringTravelBecauseOfNullSourceOrTarget`, walks the opportunity table, then calls
  `OpportunityHistory.UpdateRejectedOpportunities` and fires `OpportunitiesChanged` only if something was removed.
  With no opportunity and nothing queued from travel, the only effect is `UpdateRejectedOpportunities`.

## Fix

A swap of `UpdateOpportunities` (only when on at load): in that case it calls EA's `UpdateRejectedOpportunities`
directly; otherwise EA's body runs. Same results, no per-update garbage (less GC work on the sim thread). With
oppreject5d (docs/3500) on, `UpdateRejectedOpportunities` itself returns early on an empty table.

## Counters

| slot | meaning |
|---|---|
| 34648 | would: the fast case (runtime switch off) |
| 34649 | fast path taken |
| 34650 | errors |

## Forced repro

`oppupdatefast-force`, queue `tools/harness/queues/force-oppupdatefast-1222.json`, agent step `oppupdatefast_force`. It
picks an instantiated Sim without opportunities, calls `UpdateOpportunities` 500 times, and reads the heap growth and
the rejected table. Read-only.

- off arm: `verdict: BROKEN` (EA's body each call, would 34648 +500).
- on arm: `verdict: FIXED` (fast 34649 +500, rejected table as EA leaves it). errors 34650 stay 0.

## Overlap

oppreject5d (docs/3500) swaps `UpdateRejectedOpportunities`, which this calls; they chain. No simler90 or NRaas patch.
