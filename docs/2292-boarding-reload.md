# docs/2292: a load loses the boarding school car, the enrolment and the tuition (`boardreload`)

ts3fixes `BoardingReload.cs`, switch `boardreload` / `kBoardReload`, on by default.

## What happens

The tuition is paid at the enrolment. The next morning one car comes for the child (`BoardingSchoolPickUpSituation`). When the game is saved while
the car is on its way:

- [verified, in game] A few seconds after the load the driver's interaction ends, as the school bus driver's does (docs/2287), and the car is gone.
- [verified, decompiled] EA's `OnFailure` then takes the child out of the school and puts them back into the town school. There is no refund and
  no message.
- [verified, decompiled] The situation's `BSD` (school data) is `[Persistable(false)]`, so it is empty after every load. `bsrefund`
  (docs/546 section 12, off by default) reads it and gives nothing back in this case.

## The fix

The pick-ups in the save are noted when a world is up, with the school the child is enrolled in. For 15 sim minutes the fix looks every 3 minutes
whether one has ended with the child still in town. If so, the enrolment is restored and EA's own pick-up starts again. It costs nothing more. With no pick-up
in the save there is no alarm.

## Test

Repro `boardreload-force` (`Baseline-BP-Spring`, Steam 1.67): one save with the car on its way.

| Switch | After the load | Verdict |
|---|---|---|
| off | no car, child not enrolled | `verdict: BROKEN` |
| on | a new car comes, the child is at the boarding school | `verdict: FIXED` |

The enrolment was set by the test, without EA's dialog and payment. Not run: a save while the car waits at the house or drives away with the child.

`reflect_call Ts3Fixes.Fixes.BoardingReloadState` gives the last decision.
