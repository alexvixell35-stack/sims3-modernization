# Queue detection and built-sha gate (2026-12-13)

Branch bugfix/queue-detect-built-sha-1213, from 5a5fc5d64. Harness only.

- Running queues are found by the script node really runs (`tools/harness/proc-role.ts`), used by queue.ts, track.ts, status.ts, waitfor.ts (no-proc with a script pattern), idle-watchdog.ts, player-baseline.ts, monohost-stress.ts and audit/lint-machine.ts. Unsure = counted.
- The start check of a queue with `gateBranch` asks `tools/harness/gate-stamp.ts`: a PASS stamp whose sha registers every pinned file by sha256, built from a commit inside that sha (docs/407).
- Still by text, not changed: reap-watchers.ts LIVE_PARENT and PROTECT (they only protect), its LEAK_CMD and run flags; cleanup.ts references and CLEANER; track.ts CHAIN and lint-machine chainLikeLaunchers (shell scripts); quiet-services.ps1 (same fault, PowerShell: a script that only names queue.ts keeps services loud).

Before it goes live: run the mutants of queue.ts at a block boundary (the old detection counts that command as a running queue), one full `selftest-all.ts`, the gate of this branch, then merge between blocks.
A queue whose arms come from another lane is refused: keepset-recloud-drop-1212-rerun1-1213 pins the keepset-recloud-drop-1212 set but names merge/integration-1212d.
- Mutants killed: proc-role 11, gate-stamp 17, track 8, player-baseline 1. Not run to the end: waitfor.ts (each check is slow), queue.ts (3 new). `selftest-all.ts --changed` not run.
