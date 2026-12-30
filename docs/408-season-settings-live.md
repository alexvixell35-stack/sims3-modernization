# 408. Season Options changed mid-game: clouded catch-up and test tooling (2026-12-10)

Branch `bugfix/season-settings-live-1210`. Ledger: docs/51 §795. Builds `ts3fixes.package.season-settings-live-1210`, `ts3agent.package.season-settings-live-1210` (builds.json). Queue `clouded-season-settings-1210` (repro `clouded-season-settings`), NOT RUN, not chained.

Question: the player can disable seasons and change season lengths in Options mid-game. Which of our code assumed four seasons in natural order or a fixed length?

## 1. EA behaviour [verified, decompiled SeasonsManager / OptionsModel / OptionsDialog]
- Options apply: `IOptionsModel.<Season>Enabled` / `SetSeasonLength` -> `SeasonsManager.SetSeasonEnabled` / `SetSeasonLength` -> `ProgressManager` (in memory; `DeviceConfig` only without a manager), then `DeviceConfig.SaveOptions` + `ResetWeatherQueue`.
- Disabling the current season does not switch it: `mExpectedEndTime = now + half kDaysForSeasonTransition`, `kCurrentSeasonLengthChanged`.
- Length change of the current season: end = now + max(len * (1 - progress), min).
- `GoToNextSeason` / `GetNextEnabledSeason` skip disabled seasons; `SeasonTransitionEvent` carries `CurrentSeason` and `PreviousSeason`. A new world load re-reads Options.

## 2. Our sites
| Site | Season use | Verdict |
|---|---|---|
| CloudedCore.SeasonAt (via CloudedCatchUp seasonal state + frost) | season of a past tick from the transition log; before the first logged transition it assumed the natural order | FIXED: logs `PreviousSeason` (sSmSeasonP); `SeasonAt(times, seasons, prevs, logStart, tick, cur)` answers the logged previous season; `IsSeason` guards ids |
| CloudedSeasonMutations SmSeasonStep | log of real transitions + CurrentSeason | now also logs PreviousSeason |
| CloudedFestivalLots/Core, CloudedSpawnerSweep (wildflowers), SeasonsLogic, VenueMemo, AutShadow/AutOffload/Batch593, CbSeasonRecloud | CurrentSeason / DaysElapsed live | live reads, no 4-season or fixed-length assumption |
| FarSidecar | sample record only (HistAt has no game consumer) | none |
| Length math | none anywhere (catch-up uses logged transition times) | none |
| Caches of season list / order / lengths | none | none |
| ts3agent test_env fixed, weather season, realistic winter->spring | forced a season without checking enabled | FIXED: `EnabledSeason` maps a forced disabled season to EA's next enabled one at the 3 `ForceRequestSeason` sites |
| Native | keepopts reads Options.ini at start (n/a); monojit-cloudwarm warm list only | none |

G0 (feature/generic-catchup-g0-1210) and 1208w reuse only `SeasonAt`: the CloudedCore fix merges into both.

## 3. Test tooling
ts3agent `season_settings` (live mode only, GateHandlers): read, or set `summer|fall|winter|spring` (bool) and `<season>_days`, through EA's own IOptionsModel path + `ResetWeatherQueue`; never `SaveOptions` (the player's Options.ini stays); refuses to disable the last enabled season; `{"reset":true}` restores the values before the first set.

## 4. Decision (Rodney 12-10, main): past log days stay
Logged past days keep the season they really were, also when that season is disabled now. Reason: those days were that season on a loaded lot, so a lot paged in later shows what a loaded lot would have shown (matches vanilla / EA parity; no invented history). Only the current and future season math maps to enabled seasons (EA's `GetNextEnabledSeason`; `EnabledSeason` in the tooling).

## 5. Test
Selftest `cloudedcensus`: settings cases + 4 mutants + wiring check (3 mutants): PASS, 160/160 mutations. Queue `clouded-season-settings-1210` (dry-run clean, NOT RUN): Sunset Valley with Seasons, same two-game shape as `clouded-catchup-season-jump`; game 2 disables the current (summer) and next (fall) season and sets lengths with `season_settings`, forces winter, pages a lot in; pass = current season enabled before and after the page-in, catch-up line shows `season-skip` >= 1, no `threw`, `reset` restores the settings, scriptErrorsMax 0, household untouched.
