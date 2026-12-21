# 2492. Daycare social-worker check with a missing child (daycaresocialnull, 2026-12-21)

Status: built from code, NOT RUN in game. Switch `daycaresocialnull` (tuning `kDaycareSocialNull`), ON by default: it restores EA's intended behavior. Source
`mods/ts3fixes/src/DaycareSocialNull.cs` (rule in `DaycareSocialNullCore.cs`, self-check
`tools/selftest/daycaresocialnull`), agent check `Fixes.DaycareSocialNullCheck`. Counters 13140-13142.

## 1. Cause

[verified, decompiled `Sims3.Gameplay.CAS.Household`] After a motive failure warning, `SetSocialWorkerTrigger` sets
`mbHouseholdUnderSocialServiceWatch`, shows the warning and arms a one-shot alarm (2 h; the daycare's
`kDaycareHoursToCheckForSocialWorkerTrigger` when the home lot runs a daycare workday) that runs
`TriggerSocialWorkerForChildAbuse`. That method builds its list from the household's Sims plus, for a daycare workday on the
home lot, `SimDescription.Find(id).CreatedSim` for every daycare child id, with no null check, and then calls
`IsPetBelowSocialWorkerThresholds` on each entry. The watch flag is cleared only at the end of the method.

A daycare child id with no description, or a description with no Sim (the child dematerialized, picked up or gone home while
still monitored), throws a script error: no request is made, and the flag stays true. `SetSocialWorkerTrigger` returns early
while it is true, so that household gets no further warning and no social worker until a household switch (PlumbBob calls
`ResetSocialWorkerTrigger`).

EA's own sibling `DaycareWorkdaySituation.ChildSims` skips exactly those ids (description and Sim both non-null).

## 2. Fix

A swap of `Household.TriggerSocialWorkerForChildAbuse`, installed only when the switch is on at load:

- When every daycare child id resolves to a Sim (or there is no daycare workday), EA's body runs unchanged.
- Otherwise the same check runs over the household's Sims plus EA's `ChildSims`: the first Sim below EA's thresholds
  (`IsPetBelowSocialWorkerThresholds` or `IsChildBelowSocialWorkerThresholds`) makes EA's request on EA's internal
  `SocialWorkerChildAbuse.Instance` (reached by reflection, called as its public `Service` base).
- Either way the watch flag is cleared at the end, as EA's body does when it completes.

Every household: an EA bug fix; nothing is teleported, faked or saved differently.

## 3. Counters and check

13140 checks run over `ChildSims` (EA would have thrown), 13141 watch flags cleared that EA's body left set (it threw, or
returned early with no social-worker service), 13142 errors. `Fixes.DaycareSocialNullCheck(what)`: hooks n/1, switch, the
service, households, daycares with an id EA would throw on, households under watch.

## 4. Proof plan (forced repro, not run)

On the active household's daycare lot during a workday, with a monitored child: dematerialize that child (or add a fake id
to the situation's `mChildMonitors` by reflection), call `SetSocialWorkerTrigger(adult, Hunger)`, then invoke the private
`TriggerSocialWorkerForChildAbuse` by reflection. Off: a script error (NullReferenceException) and the watch flag still true.
On: no error, the flag false, counter 13140 +1.
