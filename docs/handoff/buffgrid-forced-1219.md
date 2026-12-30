# buffgrid-forced-1219 handoff (stopped at context cap)

Branch bugfix/buffgrid-forced-1219 from a03ec157ba. Not built, not gated, no game run.
UPDATE: finished by a later agent, see docs/1040 "Forced rerun" and queue buffgrid-forced-1219-steam.

## Triage of bp-bgt-other (verdict HOLLOW, text is the hollow label of arm 1 only)
- The job stopped at the first failed mustMatch (rule 2, v0.3.5 A then B). Rule 1, rule 0, B-then-A and lost arms never ran: our rule 0 was neither passed nor failed.
- Printed state: grid "matches True (grid 5, SimInfo 5, Sim 5 buffs, cells bad 0)" after ab. Counters printed at call start (queued 9, folded 1 before ab; 12 and 1 before grid): folded did not rise through ab, so B's event never folded onto A's task. Natural buff events (about 1 queue per second in this household) pollute the counters.
- Likely repro defect: prep added Inspired to both, then ab removed A and ADDED B again: B already had it, so B probably raised no event (no change). Fixed: every mode now toggles both Sims (a guaranteed change each).
- Code facts (game-copy/decompiled, static): SimInfo.OnBuffsChanged -> HudModel.UpdateSimInfo(this info) rebuilds that Sim's own info.mBuffs and raises SimBuffsChanged(info) once, for that Sim only. SimDisplay.OnBuffsChanged ignores info != current. So the A/B loss is real but needs B's change in the same frame as A's (rare for one selected Sim); it does not explain "never changes" alone.
- Symptom match: HudModel.GetBuffName/GetBuffDescription read PlumbBob.SelectedActor.BuffManager.GetElement(buffGuid): empty string when the selected Sim lacks that buff = nameless tooltip. A grid cell for a buff the selected Sim does not have (stale grid, or grid of another Sim) gives exactly nameless tooltip. Time dash: same stale instance. MoodletTooltip also listens to SimBuffsChanged of ANY Sim (unfiltered).
- v0.3.5 other paths: Same() in UiCaches.cs and BuffGridReuse use ReferenceEquals on BuffInstance, no guid compare; no permanently stuck flag found. Only a live task id that never runs (reused guid after world change, inferred) blocks for good; rule 0 watchdog (250 ms) covers it, tested only with the held-task arm.

## Changes (test-only, no game behaviour)
- BuffGridTick.cs BuffGridTickCheck: prep/ab/ba/cleanup toggle both Sims; grid line ends with "; BuffManager True|False" (panel vs the Sim's BuffManager by guid) and, with trace on, "; events ...".
- BuffGridTickCore.cs Changed: with Trace, notes "event selected" / "event other".
- repros.json ui-buffgridtick-othersim: new log step before the rule 2 and rule 1 grid reads, mustMatch "event selected ... event other", hollow text if the other Sim event never arrives.

## Next
1. Build ts3fixes from this branch (same way as buffgridon-1219b; builds.ts register <set> --lineage <l> --no-repin), then copy queue buffgrid-on-1219-steam.json to buffgrid-forced-rerun1-1219.json, point fixesPackage and pinReason to the new package, dry-run it.
2. node tools/selftest-all.ts (incremental), then gate with --base release/0.3.6 in background.
3. Run: from the worktree, TS3_PROPAGATE=0 node tools/harness/chain.ts <queue> (check chain.ts usage); only bp-bgt-other needs to run first (~8 min).
4. Open: if after the toggle fix "event other" still never appears, B events do not reach SimDisplay (B SimInfo not subscribed): then drop the A/B theory and look at stale-grid after Sim switch (selected-Sim change path) with the BuffManager compare.

## Finish (second agent)
- Repro split into 4 windows, queue buffgrid-forced-1219-steam.json (reuseSession onFail restart), build buffgridon-1219e (default-ON ts3fixes, tag buffgridforced-1219e, flat copies in game-copy + game-copy/buffgrid-forced-1219-on). OFF package not built (queue uses the ON one). Chain not started.
