# 2237. readyownguard: READY gate on a ts3native without JOBBUSY op 3 (2026-12-20)

Switch `readyownguard` (ts3fixes, default on since 2026-12-22, needs `readyowndone`). Counters [12360] op 3 answers contradicted by op 0,
[12361] sessions switched to op 0. Run in game 2026-12-20 on a native without op 3 (§4): fixes the caps there.

## 1. Problem (from logs, 2026-12-19)

From the first 12-19 run on, about 90-98% of async route waits ran to AsyncWait's 1000-poll cap (`ufplan: kind 0` lines
of 33-36 s; the native summary reads `started 680 ... collected 64 dropped 599`). Household Sims sat for hours in
pass-out and cooking, because a task asleep in that wait takes no cancel.

Which side changed: every run whose ts3fixes tree has `readyowndone` (v0.3.5, docs/664, default ON) shows the caps;
every run built from a tree without it (12-14 base trees, the 12-16 clouding tree) shows none. That held across three
ts3native builds (`0.36.311-m1203m`, `0.36.341-combo1211g`, `0.36.366-cc1216`), at normal and ultra speed. The two
natives the capped runs used (`0.36.311-m1203m`, `0.36.366-cc1216`) take JOBBUSY ops 0-2 only (`optLo <= 2` in
GetOptionHook); op 3 arrived with the v0.3.5 native (`optLo <= 3`, JyReadyBusy).

## 2. Cause (inferred from code and logs)

docs/664 §3 assumed that a ts3native without op 3 passes the ask on to EA's GetOption and gets false, which would turn
off only the skip. The logs show the opposite: right after each cap, StepAside's op 0 ask says "job over" within a few
ticks (`jobyield: poll cap, N ticks ..., job over`: 674 of 674 lines on 12-19, 1-5 ticks for 629 of them, 15 at most), so the worker was idle. READY returns false only
for a queued or running job, and op 3 on a native that has it answers busy only while a job runs. Only EA's answer to
the passed-on op 3 can keep the wait off READY while the worker is idle. EA's GetOption body (0x74D040) is not
decompiled here; why it answers true is the open point.

## 3. Fix

In ReadyOwnBusy, when op 3 says busy and the switch is on, ask op 0 on the probe route (the same ask jobyieldready
already makes every poll without readyowndone). On a native with op 3, busy needs a running job, so op 0 is busy too.
"op 3 busy, op 0 idle" means the ask was passed on to EA, or a job ended between the two asks. That poll goes to READY,
and after `ReadyOwnGuardCore.kMissMax` (3) such answers the session gives up on op 3 and polls as jobyieldready alone
(the pre-v0.3.5 behaviour). After the first op 3 "idle" it never does (`ReadyOwnGuardCore.kKnown`): a native with op 3
answers idle at the end of every wait, the native without it never did in the runs (§4). Until 2026-12-22 "idle" only
restarted the count, so three short jobs that each ended between the two asks could have cost a good native its op 3. Each wait reads the switches once when it starts. One
`readyownguard:` line marks the switch. Rule and self-check: `ReadyOwnGuardCore`,
`tools/selftest/readyownguard`.

## 4. Game runs (2026-12-20)

Native without op 3 (stallwatch-1205, `0.36.311-m1203m`), Sunset Valley, normal speed, autopilot + household_routine
every 140 s. Capped = `ufplan: kind 0` lines of 30 s or more.

| arm | drive | kind 0 plans capped | native collected / dropped | guard line |
|---|---|---|---|---|
| A defaults | 12 min | 490 of 494 | 50 / 561 | - |
| B readyownguard on (first build) | 12 min | 0 of 120 | 1320 / 0 | once |
| B2 readyownguard on (restart build) | 23 min | 0 of 124 | 1455 / 1 | once |
| C defaults, readyowndone off at runtime | 12 min | 93 of 171 | 846 / 96 | - |

- B2 counters at the end: [6036] op 3 asks 8, of them [12360] 7 contradicted by op 0 and 1 both busy, no op 3 "idle";
  [12361] 1; [58] poll caps 0 over [56] 1473 waits. The guard switched the session after the third answer; the other
  answers came from waits that had started on op 3.
- B's job was judged FAIL only because its job file matched the line against the agent output (`must`); the line is
  in the ts3native log (`mustLog`). B2 uses `mustLog` and passes.
- C is not a second cause: 92 of its 93 caps are waits that started in the first ~40 s of live mode, before the agent's
  `readyowndone=false` step ran (a wait keeps the switch value it started with, up to the 1000-poll cap). After the
  flip: one plan of 30 s or more out of about 79 (a 59.6 s unseen-fallback cut plan, no poll cap).
- Not covered: a native with op 3 (none on the test machine); there the guard only adds an op 0 ask on op 3 "busy".

Why it is on (2026-12-22): a player who updates the package and keeps an older `.asi` has the 35-60 s waits without it, and nothing
tells him. On a native with op 3 the guard costs one more ask per poll while the answer is busy, the same ask every poll made
before v0.3.5. A wrong contradiction only sends one poll to READY, which is EA's own way. Not run in game on a native with op 3.

Leads (not changed here): other GetOption2 messages with non-zero low bits that rely on "an older native answers false"
should be checked the same way.
