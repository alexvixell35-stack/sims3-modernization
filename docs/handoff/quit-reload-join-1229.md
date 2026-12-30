# Handoff: quit-reload-join-1229 (2026-12-30)

Done: no EA path saves after a quit skip (docs/12389), so the save-path placement and its two hooks are removed (commit 11ed733160); one log line `quitsimreset: save started after a skip, unplaced=N` stays. `quitsimreset` stays ON. Packages with rows in builds.json:
- `ts3fixes.package.quit-reload-join-1229d-ea169` (5d3942f66173)
- `ts3fixes.package.quit-reload-join-1229d-steam167` (50bbeb7048cb)

EA queue `tools/harness/queues/quit-reload-join-1229-saveguard-ea.json`: dry run passed, no slot or chain start.

Steam runs (savequit-on, travel-off, travel-on) on 1229d-steam167 must log `quitsimreset: hook Sim.AttemptToPutInSafeLocation installed`, no `NOT installed`, no `save started after a skip`; savequit-on also `quitsimreset: state=6 ... skipped=N` with N above 0.

Open:
- Save matrix: `tools/harness/queues/quit-reload-join-1229-savematrix-ea.json` (EA, case reload only, about 10 min, NOT RUN; 1229d-ea169, no clouded-lot object compare: that code is on `bugfix/stereo-matrix-keepline-1230`). `test-audit --at gate --base 907becc981` exit 0. `save-matrix.ts --recloud-first` now waits 600 s, not 180 s.
- Gate: selftest-all not run on this head.
- Merge into `merge/clouding-final-1229` is for the merger; 1229c must not be merged.
- No harness step forces a Sim reset in quit state 5.

## 2026-12-30: state 6 save+quit FAIL (why=tasks:1)
Harness fault (inferred): agent quit task counted in TaskCount. Fixed in agent (`ts3agent.package.quit-reload-join-1229e-ea169`, registered). Next: a slot for `quit-reload-join-1229-saveguard-ea-rerun1-1230`; build a Steam agent from this source for the Alienware run (see quit-reload-join-steam-1229.md). selftest-all not run. No propagate row added yet.
