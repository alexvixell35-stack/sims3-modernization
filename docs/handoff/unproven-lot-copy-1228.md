# Unproven short page-in gets a copy (I-1213-10), 2026-12-29

Branch `bugfix/unproven-lot-copy-1228`, base a7ec2c625.

- Change: born / save-load deferred lot, no id list, native page-in rc -21, count not lower, census differs:
  bad mark set (pages kept, no re-cloud), one full copy of the save before the next write, soft notice.
  Never refused. `SgUnsure` / `SgUnsureCopy` in CloudedSaveGuard.cs. No switch. No exemption site changed.
- Measured (raw logs in probe-out, archives included, duplicates possible) [verified: counted]: 1513 born
  `pagein` lines, 7 with rc=-21 (6 count higher, 1 lower); `page-in short` 0; `not judged by id` 1 raw line
  (deferred, found=2 stored=2). docs/370 sec. 64.6 "most born page-ins are -21" is native's pre-init verdict.
- Player save stopped before? No. `SgRefuseShort` runs only under `SgWriteJudge` (`sSgWrite` true), so a lot
  never refuses: full copy, then write. The log texts "(the next save asks)" and "one save is refused" are stale wording [verified: read].
- Limits: the copy is not retried across a world quit; bad mark persistence is native's. Refill rows still never judged.
  A swap that leaves native's count equal (rc 0) is still only logged.
- Tests: saveguard (1153 + shape 42), 3 mutant comments added (not run), ts3fixes builds 1.67 and 1.69. No selftest-all, no game run.
