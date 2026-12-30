# v0.3.7 rewind tooling port (12-24)

Branch `bugfix/v037-rewind-port-1224` from `merge/v037-final-1224` @ 0cc27a8b84. Harness only; no game or clouding code.

## Ported
- eca5ece0b, 0a0b64cfa, ce94d3afd, a264faea7: `tools/harness/rewind/*` taken whole from master (also brings the other
  rewind-tool commits in those files, among them 36c252e86 files by name, b87fec520 message-only windows, the `closed` command).
- `queue-rewind.ts`, `rewind-refusals.ts`, `rewind-smoke.ts`: whole from master.
- 8fdcac456: cap 4096 in `player-baseline.ts`, bridge reason line in `queue.ts`.
- 46e3287c1: resumed queue turns player-rewind on again (`queue.ts`).
- eac45eadd: preflight FAILs a rewinding queue with a missing or stale exe.

## Not ported
- 8b135f847 `queue.ts` part (logs closed handles after a FAIL): diagnostic only.
- `rewindRequireUnmet` dry-run gate and the `player-baseline.ts` busy-list change: not rewind fixes (helper is present, unused).

## Exe
- Built with `tools\harness\rewind\build.cmd` into this worktree's `out\` (git-ignored, not committed).
- This branch differs from master: the main checkout's exe is borrowed only when the tool sources are equal.
- The main checkout's exe (12-12) is older than these sources, so it is refused; it was not replaced.
- A checkout of this branch that runs the queues must build its own exe first.

## Not verified
- No live game run. Snapshot and rewind on the real game with `force-pr1029-1221` and `townmatch-1223` still need a run.
- `force-pr1029-1221` dry-run also has log-regex preflight FAILs from its pinned build; not touched.

## Tests (12-24)
- `build.cmd` toy selftest PASS (261 checks); `--self-check` of rewind-smoke (failed once at the toy run, passed on rerun),
  queue-rewind, preflight OK.
- `selftest-all.ts` (incremental): 268 PASS, 1 FAIL `tools/builds.ts` (`ts3fixes.package.v037-1224-steam167-onaging` has no
  lineage in `docs/data/builds.json`; not touched by this branch).
- Dry-runs of both queues: exit 2 on `fix-missing` ledger rows (commit ancestry, the fold handoff's open decision); no
  missing or stale exe row with the worktree's own exe.
