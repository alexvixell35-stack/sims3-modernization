# 1028 rc1219 U1: queued take-out wait counts unheld time only

Branch `bugfix/rc1219-lotlimit-wait`. Full cause, fix and queue: `docs/handoff/rc1219-lotlimit-wait.md`. Built, selftest `recloud` green, NOT RUN in game.

Symptom: `lot-limit: queued-take-out ... ms=193000..208278 limit-ms=60000 end=refused`. The retry wait was measured from `sRcNpcT0` while the step was paused or in a save, so the first answer after the hold was already over 60 s. Fix: `RecloudCore.UnheldT0` credits the held time (max 600 s per hold, then the old limit applies) and hand-offs set `sRcNpcT0` (AW33 part 3).

## Pre-mortem
1. A hold credited twice: `sRcHeldSince` is cleared right after the credit.
2. A job ends while held: impossible, ending needs a run; `sRcJob == null` clears the marker.
3. Long pause without save: capped at 600 s, then the limit applies (long hard ceiling).
4. Clock `CbNowUs` goes backwards: `UnheldT0` returns t0 when held >= now.

## Static review
The retry loop still ends by `Over(waited)` on unheld 60 s. Only the retry line and `CloudedRecloudUnit` read `sRcNpcT0`. No Sim behaviour change (a refusal line and a retry end only); household and selected Sims untouched. Mutants `RecloudCore.cs`: 20 killed, 0 survived.
