# 2491. Hired sitter's leave timer after midnight (sitterwrap, 2026-12-21)

Status: built from code, NOT RUN in game. Switch `sitterwrap` (tuning `kSitterWrap`), default off. Source
`mods/ts3fixes/src/SitterWrap.cs` (rule in `SitterWrapCore.cs`, self-check `tools/selftest/sitterwrap`), agent check
`Fixes.SitterWrapCheck`. Counters 13130-13132.

## 1. Cause

[verified, decompiled `BabysitterSituationBase.ParentsAreStillHome.Init`] A hired sitter (not live-in) whose parents are
home gets a one-shot `TimeToLeave` (job done, leave) after `max(Babysitter.EndTime - SimClock.Hours24,
Babysitter.MinBabysittingTime)` hours. `kEndTime` is 23 ("End time for babysitter to leave"), `kMinBabysittingTime` 10
(shipped; the 3 in the code is only the default).
`Hours24` is an int from 0 to 23, so the expression means "until tonight's 23:00, at least 10 h" only before midnight
(from 13:00 on it is always the 10 h). After
midnight it targets 23:00 of the next day: 23 h at 00:xx, 20 h at 03:xx, where a sitter called just before midnight
gets 10 h.

This happens when the sitter is called after midnight with the parents home, and when the parents come back within the
half hour of `ParentsHaveLeft` (EA returns to `ParentsAreStillHome`, whose `Init` arms the timer again). The sitter then
stands around the family all day for one flat fee.

[verified, our code] `serviceleave` (docs/564, ServiceLeave.cs `SlRearm`) re-arms this alarm after a worker reset with
EA's expression, so it had the same wrap.

## 2. Fix

- Rule (`SitterWrapCore.LeaveHours`): before sunrise (`World.GetSunriseTime()`; EA's own night is `SimClock.IsNightTime`,
  sunset to sunrise) the night's end time has passed, so the timer is EA's `MinBabysittingTime`. From sunrise on, EA's value.
  It is never longer than EA's value and never under the minimum. No EA tuning value changes.
- `sitterwrap` swaps `ParentsAreStillHome.Init` (only when on at load): EA's `Init` runs, then, when the rule gives a shorter
  delay, the alarm EA armed is replaced by the same alarm (callback `TimeToLeave`, name, `DeleteOnReset`, owner the worker)
  with the shorter delay. A live-in service (Butler) arms none and is untouched.
- `serviceleave`'s re-arm uses the same rule (`Fixes.SwLeaveHours`): with `sitterwrap` off it is EA's expression as before,
  with it on the fixed one. No new switch for our own copy.

Every lot: a service NPC's leave timer; nothing teleported, faked or saved differently. No player order is touched; the
player can still dismiss the sitter at any time.

## 3. Counters and check

13130 timers shortened, 13131 `Init`s left with EA's value, 13132 errors, 14060 would (the rule applies but the
runtime switch is off: EA's alarm kept). `SitterWrapCheck("result")` logs one line with them. `Fixes.SitterWrapCheck(what)`: hooks n/1, switch,
the delay now, and an off/on table over the day.

## 4. Proof (forced repro, not run)

Forced repro `sitterwrap-force`, queue `tools/harness/queues/force-sitterwrap-1221.json` (proof package built with
`--on kSitterWrap`). At 01:00 the agent step `sitterwrap_force` makes an NPC the hired sitter and sets EA's
ParentsAreStillHome state, off then on. Off must show `would` 14060 and the alarm about 22 h away; on `fixed` 13130 and
about 10 h; errors 13132 at 0. Built from code, not yet run in game.
