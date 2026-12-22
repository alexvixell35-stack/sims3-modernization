# 12100. Service work alarms that outlive the work: `svcleavealarm`

Built 2026-12-19 from decompiled code (confirmed with ilspycmd), not run in game. Default off. Counters 10650-10653
(`kCounterSlots` 10654). Code: `mods/ts3fixes/src/SvcLeaveAlarm.cs`, rule `SvcLeaveAlarmCore.cs`, self-check
`tools/selftest/svcleavealarm`, repro `svcleavealarm-check`.

## 1. The bug shape

A service situation keeps one alarm on the root situation (not on a child state), arms it when the work starts and
removes it only when the whole situation ends. Once the leave is decided (dismissed, fired, job done), the situation
moves to `ServiceSituation.LeaveLot<T>` or its own `NPCIsFired`, but the work alarm still fires and acts as if the
worker were still at work. `ChildSituation` states clean up their own alarms; these two root alarms are the ones that
do not [verified, decompiled].

## 2. Maid: `MaidSituation.mTimeToFinishHandle`

- Armed in `OnStartCleaning` (Gaussian between `kMinCleaningTime` and `kMaxCleaningTime`, 2 h; 2-6 h for an
  inappropriate maid), removed only in `MaidSituation.CleanUp`.
- `SetToLeave` (dismiss) and `SetToFire` move to `LeaveLot` / `NPCIsFired` and leave it armed.
- `TimeToFinish` then runs `Lot.MagicallyCleanUp()` (the whole lot cleaned for a dismissed or fired maid) and
  `SetState(new LeaveLot)`. In `NPCIsFired` that replaces the state while the firing social runs; `Situation.CleanUp`
  clears the social's callbacks, so `NPCIsFired.OnFinished` never runs and neither does `Service.FireSim`: the fired
  maid stays in the pool and can be sent again. In `LeaveLot` the leave restarts (a second drive-away pushed, the first
  one's callbacks cleared).
- docs/582 listed the dismiss case as a lead; `carpoolreset` (docs/2040 §7) covers a second maid re-arming the alarm,
  and `serviceleave` re-arms it after a reset only while the maid is working, so neither touches this case.

## 3. Babysitter and butler: `BabysitterSituationBase.mCheckForChildAlarm`

- Armed in `Babysitting.Init` (repeating, `kBabysitterCheckForChildTime` = 10 sim-minutes, owned by the worker),
  removed only in `EndService`. Dismiss, fire, job done and `ServiceTerminated` go through `LeaveLot` and exit without
  `EndService`. docs/976 noted the missing removal but saw no path where the worker outlives the situation; the path
  here is the leave itself.
- During `LeaveLot` / `NPCIsFired`, `CheckForChild` still runs every 10 minutes:
  - no child left in the household (`ServiceTerminated`): `SetToLeave` again, so a new `LeaveLot` every 10 minutes,
    each one pushing another drive-away and clearing the previous one's callbacks;
  - a lonely child: `AttendToNeedsOfSim` gives the leaving worker `AddExitReason(Finished)` and pushes a Chat;
  - a hungry child with too little food: a cooking push on the leaving worker.
- After the situation has exited, a worker that is not destroyed (one with a virtual home goes home instead) keeps the
  alarm and acts on the dead situation.

## 4. The fix

`svcleavealarm` hooks `MaidSituation.TimeToFinish` and `BabysitterSituationBase+Babysitting.CheckForChild`:

| situation state | result |
|---|---|
| `LeaveLot`1`, `NPCIsFired` | callback does nothing ([10650] maid, [10651] babysitter) |
| situation exited (babysitter) | the alarm is removed as EA's `EndService` removes it ([10652]) |
| any other state (cleaning, hang-around, babysitting states) | EA's callback, unchanged |
| switch off, or any exception ([10653]) | EA's callback |

It applies on every lot: it is an EA bug fix that teleports, fakes and saves nothing differently. No household or save
data is written by the hook, so there is no `hh` twin.

Repro (live, not run): an inappropriate maid dismissed after ~2 h of cleaning (on: [10650] +1, the lot keeps its mess);
a babysitter whose last child ages up to teen while she is there (off: a new `LeaveLot` every 10 minutes; on: [10651]
grows and she leaves once).

## 5. Siblings

Rule: a root-situation alarm armed in a work state, removed only in `CleanUp` or `EndService`, whose callback calls
`SetState`. In the service situations (`grep AddAlarm` over `Sims3.Gameplay.Services`): `ButlerSituation.mPayButlerAlarm`
(covered by `butlerpayalarm`, docs/593), `ServiceSituation.mAlarmShowSim` (`OnServiceStarting` re-run by
`RouteToLot`'s retry overwrites the handle; the callback only unhides the worker; listed, not fixed). Every other
service alarm lives on a child state and is removed in that state's `CleanUp`.

## 6. Proof status

Built, not run in game. Offline: `node tools/selftest/svcleavealarm/run.ts`.
