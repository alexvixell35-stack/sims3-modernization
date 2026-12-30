# clouding-final-1231: queues on clfinal1231d-ea169

2026-12-31. Nothing run in game. No slot or chain started.

- clfinal1231d = c with the agent package rebuilt (save_game second=). Pinned to it (preflight 0, dry run 0, test-audit 0): clouding-on-proof-1230-ea (queued save), spawnclear-proof-merged1-1230-ea, pair-mismatch-1230-ea (asi stays quit-reload-join-1229, which has no pair mark: that is the test), reload-world-1229-ea, lot-repair-page-1228-ea169, lot-page-copy-1228-ea169.
- Archived (passed earlier): hhcleanup-keep-ea-rerun4-1230, hhnull-early-1230-ea, quit-reload-join-1229-quit-ea, quit-reload-join-1229-reload-ea-rerun3-1230.
- pair-mismatch old arm has iniBase ts3native.ini.quit-reload-join-1229-ea169 (repo ini at 6ac8f7accf; game-copy only). Without it a real run refused to start.
- lot-*-steam167 queues not repinned: the set has no Steam build.
- Before lot-repair-page / lot-page-copy can run: full selftest and gate of this head (gateBranch is this branch), test audit review.
- Slot prepared: `C:\ts3wt\_selftest-logs\clfinalfull260.json` + `start-clfinalfull260.cmd` (mutants-missing, full selftest, push, dry runs, gate). Its sha must equal the head at start. Base 33840d2640 (newest gated ancestor). Only ts3-merger may start it.
- `--run-mutants-missing` runs only changed core files without a valid record.
