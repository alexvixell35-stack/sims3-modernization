# Handoff: bugfix/season-settings-live-1210 (WIP, context cap)

Base: merge/clouded-cost-1208v 9c37a9972 (1208w not on dev at start). Reserved: docs/408 (doc-408), docs/51 §795 (ledger-795).

## Static pass (done, write into docs/408)
EA [verified, decompiled SeasonsManager/OptionsModel/OptionsDialog]: Options apply = IOptionsModel.<Season>Enabled / SetSeasonLength -> SeasonsManager.SetSeasonEnabled/SetSeasonLength -> ProgressManager (in memory; DeviceConfig only when no manager), then DeviceConfig.SaveOptions + ResetWeatherQueue. Disabling the current season does not switch it: mExpectedEndTime = now + half kDaysForSeasonTransition, kCurrentSeasonLengthChanged. Length change of the current season: end = now + max(len*(1-progress), min). GoToNextSeason / GetNextEnabledSeason skip disabled seasons; SeasonTransitionEvent carries CurrentSeason + PreviousSeason. A new world load re-reads Options (forceFromSettings).
Sites (ours): live = CloudedCatchUp seasonal state + frost, CloudedSeasonMutations SmSeasonStep (log of real transitions + CurrentSeason), CloudedFestivalLots/Core (CurrentSeason, DaysElapsed), CloudedSpawnerSweep wildflowers (CurrentSeason + StartTime), FarSidecar sample (record only, HistAt has no game consumer), SeasonsLogic, VenueMemo, AutShadow/AutOffload/Batch593 (weather/frost live), CbSeasonRecloud (event log). Assumes all 4 seasons = CloudedCore.SeasonAt -> SeasonBefore (natural order before the first logged transition) [FIXED]; agent test_env fixed / weather season / realistic winter->spring forced a season without checking enabled [FIXED]. Assumes fixed length: none (no length math anywhere; catch-up uses logged transition times). Caches season list/order/lengths: none. Native: keepopts (Options.ini at start, n/a); monojit-cloudwarm warm list only. G0 (feature/generic-catchup-g0-1210) and 1208w only reuse SeasonAt: fix in CloudedCore merges into both.
Decision for Rodney: logged historical seasons now disabled are kept (those days were that season on a loaded lot: EA parity); only non-season ids map to today's.

## Done (uncommitted parts committed with this handoff)
- CloudedSeasonMutations: log sSmSeasonP (PreviousSeason). CloudedCore.SeasonAt(times, seasons, prevs, logStart, tick, cur) + IsSeason; CloudedCatchUp passes sSmSeasonP.
- cloudedcensus selftest: settings cases + 4 mutants + wiring check (3 mutants): PASS, 160/160 mutations.
- ts3agent: season_settings cmd (GateHandlers live-only; EA IOptionsModel path, ResetWeatherQueue, never SaveOptions, reset restores) + EnabledSeason mapping at 3 ForceRequestSeason sites. build-agent ok.
- Built (not registered): build/ts3fixes.package.season-settings-live-1210.package (1208v main tuning via --on list) + build/ts3agent.package.

## Left
1. Register both builds in builds.json (`node tools/builds.ts add`), stage under game-copy.
2. repros.json entry + queue tools/harness/queues/clouded-season-settings-1210.json (SV Seasons: mark, cloud lots, season_settings winter:false + lengths, advance, page in, season_settings get mustMatch current_enabled true, catch-up line no threw, scriptErrorsMax 0, household untouched, cleanup reset:true); regexCases; dry-run only.
3. docs/408 (site table above), docs/51 §795, index line, PLAN line.
4. selftest-all --changed --base 9c37a9972, then one full locked run; native selftest; commit; push dev.
