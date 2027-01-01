# 2039: EA skill and situation defects (six built, three not)

2026-12-14. Static: decompiled game code (the same in simler90's core). Built, not run in game.

Marks: **[verified]** = code read end to end; **[inferred]** = follows from the code, not checked in game.

Switches (default on except `activityboostsave`, section 1, and `recipeteach`, section 5): `activityboostsave`, `logiclevelinit`, `scoutgardenboost`,
`recipeteach`, `rockbandtravel`, each with an `...hh` switch (on, except `activityboostsavehh` and `recipeteachhh`), and `partyguestdup` (NPC
parties only, no `hh` switch). The base switch never acts for a household, selected or unknown-scope Sim; the `hh`
switch widens it to them (each is an EA bug and the fix keeps EA's own path). Code: `mods/ts3fixes/src/SkillFix.cs`,
rules in `SkillFixCore.cs`, self-check `tools/selftest/skillfix` (41 rows), repro `skillfix-check`, status op
`SkillFixCheck`. No counters, no save format change, nothing persisted by the mod.

Tunable values are the shipped tuning XML where it sets them, else the C# default.

## 1. `activityboostsave`: a save made during a boost activity keeps the boost for good [verified; save timing inferred]

> **Off by default since 2027-01-01, because the reason below is wrong in the usual case.** A Sim's running action is
> saved and goes on after the load (docs/242 section 1; `InteractionQueue.OnLoadFixup` keeps it), so EA takes the
> boost off itself when the activity ends. With this switch on, the file had no boost, and EA's step at the end took
> it off a second time: after such a load the Sim learned that skill slower for good, by the boost's amount, and once
> more for every further save of that kind. EA's own fault is left only where the activity does not come back after the
> load (the Sim was reset). A later fix has to act after the load and only for those Sims. Saves already made with the
> switch on keep the lower value; the switch was never in a release. Found by reading, not run in game.

- Nine activities raise a skill-gain modifier when they start and lower it when they end (in `Run` after the loop or
  in `Cleanup`); the two trainers also raise the body-shape multiplier:

  | Activity (interaction) | Raises | Shipped amount |
  | --- | --- | --- |
  | `AthleticGameObject.TrainSim` (trainee) | Athletic, shape | +0.5 / +0.5 or +1 / +1 (three tuning files) |
  | `Computer.PlayChess` (Computer Whiz) | Logic | +0.5 (in code) |
  | `Trampoline.Play` | Trampoline | +`kSkillModifierAthletic` = +1.2 |
  | `ChessTable.PracticeChess` (grandmaster opponent) | Chess, Logic | +1 / +0.5 |
  | `TrainingDummy.Train` (trainee) | Martial Arts, shape | +0.5 / +0.5 |
  | `TrainingPosts` racing tones (`TrainingTone.Begin`) | Racing, Riding | per tone |
  | `ToyPegBox.PlayWith` (toddler) | Peg Box | +0.5 |
  | `Xylophone.PlayWith` (toddler) | Xylophone | +0.5 |
  | `Guitar.Play` (per Elvis gnome) | Guitar | `MagicGnomeElvis.SkillBoost` each |

- `SkillManager.mSkillModifiers` and `SimDescription.mShapeDeltaMultiplier` are saved. ~~Interactions are not.~~ (Wrong, see above.) A save
  made while one of these runs writes the raised value; after loading it nothing takes it back, so the Sim keeps the
  boost for good. Every such save that is loaded adds one more.
- Fix, part 1 (ledger, runtime only): hooks after EA's two writers, `SkillManager.ChangeSkillGainModifier` (EA's
  `AddTo...` and `SubtractFromSkillGainModifier` call it) and `SimDescription.UpdateShapeDeltaMultiplier`. A gain is
  a live boost when all hold: the switch is on; the Sim of the current task runs one of the nine interactions; the
  skill (or the shape) is one that activity raises; and the first frame above EA's writer is the activity's own code
  (its object class, or one of our hooks swapped onto a method of it: trainboost, the TrainSim catch-up,
  guitargnomeboost). That last test keeps out a Logic level-up during chess (it adds 0.033 to every other learned
  skill, Chess included), a new skill's trait share (`Computer.PlayChess` learns Logic as it starts) and buffs. A loss
  takes back the matching records (one equal record first, else records in order that sum to it exactly: the gnome
  boosts are added one by one and taken back in one call), switch on or off. Anything else takes nothing. The ledger
  is cleared on world quit.
- Fix, part 2 (save): `CbSaveHook` (`CloudedBorn.cs`) already wraps EA's two save calls,
  `LoadSaveManager.SaveGame(LoadSaveFileInfo, bool)` and `SaveTravel()`; `SaveGame` is one call into the native
  `gLoadSaveManager.SaveGame`. Right before that call every live boost of a Sim in scope is taken out with EA's own
  `SubtractFromSkillGainModifier` / `UpdateShapeDeltaMultiplier(-x)`; right after it (also when it throws) the same
  amounts go back with `AddToSkillGainModifier` / `UpdateShapeDeltaMultiplier(+x)`. A shape strip that would hit EA's
  clamp at 0 is skipped (the restore would not be exact). The strip never blocks a save. No hook was added for this:
  the existing `CbSaveHook` swap was extended.
- Scope: the Sim whose modifier it is (trainee, toddler, player).
- Not built: repairing or counting saves inflated before the fix. EA's only rebuild of the table
  (`SkillManager.OnLoadFixup` when it is null) calls `TraitManager.AddTraitSkillGainModifiers`, which writes, and the
  saved sum mixes traits, level-ups, buffs and boosts: there is no cheap read-only count. Old inflated values stay.
- Side effect: a boost EA leaves on in the session (a trainer reset with `trainboost` off, docs/569) stays in the
  ledger and is kept out of every save until world quit.

## 2. `logiclevelinit`: Logic or Gardening learned above level 1 skips its level-1 steps [verified]

- `SkillManager.AddElement` calls `InitSkill`, `OnSkillAddition`, then `SkillLeveledUp` once if the level is above
  0. `LogicSkill.InitSkill` starts the level from Peg Box and toddler books; `Gardening.InitSkill` from Child
  Gardening and Scouting. Both `SkillLeveledUp` methods keep their first-time steps in `if (SkillLevel == 1)`, so a
  skill learned at level 2 or more never runs them:
  - Logic: `mCurSchoolPerformanceRate = kBaseSchoolPerformancePointsPerHour` (5), `mCurHomemorkCompletionRateToAdd
    = kBaseHomeworkCompletePercentPerMin` (0), `FindSuitableChessRankOpponent()`, and the Absent-Minded, Genius and
    Perceptive modifier lines. The tutoring rate starts at 0 instead of 5, so a boosted child tutors 5 points an
    hour low for good; the homework rate starts at the field's 0.1 instead of 0.
  - Gardening: `kNumSeedsOnAcquireGardeningSkill` (6) starter seeds for a selectable Sim.
- Fix: `InitSkill` (after EA) marks the skill with its level when it is 2 or more; the next `SkillLeveledUp` of that
  skill at that same level runs EA's level-1 steps once, then EA's own call. `AddAutomaticSkill` and
  `AddRobotOverrideSkill` call `InitSkill` without that `SkillLeveledUp`; a later real level-up is a level higher and
  does nothing. The per-level increments of the skipped levels 2 to L-1 are not replayed (not part of this fix).
- The trait lines run only while the Logic modifier is 0. The trait path (`AddTraitSkillGainModifiers`, from
  `AddTrait` or the load rebuild) already adds the Genius, Perceptive and Absent-Minded share to Logic, learned or
  not, and EA's level-1 lines add it a second time (the double count noted in docs/2021, branch
  `fix/trait-audit-1213`, not built there). With both: a boosted Genius child has the share from the trait path, so
  the line is skipped and the share is there once. If that double-count fix later drops the trait path for unlearned
  skills, the modifier is 0 when Logic is learned and the line adds it once.
- Seeds: EA's call (`PlantHelper.CreateRandomPlantables(Common, Neutral, true, false, Exposed, n)` into the
  inventory), selectable Sims only, as EA.
- Scope: the skill's owner.

## 3. `scoutgardenboost`: Scouting overwrites a higher Child Gardening boost [verified]

- `Gardening.InitSkill` calls `DoSkillBoostFromPreviousSkill(ChildGardening)`, then `(Scouting)`. Each sets the level
  to that skill's level when it is above 0, so Child Gardening 5 with Scouting 2 starts Gardening at 2.
- Fix: after EA's `InitSkill`, a level below the Child Gardening level is raised to it (at most the skill's max), with
  EA's points for that level (`PointsForNextLevel[level - 1]`). A higher Scouting level stays. Section 2 then sees the
  final level.
- Scope: the skill's owner.

## 4. Gig Master threshold: already shipped, not built again

- `RockBand.get_OppGigMasterCompleted` is `gigs > kNumGigsToBecomeGigMaster` (15) while the reward text says 15.
  This is `gigmaster` (docs/591 C5, `Batch591Logic.cs`, `>=`, default on, all Sims). A second hook would swap the same
  getter twice.

## 5. `recipeteach` (default off, intent unclear): Ask for Recipe teaches recipes the teacher does not know [verified]

- `SocialCallback.GetAvailableRecipesForSimToLearn(learner, teacher)` lists the learnable recipes the learner lacks
  at the learner's level. The teacher is only null-checked.
- Fix: after EA's list, keep the recipes in the teacher's `Cooking.KnownRecipes`.
- Shipped data (`RecipeMasterList`, 144 recipes; the table's default row makes `Learnable` true): 31 snacks and 49
  other recipes are not learnable. Of the 64 learnable recipes, 30 are `Auto_Learn` (every cook knows them at their level, the learner too, so they are never listed) and
  34 come only from a recipe book or this social (24 base game and World Adventures by default, such as Ratatouille
  L1, Cookies L3, Cobbler L6, Ambrosia L10, Crepes, Egg Rolls, Falafel, Frog Legs, Shawarma, Stir Fry, Cheese Plate,
  Bouillabaisse; 10 Supernatural (EP7) rows marked learnable). A teacher knows one of the 34 only after reading the book
  or learning it in this social, so a typical NPC teacher knows none of them: with the fix their list is usually
  empty. EA may mean "any cook can teach what the learner can learn", so the switch is off.
- Scope: learner and teacher; `recipeteachhh` (off) for household or selected Sims.

## 6. Loner group leader: trait design, not built

- `GroupingSituation.ValidateGroupCallback` makes a Loner leave a group of `kNumSimBeforeLonerQuits` (4) or more,
  the leader too, and `RemoveAndReplaceLeader` picks a new leader. `SocialTest` blocks a Loner from forming or
  joining such a group with the tooltip `FormDisabledForLoner`; no leader exemption exists anywhere. Consistent
  design, not a bug.

## 7. `partyguestdup`: an NPC party's guest top-up counts guests twice [verified]

- `NpcParty.ChooseHostAndGuests`: the list is `GetCandidateNpcGuests(host)`, every Sim with a relationship to the
  host that passes `NpcGuestTest`. Below `kNumNpcGuests[0]` (5) it tops up from the other candidate hosts with the
  2-argument `NpcGuestTest(candidate, host)` and adds them with no `Contains` check. A candidate host with a
  relationship to the host passes the same test and is already in the list: it is added and counted twice. The party
  goes ahead with fewer distinct guests, and `ChooseNpcGuests` can pick the same Sim twice (two `AssignRole`, two
  `Guests` entries).
- Fix: `ChooseHostAndGuests` sets a flag for its run, `ChooseNpcGuests` clears it at its start, and while it is set the
  2-argument `NpcGuestTest` returns false where EA passed a Sim with a relationship to the host. The top-up loop is the
  only 2-argument call in that window.
- Scope: NPC parties; nothing changes when the candidate or host is a household or selected Sim (an NPC roommate of
  the active household). No `hh` switch.

## 8. `rockbandtravel`: the band's gigs played on a trip are dropped [verified; trip copy inferred]

- `RockBand` exports and imports `mBandGigsStats` and `mOppGigMasterIsNew` with the skill. `Skill.MergeTravelData`
  copies level, points, rate and opportunities back home; `RockBand` has no override, so the gig table from the trip
  is lost. `mBandInfo` is not exported and is left alone.
- Fix: after EA's `MergeTravelData`, when both copies are `RockBand` and the trip copy has a table, home takes the
  trip's table and flag (the trip copy started from home's export, so it holds home's gigs plus the trip's).
- Scope: the skill's owner.

## 9. Group-chat roles leak: documented only

- `SocialGroupInteractionSituation` assigns a role to queued Sims (`AssignRole`, :125), drops them from
  `mQueuedSims` without `RemoveRole` when they join (:136) and clears the queue in `OnFinishedRunning` (:288); the
  member dictionary is also cleared or trimmed without `RemoveRole` (:162, :170, :242).
  `GroupInteractionSituation.CleanUp` removes roles only for dictionary entries (:299-310). The leftover entries stay
  in the Sim's `Autonomy.SituationComponent.Situations` until a load purges them (`CleanupBadSituations`).
- Not built: a Sim can be in the queue and the dictionary at once, so removing roles on these paths can drop a live
  role. Not a few clearly safe lines.

## 10. Checks

- `node tools/selftest/skillfix/run.ts`: 41 rows (household gate, ledger take-back, level-1 marker, trait-line guard,
  garden level, recipe filter, guest dup, gig merge, EA's code as mutants).
- Repro `skillfix-check`: base switches off, `SkillFixCheck status`, all switches on, `status`. Expected:
  `hooks=11/11 sites=9/9 errors=0 not-found=none`, switches `01010100001` then `11111111111`.
- `SkillFixCheck status`: `hooks= sites= live= saves= stripped= last-save= boosts-seen= boosts-ended= other-gains=`
  and per fix how often it acted this session. Switch order: `activityboostsave`, `hh`, `logiclevelinit`, `hh`,
  `scoutgardenboost`, `hh`, `recipeteach`, `hh`, `partyguestdup`, `rockbandtravel`, `hh`.

### Proof (forced repros, built 2026-12-21 from code, not yet run in game)

- Queue `tools/harness/queues/force-pr1114-1221.json`, one job per repro: `logiclevelinit-force`, `scoutgardenboost-force`,
  `recipeteach-force` (proof package with `kRecipeTeach` on), `rockbandtravel-force`. Each flips the switch off, then on,
  with agent steps `<switch>_force` (setup / trigger / read) on NPC Sims: off must read `verdict: BROKEN`, on `verdict: FIXED`.
- Counters 22960-22999 (would / fixed / fixed hh / errors per fix, partyguestdup without hh; `SkillFixCheck result` or
  `result-<switch>` writes one `<switch> result (switch on|off): ...` line per fix to ts3native.log).
- Not forced: `activityboostsave` needs a boost activity and a real save during it; `partyguestdup` needs EA's random
  party scheduler to pick a fitting host. Their `_would` / `_fixed` counters show the cases in normal play.

## 11. Still inferred

- The in-game effect of all six fixes: nothing was run in game.
- Save timing (section 1): the strip runs right before EA's call into the native save and the restore right after
  it. Assumed: the native write reads the values during that call with no script task in between, and no other save
  path skips `CbSaveHook` (its own claim). If a Sim task did run inside the call and a boost ended there, the restore
  still puts back only what the strip took, so the result is still right.
- The caller test (section 1) relies on `StackFrame` in TS3's interpreter naming the EA caller (other fixes use it
  the same way). A swapped body that shows up as our hook class is covered. A miss only leaves a boost in the save, as
  EA does.
- A racing tone picked from the UI may change the modifier off the Sim's task: that boost is not recorded and is
  saved as EA does.
- Section 2: a buff or a live boost on Logic when it is learned makes the modifier non-zero and skips the trait lines.
- That each hook goes in (`hooks=11/11`): the targets resolve at build time, the swap itself runs in game.
