# Flaky self-tests (2026-12-03 / 12-04)

Rule: fix the root cause, else split, else disable with a comment. Branch `bugfix/flaky-tests-1203` (on `dev`).

| Flake | Cause | Fix |
|---|---|---|
| vanilla.ts self-check | read the live `probe-out/queue/job-running` | `Spec.queueDir`, temp dir (on master) |
| deadrefs / rewind-smoke build timeout | heavy cl/csc checks overlapped in the 4-wide pool | heavy lane (TIMEOUT_S checks one at a time) (on master) |
| offload3-closure, autonomy-tier2, tier2-blockers 61 s | each parses the 37 MB call-graph index: 24-30 s alone, over 60 s with a game + agents running | TIMEOUT_S 180, they run in the heavy lane |
| cleanup.ts 61 s | temp git repos and worktrees, 16 s alone | TIMEOUT_S 180 |
| worktree-clean.ts | 5 s alone; the final temp-dir rm can hit an AV/indexer hold | TIMEOUT_S 120, `rmSync` with maxRetries |
| rewind-smoke toy build | build and toy selftest ran in one spawn, so a wall-clock toy case looked like a build failure | `build.cmd --no-test`, then the selftest apart; with a game running one more attempt and a WARN line |
| unseenfbc-test.h wall-clock bounds (TestUfHostLate, 2 asserts) | a thread preempted between `HcNow()` and the wait moves the sample outside the bound [inferred: which assert failed was not logged] | measure again, up to 8 times; a real bug fails every time |

## Open
- P5b (`p5b-test.h`, gate counters, commit 4c4238090): candidate fix, unproven (0 fails in 12 runs on master and on the branch). `p5c-test.h:391` `TIMING_ASSERT(HoldKeyed=2 site 10 admitted)` flaked 3 of 24 pinned runs. Next: drive misses to 0 (pin sim + worker on one core with burners), then keep the fix or make it a TIMING_ASSERT naming the cause.
- Parallel selftest.exe runs share a dump path (`WgDiffAndDump`); selftest-all and build.cmd run one at a time.
