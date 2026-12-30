# Handoff: clouding gap tests 2 (2026-12-19)

Branch `bugfix/clouding-gap-tests2-1219`, base `merge/rc1219d-prep-1219` @bc42f52eb7. Nothing run in game, nothing pushed.

The combined queue was retired (git rm, never run) and split: `clouding-gap-steam-1219.json` (masterpush, desim-return, hbsail-live, desim-refs, far-buffs) and `clouding-gap-lenovo-1219.json` (see docs/handoff/clouding-gap-lenovo-1219.md). Both `rewind: off` (unproven with clouding, ~8 min per half at most), `independentJobs`. Start: `TS3_PROPAGATE=0 node tools/harness/chain.ts start <name> <queue path>` from inside the worktree.

Not covered by any job: kCloudedGraveLookup (no repro; needs a household Sim death on a lot that is then clouded, then a ghost/grave lookup), kDesimSitKeep, kCloudedArrivalDefer, kFarSimFloor, kFarSimVisitT4, kCloudedRecloudRouteCross, kUnloadDesimFarWake, kCloudedModPlaced, kCloudedTimeStatue, kCloudedHolidayLights, kCloudedProtestPage, kCloudedRhqLength, kCloudedVenueRouteHook, kCloudedModGuardLog (log only), kCloudedGenericProducers/Decay/Processes (OFF, docs/403 sec 4.8: built, NOT RUN, no forced repro).

Old queues on the same repros: clouded-festival-1209 and clouded-masterpush-sv-1209 archived (docs/data/queue-archive-2026-12-19.md). clouded-festival-followups-1209 kept and repinned to rc1219d steam167 (vanilla arm), not run, not chained.
