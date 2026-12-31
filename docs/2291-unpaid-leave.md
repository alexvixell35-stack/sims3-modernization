# docs/2291: paid days off wipe an unpaid leave (`unpaidkeep`)

ts3fixes `UnpaidLeaveKeep.cs`, switch `unpaidkeep` / `kUnpaidKeep`, on by default.

## What happens

A Sim can ask for 1, 2 or 5 days of unpaid leave by phone. If they get paid days off during it, the rest of the unpaid leave is gone.

- [verified, decompiled] `Occupation.TakePaidTimeOff` adds the paid days and sets `mUnpaidDaysOff = 0`. It leaves the time until the Sim may ask
  again (`mUnpaidTimeOffCooldownTimeStamp`, up to 240 hours) as it is.
- [verified, decompiled] Callers: a wedding (2 days for both), an adoption, a pregnancy, a day off for a child's sake, a sick day.
- [inferred] It may be meant that paid days replace unpaid ones. But a Sim with 5 days who marries then has 2, must go to work sooner than
  without the wedding, and cannot ask again.

## The fix

Paid days still replace unpaid days, but only as many as were given: 5 unpaid and then 2 paid are 2 paid and 3 unpaid, 5 in all.

## Test

Repro `unpaidkeep-force` (`Baseline-BP-Spring`, Steam 1.67), with EA's own `TakeUnpaidTimeOff(5, 240)` and `TakePaidTimeOff(2)`.

| Switch | Paid | Unpaid | Next work | Verdict |
|---|---|---|---|---|
| off | 2 | 0 | in 49 h | `verdict: BROKEN` |
| on | 2 | 3 | in 121 h | `verdict: FIXED` |

A real wedding was not played.
