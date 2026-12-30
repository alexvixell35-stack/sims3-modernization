# 409: Player options vs our catch-up, far-sim and clouding code (static census)

Status: static census, 2026-12-10, nothing built. Rule (Rodney 12-10): every player option that our catch-up, far-sim, clouding, re-cloud or generic catch-up code touches is read live at use time and handles a mid-game change. Seasons is fixed separately on `bugfix/season-settings-live-1210`. Ledger §797.

Code searched: master, `merge/clouded-cost-1208w`, `feature/generic-catchup-g0-1210`, `feature/far-rh-l1-1210`, `bugfix/season-settings-live-1210` (mods/ts3fixes/src, native/ts3native). `feature/catchup-cost-1210` and `feature/coop-eggs-catchup-1210` have no mods/native diff against 1208w [verified, `git diff --stat`]. ts3native reads no game option [verified, grep].

## Where EA keeps each option (Sims3GameplaySystems decompile, read only)
- Option keys: `OptionsModel.cs:23-133`; live store per option below. Every `GetOptionSetting` key in the game DLLs was counted [verified]; none exists for ghosts, pregnancy, wishes, University, Island Paradise (houseboat, resort, mermaids) or Into the Future.
- Aging on/off: `OptionsModel.AgingEnabled` (:322) sets `AgingManager.Enabled` (`AgingManager.cs:519,559`); EA's day pass and age-up checks read it (:1672, :1687, :2278).
- Lifespan: `AgingManager` statics and fields `mAgingStageLength*` (:497-533), loaded from options (:760-812), `SimDaysPerAgingYear` (:599); accessor `GetCurrentAgingStageLength`.
- Story progression: `OptionsModel.StoryProgressionEnabled` (:333) to `StoryProgressionService.SetMode` (:178), `mMode` (:138), `SetModeInternal` (:507); world-load read (:216).
- Per-EP population toggles (vampires, werewolves, fairies, witches, pets, horses, celebrities): `Demographic.IsEnabledInOptions` (`Demographics.cs:1250, 2242, 2452, 2525, 2598, 2643, 2733`), read live by `GenerateActions` (:3379). The mermaid demographic (:2268) has no toggle. Celebrity opt-out: `SimDescription.cs:1851, 1865`.
- Free will: `OptionsModel.AutonomySetLevel` / `AutonomySetPetLevel` (:415, :434) to `AutonomyRestrictions.sLevel` / `sPetLevel` (`AutonomyRestrictions.cs:11-13`); `IsAnyAutonomyEnabled` (:211), `IsTotallyOffForAllSims` (:17, read by `Lot.cs:8777`).
- Weather types: keys `FogEnabled` / `RainEnabled` / `SnowEnabled` / `HailEnabled` (`OptionsModel.cs:127-133`); `SeasonsManager.cs:1648` (config), `IsWeatherEnabled` (:1682, :4118), weather pick (:1741).
- Lunar cycle: `OptionsModel.LunarCycle` / `LunarPhase` (:465, :477) go to native `World.SetLunarCycle` / `SetLunarPhase`; `LunarCycleManager.cs:79-86` (length, phase), full-moon zombies (:54, :115, :138, :164).
- Holidays (Seasons calendar): `HolidayManager.IsThisDayAHoliday`; careers take a paid day off in `Occupation.TryGiveDayOffForHoliday` (`Occupation.cs:3369, 3388`).

## Our sites
Status: ok-live (reads at use), inherited (runs inside an EA path that reads the option live), cached, ignored, assumes-fixed, n/a (no option exists or the code does not act on it). Household Sims are never touched by any of these sites (far, clouded and catch-up code exclude household, selected and unknown scope), so every risk is an unseen NPC or lot effect.

| # | Option | Our site (branch) | Status | Risk | Fix proposal | Mark |
|---|---|---|---|---|---|---|
| 1 | Aging on/off | `EaFixes.cs:213` reads `d.AgingEnabled` (master) | ok-live | none | none | verified |
| 2 | Aging on/off, lifespan | Far / clouded / catch-up files: no age-up call of their own; `FarSimShadow.cs:489`, `FarSimPark.cs:245` only exclude a Sim in an age-up; `FarSimNraas.cs:36` hooks `AgeUp.Execute` to wake (1208w) | inherited | none: EA's aging alarms sit on `AlarmManager.Global` with a SimDescription owner (`AgingManager.cs:1193-1769`); `CloudedAlarmPark` never parks Sim-owned alarms | none | verified (code); EA alarms keep running for parked / T4 / de-simmed Sims: inferred, I-797-3 |
| 3 | Lifespan | `Batch582iLogic.cs:405` `GetCurrentAgingStageLength` (master) | ok-live | none | none | verified |
| 4 | Story progression | `Batch588Logic.cs` hooks (Collect :76, GetActionItem :358, FindOccultSimDescription :600, TryOneAction :718) (master) | inherited | none: all below EA's mode check and the `IsEnabledInOptions` gate | none | verified |
| 5 | Story progression | `CloudedBorn.cs:272-274` pre-hooks on `Lot.MoveIn` / `SelectRandomLotForNPCMoveIn` (page-in only) (1208w) | inherited | none | none | verified |
| 6 | Story progression | Far / clouded / catch-up code makes no move-in, move-out, death, marriage or birth [grep] (1208w, g0, rh) | n/a | none | keep: any future far-model life event must call EA's SP mode and `IsEnabledInOptions` at apply time | verified |
| 7 | Occult / pets / horses / celebrity toggles | No spawn of occult, pet or horse Sims in our code [grep] | n/a | none | same as row 6 | verified |
| 8 | Free will | `NextPlan.cs:148`, `QueueWake.cs:67` `IsAnyAutonomyEnabled` (master) | ok-live | none | none | verified |
| 9 | Free will (off for all Sims) | Far machine (`FarSimModel`, `FarSimShadow`, `FarSimPark`, `FarSimT4`): plans and parks never read `AutonomyRestrictions` (1208w) | ignored | low: model keeps planning NPC days while vanilla NPCs stand idle; stage 2a never moves a parked Sim, so the gap is state, not position | read `IsTotallyOffForAllSims` (and pet level) each pass: no new parks, plans frozen while off | verified (no read); effect inferred, I-797-1 |
| 10 | Weather types | No weather pick or apply in our code; `FarSidecar.cs:148-152` samples `CurrentWeather` live, history has no reader (`HistAt` unused) (1208w) | ok-live | none | a later reader must use the logged value, never a default | verified |
| 11 | Weather types | `CloudedWeatherStone.cs` runs EA's `TrySpawnWeatherStone` draw with page-ins (1208w) | inherited | none | none | verified |
| 12 | Seasons on/off | `CloudedCatchUp.cs:445` `SeasonsOn()`, `CloudedSeasonMutations.cs:271` `SeasonsManager.Enabled` (1208w) | ok-live | none | none | verified |
| 13 | Season order / enabled seasons | `CloudedCore.cs:843` `SeasonBefore` fixed Summer-Fall-Winter-Spring order (1208w) | assumes-fixed | low: plant season jump on a span before the log start | being fixed: `SeasonAt` reads the logged previous season (season branch `CloudedCore.cs:853-861`) | verified |
| 14 | Frost / weather over a span | `CloudedCatchUp.cs:456-462` uses today's `FrostLevel` and shelter for every replayed growth day (1208w) | assumes-fixed (now for the span) | low: random-equal by design (docs/370 §54.8) | optional: frost from the FarSidecar history once it is sampled in the clouded build | verified |
| 15 | Holidays | `FarCareerCore.cs:165` (Run) counts every `DaysOfWeekToWork` day as a shift; `FarCareer.cs:213-237` pays it (rh) | ignored | medium: a far NPC is paid a shift and gains performance on a holiday where EA gives a paid day off | at settle, per day: `HolidayManager.Instance.IsThisDayAHoliday` live (the calendar can change mid-game); skip the shift as EA's `TryGiveDayOffForHoliday` | verified (no read); effect inferred, I-797-2 |
| 16 | Holidays | `FarCareerL1.cs:152` hand-back `GoToWorkDue` checks vacation only (rh) | ignored | medium: Sim sent to work on a holiday | same test before the push (`IsWorkHour` + holiday) | verified |
| 17 | Holidays | `SeasonsLogic.cs:161` (master) | ok-live | none | none | verified |
| 18 | Lunar phase | `RecloudCore.cs:176`, `CloudedRecloud.cs:1593` MoonDial effect from `World.GetLunarPhase()` at page-in (1208w) | ok-live | none | none | verified |
| 19 | Lunar / zombies | `FarObj.cs:146-152` owed `UpdateNumZombiesOnLot` time paid through EA (1208w) | inherited | none | none | verified |
| 20 | Lunar / zombies | `FarObjChecks.cs:192-195` harness check forces a full-moon Zombie buff whatever the moon or option (1208w) | assumes-fixed (test only) | none in play: reached only by reflect_call | none | verified |
| 21 | Celebrity | `CloudedArrive.cs:218` logs only; far career level changes wait for EA's setters (celebrity points stay EA's) (1208w, rh) | inherited | none | none | verified (code); points path inferred |
| 22 | Ghosts (no EA option) | `CloudedBornUrn.cs:249` re-arms EA's `CreateAlarmSpawnGhost`; `CloudedIdentityUrn.cs` de-instantiates out ghosts (1208w) | n/a | none | none | verified |
| 23 | University / IP / ITF (no EA option) | `CloudedHouseboats`, `CloudedTimePortal`, `UniTravelLogic` | n/a | none | none | verified |
| 24 | Pregnancy (no EA option) | `FarSimShadow.cs:488` excludes pregnant Sims (1208w) | n/a | none | none | verified |
| 25 | Wishes (no EA option) | `CloudedHousehold.cs:215` cancels unpromised wishes about a re-clouding lot (memory tight only) (1208w) | n/a | not a setting; see open question | none here | verified |
| 26 | Generic catch-up | `GenericCatchUp.cs` G0 classifies only, applies nothing (g0) | n/a | none | G1-G3 apply lanes must read options at apply time | verified |
| 27 | NRaas StoryProgression | `FarSimNraas.cs:36-60` detects the assembly by name once at start, stands down while `farsimnraas` is off; reads none of its own options (1208w) | cached (load-time; assembly set fixed per session) | none while off; with `farsimnraas` on the machine wakes the Sim before NRaas acts | none | verified |
| 28 | NRaas MasterController | No MC setting read; `CompatResolve` hooks only | n/a | none: MC's aging and lifespan options write EA's `AgingManager`, which rows 1-3 read live | none | inferred, I-797-4 |

## Counts
28 rows: ok-live 7 (1, 3, 8, 10, 12, 17, 18), inherited 6 (2, 4, 5, 11, 19, 21), ignored 3 (9, 15, 16), assumes-fixed 3 (13, 14, 20 test only), cached 1 (27), n/a 8 (6, 7, 22-26, 28).

## Fix lanes
1. far-career holidays (rows 15, 16): one small change in `FarCareerCore.Run` + `FarCareerL1`, a selftest case, one repro with a holiday on a work day. ~1 h.
2. far machine free-will stand-down (row 9): one live read per pass. ~30 min plus one repro at level off-for-all.
3. Seasons (rows 13, 14): on the season branch already; row 14 only after the sidecar sampling ships.
4. Guard rule for future lanes (rows 6, 7, 26): any far-model or catch-up life event (age, death, move, occult, pregnancy) reads EA's own option at apply time; add it to the lane quality gate (docs/407).

## Status 2026-12-10 (built, branch `feature/far-rh-l1-1210`, NOT RUN in game)
- Rows 15 / 16 (holidays): `FarCareerCore.Run` takes a live `HolidayProbe` (`FarCareer.cs` `FcHoliday` = `HolidayManager.Instance.IsThisDayAHoliday` at noon of the work day, asked at every settle and hand-back, never cached). A holiday work day is paid at EA's PTO amount (`Career.GetPayForPto` = `PayPerHourOrStipend * DayLength`, the same sum as a shift, `Career.cs:2172`; `TakePaidTimeOff` sets `mDaysOff`, the pay is `PayPto`, `Occupation.cs:3700-3740`) with no shift counted and no performance step. Closes the open question below [verified, read]. Row 16 needs no code: the hand-back runs EA's own `RegularWorkDayTwoHourBeforeStartAlarmHandler`, which calls `TryGiveDayOffForHoliday` first (`Occupation.cs:3369`; `ActiveCareer.cs:1732`), so a Sim is not pushed to work on a holiday, and a second pay would double EA's; a skip in `GoToWorkDue` was built and dropped for that reason [verified Occupation / ActiveCareer; the Academic, FireFighter, ProSports and School overrides not read]. Limit: EA keeps one holiday (the current or next), so a long past holiday is a work day [inferred].
- Row 9 (free will): `FsExcl` (the far pass's single exclusion source) answers `FSituation` with `FarSimOwnCore.SituationFact(AutonomyRestrictions.IsTotallyOffForAllSims, situations)`, read live at every probe. Off for all Sims: every NPC is excluded as XSituation (settles to now, goes live, none goes far); back on: the next pass lifts it. Scope facts stay before it (household, selected, unknown scope keep their scope reasons). One line in `FarSimShadow.cs` (`FsExcl`) and the rule in our `FarSimOwnCore.cs`; nothing in `FarSimModel`. `OffForSelectableSims` (npconly) leaves NPCs autonomous, so it is not read; pets are excluded already (XPet).
- Rule 4 added to docs/407.
- Tests: `tools/selftest/farcareer` (93 rules, 50 core + 2 game mutants, 26 shape pins), `tools/selftest/farsimown` (`--mutate` 4/4).
- Still to run: one repro each (holiday on a work day, far Sim with a job; free will off for all Sims at a pass).

## Open questions
- Row 25 touches household Sims' wishes on the memory-tight path; check against the household rule (not an option issue).
- ~~Does EA's holiday paid day off change pay as well as performance for an NPC?~~ Answered: it pays the day as a shift (no performance step); see Status.

- Repros queued (2026-12-10, NOT RUN): `farrhl1-holiday-sv` and `farrhl1-freewill-sv` in queue `far-rh-l1-1210` (jobs `sv-farrhl1-holiday`, `sv-farrhl1-freewill`), test tooling `FarRhEaCheck` (`FarRhEaCheck.cs`, build `ts3fixes.far-rh-l1-1210e`). Holiday: EA's `HolidayManager` set (ClearCurrentHoliday + EA's private SetHoliday) on the picked far worker's last full work day, stretch aged to that day, real settle: 1 holiday, 0 shifts, pay = `Career.GetPayForPto`, performance unchanged, line `farcareer: settle holiday days=1`; calendar restored with EA's SetUpHolidayManager. Free will: EA's debug path `Autonomy.SetAutonomy("off")` (the Options UI setter `AutonomySetLevel` only reaches levels One..Three, never off [verified, OptionsModel.cs]); probe after one far pass: NPCs excluded as situation, household / selected / unknown-scope keep a scope reason (leak 0); level back mid-game, next pass picks NPCs up. Nothing is saved; OptionsModel is not touched. [inferred] the holiday pay may differ from PTO when `SalaryMultiplier` is not 1 (the far pay multiplies, EA's PTO does not): the repro would show it.
