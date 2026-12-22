# 3500. A refused opportunity is forgotten after ~192 sim-minutes, not 5 sim-days (oppreject5d, 2026-12-22)

Status: built from code, NOT RUN in game. Switch `oppreject5d` (tuning `kOppReject5d`), default ON: it restores EA's
tuned 5-day memory. Source `mods/ts3fixes/src/OppReject5d.cs`, check `Fixes.OppReject5dCheck run|result`
(`OppReject5dChecks.cs`). Counters 34600-34603 (34604-34607 spare).

## What EA's code does

- [verified, decompiled `OpportunityHistory.AddRejectedOpportunity`] a refused opportunity goes into
  `mUserRejectedOpportunities` stamped with `SimClock.CurrentTicks`.
- [verified, decompiled `OpportunityHistory.UpdateRejectedOpportunities`] the prune drops an entry once
  `(float)CurrentTicks - stamp >= kSimDaysToRememberUserRejection * 1440f`. That compares ticks with minutes. A
  sim-minute is 37.5 ticks (`SimClock`), so the 7,200 limit is about 192 sim-minutes, not 5 sim-days.
- [verified, decompiled `OpportunityManager.UpdateOpportunities`] the prune runs on every update of every selectable Sim.
- [verified, decompiled `OpportunityManager.GetRandomOpportunityForSim`] a remembered refusal gets
  `kUserRejectedOpportunityWeightMultiplier` (x0.25) on its phone weight. Phone calls, PrivateEye case calls, celebrity
  Special calls and job board picks all use this pick, and they come hours to days apart, so the cut almost never
  applies: a refused opportunity comes back at full weight.

## Fix

A swap of `UpdateRejectedOpportunities` (installed only when the switch is on at load) that compares against
`SimClock.ConvertToTicks(kSimDaysToRememberUserRejection, TimeUnit.Days)`. Same table, same stamps, same float math,
the tuned 5 days now read as days. No tuning value changes. It applies to every Sim (a gameplay restoration, no
teleport or save-format change; the table and its stamps are EA's own).

Exact speedup in the same hook: an empty table returns at once, and the drop list is made only when something expires
(EA allocates a list on every call).

With the runtime switch off after load, the hook counts the entries EA drops early (would) and runs EA's body.

## Counters

| slot | meaning |
|---|---|
| 34600 | would: a refusal EA drops before 5 days (runtime switch off) |
| 34601 | kept: a refusal past EA's 192-minute limit kept (counted once per entry) |
| 34602 | dropped after 5 days |
| 34603 | errors |

## Forced repro

`oppreject5d-force` (tools/harness/repros.json), queue `tools/harness/queues/force-oppreject5d-1222.json`, agent step
`oppreject5d_force` (`ForceOppReject5dHandlers.cs`). The step puts two refusals with unused guids into the active Sim's
history (8,000 ticks old and 280,000 ticks old), calls the prune, reads the table and the counter deltas, and takes the
entries out again.

- off arm: `verdict: BROKEN`, the 3.6-hour-old refusal is gone, would 34600 up.
- on arm: `verdict: FIXED`, it is kept, the 5.2-day-old one is dropped, kept 34601 and dropped 34602 up.
- errors 34603 stay 0.

## Sibling sweep (tick against minutes, all assemblies)

Rule `tools/static/tick-minute-shapes.py` over all decompiled assemblies (gameplay, objects, store, UI, ScriptCore,
SimIFace), plus a per-file pass over every variable stamped from `SimClock.CurrentTicks`: every other tick
difference converts with `ConvertFromTicks` / `ConvertToTicks` or compares two tick values. Two raw tick constants have
no minute evidence and are left alone: `KissingBoothAttendant.TakeABreak` (+300 ticks, about 8 sim-minutes; no
tunable), `Camera.kActiveLotEvaluationPeriod` (60 ticks, typed as a tick period).

## Overlap

No other ts3fixes switch swaps this method. simler90's core does not patch it (docs/data/mod-method-diff.csv). NRaas
does not either.

## Larger worlds

Per Sim, per update, one small table; nothing scales with the world.
