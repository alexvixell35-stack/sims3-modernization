# Older queues in the gate of test/clouding-combined-1219 (2026-12-19)

Branch `bugfix/combined-old-queues-1219`, on top of `test/clouding-combined-1219`. Harness only, no game run.

Cause: the gate dry-runs every queue that names a changed repro. The combined branch changes 12 existing repros; the sibling branch changed none (0 dry runs). The 11 queues fail on their own old pins, not on the repro changes.

- Archived (replaced): 6 queues, table in `docs/data/queue-archive-2026-12-19.md`.
- Repinned to clouding-combined-1219-ea169 (asi and ini rc1219d-fold-1219-ea169), gateBranch `test/clouding-combined-1219`, not run in game: `clouded-native-defer-1210-1208w` (rewind off), `far-newrepros-1212-far-sim-1213-ea169`, `night-savemark-1214-ea` (smoke job stops the queue), `save-empty-lot-1212`, `clouded-savecomplete-1205`.
- `clouded-native-defer-1210-1208w` also got a regexCases entry for its pkglock rule, and its repro a progress guard on the main menu wait.
- `clouded-savecomplete-1205` keeps both jobs. New: set pin, version read-back rule with cases, gateBranch, rewind off with `rewindGroupBySave`, three missing regexCases. No rule was removed or changed. Its Bridgeport repro got the five wait guards that the Sunset Valley repro already has (steps 1, 5, 12, 16, 23).
- Its Sunset Valley job is NOT replaced by `sv-savecomplete-recloud-slot` of the save matrix queue, see the comparison in the archive doc.
- `night-savemark-1214-ea`: repros `recloud-auto-hh-sv` and `recloud-auto-stale-sv` got progress guards (menu wait; game clock in the long wait). Two more old queues name these repros (`recloud-trigger-c2-1211`, `-c3-1211`): their extra log rules moved into the two matching night jobs, then both were archived. The night jobs keep their 21 min timeout (the old queues had 45 and 40).
- `save-empty-lot-1212`: repros `clouded-save-during-pageout-sv-off` and `clouded-save-refused-sv` got the guards of `clouded-save-during-pageout-sv`. Its save-load job now uses `clouded-saveload-guarded-sv`, a copy of `clouded-saveload-sv` with a guard on step 17: 13 older queues name the original, and a change there would pull all of them into the gate.

Open: the first live run of these five queues. `clouded-savecomplete-1205` now runs on an ini with `Clouded.SaveLoad=1` and `KeepScriptState=1` (its old base ini was older), so its rule `manifest-read lots=0` after the reload is checked against the build's log formats only, not against a live log.
