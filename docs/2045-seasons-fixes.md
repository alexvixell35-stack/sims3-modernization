# 2045: EA Seasons defects (kissing booth, love tester, gift pile, snow day, snowball fight, allergies, vaccination)

2026-12-14. Static: decompiled game code (the same in simler90's core) and the shipped tuning. Built, not run in game.

Marks: **[verified]** = code read end to end; **[inferred]** = follows from the code, not checked in game.

Switches, one pair per fix: `kissboothpay`, `lovetesteroccult`, `giftodds` (default OFF), `giftpileempty`, `snowdayoff`,
`snowballhitchance`, `insideoutsidespam`, each with an `...hh` switch, and `vaccinationfill` (no `hh` switch: it only
routes NPCs, by EA's own test). The base switch never acts when a household, selected or unknown-scope Sim is
involved; the `hh` switch widens it to them (each is an EA bug and the fix keeps EA's own path). Code:
`mods/ts3fixes/src/SeasonFix1214.cs`, rules in `SeasonFix1214Core.cs`, self-check `tools/selftest/seasonfix1214`
(97 rows), repro `seasonfix1214-check`, status op `SeasonFix1214Check`. Counters 23160-23184 (would / fixed / errors per fix), nothing saved, no save format change.

Paths below are in the decompiled core (`sys/` = Sims3GameplaySystems, `obj/` = Sims3GameplayObjects). Tuning values are
the shipped XML unless marked "code default".

## 1. `kissboothpay`: the kissing booth pays the customer [verified]

- `obj/.../KissingBooth.cs:128-150`, `AskToBeKissed.Run` (Actor = customer, Target = attendant). When the attendant is
  selectable and the customer is not: `interactionCost += GetInt(kSelectableSimExtraCost)`, then
  `Actor.ModifyFunds(interactionCost)` and `AmountEarned += interactionCost`.
- `ModifyFunds(+cost)` on the Actor credits the NPC customer's household. `AmountEarned` is only read by
  `AttendingKissingBooth.OnExitPosture` (`:344`) for the "you earned X" notification. The attendant's household never
  gets the money the notification reports.
- The other branch (selectable customer, NPC attendant) charges the customer with `Actor.ModifyFunds(-cost)`: correct.
- Fix: `Sim.ModifyFunds` already has one hook (`BPhHook`, photofunds, docs/589 B11 §7); it now asks `SfxKissPayee`
  first. When the Sim being paid is an NPC running `AskToBeKissed` (type compare on its current interaction), its
  attendant is selectable and still in the booth posture, and the amount is positive, EA's `ModifyFunds` is called on
  the attendant instead. No second swap of `ModifyFunds`; the cost on every other call is one type compare.
- Scope: customer or attendant. The attendant is always selectable here, so the `hh` switch does the work.

## 2. `lovetesteroccult`: the love tester's occult rules never fire [verified]

- `obj/.../LoveTesterMachine.cs:379-424`, `UseWith.IsOccultWithHighChemistry` has `(vampire && other.HasOccultType(None))`
  both ways; `IsOccultWithLowChemistry` has the same for Witch.
- `OccultManager.HasOccultType(type)` is `(mCurrentOccultTypes & type) != 0` (`sys/.../OccultManager.cs:121-124`):
  with `None` (0) it is never true. A vampire with a human never gets the forced positive result (Loins Burning, +liking,
  tickets), a witch with a human never the forced negative one.
- Fix: after EA's method answers false, the same rule is asked with "the other Sim has no occult type"
  (`CurrentOccultTypes == None`). EA's other rules and the order (high before low) are unchanged.
- Scope: either Sim.

## 3. `giftodds` (OFF): the gift pile's shares sum to 1.3 [verified code + tuning; design call]

- `obj/.../GiftPile.cs:712-760`, `CreateGift`: one roll `GetFloat(1) + delta` (Lucky +0.05, Unlucky -0.05) against the
  running sums `bad`, `bad + age`, `bad + age + trait`; a tier without a list for the Sim falls through; the rest is the
  general ("Misc") gifts. Tunable comment: "remaining odds after bad/trait/age = odds of general gift".
- Code defaults 0.1 / 0.3 / 0.3 (general 30%). Shipped: bad 0.15, age 0.9, trait 0.25, sum 1.3.
- Gift data (`GiftPileGifts`): age gifts exist for Child only (6 toys); trait gifts for Artistic, Virtuoso, Genius,
  ComputerWhiz, CouchPotato, GreatKisser, HatesOutdoors.
- Shares, measured by sweeping EA's own tier tests (`SeasonFix1214Core.GiftTier`, the self-check asserts every number):

  | Sim | EA (bad / age / trait / general) | with `giftodds` (shares x 1/1.3) |
  |---|---|---|
  | child, a listed trait | 15 / 85 / 0 / 0 | 11.5 / 69.2 / 19.2 / 0 |
  | child, no listed trait | 15 / 85 / 0 / 0 | 11.5 / 69.2 / 0 / 19.2 |
  | teen or older, a listed trait | 15 / 0 / 85 / 0 | 11.5 / 0 / 88.5 / 0 |
  | teen or older, no listed trait | 15 / 0 / 0 / 85 | 11.5 / 0 / 0 / 88.5 |
  | Lucky child, a listed trait | 10 / 90 / 0 / 0 | 6.5 / 69.2 / 19.2 / 5 |
  | Unlucky child, a listed trait | 20 / 80 / 0 / 0 | 16.5 / 69.2 / 14.2 / 0 |

- Fix (when on): EA's method runs with the three shares scaled to sum 1 (only when they sum to more), then the
  tunables are put back. EA's tiers, fall-through and lists are unchanged.
- **Default OFF**: what the tuner meant by 0.9 is not known (perhaps "children get a toy 90% of the time"). Scaling
  only keeps the tuned ratios: children get trait or general gifts, a teen or older with a listed trait still gets the
  trait gift about 88% of the time. A larger change is a design choice, not a repair.

### 3b. `giftpileempty`: `OpenNextGift` indexes an empty list [verified code; trigger inferred]

- `GiftPile.OpenNextGift` (`:791-828`) removes the start alarm, then reads `mSimsReady[0]` (no current Sim) or the entry
  after the current Sim, wrapping to 0. With `mSimsReady` empty both read index 0 of 0: ArgumentOutOfRangeException.
- Two callers reach it with the list empty: `GetGift.Cleanup` (`:213-232`) calls `OpenNextGift` unconditionally after
  `RemoveSim(Actor)` when the player cancels the gift of the last ready Sim (one Sim opening presents alone); and the
  30-minute start alarm (`StartOpeningGifts`, `:788`) when nobody has arrived or every invited Sim left. In `Cleanup`
  the exception leaves the interaction's cleanup **[inferred: a script error, possibly a reset of the Sim]**.
- Fix: with the list empty, EA's first lines run (the start alarm is removed and its handle cleared, as EA does before
  the throw) and the pick is skipped. Non-empty lists run EA's method.
- Scope: the current Sim (none = unknown scope: the `hh` switch).

## 4. `snowdayoff`: a snow day is not a day off, and its flag outlives the day [verified]

- `sys/.../School.cs:1328-1385`, `RegularWorkDayTwoHourBeforeStartAlarmHandler` (7:00; both schools start at 9:00 in
  every world, data `Careers`): resets `IsSnowDay`, sets it when Seasons is on, it is no holiday, the snow level is
  Medium or more and the last heavy snow is under `kSnowDayTimeWindow` (8 h shipped, 12 code default) ago. A holiday
  calls `TakePaidTimeOff(1)`; a snow day only sets the flag, shows `SnowDaySchoolTNS` and sends `kSnowDay`.
- Start alarm (`:1389`): `mSkippedDayOfWork = !IsAtWork` (true). End alarm (`:1427-1435`): `ShouldHaveWorkedToday() &&
  mSkippedDayOfWork` sends `kSkippedWork`, which fulfils the "Skip school" wish (2111121351). On a holiday
  `HasVacationOrLeave` makes `ShouldHaveWorkedToday` false, so nothing is sent.
- Nothing clears `IsSnowDay` until the next school day's two-hour alarm. Readers: the HUD text
  (`GetHoursUntilWorkString`, `:1276`, "Snow day" until the after-school window ends, any day) and `GetOutOfBed`
  (`obj/.../GetOutOfBed.cs:121`, cheer or annoyed). After a Friday snow day both say "snow day" all weekend; every next
  school morning they say it until the 7:00 decision.
- Fix: (1) after EA's two-hour handler, when EA got past its own early returns (Sim instantiated, a school day, asked
  before the call) and decided a snow day, and no day off is pending, EA's holiday branch runs:
  `TakePaidTimeOff(1)`. The start alarm takes the day off, the end alarm sees no work hour (no "skipped school"),
  exactly as on a holiday. (2) The flag is cleared `kAfterschoolActivityLength` (2 h shipped) after school, when EA's own
  snow day text ends.
- **Corrected 2026-12-22**: the flag was cleared at the end of school. EA needs it for two more hours: without it
  `GetHoursUntilWorkString` went on to "missing the after-school activity" for every child with a club, on a day without
  school. The clear now runs from an alarm that is not saved; after a load a flag of an earlier day goes at once and one of
  today gets its alarm again. The repro runs at 18:00, when the text is over.
- Not changed: adult jobs (EA has no snow day for them). The HUD's "Snow day" ends when EA lets it end.

### "Go to school" and the bus on a snow day (four leads, traced)

- **Most likely cause [verified mechanism; that it is what the player saw is inferred]**: the stale flag above. On the
  school morning after a snow day the HUD says "Snow day" and a child who gets up before 7:00 cheers; at 7:00 EA decides
  (correctly) there is no snow day, shows "the school bus arrives at 8:00" and the bus comes. Part (2) of the fix
  removes the stale flag, so the morning shows the normal school text from the start.
- (a) The two-hour handler returns before resetting or deciding when `CreatedSim == null` **[verified]**: the flag
  stays from an earlier day and no snow-day TNS is shown. A stale `true` is now cleared two hours after each school day
  (the clear does not need the Sim). The missing decision itself is not replaced (it needs EA's snow test without a
  Sim) **[inferred rare: active-household children are instantiated at 7:00]**.
- (b) `GetChildrenForBus` (`:1767`) tests the carpool owner's `IsSnowDay`, but also each rider's own
  `School.IsAllowedToWork()`, which is false on that rider's snow day **[verified]**: a rider with a snow day never
  boards. Not a cause. Side finding: `CarpoolData.RemoveRef` moves the rider delegate only to a Sim's `Occupation`,
  never to a `School`, so a shared school bus keeps asking the old owner's school after it ends **[verified code;
  effect inferred: a frozen `true` would stop the bus on every day]**. Not built.
- (c) The only morning bus notification is School's own `PickUpCarpool.TryShowTNS(SchoolBusComing)`, behind
  `!IsSnowDay` **[verified]**; `mbHasShownTNS` only dedupes it per pickup. The base `CarpoolComing` notification is the
  adult career's handler, which School overrides without calling base. Not a cause.
- (d) `Career.RegularWorkDayGoToWorkHandle` (`Career.cs:2873`) does not test `IsAllowedToWork` **[verified]**, but
  School creates that alarm for a child without a bus, on a snow day too; it fires the same morning, and `GoToSchoolInRabbitHole`'s
  test refuses on a snow day (`IsAllowedToWork` false) **[verified]**. No path found that sends a child on a snow day.
  Not changed (the existing `gotoworkstale` hook would be the place).

## 5. `snowballhitchance`: a clumsy target is harder to hit [verified]

- `sys/Sims3.Gameplay.Objects/SnowWaterFight.cs:797-857`, `SnowWaterFightThrow.DetermineHitChance(target)`: base 50,
  + thrower's skill modifier, - target's skill modifier, + 5 per positive trait / buff **of the thrower**, then
  `kModifierPerNegativeTrait` (-5) per negative trait (Clumsy, AbsentMinded, Unlucky, Loser) and
  `kModifierPerNegativeBuff` (-5) per negative buff (Exhausted) **of the target**.
- So an exhausted or clumsy target lowers the thrower's chance; the thrower's own clumsiness does nothing. The
  positive side reads the thrower only, so the negatives were meant for the thrower too.
- Fix: after EA's method, the result is moved by the two modifiers times (thrower's count - target's count): the
  negatives count on the thrower. Equal counts keep EA's number.
- Scope: either Sim.

## 6. `insideoutsidespam`: the inside/outside event repeats under sun protection [verified mechanism; effect inferred]

- `sys/Sims3.Gameplay.Actors/SimUpdate.cs:763-795`, `CalculateSimEnvironmentScore` (every 2 sim-minutes per Sim):
  outside the vampire-in-sun branch, `if (OccultVampire.IsProtectedFromTheSun(sim)) SendEvent(kChangedInsideOutsideStatus)`
  for every Sim, vampire or not, under an umbrella or parasol, in a car, booth or under a shelter. ts3fixes'
  environment replica (`AutOffload.cs:1312`) repeats it.
- The change-only sender is `Sim.RoomChanged` (`Sim.cs:51914`, room 0 to non-0 and back); rabbit holes and the hover
  train send on entry and exit.
- The one code listener, `HealthManager.OnSimInsideOutside` -> `UpdateInsideOutside` (`HealthManager.cs:286-330`), rolls
  `PossiblyTriggerAllergies` each time the Sim is outside: in spring, 0.1 per event for a Sim with allergies (168 h
  cooldown). A Sim under an umbrella rolls 30 times an hour, one who walks out unprotected once.
- Fix: a hook on the listener only (other listeners of the event are untouched). It keeps the Sim's last state
  (`SimInRabbitHolePosture || RoomId != 0`, EA's own test without its pool case) per object id and skips an event that
  finds the same state. A Sim never seen runs EA's listener. Cost per event: one dictionary look-up.
- Self-check: two trips outside with 30 umbrella updates: EA 32 allergy rolls, the fix 2.
- Scope: the Sim. **[inferred]** The pool case (a selectable Sim in an open-air pool counts as outside) is not in the
  state, so a repeat event there is skipped too; EA's room change does not send one there either.

## 7. `vaccinationfill`: a session routes the request twice [verified]

- `sys/.../VaccinationSessionSituation.cs:625-645`, `BringRandomSimsToSession(n)`: `num` = the free places; with Seasons
  `num2 = RouteRandomNPCSimsHere(num, BringRandomSickSimTest)` (Germy NPCs first), then `if (num2 != num)
  RouteRandomNPCSimsHere(num, BringRandomSimTest)`: num more, not `num - num2`. Six places and two sick NPCs send eight.
  The arrivals past the cap are not let in (`OnEnterBroadcaster`, `:96`): they travel for nothing **[inferred]**.
- Fix: EA's method runs; nothing of its body is carried. While it runs, a scoped hook on
  `Lot.RouteRandomNPCSimsHere(int, RouteRandomNPCSimsToLotTest, Callback)` counts the calls for the session's lot: it
  records what the first one routed and asks the second for `num - num2` (`SeasonFix1214Core.VacCall`, `VacSecond`).
  Without Seasons EA makes only one call and nothing is lowered. Calls for other lots and calls outside the session's
  method are EA's. Off: EA's numbers, the case is only counted.
- **Together with `audiencehuman` (docs/7900, pull request 1706), corrected 2 January 2027**: the hook used to know the
  passes by the test delegate (target the session, EA's method name). `audiencehuman` swaps the same method later
  (`ApplyCelebFixes` runs after `ApplySeasonFix1214`), so its `LncLotHook` runs first and hands on a delegate of its own
  around EA's test. The passes were then never found: the session sent too many Sims again and 23182-23184 stayed 0.
  Counting the calls does not depend on the test. `filmextracount` alone does not wrap the test.
- Why counting is safe. Read **[verified in code]**: EA's method has just these two route calls; `RouteRandomNPCSimsHere`
  and `InteractionQueue.InsertInteraction` have no sleep in their own bodies; a refused queue insert calls
  `OnVaccinateeRouteFail`, which asks the session for one more Sim from within the pass. **[inferred, callees not all
  traced]**: nothing else runs in between (the insert also calls the autonomy, event and queue-changed code and may cancel
  entries of lower priority, whose callbacks were not followed). If something does come back through the session's method,
  the count is kept and put back around that inner call; a call for another lot is left alone.
- Fact request R7-VAC of 2026-12-14, answered from the decompiled code on 2 January 2027: (1) not virtual, no sleep in
  its own body (callees not all traced); (2) no longer needed, the test is not looked at; (3) yes. The request was: (1) the exact signature of `Lot.RouteRandomNPCSimsHere`
  (`int (int, Lot.RouteRandomNPCSimsToLotTest, Callback)`), whether it is virtual or overridden (a `RabbitHole` method
  of the same name exists, docs/356) and whether it yields; (2) that `BringRandomSimsToSession` passes delegates bound
  to the session itself (`Target` is the situation, `Method.Name` the test's name), as the scoped hook assumes; (3)
  whether its return value is the number of NPCs routed. Why: if (2) fails the hook never matches and the fix is a
  no-op (`vaccinationfill=0`); if (1) fails the swap refuses (`hooks=10/11`). Neither breaks EA's behaviour.
- Scope: `BringRandomSimTest` takes NPCs only (`!sim.IsNPC` refused); no `hh` switch. The vaccinator may be a player
  doctor; the session then gets the number it asked for.

## 8. Checks

- `node tools/selftest/seasonfix1214/run.ts`: 97 rows (household gate, each rule, EA's code as mutants, the share table).
- Repro `seasonfix1214-check`: switches off, `SeasonFix1214Check status`, all on, `status`, defaults, `status`.
- Forced repros (2026-12-21): `<switch>-force` for kissboothpay, lovetesteroccult, giftodds, giftpileempty, snowdayoff
  (the flag-clear half), snowballhitchance, insideoutsidespam and (2 January 2027) vaccinationfill; queue `tools/harness/queues/force-pr1119-1221.json`.
  Each turns the switch off, forces the case with EA's own method (agent steps `<switch>_force`), then on. The off arm must
  show `verdict: BROKEN` and a would counter, the on arm `verdict: FIXED` and a fixed counter. `SeasonFix1214Check result
  <switch>` writes one line per fix to ts3native.log. Built from code, not yet run in game.
- `vaccinationfill-force` asks a made session for 6 Sims with up to four NPCs made sick, counts the Sims sent and calls them
  back at once. Alone it proves this fix. The clash with `audiencehuman` shows only in a build that also has pull request
  1706: the same repro then runs with both on, and its line says `audiencehuman on`.
  Setup takes only NPCs whom EA's own `BringRandomSimTest` accepts for the chosen lot (not at work, not on screen, not
  there already), at 19:00 when fewer are at work. The line also says how many sick Sims and how many in all EA's tests
  accept: with no sick one, or with 6 or fewer when both numbers are added, the bug cannot show, so a NOBUG explains itself.
- `SeasonFix1214Check status`: per fix, how often it acted this session. Expected `hooks=11/11 errors=0 not-found=none`.

## 9. Still inferred

- The in-game effect of every fix: nothing was run in game.
- That each hook goes in (`hooks=11/11`): the targets resolve at build time, the swap runs in game.
- §3b: what the exception in `GetGift.Cleanup` does to the Sim.
- §4: that the player's "bus on a snow day" was the next-morning stale flag.
- §6: the allergy rate in play (the roll count is the self-check's model).
- §7: that a second route call can pick an NPC the first one already sent (EA's tests do not exclude it); unchanged.

## Run of 2 January 2027, multi-29n: together with the fixes it clashed with

Sunset Valley, off and on.

| A session asks for 6 Sims, build with #1706 and `audiencehuman` on | Off | On |
|---|---|---|
| Sims sent | 8 | 6 |

Four of them were sick. `audiencehuman-force` of #1706 passed in the same game.
