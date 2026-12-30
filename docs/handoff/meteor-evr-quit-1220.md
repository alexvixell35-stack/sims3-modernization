# Handoff: bugfix/meteor-evr-quit-1220 (2026-12-20)

Triage of sv-meteor-lot (chain meteor-lot-rerun1-1219): FAIL on `lot-limit: queued-take-out lot=0x7D6F001A00D62480 ms=278886 limit-ms=60000 end=refused`.
Cause (inferred from log order, same lot id and text as the Lenovo case): the job quits to the menu and loads Sunset Valley a second
time (ts3native log: world load #1, `ts3fixes: world quit`, world load #2); the EP-venue re-cloud state (sEvrRunning, sEvrFirst, docs/405 §10)
was reset only in CbMark, so session 2 handed the old lot with the old first-try time and the first "in flight" answer read 278 s.
Not a regex or repro fault; regex not loosened. Fix = Lenovo 6ef3c2339 + 2012733a0 cherry-picked onto 20461bd897 (rc1219d code), EvrReset without sEvrGiven.
Release: kCloudedEpVenueRecloud / queued-take-out do not exist in merge/v036-final-1220 (git grep empty): clouding track only, no v0.3.6 blocker.
Build: game-copy/ts3fixes.package.meteor-evr-quit-1220-steam167 (597b72f054a2), in builds.json (lineage meteor-evr-quit-1220, no repin).
Queue: tools/harness/queues/meteor-lot-rerun2-1220.json (dry run exit 0). Arm: from this worktree
`TS3_PROPAGATE=0 node tools/harness/chain.ts start meteor-lot-rerun2-1220 <abs queue> --after recloud-slot-cand-1219`.
Open: gate, push (not allowed), propagate.ts add after push.
