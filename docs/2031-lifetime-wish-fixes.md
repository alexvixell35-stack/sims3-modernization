# 2031: EA lifetime wish defects

2026-12-14. Static: decompiled game code (the same in simler90's core) and the shipped DnP primitive table
(`DreamsAndPromisesNodes` tuning, 2877 primitives). Built, not run in game.

Marks: **[verified]** = code read end to end; **[inferred]** = follows from the code, not checked in game.

Switches, all default on. A fix that can touch a household Sim has a base switch and an `...hh` switch: `bsltwguard`,
`ltwretest`, `ltwcareerhighest`. The base switch never acts when a household, selected
or unknown-scope Sim is involved; the `hh` switch widens it to them (each is an EA bug and the fix keeps EA's own path).
Only Sims with a wish manager have an LTW node, and those are the active household's Sims, so the `hh` switches do the
work. One switch each: `ltwcashcount` and `ltwcountnull` (display only), `ltwrecurse` (crash guard), and the
no-manager part of `bsltwguard`. Code: `mods/ts3fixes/src/LtwFix.cs`, rules in `LtwFixCore.cs`, self-check
`tools/selftest/ltwfix` (35 rows), repro `ltwfix-check`, status op `LtwFixCheck status`. Counters 22640-22660 (see
Proof), nothing saved, no save format change.

Where a hook replaces EA's method, the hook is EA's body with the one change; every other case runs EA's method.

## 2. `ltwcashcount`: the cash LTW's progress shows the base number [verified]

- `NSimoleonsInCashCountFunction` shows `FamilyFunds` of `InputNumber`. The `ActiveDreamNode` constructor raises
  primitive 3609988628's `InternalCount` by the funds the Sim has when it is picked (rounded down to 1000), and the
  check (`NSimoleonsInCashMajorDreamCheckFunction`) and the feedback test `InternalCount`; the bullet text shows it too.
- Seen in play **[inferred]**: a Sim with 20,000 picks "50,000 in cash"; the text says 20,000 / 50,000, the LTW
  completes at 70,000.
- Fix: for primitive 3609988628 the text shows `InternalCount`, through EA's own string. The regular wish "Have more
  than $n simoleons" (990318799) shares the count function and keeps EA's text.
- Display only.

## 3. `bsltwguard`: boarding school graduation and the LTW picker [verified; the unplayed-household trigger inferred]

- `BoardingSchool.RemoveCommon`, `Graduated`, young adult: when either pick list has an entry it shows
  `LifetimeWishSelectionDialog` (no cancel) and calls `sim.DreamsAndPromisesManager.TryAddLifetimeWish()`. No test of
  the manager or of an LTW the Sim has. `AgingState`'s own young adult step asks only for a selectable Sim with a
  manager and no LTW.
- An uninstantiated student ages up through `AgeUp.Execute` and graduates (`GraduateSim`). For a Sim of any household
  but the active one the Sim has no wish manager (only `SetupSelectableSimManagers` makes one): the player sees the
  picker for that Sim, then `TryAddLifetimeWish` throws and the rest of the graduation (alma mater, diploma, buffs, the
  trip home) is lost. **[inferred]** Reached by enrolling a teen, then playing another household.
- `RemoveCommon` instantiates the Sim itself. For an active-household Sim that makes a new wish manager, whose
  `SetupForNewSim` picks a random LTW when the Sim has none; EA's picker then lets the player choose. So "has an LTW"
  is read before `RemoveCommon` runs, not when the picker would show.
- Fix: inside `RemoveCommon` both pick lists come back empty for the graduate (EA then skips the picker and the call)
  when the Sim has no wish manager (base switch, any Sim) or when it had an LTW before graduating (`bsltwguardhh`).
  Every other call of the two lists is EA's.
- Effect of the `hh` part is small: a fresh manager rebuilds the LTW anyway, so only the extra picker goes away.

## 4. `ltwretest`: an LTW the Sim already meets never completes [verified path; the level 10 case inferred]

- `RetestVisibleNodes` (EA's retest points: the `kDnPRetestVisibleNodes` event, sent by a repeating alarm every 2 Sim
  hours and on an age-up) loops promise slots from 1; slot 0 holds the LTW. `RetestNode` has no `kMajorDreamComplete` case either.
- Five LTW primitives have no check function (the table binds `DefaultCheckFunction`, which returns `kBecomeActive`)
  and the feedback `CareerLevelGreaterThanOrEqualToN` on `kActiveCareerAdvanceLevel`: 160825286 Ghost Hunter,
  161283248 Stylist, 207663731 Singer, 207663732 Magician, 207663733 Performance Artist (level 10). A Sim already at
  level 10 when the LTW is picked (changed LTW, CAS) gets no further level-up event: the LTW never completes.
- Fix: after EA's retest ran (home world, retest flag set), the slot-0 LTW of a primitive with no check function and
  that feedback runs EA's `DreamsAndPromisesManager.RunFeedbackFunction` (EA's check: install, owner, vacation) with
  the event an active career sends on a level-up, `Event(kActiveCareerAdvanceLevel, owner)`. EA's
  `CareerLevelGreaterThanOrEqualToN` and `CareerMatchesSubject` decide. When it passes, the node is completed as
  `TryAddLifetimeWish` completes a `kMajorDreamComplete` LTW (`RemoveListenerFromTracker`, `SetDebugComplete(kGeneral)`,
  `SetToUpdate(true, false)`); the next full update hands out the reward. An LTW stuck in an old save completes at the
  first retest.
- Not probed: LTWs with a real check function (`TryAddLifetimeWish` already tests them), count LTWs (they start from
  0), and Scientific Specialist (203587091, a feedback on its own event; not in the LTW category of the table).
- Scope: the LTW's owner.

## 5. `ltwrecurse`: TryAddLifetimeWish can call itself without end [verified code; trigger inferred]

- For a wish id that is no key of `sMajorWishes` and not completed, `TryAddLifetimeWish` assigns
  `ChooseRandomLifetimeWish()` and calls itself. That returns 0 for an empty pick list, 0 is no key: the call repeats
  until the stack overflows.
- **[inferred]** The list is empty when every LTW test fails for the Sim, e.g. on vacation, where every LTW primitive
  without `IsValidInVacationWorld` reports `kBecomeActiveButNonVisible`, for a Sim whose LTW came from a pack that is
  not installed.
- Fix: a hook before EA's method runs EA's else branch first: the pick is made with EA's method; a pick EA can find
  is assigned and EA's call finds it at once (one step of EA's recursion). A pick EA cannot find is not assigned (the
  Sim keeps the id it had, so a pack installed later still finds it) and the call ends.
- Any Sim: it only acts where EA would overflow the stack.

## 6-7. `ltwcountnull`: two progress texts skip their checks' guards [verified]

- `RaiseNChildrenFromBabyToYoungAdultCountFunction` reads `child.IMiniSimDescription.TeenOrAbove`; the check guards a
  null genealogy, null children and a null description (`Genealogy.IMiniSimDescription` returns `mMiniSim`, which can
  be null).
- `HaveNFriendsOrBetterCountFunction` looks the friend up as a mini description first and calls
  `(CASGenealogy as Genealogy).IsBloodRelated` with no test; the check looks the full description up first and tests
  `CASGenealogy is Genealogy`.
- A throw there breaks the wish's tooltip **[inferred]**; the friends text can also count a friend from the stale
  record.
- Fix: both texts use their check's lookup and guards, EA's string otherwise.
- Display only.

## 10. `ltwcareerhighest`: "Reach level 5 in 4 careers" counts today's level [verified]

- `ReachLevel5In4CareersMajorDreamCheckFunction` (its feedback calls it) counts the current job and every quit career
  at `CareerLevel >= 5`. A quit career is the old job object (`CareerManager.AssignJob`); a job left after a demotion,
  or rejoined lower and left again, counts at that lower level. `Occupation.HighestLevelAchieved` keeps the highest
  level reached (EA uses it to allow a rejoin at that level).
- Fix: EA's check always runs, and its result is returned unless it is not complete. Then (switch on) the hook counts
  again with the higher of `CareerLevel` and `HighestLevelAchieved` (-1 when never set) for the current job and each
  quit career, skipping the quit entry of the current job when that one counted (`LtwFixCore.ReachedCount`), and
  returns `kMajorDreamComplete` at 4 (`CareersPromote`). The fixed count is never lower than EA's, so EA's complete is
  never undone. Off: EA's result.
- Fact request R7-LTW (no decompiling; answer from the game): (1) does `ReachLevel5In4CareersMajorDreamCheckFunction`
  return only `kMajorDreamComplete` or `kBecomeActive`, with no side effect, so that calling it first and replacing a
  not-complete result is the same as EA's check with the fixed count; (2) is `CareerManager.QuitCareers` a dictionary
  keyed by `OccupationNames` (the hook reads `Count`, `Keys` and the indexer). Why: if (1) has a side effect it runs
  once more per check than before (no more than EA itself); if (2) differs the build fails, not the game.
- Scope: the LTW's owner.

## Not built

- 1. The Fortune Teller LTW checks test each other's branch [verified]: `Level10OfFortuneTellerScamArtistBranchMajorDreamCheckFunction`
  tests `"Mystic"`, the Mystic one `"ScamArtist"` (primitives 203586898, 203586899; the feedback functions are right).
  8. The Canine Companion check counts `AllDogsMask` only, its feedback and count functions add `AllLittleDogsMask`
  [verified]. Both are fixed by open PR #1013 (`wishfortunebranch`, `wishcaninelittle`, docs/923, default off there)
  with swaps on the same check functions. A second swap here would stack on them, and with both Fortune Teller
  switches on the two crossings cancel out: left to #1013.
- 9. Animal Rescuer counts every adoption, not strays only (`PetAdoption`): maybe design.
- 11. "$n net worth": the target (`ActiveDreamNode` constructor) adds `Household.CalculateTotalWorth` (funds + home
  lot), the progress (`NNetWorthMajorDreamCount`) also adds real estate. The fix would be in the node constructor and
  change a saved `InternalCount`: not a one-line change.
- Primitive 153251933 "*Have more than $n customers as a maid": no trigger, check or feedback function in the table,
  so it can never complete. Whether any LTW tree uses it is not known (the trees are not in the dump); nothing to hook.

## Check

`LtwFixCheck status` (repro `ltwfix-check`): `hooks=9/9` on a full install, per fix how often it acted this session (cash
texts with the node's target, graduate LTW steps left out, slot-0 LTWs completed, endless calls stopped, progress-text
rows EA would have thrown on, 4-careers checks that complete where EA's would not), `errors`, `not-found`, and the switches (base and hh) in the order of this doc.

## Proof

Counters, per switch would / would hh / fixed / errors: `ltwcashcount` 22640-22642, `bsltwguard` 22643-22646,
`ltwretest` 22647-22650, `ltwrecurse` 22651-22653, `ltwcountnull` 22654-22656, `ltwcareerhighest` 22657-22660.
`LtwFixCheck result` writes one line per switch to ts3native.log. Queue `tools/harness/queues/force-pr1106-1221.json`
runs the forced repros `ltwcashcount-force`, `bsltwguard-force`, `ltwcountnull-force` and `ltwcareerhighest-force`
(switch off, then on). `ltwretest` needs a Sim in an active career at level 10, and the off arm of `ltwrecurse` is EA's
endless recursion, so neither has a short forced job; in play their counters `ltwretest_would` / `ltwretest_fixed` and
`ltwrecurse_would` / `ltwrecurse_fixed` show the case. Built from code, not yet run in game.
