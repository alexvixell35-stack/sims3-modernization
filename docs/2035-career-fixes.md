# 2035: six EA career defects

2026-12-14. Static: decompiled game code (simler90's core; `XpBasedCareer.UpdateXp` and `GetCurrentLevelGoalXp` read
in the s90 DLL itself). Built, not run in game.

Marks: **[verified]** = code read end to end; **[inferred]** = follows from the code, not checked in game.

Switches, one pair per fix (defaults as shipped in v0.3.6: `careerclonefresh` and `careerclonefreshhh` on, the
other ten off): `careerclonefresh`, `reportsalarmkeep`, `skillstipendload`, `xplossbuffs`,
`overmaxgoal`, `embezzleclamp`, each with an `...hh` switch. The base switch never acts for a household, selected or
unknown-scope Sim; the `hh` switch widens it to them (each is an EA bug and the fix keeps EA's own path). Code:
`mods/ts3fixes/src/CareerFix.cs`, rules in `CareerFixCore.cs`, self-check `tools/selftest/careerfix` (58 rows), repro
`careerfix-check`, status op `CareerFixCheck`. Counters in block 22880-22919 (see Proof below); no save format change,
nothing saved by the mod.

**`overmaxgoal` makes the game harder for the player** (section 5): EA's bug makes overmax about 15% cheaper than tuned.
The tunable's own comment says what EA meant; the switch is off by default since v0.3.6.

Some fixes touch code EA runs for household Sims only (`embezzleclamp`: the event needs `ShouldShowNotification`; the
stipend pays the active household only). For those the `hh` switch does the work; the base switch alone changes nothing
visible. `xplossbuffs` is not one of them: EA scales any instantiated Sim's loss, NPCs included.

## 1. `careerclonefresh`: every Sim of a job shares the static career's metric lists [verified; save identity inferred]

- Every Sim's career is `staticOccupation.Clone()` (`CareerManager` new job and character import), and
  `Career.Clone` / `ActiveCareer.Clone` start with `MemberwiseClone`. `Career.Clone` re-allocates only Tones, Coworkers,
  the event manager and the hours-to-work table. Field-initialised containers stay the static career's objects:
  - `Business.mMeetingsOnLastNDays`, `Education.mLecturesInLastNDays` (int arrays);
  - `Journalism`: `SimsInterviewed`, `SimsTrashScoped`, `CompletedStorySubjects`, `mStoriesWrittenPastNDays`,
    `RabbitHolesReviewed`; `LawEnforcement`: `SimsInterviewed`, `SimsReported`, `mReportsWrittenPastNDays`;
  - `FortuneTellerCareer.mLastReadingTimes`;
  - `PrivateEye`: `mPossibleBlackmailOpportunities`, `mAvailableJobs`, `mTakenJobs`; `Daycare`: its eight lists and
    dictionaries (child managers, forbidden list, missed appointments, replacement cooldowns, weekend lists).
- EA knew the pattern: `SingerCareer.Clone` and `PerformanceCareer.Clone` put fresh containers on the static career
  before `base.Clone()`.
- Effect: every Sim's daily metric alarm (`MeetingsHeldCallback`, `ReportsAndReviewsCallback`, `ReportsCallback`, the
  lecture callback; AlwaysPersisted, NPCs included) shifts the one array and writes its own count, 0 for an NPC. With 7
  Sims in the job the player's 7-day window reads 0 every day. An NPC promotion runs `OnPromoteDemote`, which clears the
  shared interview lists; two player journalists block each other's interviews.
- Fix (a): after EA's `Clone`, a clone of a listed class gets fresh containers (empty lists and dictionaries, arrays of
  the same length). The owner is set after `Clone` returns, so this is unknown scope: it needs `careerclonefreshhh`.
- Fix (b): at world load and in the status call, every current and quit career of a listed class is checked against
  the static careers and the other Sims' careers. A career that holds a container together with another holder gets a
  copy of its current contents (nothing lost). The static career keeps its object; without `hh` a household Sim's career
  keeps its object too, and the NPCs that shared it get copies. The last holder of an object keeps it.
- Daycare's `mWeekendPhoneCallAlarmHandles` and `mDaycareChildManagers` hold per-career entries: `RemoveWeekendCallAlarms`
  removes every handle in the list, and each child manager names its Daycare (`mDaycare`). A shared one is copied per
  career with that career's entries only: the handles whose alarm callback is on this career (the global alarm
  manager's timer, as `mermaidtimer` reads it) and the managers whose `mDaycare` is this career. Every Daycare in scope
  takes its own; only the static career or an out-of-scope household Sim keeps the shared object. A handle whose alarm
  is gone is dropped (removing it did nothing). If the alarm manager's or the manager's field is not found, that
  container is left as EA has it (`not-found` in the status).
- Status: `shared-at-load=<n>` (careers found sharing at the last world load, -1 = no scan yet), `shared-now=<n>` (found
  by this call), `unshared-now=<n>` (careers given copies by this call), then every fix's counters (fresh clones and
  copied careers count as `careerclonefresh` fixed).
- **[inferred]** Whether a save keeps the shared object shared after a reload depends on the persistence keeping object
  identity; `shared-at-load` answers it in game.
- Limit: with the base switch alone, a career hired mid-session shares until the next load or status call.

## 2. `reportsalarmkeep`: every second promotion removes the reports alarm [verified]

- `Journalism.UpdateReportsAndReviewsAlarm` / `LawEnforcement.UpdateReportsAlarm`:
  `if (invalid && CanInterview()) add; else if (valid) remove;`. `SetLevel` calls it on every promotion and demotion;
  start-up calls it only when the handle is invalid.
- Effect: the second promotion removes the alarm, the third adds it, and so on. Without it `StoriesWrittenToday` /
  `ReportsCompltetedToday` never reset and the window never moves; `RabbitHolesReviewed` never expires. A reload heals it
  (`SetupReportsAndReviews` adds it again), the next promotion breaks it again.
- Fix: a hook around EA's method. When EA's call removed a live alarm and `CanInterview()` is still true, EA's method runs
  once more: with the handle invalid it adds the alarm at the new level's `FinishTime()`. A level that cannot interview
  still loses the alarm, as in EA.
- Scope: the career's owner.
- Not changed: `Business.UpdateMeetingsHeldAlarm` and the Education alarm only add when missing, so they keep the first
  level's time after a promotion (minor).

## 3. `skillstipendload`: the self-employed weekly stipend stops after a load [verified]

- `SkillBasedCareer.SetupWeeklyStipendAlarm` (private) adds a NeverPersisted alarm; only `SetAttributesForNewJob` calls
  it. `XpBasedCareer.OnLoadFixup` does not re-arm it and `SkillBasedCareer` has no `OnLoadFixup` /
  `OnOwnerBecameSelectable`. `ActiveCareer` re-arms its own stipend alarm in both.
- In the shipped data only Bot Builder has a stipend (50 to 100 a week, every level).
- Fix: after EA's `XpBasedCareer.OnLoadFixup` (when it returned true) and `Occupation.OnOwnerBecameSelectable` (not
  while travelling), EA's `SetupWeeklyStipendAlarm` runs for a current SkillBasedCareer job with a stipend, outside a
  vacation or future world. EA's method removes the alarm it holds before adding one, so a Sim never has two. The handle
  saved with the career is stale after a load; `AlarmManager` saves its counter, so removing it cannot hit another alarm.
- Scope: the career's owner. Only the active household is paid (EA's callback), so `hh` does the visible work.
- EA's leak, fixed here too [verified]: `mWeeklyStipendAlarm` is touched only in `SetupWeeklyStipendAlarm`.
  `LeaveJob`, `LeaveJobNow` and `CleanUpAlarmHandles` never remove it, and `WeeklyStipendAlarmCallback` does not ask
  whether the owner still has this career. A quit, fired or retired Bot Builder keeps being paid every week, and a new
  self-employed job pays twice. EA leaks it for a job joined in the same session; the re-arm at load would extend it
  to every career armed then. After EA's `SkillBasedCareer.LeaveJob` the hook removes the alarm (`RemoveAlarm`, handle
  back to invalid), same scope and switches. Status: `stipend-dropped=<n>`.

## 4. `xplossbuffs`: Jobtastic and Basil scale career xp losses [verified]

- `XpBasedCareer.UpdateXp(float, bool)` multiplies by `kJobtasticMultiple` (2) and `Basil.CareerGainMultiplier` (1.05)
  for any sign. The other modifiers wait for `xp >= 0f || kApplyXpBonusToXpLoss` (shipped False). simler90's version
  is the same apart from its `TuningExtras` multiplier at the end.
- Loss sources: a failed fire job (-30, `FireFightingJob`), fake sick caught (-25), `Job` failures.
- Fix: a hook before EA's method. For a loss it divides by the product of the buffs that will apply, so EA's
  multiplication gives the loss back; gains, `kApplyXpBonusToXpLoss`, a factor of 0, NaN or infinity are left alone.
  EA's body, simler's `TuningExtras` line included, runs unchanged.
- Scope: the career's Sim if instantiated (EA reads the buffs of `OwnerDescription.CreatedSim`, any Sim, no NPC test).
  The base switch acts for NPCs, the `hh` switch for household, selected and unknown-scope Sims. Until 2026-12-21 the
  hook skipped every non-selectable Sim (`IsNPC`), so the base switch never acted and NPC losses stayed scaled.

## 5. `overmaxgoal`: the overmax goal adds its "multiplier" [verified]

- `XpBasedCareer.GetCurrentLevelGoalXp`: in overmax, `num += kOvermaxXpRequiredToLevelUpInitialMultiplier` (shipped
  1.17), then `*= kOvermaxXpRequiredToLevelUpAdditionalLevelMultiplier` per level. The tunable's comment: "Basic
  multiplier applied to the final level XP requirement".
- Effect: each overmax step needs goal x 1.17^k instead of goal x 1.17^(k+1): about 14.5% less than tuned.
- Fix: EA's method always runs. In overmax (switch on, `OvermaxLevel >= 0`) the hook rescales its result by
  `GoalXp * initial / (GoalXp + initial)` (`CareerFixCore.OvermaxFixUp`), which is the goal with `*=` in place of `+=`
  (top level goal 10000: first step 11700, not 10001.17). EA's -1 (no level data) is returned as it is. Outside
  overmax, or with the switch off, EA's result is returned unchanged. The self-check compares the rescaled result with
  the `*=` goal at overmax 0..6 (relative 1e-5, float rounding).
- Fact request R7-OMG (no decompiling; answer from the game): in overmax, is `GetCurrentLevelGoalXp`'s result exactly
  `(GoalXp + kOvermaxXpRequiredToLevelUpInitialMultiplier) * kOvermaxXpRequiredToLevelUpAdditionalLevelMultiplier^OvermaxLevel`
  with `GoalXp` from `GetCurrentLevelStaticDataForXpBasedCareer()`, and does it return -1 when that data is null? Why:
  the fix-up divides EA's result by `GoalXp + initial`; another term (a career override, another reader of the level
  data) would be scaled with it. If it differs, the fix's goal differs from the tuned `*=` goal by that term.
- **This makes overmax harder than today.** A Sim whose xp is above the new goal is not demoted; the bar shows less.
- Scope: the career's owner. Not changed: the overmax pay loop in `Occupation` (lead, data not checked).

## 6. `embezzleclamp`: the campaign-fund theft drives the fund negative [verified]

- `Political.EventTakeCampaignFunds.RunEvent`: `num = fund * kPercentCampaignFundsToSteal` (0.1), held between
  `kEmbezzleMin` (50) and `kEmbezzleMax` (5000), paid to the Sim and taken from `CampaignMoneyRaised` whatever it holds.
  A promotion sets the fund to 0, so an empty fund pays 50 and goes to -50. The event is picked at the start of the day
  and runs hours later.
- Fix: a hook before EA's method. When EA's own amount would be more than the fund (a fund under 50, or a share above 1
  from a tuning mod), the event does not run: no dialog, no money, no risk of being caught, as when EA's
  `ShouldShowNotification` test fails. Otherwise EA's method runs (its amount is then never more than the fund).
- Scope: the career's owner (EA shows the event to the household only).

## Proof

- Forced repros `careerclonefresh-force`, `reportsalarmkeep-force`, `skillstipendload-force`, `xplossbuffs-force`,
  `overmaxgoal-force` (agent steps `<sw>_force` in ForceCareerFixHandlers.cs; they replace `careerclonefresh-force-off/-on`),
  queue `tools/harness/queues/force-pr1112-1221.json`. Each runs the switch off (verdict BROKEN) then on (verdict FIXED).
- Counters: would / fixed / fixed hh per fix: careerclonefresh 22881-22883, reportsalarmkeep 22884-22886,
  skillstipendload 22887-22889 (22899 stipend alarms dropped), xplossbuffs 22890-22892, overmaxgoal 22893-22895,
  embezzleclamp 22896-22898. Errors, one slot per fix (every catch of that fix): careerclonefresh 22900,
  reportsalarmkeep 22901, skillstipendload 22902, xplossbuffs 22903, overmaxgoal 22904, embezzleclamp 22905 (22880, the
  shared errors slot until 2026-12-21, is unused). `CareerFixCheck result [<sw>]` writes one `<sw> result (switch on|off): ...` line per fix.
- `embezzleclamp` has no forced repro: EA's event runs only for a selectable Sim and opens a modal choice dialog first, so
  a short job cannot drive it. In normal play `embezzleclamp_would` / `embezzleclamp_fixed_hh` count the cases.
- `xplossbuffs-force` runs four arms: both switches off on an NPC (BROKEN), the base switch alone on an NPC (FIXED,
  fixed 22891), the base switch alone on a household Sim (still BROKEN: household Sims untouched without `hh`), both on
  for the household Sim (FIXED, fixed hh 22892).
- Built from code, not yet run in game.

## Not built

- `Occupation` overmax pay loop (`i = 1 .. OvermaxLevel - 1`): needs the data checked.
- `ActiveCareer` perfect-day bonus when no job is left (timed-out jobs cleaned first): needs a look in game.
- Lead from the static scan, not checked: the Journalism level 7 row seems to lack the `StoriesAndReviews` metric, so
  `CanInterview()` would be false there and EA removes the alarm at that level (data).
