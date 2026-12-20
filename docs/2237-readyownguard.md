# 2237. readyownguard: READY gate on a ts3native without JOBBUSY op 3 (2026-12-20)

Switch `readyownguard` (ts3fixes, default off, needs `readyowndone`). Counters [12360] op 3 answers contradicted by op 0,
[12361] sessions switched to op 0. Built from code and logs, not run in game.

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
(the pre-v0.3.5 behaviour). One `readyownguard:` line marks the switch. Rule and self-check: `ReadyOwnGuardCore`,
`tools/selftest/readyownguard`.

## 4. Proof plan

A/B on a native without op 3 (stallwatch-1205), Sunset Valley, normal speed, 16 min each: A defaults (expect the caps),
B readyownguard ON (expect [12361]=1, the line, and caps near 0), C defaults with readyowndone flipped off at runtime
(cause check without the fix). Judge by the share of `ufplan: kind 0` lines of 30 s or more and by the native
`collected` / `dropped` counts.

Leads (not changed here): other GetOption2 messages with non-zero low bits that rely on "an older native answers false"
should be checked the same way.
