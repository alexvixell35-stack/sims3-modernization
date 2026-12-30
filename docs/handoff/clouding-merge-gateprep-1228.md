# Release-build gate pre-check: dry-run prep (2026-12-28, not finished)

- Scope with `--base fcc0bc3a8` (base of the 12-28 lane rows): 261 queues, plus 2 only selected by other bases = 263.
  Other bases select: `c93455b9e` (nearest gated ancestor) 10, `dev/master` 14, local `master` 348. Selection only, not a gate result.
- Dry-run one at a time, below normal priority, game measuring runs going: 12 of 263 done, 721 s (13-171 s each). The 1500 s limit
  cannot hold the 261-queue scope at this speed (4 in parallel included).
- Missing files (static scan of all 263): `clouded-movein-1227-ea169` (build never made), `farsim-live-walk-1218-sv-ea169`
  (superseded pin, no dir under that name): both parked in `tools/harness/queues/archive/`. `force-famappreciate-1222` names a
  Steam package that is absent here; not yet dry-run.
- Still failing: `trip-hold-port-1228` (waits for the merged build), `family-switch-1227-ea169` (edition check: the pinned
  `ts3native.asi.family-switch3-1227-ea169` has no EA host string; build or pin to be checked).
- `route-frames-{load,main,safespot}-1228-ea` are not on this branch. `recloud-marker-last-1228-ea` passes its dry-run.
- Resume: scratch files `clouding-merge-1228-gateprep-*` in the selftest-logs folder beside the worktrees; `-run.mjs <list> fcc0bc3a8 <hours>`
  skips queues already in `-dry.log`.
