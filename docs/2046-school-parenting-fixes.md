# 2046: six EA school and parenting defects

2026-12-14. Static: decompiled game code (the same in simler90's core). Built, not run in game.

Marks: **[verified]** = code read end to end; **[inferred]** = follows from the code, not checked in game.

Switches (all default on), one pair per fix: `boardingtraitswap`, `forgivedecay`, `recitalreoffer`, `playdatepair`,
`schoolwarnreset`, `dreammanagerfirst`, each with an `...hh` switch. The base switch never acts when a household,
selected or unknown-scope Sim is involved; the `hh` switch widens it to them (each is an EA bug and the fix keeps EA's
own path). Most of these code paths only ever see household Sims (boarding-school students, selectable students, the
active household's children), so in practice the `hh` switch is the one that matters. Code:
`mods/ts3fixes/src/SchoolParent.cs`, rules in `SchoolParentCore.cs`, self-check `tools/selftest/schoolparent`
(47 rows), repro `schoolparent-check`, status op `SchoolParentCheck`. Counters 23240-23262 (would / fixed / errors per fix), nothing saved.

Numbers below are the shipped tuning (the C# defaults differ for some of them).

## 1. `boardingtraitswap`: the boarding-school trait swap never happens for a full trait set [verified]

- `BoardingSchool.BoardingSchoolInfo.AlarmCallbackSchoolUpdates` (BoardingSchool.cs:162-252, trait step :177-199), daily at 9:00: with
  `kDailyChanceTraitChange` (70%) and under the school's `MaxTraitsReplacedChild` / `MaxTraitsReplacedTeen` cap, it
  should swap one of the school's offensive traits for one of its school traits.
- It filters the school traits with `TraitManager.CanAddTrait(ulong)` BEFORE it removes the offensive trait.
  `CanAddTrait(ulong)` tests `TraitsMaxed()` (visible traits >= 3 for a child, 4 for a teen). A student with every
  slot full, which is every student made in CAS or aged up with a full set, gets an empty list and nothing happens.
- The same order also rejects a school trait that shares a set with the trait about to go (Slob -> Neat).
- Seen in play: the report card lists no trait gained or lost [inferred].
- Fix: a hook on the alarm callback. When the switch applies it runs EA's trait step with the offensive trait taken off
  first: same chance, same cap, same random picks, school traits filtered with EA's `CanAddTrait`, one added with EA's
  `AddElement`, the removed trait put back when none is left or `AddElement` refuses (EA's own else branch, also after
  an exception). The report-card lists are filled through EA's `AddTraitGained` / `AddTraitLost`. Then EA's method runs
  with `kDailyChanceTraitChange` at 0 for that call only (restored in a `finally`), so its skill steps run unchanged.
- Scope: the student.
- Save: the callback is an `AlwaysPersisted` alarm. As for every swapped callback, the save names the hook class and
  `swapdelegates` (docs/576 §1) maps it back on load; a player who uninstalls the package mid-term loses the daily
  updates of that term (docs/576 §1 "Not covered").

## 2. `forgivedecay`: forgiveness wipes the trouble points it should leave [verified]

- `Punishment.ForgiveSim` (Punishment.cs:1338-1347), from `OnPunishmentForgive` and `BegForForgivenessSuccess`:
  `ApplyTroublePoints(-50)` (`kTroublePointsRemovedFromBeingForgiven` / `...FromSuccessfulBegForForgiveness`), then
  `ClearPunishment`, which sets `mLastTimeDecayedTroublePoints.Ticks = 0` (:1272).
- `GetTroublePoints` (:1618-1632) decays `kTroublePointsDailyDecay` (12) per day since that stamp: days since tick 0,
  so on the next read every point left is gone. Beg For Forgiveness is refused above 80 points, so up to 30 are left.
- Fix: after EA's method, when points are left and the stamp is 0, the stamp is set to now (what `ApplyTroublePoints`
  had just set before `ClearPunishment` zeroed it). The points then decay at 12 a day from the moment of forgiveness.
- Not changed: everything else `ClearPunishment` clears (buffs, the IsPunished topic, the highest points reached).
- Scope: the forgiven child.

## 3. `recitalreoffer`: a child's after-school recital comes back after every school day [verified]

- `AfterschoolActivity.CheckForSpecialEvent` (AfterschoolActivity.cs:975-1054), after each school day of a selectable
  student (GoToSchoolInRabbitHole.cs:296).
- For a teen, `flag` = any activity has `HasHadRecitalOffered`, and both recital branches test `!flag`. For a child
  `flag` is never set, and the two recital branches (maxed skill :1015, age-up within `kDaysBeforeAgingTrigger` :1030)
  do not test the activity's `HasHadRecitalOffered` (the child audition branch does).
- `AddOpportunityNow` only refuses a completed opportunity (`RepeatLevel` Never) or one in the same category that is
  active. A rejected recital goes to the rejected history, which `AddOpportunityNow` does not read
  (OpportunityManager.cs:3606-3609), so the dialog comes back after the next school day, and the next.
- Fix: for a child with at least one activity whose recital was offered, EA's method runs as a copy with
  `!HasHadRecitalOffered` added to both recital branches (`SchoolParentCore.RecitalAtMaxSkill` / `RecitalBeforeAgeUp`).
  Every other line is EA's. Any other Sim runs EA's method. For a teen the test is a no-op (`flag` already holds).
- Effect: once offered (accepted or rejected), that activity's recital is not offered again, as for teens. A recital
  that was accepted and then failed or expired is not offered again either [inferred design: the teen rule].
- Scope: the student (always selectable here).

## 4. `playdatepair`: the play date checks our child against the other parent [verified]

- `PlayDateManager.OnDailyPlayDateCheckAlarm` (PlayDateManager.cs:147-265), weekends, `kChanceOfPlayDate` (0.25).
- Branch 1 (:162-197): the children like each other (`kChildLikingMinimumThreshold` 15), the parents are not hostile.
- Branch 2 (:198-231): our parent likes the other parent (`kParentalLikingMinimumThreshold` 15), and then
  `sim3.GetRelationship(otherSimDescription2)` (:220) is held against the child threshold: our child against the OTHER
  PARENT. The other child (`simDescription6`) is never checked.
- Seen in play [inferred]: two children who hate each other get a play date because the child never met the other
  parent; two friends get none because the child dislikes the other parent.
- Fix: the alarm runs as a copy of EA's method with that one check run on `simDescription6`, in EA's own form (no
  relationship, or liking at or above 15: the mirror of branch 1's parent test). Every other line is EA's, the
  alarm helpers and statics through reflection.
- Branch 1 also pairs pets [verified, decompiled; not seen in game]: its only age test on the other "child" is
  `otherSimDescription.Child`, an age flag that a puppy, kitten or foal also has (`IsPuppy` is `Age == Child`), and
  `Relationship.GetRelationships` returns pet relationships too. For a neighbour's puppy whose genealogy parent is the
  dog living with it, the dog passes the parent tests (our parent has no relationship with it: EA's `null` case), so the
  pair is (dog, our parent): the dog is instantiated with its `.Child` genealogy children and "<dog> wants to bring the
  kids over" rings our parent. Branch 2 is safe: `CurrentMembers.SimDescriptionList` holds humans only. The copy keeps
  branch 1 to human children (`SchoolParentCore.PlayDateChild`), counted as `pet-skipped` in `SchoolParentCheck`.
- Scope: every pair starts from an active-household child, so only the `hh` switch lets it act.

- **Special households** (2026-12-22): both branches leave out every household EA calls special (`Household.IsSpecialHousehold`:
  service, tourists, earlier travellers, pets, aliens, mermaids, descendants, servobots). EA's method names only the service
  one. Such a family has no home here that a child could come over from. A widely used gameplay core mod (simler90's Gameplay
  Core Mod) replaces this method and leaves them out too; the first version of the copy took that away again. The copy runs
  on EA's body and on that mod's. On any other body it stands down (`BodyOwner.cs`, docs/11900).
- **Works with `ghostplaydate`** (docs/7402, #1692; corrected 2026-12-22): both hook this method. Whichever is installed
  later runs first. When that was `playdatepair`, its copy ran instead of the other hook, and ghost children got no play
  dates. The copy now asks for the switch `ghostplaydate` itself: with it on, a playable ghost does not count as dead (EA's
  own rule for playable ghosts). Without that fix the switch is unknown and reads as off, so EA's test stays. The counters of
  `ghostplaydate` stay at 0 in that order, because its own hook does not run.

## 5. `schoolwarnreset`: the failing and honor-roll notices come once per school [verified code, intent inferred]

- `School.RegularWorkDayEndAlarmHandler` (School.cs:1426-1459): the failing notice (and the parents' "Worry About
  Grades" topic) is shown when `!mReceivedFailingWarning && Performance <= GradeThresholdF` (-90), the honor-roll notice
  when `!mReceivedHonorRollTNS && days with an A >= DaysWithAForHonorRoll` (3). Both flags are set and nothing clears
  them, so each notice comes once per school (a new School object at the move to high school).
- Choice: a flag is cleared after EA's handler once EA's own test for it no longer holds: the grade is above F
  (`Performance > GradeThresholdF`, EA's D or better), or the A streak broke (`FinishWorking` sets it to 0 on a day
  without an A, so the count is under 3). The notice then comes again only when EA's own test is met again: one per
  failing spell, one per honor-roll streak, never daily while it lasts. No hysteresis was added: a grade that
  crosses -90 every other day gets a notice on each drop, as EA's own test would.
- Not changed: the Failing / Honor Student buffs (`FinishWorking`) were never once-only.
- Scope: the student (the notices are for selectable Sims only).

## 6. `dreammanagerfirst`: GetSleepDreamManagerForSim returns null the first time [verified]

- `SleepDreamManager.GetSleepDreamManagerForSim` (SleepDreamManager.cs:94-110) makes `sim.SleepDreamManager` when it is
  null and returns the local it read before, null. The first caller per Sim fails: the Dream About test on the bed,
  the valedictorian and prom modifiers, the dream-come-true checks of skipping school, dates and prom.
- Fix: when EA returned null, the Sim had no manager before the call and has one after it, the hook returns that one.
  A Sim who cannot dream (EA's null with an old manager kept) still gets null.
- Scope: the Sim.
- Documented only, not changed: `OnWakeUpFromDream` (:279-308) adds `kHoursRequiredToDream` (4) to
  `mDreamStartTime` itself on every wake until the dream comes true, then tests `now >= mDreamStartTime`. The first
  wake tests start + 4 hours as meant; each early wake moves the goal 4 more hours away (start + 8, + 12, ...).

## Not built

- `Opportunity` `HasGrade` tests the grade for equality (Opportunity.cs:3323-3326): `SchoolGrade_Failing` (HasGrade D) is
  never offered with an F. Intent unclear.

## Check

- `node tools/selftest/schoolparent/run.ts`: 47 rows, EA's formulas as mutants (a full trait set gets nothing; 30
  points left vanish; five recital offers in five days; the play date pairs; one notice for two spells; a puppy paired as the play-date child).
- In game: repro `schoolparent-check` arms the six pairs and reads `SchoolParentCheck status` (hooks=6/6, errors=0,
  not-found=none). No step forces a case.

## Proof status

Forced repros `boardingtraitswap-force`, `forgivedecay-force`, `recitalreoffer-force`, `playdatepair-force`,
`schoolwarnreset-force` and `dreammanagerfirst-force`, one queue `tools/harness/queues/force-pr1121-1221.json`. Agent steps
`<switch>_force` (ForceSchoolParentHandlers.cs) build each case, run EA's method off and then on, and read a verdict.
Off must count `would` (23240 / 23244 / 23247 / 23250 / 23256 / 23260), on `fixed` (23241 / 23245 / 23248 / 23251 / 23257 /
23261), and errors stay 0. `SchoolParentCheck "result <switch>"` writes that line to the log. Built from code, not yet run in game.
