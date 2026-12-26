# 3804. Family funds clamped before the no-change test (fundsnochange, 2026-12-22)

Status: built from code, NOT RUN in game. Switch `fundsnochange` (tuning `kFundsNoChange`), default ON (EA intent).
Source `mods/ts3fixes/src/FundsNoChange.cs`, result line `Fixes.FundsNoChangeResult result`.

## What EA does

- [verified, decompiled] `Household.SetFamilyFunds(int value, bool sendEvents)`: `if (mFamilyFunds != value)` with the
  unclamped value, then `mFamilyFunds = Math.Min(Math.Max(value, 0), 99999999)`, `FamilyFundsChanged(old, new)`, and
  either `GameObject.sFundsDeltaInBuildBuy += value - old` (Build/Buy) or `SendEventsOnFundsChanged(old)`.
- At 0 funds a set to -50 (a cost charged when broke) fires `FamilyFundsChanged(0, 0)` and `SendEventsOnFundsChanged`
  (the "Worry About Money" topic and `kLowFamilyFunds` for every member) though nothing changed. In Build/Buy the delta
  gets the unclamped amount; `GameObject` sends it on leaving Build/Buy as `kHomeValueIncreasedInBB` (wish and
  opportunity progress for money spent) and as the old value of `SendEventsOnFundsChanged`. At the top cap the same.

## Fix

- The value is clamped first, as EA does. If it equals the current funds nothing happens (EA's own `!=` test).
  Otherwise EA's `SetFamilyFunds` runs with the clamped value, so events and the Build/Buy delta use the real change.
- In-range sets go straight to EA's method.

## Counters

| Slot | Meaning |
|------|---------|
| 36440 | would: an out-of-range set (switch off, EA's method with the raw value) |
| 36441 | fixed: no-op set skipped |
| 36442 | errors |
| 36443 | fixed: out-of-range set passed on clamped |

## Proof status

Forced repro `fundsnochange-force`, queue `tools/harness/queues/force-fundsnochange-1222.json`: an NPC household set to
0 with EA's `SetFamilyFunds(0, false)`, `FamilyFundsChanged` listened to, EA's `SetFamilyFunds(-50, false)`, funds put
back. Off must fire the event (would 36440), on not (fixed 36441), errors 0. Built from code, not yet run in game.
