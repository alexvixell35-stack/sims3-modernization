# 2105. Hospital therapy and shots bill a Sim with exactly the cost (`hospitalexactcost`)

2026-12-19, decompiled, built from code, not run in game. Default off. Counters 10059-10062. Code:
`mods/ts3fixes/src/HospitalExactCost.cs`, rule `HospitalExactCostCore.cs`, self-check `tools/selftest/hospitalexactcost`.

## 1. Bug [verified, decompiled]

`Hospital+GetTherapy`, `+GetAllergyShot` and `+GetFluShot`: each Test greys the interaction out ("Can't afford") only
when `FamilyFunds < cost`, so a Sim with exactly the cost may start it. After the stage, `InRabbitHole` charges only
when `FamilyFunds > cost`; otherwise (outside the future world) it shows the "not enough Simoleons" notice and adds the
cost to `UnpaidBills`. So a Sim with exactly the cost is told it cannot pay and gets a bill, with the money untouched.
`Hospital+GetMedicalAdvice` is consistent (its Test and its charge both use `>`) and is not changed.

## 2. Fix

With `hospitalexactcost` on (installed only when on at load), the three `InRabbitHole` hooks run EA's steps (therapy's
confirm dialog, the stage, commodity updates, and on stage complete: end the midlife crisis / `AllergyShot` /
`Vaccinate`) with the Tests' rule for the charge: `funds >= cost` pays. Funds below the cost are billed with EA's notice,
and the future world stays free, as in EA's code. Switch off at run time, or a reflection miss: EA's own body runs.
Applies to every Sim (an EA bug fix). No mod overlap known.

## 3. Counters and check

[10059] exact-cost Sims charged instead of billed, [10060] finished runs (on), [10061] errors (EA body ran),
[10062] billed (funds below the cost).
`Ts3Fixes.Fixes.HospitalExactCostCheck run|result` (repro `hospitalexactcost-check`): the pure charge decision for
funds == cost (off: billed, BROKEN; on: charged, FIXED) with funds < cost as control.

Game repro (not run): household funds set to exactly the flu shot cost (`kCostOfFluShot`), Get Flu Shot at the
hospital. Off: notice and unpaid bill, funds unchanged; on: funds go to 0, no notice, no bill.
