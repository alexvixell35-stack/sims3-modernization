# Handoff: clouded load after P2 managed half (2026-12-04, fourth agent)

Branch `feature/clouded-load-1204`, draft PR on the dev repo. Built: native core (`clouded.cpp`, `[Clouded] Born=0`) and the
ts3fixes half (`mods/ts3fixes/src/CloudedBorn.cs`, switch `cloudedborn`, tunings `kCloudedBorn` / `kCloudedVacant` false,
counters 1980-1987). Pure rules in `CloudedCore.cs` (`SlackStep`, `MarkFacts`, `ClassCensus`), selftest
`tools/selftest/cloudedcensus`. Native hook sites verified on Steam 1.67 (docs/51 V-660-1). Docs: docs/370 "Fourth agent".

Queue `tools/harness/queues/clouded-p2-1204.json` (NOT RUN, dry-run 0 WARN): SV + BP, repros `clouded-born-sv` / `-bp`
in `tools/harness/repros.json`: two new games via the family picker (`load_world state PlayFlow` + `picker_play`), mark then
born, npcpick, save mid-fill, reload, wait for `Ts3Fixes.Fixes.CloudedBornLeft()` = 0. Packages
`game-copy/ts3fixes.package.clouded-p2b-1204` (switches on) / `clouded-p2a-1204` (release defaults), native
`ts3native.asi.clouded-p2-1204` with `ini Clouded.Born=1`.

## Next, in order

1. **Read the queue run.** If the npcpick line says `forced 0`, the world has no furnished vacant home without a mailbox
   (Mailbox is a pin class): the vacant repro is hollow. Then add a census line for vacant-later lots per world and decide
   with Rodney whether `kCloudedVacant` is worth keeping.
2. **P3** (docs/370 P3): port Atlas `loadera.inl` into `clouded.cpp` (decode-ahead worker + per-tick init budget), so one
   lot's page-in spreads over ticks inside `CloudedCore.SlackStep`'s budget. Today a page-in is one synchronous script call
   (one frame of est 0.85 ms/object). A multi-tick page-in needs the save gate: `ClSavePre` must drain or refuse while
   `g_clReq` is set, and `CbPageIn` must yield (`Simulator.Sleep(0)`) between steps with the world-quit epoch check.
3. World-file-changed refill: manual run (swap the world file between game 2 and the reload), or a harness key for it.
4. Edit Town pages every born lot in at once (a hitch on entry); Play Flow pages vacant ones. If Rodney wants Edit Town
   cheaper, pre-hook the Edit Town lot actions instead (bulldoze, move, change type, enter build) and fill the rest from slack.

Rules unchanged: household untouched (household / near / unknown scope page in at once), no refusal stopgaps, no mod data
in `.sims3`, default off, Atlas untouched before 12-10.
