# 3503. "Suppress opportunity dialogs" also eats the day's career chance card (oppsuppresscards, 2026-12-22)

Status: built from code, NOT RUN in game. Switch `oppsuppresscards` (tuning `kOppSuppressCards`), default ON: a logic
fix that only matters with the option on. Source `mods/ts3fixes/src/OppSuppressCards.cs`, check
`Fixes.OppSuppressCardsCheck run|result`. Counters 34624-34626 (34627-34631 spare).

## What EA's code does

- [verified, decompiled `CareerEventManager.RollForEvent`] once a day, every event whose `IsAvailable` holds goes into
  one weighted pick (chance of any event `1 - prod(1 - L)`), career opportunity events included.
- [verified, decompiled `Career.EventOpportunity.IsEligible` / `RunEvent`] eligibility asks only "no career opportunity
  yet" and `IsOpportunityAvailable`; `RunEvent` calls `AddOpportunityNow(guid, allowReject: true, allowSuppression:
  true)`.
- [verified, decompiled `OpportunityManager.AddOpportunityNow(guid, bool, bool)`] with `SupressOpportunityDialogs` = 1
  it returns false at once. So with the option on, a day whose roll lands on an opportunity event has no event at all.
  On careers whose daily events are mostly opportunity events, the player gets few chance cards.

## Fix

A swap of `EventOpportunity.IsEligible` (only when on at load): with the option at 1 it returns false, so the roll runs
over the real cards with EA's weights and EA's formula. With the option off, EA's body runs unchanged. The other users
of these events (CrystalBall, the career-event cheat) add nothing with the option on anyway. A side effect, EA's own:
with no opportunity event available that day, `RollForEvent` clears the last career opportunity (`ClearLastOpportunity`),
which only feeds the opportunity chain test, and no opportunity is added with the option on.

Different from EA: with the option on, more chance cards than today (the rate EA's weights give when opportunity events
are excluded). No tuning changes.

## Counters

| slot | meaning |
|---|---|
| 34624 | would: an opportunity event left in the roll with the option on (runtime switch off) |
| 34625 | left out of the roll |
| 34626 | errors |

## Forced repro

`oppsuppresscards-force`, queue `tools/harness/queues/force-oppsuppresscards-1222.json`, agent step
`oppsuppresscards_force`. With the option at 0 the step finds a career opportunity event eligible for the active Sim
(a detached career object of that career, owned by the Sim), sets the option to 1, asks `IsEligible` and runs EA's
`AddOpportunityNow(guid, true, true)`; undo puts the option back.

- off arm: `verdict: BROKEN` (eligible, nothing added, would 34624 up).
- on arm: `verdict: FIXED` (not eligible, out 34625 up). errors 34626 stay 0.

## Overlap

oppworldavail (docs/3504) also narrows opportunity eligibility (world rule, in `Opportunity.IsAvailable`); different
methods. No simler90 or NRaas patch on this method.
