# Handoff: bugfix/selftest-timing-reclass-1212 (2026-12-12)
Worktree `.claude/worktrees/stt-reclass-1212`. Code, docs (docs/1006 last section), PLAN done and pushed to dev. Numbers so far:
- Before (master code, full run): 218 PURE / 166 SLOW / 141 TIMING, total 389.9 s.
- Mutants (run on a copy): selftest-lock.ts 5/5 killed, gate-check.ts 2/2, selftest-all.ts 3/3, selftest-clock-trap.mjs 1/1, queue.ts 2/2.
- After (`--timing`, full, 0 FAIL, no clock-trap hit): 318 PURE / 168 SLOW / 39 TIMING, total 569.0 s (slower than before: same busy machine,
  not a quiet A/B; PURE phase 30 s at BelowNormal). Item 1 below is done: no demotions needed.
Left to do:
1. (done) Read the after run (`node tools/selftest-all.ts --timing`, started before this commit): phases line + total. Any `SELFTEST-CLOCK` FAIL of a
   PURE/PURE-TRAP check = demote that line in tools/selftest-pure.txt to TIMING (the Atomics.wait trap was added after the evidence run).
2. Record mutants: `node tools/harness/gate-check.ts --record-mutation <file> --killed N` for the five files above (after the last edit).
3. Lane stamp: `node tools/selftest-all.ts --max-hours 3` on the committed tree (defers TIMING); note the deferred count and total time.
4. `node tools/harness/gate-check.ts --branch bugfix/selftest-timing-reclass-1212 --base master --json`; report. Do not merge.
