# lot-copy-minors-1228 handoff

Base a7ec2c625, branch bugfix/lot-copy-minors-1228. Two review findings, both confirmed in code.

1. A newest page locked past the 250 ms load budget (or ACCESS_DENIED, read as damaged) let the older page load, and the next save lost the retry mark. Fix: `ClStaleHold` (that lot only, 30 s ceiling), `ClStaleCarry` (mark follows saves), `ClLocked` includes ERROR_ACCESS_DENIED.
2. Lost older page: t0 = 0 put ids of older lots on the skip list. Fix: `ClPageOrCopyTime`.

State 2026-12-29: `build.cmd` and native selftest (with `--clouded`) pass. The line-602 assert was a test error: that load lists L2 and restores L1, so 2 rows, not 1.
Open: selftest-all, gate-check, build registration.

Release review follow-up (same day):
- A page denied for good: page-ins had no ceiling (backoff doubles to 5 min, retried for ever; only the repair path has kRepairTries, and it is reached only for a damaged verdict). Now `ClBusy`: 30 s per file, then the damaged verdict. Nothing deleted. Locks have no new ceiling.
- After a page-in that read an older page (mark op 31), ts3fixes shows `OlderCopyNotice` once per lot per session; not after a repair (it has its own notices). No new counter or mark id.
Not covered: a lot saved while loaded from the older page keeps the newer one only for hand repair. [inferred] an ACL denial reaches the damaged repair path in game as a damaged page does; no live run.

Follow-up checks: native `--clouded` PASS, full `build.cmd` selftest ok, saveguard 515 + sepsave, saveaudit, householdexempt, ts3fixes compile on 1.67 and 1.69 assemblies. Mutants of the new `// mutant:` lines (ff832ac93, 10c93e94f): 11 run, 11 killed (8 native `--clouded`, 3 managed saveguard), 0 survivors, no test added. No mutation record written (scratch runner over `parseMutants`/`applyMutant`, those lines only).
