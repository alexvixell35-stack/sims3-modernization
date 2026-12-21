# 2052: eight EA travel and world-transition defects

2026-12-14. Static: decompiled game code. simler90's core has the same code for every hooked method; it only adds
unrelated calls to `ImportTravellingHousehold` (partner and ghost age-up fixes) and to
`SimDescription.MergeTravelInformation` (alma mater, quit careers). Built, not run in game.

Marks: **[verified]** = code read end to end in simler90's core and compared with vanilla; **[inferred]** = follows from
the code, not checked in game.

## Switches

All default on, one switch per fix: `earlydepcap`, `vachomerezone`, `tripbillsmerge`, `midlifetripmerge`,
`lasttriptime`, `tripcostreset`, `dyingtripend`, `portalboarding`.

- **One switch, no `hh` pair:** only the active household travels. Every hooked path acts on that household or its
  Sims only: the counts serve the active household, and the merges serve its returning travellers. The car, van and
  portal actors are selectable Sims, and the trip-over call is the travelling household's. A base switch "never a
  household Sim" would be dead code. Each fix is an EA bug on EA's own path, so it covers the household, as EA intended.
- **No new alarm or scan:** every fix runs inside an EA call (a getter, a merge, an arrival step, Run, the midnight
  vacation update).
- Code: `mods/ts3fixes/src/TravelFix1214.cs`. The midlife field copy is `McTravelMerge` in `Batch582hLogic.cs`, next to
  `midlifewishsave`. Rules: `TravelFix1214Core.cs`. Self-check: `tools/selftest/travelfix1214` (36 rows). Repro:
  `travelfix1214-check`. Status op: `TravelFix1214Check`. Counters 23480-23519 (§10). No save format change.
- 11 swaps. None of the methods is swapped elsewhere in origin/main or in tonight's combo of unmerged branches. A grep of
  `Patch(` found no swap of `Household.MergeTravelData`, `SimDescription.MergeTravelInformation`, the `GameStates`
  getters, the hooked `TravelUtil` members, `VisaManager` or `TimePortal.TravelToFuture`. `UniTravelFlagHook` swaps
  the static `TravelUtil.TriggerTravelToUniversityWorld(List, int)`, a different method from the van's private
  `TriggerTravelToUniversityWorld()`.

## 1. `earlydepcap`: early leavers count nowhere during a trip [verified]

- `GameStates.NumHouseholdMembersNotInWorldCountingPregnant` and `GetNumHouseholdMembersSimsAndPetsNotInWorldCountingPregnant`
  add up the Sims left at home and the ids in `mEarlyDepartureIds`. Only `ReturnFromVacationWorld` writes those ids,
  when the trip ends.
- During the trip the early leavers are in `mEarlyDepartures` (`List<Sim>`) and out of the household. This covers
  World Adventures "Return Home" (`PerformEarlyDepartureToHomeWorld`) and University drop-outs
  (`HandleEarlySingleDeparture` via `GameStates.AddEarlyDepartureSim`). They count nowhere.
- Readers: `Household.NumActorMembersCountingPregnancy` and `GetNumberOfSimsAndPets`. These feed the cap of 8 (phone
  adoption, Philosopher's Stone, alien and pet pregnancy, `Pregnancy` birth count, `CanAddSpeciesToHousehold`).
- Effect: a household of 8 with one early leaver can add a 9th Sim on the trip.
- Fix: both getters add each early leaver who is out of the active household, by EA's own id rule (1, plus 1 more when
  pregnant). Humans count as Sims and others as pets. A leaver still in the household counts 0: the last Sim stays in
  the household until the return.
- **[inferred]** The household's own Sim cap is EA's intent here (the count exists to hold it). This changes balance
  against the player.

## 2. `vachomerezone`: a rezoned vacation home is refunded on every trip [verified code; trigger needs a rezone]

- `TravelUtil.ProcessDeedsAndMoveInHousehold` (arrival) refunds `StoredValue` for each vacation home whose lot is no
  longer `kEP1_PlayerOwnable` and shows "LotRezoned". It removes the deed only from the list
  `RealEstateManager.GetAllVacationHomesInWorld` returns, which is a new list.
- `RealEstateManager.OnLotUpdateType` / `OnLotBulldozed` sell Venue, Resort and PrivateLot properties, never VacationHome.
- The deed stays in `mAllProperties`, the manager carried home through `sTravelData.mRealEstateManager`. Every later
  trip refunds it again. The home bill keeps adding its value (`Mailbox.CreateRegularBillForHousehold`, simler's
  `BillsValueOfAllVacationHomes`).
- Fix: before EA's method the deeds that match EA's test are listed. After EA's method returns, each is removed with
  `RealEstateManager.RemoveFromProperties` (EA's own call: property-sold event, holiday lights off, dispose). If EA's
  method throws, nothing is removed.
- A deed with `StoredValue` 0 is removed too (EA drops it from the home-lot choice as well).
- **[inferred]** How often rezones happen: they need Edit Town or a world update. Removing the deed changes save data.
  This is the state EA's refund implies.

## 3. `tripbillsmerge`: trip bills are lost on the return [verified]

- `Household.MergeTravelData` copies funds, name, money saved, coins and the real-estate manager, but not
  `mUnpaidBills`. Export and import do carry it, so the travel copy starts from the home value.
- In travel worlds `Mailbox.CreateRegularBillForHousehold` returns early, so trip charges pile up on the travel copy:
  `Restaurant.ChargeBill` (not in the future world), the bar tab, and the Eiffel Tower (France).
- Effect: the notice says the charge goes on the bills; it never arrives. Bills paid on a trip would come back too.
- Fix: after EA's merge the home household takes the travel copy's `UnpaidBills` (EA's setter, never below 0). The home
  world does not run during a trip, so the travel value is the complete one.
- This changes balance against the player (EA's intent, per the notice text).

## 4. `midlifetripmerge`: midlife crisis records of a trip are lost [verified]

- `SimDescription.MergeTravelInformation(SimDescription)` never touches `MidlifeCrisisManager`. Import reads it
  (`SimDescription.ImportContent`, a child stream).
- On the return the home copy keeps its pre-trip manager and the imported one is disposed.
- On a repeat visit (`ImportTravellingHousehold` StartVacation, `PreviousTravelerHousehold`) the destination's stale copy
  from the last trip keeps its manager.
- Effect: records of the trip are lost: marriage, kids and their age, a move, break-ups, divorces, family deaths
  (`SuccessfulEnding` picks a lower tier), and wishes fulfilled (`MidlifeCrisisPromiseCompleted`).
- Fix: after EA's merge the imported manager's 8 exported fields are copied into the home copy. The wish count and
  update date are copied too when the imported date is set. A crisis start sets both, so a zero date means the stream
  did not carry them (`midlifewishsave` off at either end) or there never was a crisis; the home values then stay. A
  home copy without a manager gets one (EA's constructor, no initial state).
- `midlifewishsave` (docs/582 B8b §1, default off) carries the two extra fields through export / import. Its comment
  said "comes back with 0 wishes". That was wrong: the destination copy starts with 0, and the home copy keeps its
  pre-trip count. The comment is corrected in `Batch582hLogic.cs`. With both switches on, the whole manager comes home.
- **[inferred]** With `midlifewishsave` off (its default), a repeat visit keeps the stale copy's wish count (EA's
  behaviour, not made worse).

## 5. `lasttriptime`: the last-trip day is never set [verified code; wish effect inferred]

- `VisaManager.UpdateDaysSpentInWorld`: China, Egypt and France each `break` before `default:`. Only `default:` sets
  `mLastTimeOnVacation`. Its callers (`Household.OneDayPassedVacationUpdates`, `UpdateRomancesAndVisaManager`) run only in
  those three worlds, so it is never set.
- `MergeVisaData` drops the field as well. Its caller is `SimDescription.MergeTravelInformation`; docs/607 §4 said it
  had none, and that line is corrected.
- Readers: `NDaysSinceLastTripCheckFunction` (dreams and promises, and the challenge copy) throws the node away while
  the value is 0. The trip planner's `numDaysSinceLastInDestWorld` only feeds `SpecialStoryProgression`, which acts at
  University only (no effect).
- Fix: after EA's merge on a World Adventures return (`GameStates.ReturningFromWorld == Vacation`), the field is set to
  the home day (`SimClock.ElapsedCalendarDays()`). EA does the same for University
  (`AcademicDegreeManager.LastTimeAtUniversity`) in the same loop.
- **[inferred]** That an EP1 wish ("$n days since last trip", primitive 764284530) uses the node. Not traced in the DnP
  data.

## 6. `tripcostreset`: a reset before boarding keeps the trip cost or tuition [verified code; trigger inferred]

- `TravelUtil.SitInCarToTriggerTravel.Run` takes `TravelCost` when funds allow, then routes to the lot.
- `SitInMovingVanToTriggerTravelToUniversity.Run` always takes the tuition, then gathers and routes.
- Each Run then calls its trigger (`TriggerTravelToVacationWorld` / private `TriggerTravelToUniversityWorld`), which
  travels or, on a failed boarding, refunds. A reset while routing (a `ResetException`) ends Run before the trigger:
  no trip and no refund. `Cleanup` refunds nothing.
- Triggers: a Sim reset by the player, by EA, or by a route watchdog (ts3fixes' "route plans failing" rule).
- Fix: Run's hook lists the instance when EA's Run takes the cost (the car: funds >= cost, the same test EA makes
  synchronously before charging; the van: always). The trigger's hook takes it off the list: from there EA travels or
  refunds. If Run ends by an exception while still listed, `Actor.ModifyFunds(cost)` refunds, as EA's failed boarding
  does (no notice).
- This includes the University tuition lead parked in docs/573 ("needs a design: refund in Cleanup when travel never
  started"). The same flag-and-refund pattern covers it without a body swap.
- **[inferred]** Saving is refused while `PlayerMadeTravelRequest` is set (docs/573 §8), so no saved task frame sits in
  the hook. A Run hook wraps EA's yielding Run as other Run hooks here do.

## 7. `dyingtripend`: a dying Sim on the trip-over night [verified, rare]

- `Household.OneDayPassedVacationUpdates`, day > trip length: for each household Sim
  `UpdateDaysSpentInWorld(world, CurrentDayOfTrip - 1)`, noting any dying Sim. Then `ShowTripOverDialog` runs anyway, and
  the return is skipped while someone is dying.
- The next midnight repeats it with a day count one higher, added on top. A 3-day trip that ends a night late counts
  3 + 4 = 7 days.
- Fix: on that night (day > length, not travelling, a household Sim dying) EA's method is skipped: no days and no
  dialog. EA's own next midnight call ends the trip and adds the days once (4 in the example: the real stay). No alarm
  is added. A retry one sim-hour later would end the trip sooner, but it needs an alarm, and EA already retries at the
  next midnight.
- **[inferred]** A Sim stuck "dying" forever keeps the trip going, as in EA, now without the nightly dialog. The phone's
  "Return Home" still works.

## 8. `portalboarding`: the time portal skips the travelling Sim's boarding check [verified, low]

- `TimePortal.TravelToFuture` calls `TravelUtil.FinalBoardingCall(Actor.Household, Followers, FutureWorld, false)`.
  Solo Travel passes an empty list, so the check always passes. The car and the van add the actor to the list.
- `CheckForReasonsToFailTravel` checks things that can change between queueing and boarding: visible pregnancy, male
  pregnancy, Vampire Bite, dying, Ensorcelled, a blocking transform buff, boarding school, Passport.
- Fix: before EA's method the actor alone goes through `FinalBoardingCall`. On a fail, EA's own failure branch runs
  ("CantTravelFutureTNS", return false). Travel then plays "Spit Out" and TravelWith cancels its followers, as EA does.
- **[inferred]** Low reach: the interaction's test already refuses most of these at queue time.

## 9. Pre-mortem

- A hook refused at load (inlining, a renamed member): `TravelFix1214Check` shows `hooks=N/11` and `missed=` with
  Patch's reason. EA then runs unchanged for that method.
- `earlydepcap` counting a leaver twice: only while the leaver is in the household too, and the rule counts 0 then.
  The ids list and the Sim list never hold the same trip at once (the return nulls the list).
- `tripcostreset` refunding a trip that happened: the trigger hook takes the Run off the list before EA's trigger
  body runs, so anything after boarding counts as triggered.
- `vachomerezone` removing a live deed: only deeds matching EA's own refund test, and only after EA's method returned.
- NRaas Traveler replaces `MergeTravelInformation` with its own copy. With it installed, sections 4 and 5 may never run
  (nothing breaks).

## 10. Checks

- `node tools/selftest/travelfix1214/run.ts`: 36 rows, with EA's behaviour as mutants (cap of 9, three refunds, lost
  bills, node always thrown away, cost kept after a reset, 7 days for a 4-day stay, actor never checked).
- Repro `travelfix1214-check`: switches off, `TravelFix1214Check status`, switches on, `status`. Expected:
  `hooks=11/11 missed=none errors=0 not-found=none`; switches `00000000` then `11111111`.
- `node tools/harness/fix-repro-check.ts` and `node tools/static/check-live-map.ts --check`: pass.


### Forced repros and counters (2026-12-21)

- Counters, fix i in the order of the switch table (0 earlydepcap .. 7 portalboarding): 23480+i would (the bug case
  seen with the runtime switch off; EA's result kept), 23488+i fixed, 23496+i errors; 23504-23519 spare. The counter
  dump names them `<sw>_would`, `<sw>_fixed`, `<sw>_errors`. `TravelFix1214Check result [<sw>]` writes one line per fix,
  `<sw> result (switch on|off): would ..., fixed ..., errors ...`, to ts3native.log.
- Forced repros `earlydepcap-force`, `vachomerezone-force`, `tripbillsmerge-force`, queue
  `tools/harness/queues/force-pr1127-1221.json` (one job each). Agent steps in `ForceTravel1214Handlers.cs` run EA's own
  method once on throw-away state: the not-in-world getters with one NPC early leaver, the arrival deed step on a
  temporary household with a rezoned vacation home, `MergeTravelData` on two temporary households. Off must show
  BROKEN and `would` up, on FIXED and `fixed` up, errors 0. Built from code, not yet run in game.
- No forced case for the other five; only `travelfix1214-check` arms them, and their counters show in normal play.
  `midlifetripmerge` and `lasttriptime` hook `SimDescription.MergeTravelInformation`, which rewrites a Sim's traits,
  skills and outfits and only runs on a travel return (lasttriptime also needs `GameStates.ReturningFromWorld`).
  `tripcostreset` needs a reset inside the car or van `Run` after the cost is taken: a real trip start. `dyingtripend`
  needs a trip-over night on vacation with a dying Sim. `portalboarding`'s off arm would really travel to the future.

## 11. Still inferred

- The in-game effect of all eight fixes: nothing was run in game, and no step of the repro travels.
- That each hook goes in (`hooks=11/11`): the targets resolve at build time (refs-resolve-check 0), but the swap
  itself runs in game.
- Sections 2, 5, 6 and 8 as marked.
