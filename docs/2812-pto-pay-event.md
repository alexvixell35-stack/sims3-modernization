# 2812. Paid days off and the pension send the pay event twice (ptopayevent, 2026-12-22)

Status: built from code, NOT RUN in game. Switch `ptopayevent` (tuning `kPtoPayEvent`), default ON because it restores
EA's intended behavior (an EA bug fix; it covers household Sims by design, the pays are household pays). Source
`mods/ts3fixes/src/PtoPayEvent.cs`, check `Fixes.PtoPayEventCheck run|result`, forced repro `ptopayevent-force`
(queue `tools/harness/queues/force-ptopayevent-1222.json`).

**Gameplay change, stated plainly:** "earn N simoleons" wishes and challenges count a paid vacation day, a paid sick
day and each pension payment once, as they count every other pay. Money paid is unchanged.

## What EA's code does

- [verified, decompiled `Occupation.PayOwnerSim`] with a household: `ModifyFunds(amount)` and
  `GotPaidEvent(CreatedSim, amount, type)`. The `ActiveCareer` and `SkillBasedCareer` overrides call it first.
- [verified, `Occupation.PayPto`] `PayOwnerSim(pay, kCareerVacationPay)` and then its own
  `GotPaidEvent(..., pay, kCareerVacationPay)`.
- [verified, `Occupation.RetirementAlarmCallback`] `PayOwnerSim(pension, kCareerRetirementPay)` and then its own
  `GotPaidEvent(..., pension, kCareerRetirementPay)`.
- [verified] every other `GotPaidEvent` site (normal pay, bonus, job cash, opportunity rewards, gigs, royalties, sales)
  sends it once.
- [verified, `DreamsAndPromisesDelegateFunctions` / `ChallengeDelegateFunctions.EarnNSimoleonsFeedbackFunction`] the
  listeners add `GotPaidEvent.Amount` for any pay type. `EventTracker.SendEvent` runs listeners at once.

In play: each paid day off and each pension payment counts double toward "earn N simoleons"; a retired Sim reaches such
a wish at half the money.

## Fix

Swaps of `Occupation.PayPto` and `Occupation.RetirementAlarmCallback` mark the one `PayOwnerSim` call they make (this
occupation, this pay type). A swap of `Occupation.PayOwnerSim` sees the mark: with a household it pays
(`ModifyFunds`, EA's body) without its own event, so EA's explicit event right after is the single one. With no
household EA's `PayOwnerSim` does nothing and the explicit event is the only one; that path is unchanged. The mark is
taken by the first matching call (before any event can yield) and restored in a `finally`. Hooks only when the switch is
on at load; flipped off at run time the doubled event is kept and counted as "would".

## Siblings

A tool scan (method that sends event X, called within three lines before the same X is sent) over all decompiled
gameplay code: the only money-event pairs are these two. Other hits were the scanner seeing the method's own header
(`SellImageObject` sends `kSoldObject` for the seller and for a different artist Sim, by design;
`SportsAgentCareer.FinishWorking` sends `kEarnedMoneyAsSportsAgent` once). No other fix.

## Efficiency

The touched code runs once per pay; nothing to save. No efficiency switch.

## Counters

| slot | meaning |
|---|---|
| 30220 | would: a doubled pay event kept, runtime switch off |
| 30221 | fixed: `PayOwnerSim`'s own event dropped, EA's explicit one kept |
| 30222 | errors |
| 30223 | spare (30224-30229 spare too) |

## Forced repro

`ptopayevent-force` (agent step `ptopayevent_force`, `ForcePtoPayEventHandlers.cs`): an NPC with a paying Career and a
household; a `kGotPaid` listener for that Sim; `mPaySimForTimeOff` set (as `UpdateDaysOff` does) and EA's `PayPto`
called; then EA's `RetirementAlarmCallback` on the same career (an NPC gets no notice); events counted per call; the
money is given back and `mCalledInSick` restored. Off: 2 events per call, would +2, verdict BROKEN. On: 1 per call,
fixed +2, verdict FIXED. Errors 0. Not run yet.
