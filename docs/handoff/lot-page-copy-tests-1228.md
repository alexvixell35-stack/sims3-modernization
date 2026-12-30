# Handoff: lot-page-copy-tests-1228

- Done: Redemptor's tests brought over; fault 1 (locked-read limit) and fault 2 (copy without .hdr) fixed with tests; `selftest.exe --clouded` PASS (MSVC).
- Full native selftest: stops at p5b-test.h:455 (steering assert, not clouded code); not checked on 2fd85d6f7 alone, not rerun.
- build.cmd does not parse with LF line endings in this worktree; a CRLF copy built it.
- Open: hand mutant checks not run (stopped at the context cap). Run: python %TEMP%/lot-page-copy-tests-1228-out/lot-page-copy-tests-1228-mut.py (mutates a copy, never the worktree; ends with MUTDONE).
- Not pushed.

## Mutant results (2026-12-28, scratch copy, worktree untouched)

Baseline `selftest.exe --clouded`: PASS (46 s).

| Mutant | Site | Result |
|---|---|---|
| page header's own CRC not checked | clouded-pagecopy.inl:79 | killed (clouded-test.h:1316) |
| another generation's verdict used | clouded-pagecopy.inl:217 | killed (:1300) |
| another lot's verdict used | clouded-pagecopy.inl:217 | killed (:1299) |
| copy without its header written off (fault 2) | clouded-pagecopy.inl:273 | killed (:1335) |
| locked copy asked for without end (fault 1) | clouded-pagecopy.inl:288 | killed (:739) |
| counting slot taken for another lot (fault 1) | clouded-pagecopy.inl:223 | killed (:1348) |
| done of another lot frees the slot | clouded.cpp:2694 | hung, cut at 600 s; not rechecked |
| 3 orphan sweep mutants | clouded.cpp:877-879 | NOT RUN |

Open:
- Orphan sweep mutants not run. The script's `build()` uses `capture_output`, and the builds timed out (600 s, 1500 s),
  likely because a tool child (vctip.exe) keeps the pipe open [inferred]. Send build output to a file, then run
  `python %TEMP%/lot-page-copy-tests-1228-out/lot-page-copy-tests-1228-mut.py` (its second `want=` line limits it to these four).
- Full native selftest not rerun. p5b-test.h:455 is `TIMING_ASSERT("P5b mean waits drop per mode")`: it compares measured
  mean wait times, so it depends on time, although it is not on the known flaky list.
