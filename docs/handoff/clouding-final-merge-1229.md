# clouding-final-1229 merge: queue repairs, state 2026-12-29 ~11:35 PHT

Merged bugfix/recloud-walk-stale-1229 (d0ad494d3). Gate base c93455b9e: 31 queues selected, 24 dry-ran OK, 7 failed.

Fixed (dry run exit 0): clouded-lot-visitors-ea-1228-ea169, ea-separate-save-1227, family-switch-1227-ea169, trip-short-wait-1228, save-own-1228-ea, clouded-lot-visitors-1227 (marked edition steam).
- ts3fixes.package.clouded-lot-visitors-1227c lost; 1227e rebuilt from 5cc36d3158 registered.
- ts3native.asi.family-switch3-1227-ea169 is a Steam build under an EA name: do not use it.

Open: trip-hold-port-1228 (audit "superseded"): lineage trip-hold-port-ea169 has 1228b-ea169 (commit 2e6c8317), but that package is not in game-copy. Rebuild it from 2e6c8317, register under a new name, repin.

Not done: compile of both packages; suites recloud, recloudtrigger, fix-repro-check, fixes-require (CPU rule: chain93-quitfreeze had not started at 11:30).
