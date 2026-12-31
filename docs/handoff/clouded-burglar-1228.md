# Handoff: clouded other Sims, package P4 (burglar, police for him, repo man), 2026-12-28

Design: `clouded-events-design-1228.md` section 3 (branch `docs/clouded-events-design-1228`). Base `9f2184928`.
`S:` = line in the 1.69 IL of Sims3GameplaySystems.

## Gates

State: **steps 1 to 3 built** (`OsVisitCore.cs`, `CloudedOtherSimsVisitors.cs`, switch `kCloudedOsVisitors`, default on). Step 3 is not
compiled or tested yet. Steps 4 to 7 open; see "Built". Where a gate and "Answers to the open points" differ, the answers are right;
where the answers or "Build list" differ from "Built" (no nudges on a household or unknown visit), "Built" is right.
Marks: [read] = read in the 1.69 IL by this lane; [open] = not read, do not build on it.

1. **Where the burglar spawns** [read]
   - Normal path: `Burglar.CheckForBurglarSpawn` (S:2558288) lets a null selected Sim or null household through, but the alarm it
     sets runs `BurglarSpawnHelper.SpawnBurglar` (S:2557735), which checks again `lot.EffectiveHousehold == ActiveHousehold`,
     not the world lot, and all Sims asleep or gone. So this path is for the active household only, at the moment of the request.
   - The test is `EffectiveHousehold`, not `LotHome`. The scope test of this package must use the same one.
   - Second path **without any household test**: `PetGuardSitutation.GuardTheHouse.GuardTheHouseLoop` (S:645909) rolls a chance and calls
     `mLotToGuard.SpawnBurglar()`; `Lot.SpawnBurglar` (S:1711367) and `Burglar.MakeServiceRequest` do not test the household.
     [open] who can run GuardTheHouse, and on whose lot. Until read, do not call the settle path rare.
   - Also possible in both: the player switches family between the request and the arrival, or during the visit.
2. **Repo man** [read]: `Household.SetRepomanRevisitTrigger` (S:12846) tests `IsActive`; `TriggerRepoman` (S:12883) tests nothing
   and requests him for `mLotHome` when its alarm runs, so a switch in between sends him to a non-active household.
   Candidates need an active owner household (S:1759719), so there he takes nothing. [open] the first request (not the revisit).
3. **`RescheduleRepossession.Init` with a non-active household** (S:1758946) [read]: no message and no revisit alarm, only
   `SetToLeave()`. The debt stays. The design text "EA's revisit trigger" is true for the active household only.
4. **Fight** `SocialCallback.DecideWinnerOfFightGeneral` (S:1888330) [read, operands not]:
   - Bonehilda wins. Then three one-sided tests decide outright: trait `0xb82d0015b9294440` (the side that has it loses or wins:
     read the operands), `Athletic.IsBodyBuilder`, and a third pair of flags built from skill 32 (first flag pair: read the operands).
   - Else `RandomChance01(base + athletic + traits + police + martial)`: base 0.5; athletic = (level actor - level target, each at least 0)
     x `Conversation.AthleticSkillFightModifier`; `TraitSimFightModifier` added for the actor and subtracted for the target when one of
     traits `0xb82d0015b92941c0`, `0xb82d0015b92942a0`, `0x04c800171bd46ac0` or buff `0x8bfc001dad2c6ff0` is there;
     `Police.PoliceFightModifier`; `Conversation.kMartialArtsSkillFightModifier`.
   - **The design is wrong that it can just be called.** It writes `SocialInteractionA.ActorWinsFight`, creates a reaction broadcaster
     and calls `PetStartleBehavior.CheckForStartle`; it needs a live SocialInteractionA. The settle needs our own formula over EA's tunables.
   - After a lost fight the officer tries again up to `Police.kMaxNumFightFailures` (`FightBurglar.OnFightFailed`, S:1162587), then calls
     `SetToLeave()` on the burglar's situation. One roll is not EA's result; the settle must repeat it.
5. **Alarm** [read]: `ReactToAlarm.FreakOutFinished` (S:700793) goes to **`LeaveSuccessful`**, not `LeaveUnsuccessful` as the design says.
   With no police he keeps what he has. No further stealing happens after the alarm: step 3 of design 3.3 must not run on that path.
6. **Goods** [read]: `Steal.Run` takes an object as `UnParent`, `RemoveFromWorld`, `ItemStolenCallback(EffectiveHousehold)`, add to
   `StolenObjects`, add its value to `CurrentValue`. `LeaveSuccessful.DealWithStolenGoods` (S:701935) needs `EffectiveHousehold`: it puts
   each object on `ComeAndSeeOutOfWorldObjects` and pays the burglar its value. It is called from two places: `BurglarLeft`
   (listener, S:701766) and `FadeDone` (S:701888, only when the listener has not run). At most once therefore also means:
   remove EA's listener, or prove that the list is empty after the first call [open: how the list is emptied].
7. **1.67 against 1.69** [counted]: 252 methods whose name matches burglar, repo man, fight and lot-owner terms: 246 same text; the 6 that
   differ are two classes both named `FreakOut`, listed in another order (pairing by name, not a difference proven or excluded).
   [open] the nested states whose names do not match (`Stealing`, `Leave*`, `WaitToBeFought`, `RepoWithRegularRouting`, `RepoTeleport`).
   A whole-class comparison was started and timed out; it gave no result.

## Answers to the open points (second read, 2026-12-28)

Marks: [verified] = read in the 1.69 IL at the line given; [inferred] = follows from it, not read; [open] = not read.
"Unit" = EA's alarm unit as passed (1 = sim-minutes, 2 = sim-hours [inferred]).

### Corrections to the gates above
- Gate 4: `kMartialArtsSkillFightModifier` is loaded and dropped; it is **not** part of the chance (S:1888330-1888616) [verified].
- Gate 4: `kMaxNumFightFailures` is **not** a retry after a lost fight. `OnFightFailed` is the callback for a fight that could not run
  (third callback, S:1162550-1162587) [verified]. A lost fight ends the matter at once (answer 4).
- Hang list: `StealFailed` **always** schedules the next step. The mask `0xa30` only skips adding the object to `IgnoreObjects`
  (S:700384-700399) [verified].
- Gate 6: `LeaveSuccessful.DealWithStolenGoods` never empties the list (S:701935-702012) [verified].

### 1. Can a visit hang on the player's own unseen lot?
Mostly no. A few cases are left where nothing in the code read moves him on; each has a small nudge.

| Place | Does EA rescue him? | Nudge |
|---|---|---|
| `Stealing.Init`, fire (S:700106-700333) | Yes on the normal end: the last step of `ReactToFire` calls `SetToLeave()` for a burglar (S:2385079) and `RescheduleRepossessionThenLeave()` for the repo man (S:2385067) [verified]. No, when that interaction is not queued (`PushReactToFire`, S:1808414, drops the result of `Add`) or is removed before its end [inferred] | A |
| `Stealing.Init`, `EffectiveHousehold` null | No next step [verified]. Cannot be the player's lot: our scope test is `EffectiveHousehold` = active household | none; hold |
| `StealFailed` with mask `0xa30` | Not a hang: next step after 1 unit. The same object can be tried again without a limit while he keeps being interrupted [verified] | none |
| Steal interaction dropped without either callback (reset, queue cleared) | `Stealing` has no alarm of its own at that point [verified]; whether a reset calls back is [open] (`Situation.OnReset`, S:383969) | A |
| `WaitToBeApprehended` (S:701221), `WaitByCar` (S:701401) | No time limit and no alarm [verified]. The first is entered only after the burglar lost a fight while an officer is assigned to the active home and not leaving; on the active home lot the officer goes to his arrest state in the same call, elsewhere the burglar goes to `LeaveUnsuccessful` in the same call (S:1888930-1888975) [verified]. If the officer then disappears, nothing moves the burglar [inferred]; the arrest states' own failures are [open] | B |
| `Leave.OnRouteFail` / `DoLeave` (S:701838, S:702014, S:702073) | Yes. `DoLeave` sets the same leave state again. This repeats every 3 units only while he was interrupted (`0xa30`) and is still on the lot; every other failure fades him out and exits [verified]. A running fight delays it | none |
| Repo man, routing states | Yes. Route fails, next state after 1 unit; then teleport; a failed teleport puts the object on `FailedRepossessions` and goes to the next one (S:1758171-1758763) [verified]. A reset in the first state has its own alarm of 5 units (S:1758102) [verified]; a reset in the other two is [open] (S:1759222) | C |
| Repo man, `Leave.Init` (S:1758791) | With a mailbox yes: both route callbacks lead to the drive-off, both of its callbacks exit [verified]. **Without a mailbox on the lot nothing is started** [verified] | D |

Nudges, only when the child state is unchanged for `kCloudedOtherSimsServiceLimitMin`, his queue is empty, and
`IsBurglarBeingFought()` is false:
- **A** (child is `Stealing`): call EA's private `Stealing.LeaveOrStealMore()` (S:700491). It is the step EA's own alarm would run:
  next object, or `LeaveSuccessful`. If the fire still burns, `Init` pushes the fire reaction again and that ends in `SetToLeave()`.
- **B** (child is `WaitToBeApprehended` or `WaitByCar`): only if `Police.Instance` has no Sim assigned to the active home (EA's own test in
  `WaitToBeFought.DoLotCheck`, S:701327): call `SetToLeave()`. `HasBeenDefeated` is already set (S:1888906), so this gives
  `LeaveUnsuccessful` and the goods go back; if the police already gave them back, the list is empty.
- **C** (child is one of the three repo states): set a new `RepoWithRegularRouting(parent)`, EA's own next step (S:1758723).
- **D** (child is the repo `Leave`, no mailbox): `Exit()` on that child, as `Leave.OnRoute` does (S:1758874). It is not read what the
  body does without the car: check in the game.

None of them takes, returns or decides anything itself. Without them the lot can stay loaded for good in these cases; with them the
wait is bounded, apart from the [open] arrest states.

### 2. How often is the settle path used?
- `GuardTheHouse` is a solo interaction added to pets (S:273450; cats and dogs [inferred] from the neighbours). Its `Test` asks only: not
  asleep, has a home lot, lot without virtual residential slots, and one trait is refused when autonomous (S:645185-645231). It does **not** ask
  for the active household. The lot guarded is the pet's own `LotHome` (S:645452-645458), and the loop rolls `kChanceToSpawnBurglar`
  every `kTimeDelayBetweenTryingToSpawnBurglar` (S:645878-645912) [all verified].
- So a pet of **any** household can call a burglar to its own home while it has a body and guards [inferred from the above]. The settle path is
  real for the burglar without a family switch. How often depends on tuning and autonomy [open: values not read].
- Off the active home there is normally no police result: both the officer check and the end of the fight look at officers assigned to the
  **active household's** home (S:701327, S:1888942-1888950) [verified].
- Repo man: the first request is in the bill code and needs the bill's household to be active, with a home lot (S:2583088-2583125)
  [verified]. His settle path is therefore only for a family switch (request, revisit alarm or visit). `set_DelinquentFunds` has one more
  caller, S:1206312 [open].

### 3. Goods: at most once, nothing half taken
- `ReturnStolenGoods` (S:703004): `TryToAdd` for each object to the family inventory, the answer is **ignored**, then `Clear()` [verified].
  A refused object is lost. A null household throws.
- `LeaveSuccessful.DealWithStolenGoods`: per object, make the come-and-see object, pay the burglar, then touch the household's list. A null
  household throws after the first payment. The list stays full [verified].
- EA's "once" rests only on the listener: `BurglarLeft` sets it to null first (S:701766), `FadeDone` acts only when it is set and not
  completed (S:701888) [verified].
- `EndService()` and `CleanUp()` do not touch the goods (S:702896, S:702915) [verified]: an exit with a full list loses them.
- Rule for our settle: test household and state first. Take one object at a time: hand it over, and only then remove it from
  `StolenObjects`. A refused object stays in the list and the answer is hold; the next pass goes on with the rest. Exit only with an empty
  list. An empty list makes every later EA call harmless, so EA's listener needs no special care. Do not call EA's two goods methods.

### 4. The fight, in steps
Actor = officer, target = burglar (S:1162550-1162587). First match decides (S:1888330-1888600) [verified]:
1. Actor is Bonehilda: actor wins. Target is Bonehilda: target wins.
2. Skill 32 (martial arts) above 0 on exactly one side: that side **wins**.
3. Trait `0xb82d0015b9294440` on exactly one side: that side **loses**.
4. `Athletic.IsBodyBuilder()` on exactly one side (no skill = false): that side **wins**.
5. Else the actor wins with `RandomUtil.RandomChance01(p)`, where p is the sum of:
   - 0.5 (the other base value is for tomb mummies only);
   - (max(0, athletic actor) - max(0, athletic target)) x `Conversation.AthleticSkillFightModifier` (skill 2);
   - plus `Conversation.TraitSimFightModifier` if the actor has any of the traits `0xb82d0015b92941c0`, `0xb82d0015b92942a0`,
     `0x04c800171bd46ac0` or the buff `0x8bfc001dad2c6ff0` (once, not per trait);
   - minus the same value if the target has any of them;
   - plus `Police.PoliceFightModifier` if the **actor** has trait `0x70a9011c931363d0`.

   No clamp in this method; pass p as it is.

After the fight (S:1888880-1888989) [verified]: actor wins = `HasBeenDefeated`, then arrest on the active home, `LeaveUnsuccessful` elsewhere.
Actor loses = the officer gets `StopTrying`, the burglar `SetToLeave()`, which is `LeaveSuccessful`: he keeps what he has and **steals nothing
more**. So one roll is EA's result, and design 3.3 step 2 "go on with 3" is wrong. When the fight cannot run, EA tries again after 1 unit until
the counter passes `kMaxNumFightFailures`, then also `SetToLeave()` (S:1162587-1162665); a settle with two bodies does not need that.

### 5. 1.67 against 1.69
`BurglarSituation`, `PoliceSituation`, `RepomanSituation` with all nested classes, 62 classes, 10356 lines, compared without comments: 60 have the
same text, the other two (the outer burglar and repo classes) have the same lines in another order. As sorted lines all 62 are equal [verified].
One code path for both versions. Line numbers differ. Not compared: the fight code and `ReactToFire` (outside these classes).

### 6. What `Exit()` does (third read, 2026-12-28)
- `Situation.Exit` (S:383638-383690) **always ends the whole tree**, also when it is called on a child: it starts at the deepest child, marks
  every level as exited, then goes up and runs `CleanUp()` and `Dispose()` on each level. The `OnExit` callback runs only for the root, before
  the root's `CleanUp()` [verified]. So "exit the child" in nudge D is the same as "exit the visit".
- Base `CleanUp` (S:383790): unlinks parent and child, removes the situation's checks, its own social interactions and all alarms owned by
  the situation. It does **not** cancel what is in the Sim's queue [verified].
- Root `OnExit` = `Service.OnAssignmentFinished` (hooked at S:403945; body S:404006-404164): removes the Sim from the service's assigned lists,
  so EA's "officer assigned to the active home" test is false from then on, and queues `DestroyMyself` on a body whose household is the
  NPC household [verified].
- `ServiceSituation.CleanUp` (S:395500-395619) [verified]: clears the worker's special flags, role and service. With `mDestroyWorkerOnExit`
  (true by default, S:394876-394913) and a worker of the service household: no virtual home = unparent, fade out and destroy; with a virtual home =
  `MakeSimGoHome`. With `mDestroyCarOnExit` (also true) his service car is destroyed. A null `Worker` throws here.
- `EndService()` of both visitors sets `mDestroyWorkerOnExit` to false first (S:702896, S:1759174): **the body stays in the world** without a service
  [verified]. Do not use it for a settle; use `Exit()`.
- Burglar `CleanUp` (S:702915) also disarms the lot's burglar alarms and removes his motive and broadcaster. `Stealing` and `Leave` remove their own
  alarms and the left-lot listener (S:700335, S:701519), so after `Exit()` EA cannot pay out a second time [verified]. The police side: answer 7.
- **Our settle may call `Exit()` on the burglar's root**, under these conditions: `Worker` not null, `StolenObjects` empty (nothing in this
  chain reads the goods, so a full list is lost), no fight or steal interaction running, and called from our own pass, not from inside a
  situation callback. A second call is not guarded by EA: test `SituationExited` first.
- `ServiceSituation.OnParticipantDeleted` (S:395404) is `Exit()` when the worker is deleted: if his body is destroyed by anything else before
  the settle, the goods are lost [verified for the call; the loss is inferred].

### 7. Police arrest states (third read, 2026-12-28)
Not read: `GoToPoliceCar.Run`, `DriveAwayInServiceCar` and the teen states (vehicles lane).

| Officer's state | Waits on | Way out |
|---|---|---|
| `LookForBurglar` (S:1162920) | search interaction, both callbacks | burglar found = `AssessBurglarSituation`, else `ExpressDisappointment` [verified] |
| `FightBurglar` (S:1162431) | "Fight!" social | puts the burglar in `WaitToBeFought` first; a failed fight is tried again up to the limit [verified] |
| `ArrestBurglar` (S:1163045) | arrest social | success: burglar to `WaitByCar`, officer to `GoToCar`. Failure: again after 1 unit in a **new** state object, so the counter starts at 0 and EA's limit of 3 never applies: repeats without end while the social keeps failing [verified] |
| `GoToCar` (S:1163394) | one alarm (`FollowDelay`), then two routes; both callbacks go on | `SurveyHouse` [verified] |
| `SurveyHouse` (S:1163562) | search, both callbacks go on | `TalkToSim`, or `DontSetTheBurglarFree` when a Sim released him [verified] |
| `TalkToSim` (S:1163681) | social with the nearest household adult; nobody there = goes on at once | **returns the goods** and pays the reward (S:1163741), then `HangAroundBeforeLeaving` [verified] |
| `HangAroundBeforeLeaving` (S:1164394) | one alarm in hours, longer after a social | `Leave` with the burglar [verified] |
| `Leave` (S:1164543) | walk to car, burglar gets in, drive off; both callbacks go on | `Exit()` on the burglar, then on himself (S:1164743) [verified] |

- No state has a time limit. All of them stop for good when their forced interaction disappears without a callback: `PoliceSituation` and
  `BurglarSituation` have no `OnReset` [verified]; that a reset or a cleared queue drops the callback is [inferred].
- **Officer gone:** his body deleted = `Exit()` on his situation (S:395404), which takes him off the assigned list (answer 6). The burglar in
  `WaitByCar` or `WaitToBeApprehended` is not told [verified]; `WaitToBeFought` has its own check every 0.5 h (S:701327).
- **Burglar gone first:** the officer's `Leave.OnRoute` calls `Exit()` on the burglar's situation without a null test (S:1164743). With no such
  situation it throws before the officer's own `Exit()`, so the officer stays [verified in the code; the effect is inferred].
  **Order for every settle: goods, police `Exit()`, burglar `Exit()`. Never the burglar first.**
- `Leave` does not return goods. An officer who reaches `Leave` without `TalkToSim` (for example through `SetToLeave()`, S:1166546) loses them
  when the burglar exits [verified for the calls; the loss is inferred].
- `CheckForBurglar` (S:1166863) lets any officer on the lot take over the burglar, also one called for curfew. The settle may exit an officer only
  when `mBurglar` is this burglar, `IsCurfewSituation` is false and `Teens` is empty; else hold.

**Nudge B is safe** as written (no officer assigned to the active home): nobody else holds the burglar, `SetToLeave()` tests
`HasBeenDefeated` (S:702690-702723) and gives `LeaveUnsuccessful`, which returns the goods (S:702069) [verified]. For a burglar who was
not defeated the same call gives `LeaveSuccessful`, so B must also test `HasBeenDefeated`, else hold.
It is **not enough**: with an officer present but stuck, B never fires. New nudge:
- **E** (an officer has this burglar as `mBurglar`, his child state is unchanged for the limit, his queue is empty, no fight):
  - `FightBurglar`, `LookForBurglar`, `ArrestBurglar`: call EA's `AssessBurglarSituation(burglar)` (S:1166902). It picks arrest or fight from the
    burglar's state, and exits the officer when the burglar has no situation. Only when the burglar is **not** in `WaitByCar`.
  - `GoToCar`, `SurveyHouse`, `TalkToSim` with the burglar in `WaitByCar`: set a new `TalkToSim(police)`, EA's own later step. Goods and reward are
    given once, because the next state follows in the same call. The old state's callbacks are cleared by its `CleanUp` (S:383996) [verified].
  - `HangAroundBeforeLeaving`: no nudge, its alarm ends it. `Leave`: car part, vehicles lane; no nudge from us.
  - That E ends the visit in the game is [inferred]: test it.

**Nudge D is safe**: `Exit()` on the repo `Leave` ends the whole repo visit, removes the body and his car by answer 6, and touches no police state.

### 8. Resets
- `SituationComponent.OnReset` (S:2705250) calls `OnReset` on every situation the Sim is in. The base method is empty (S:383963) [verified].
- Burglar and police: no override, so a reset starts nothing. Nudges A, B and E are the only bound after a reset.
- Repo man: `RepomanSituation.OnReset` (S:1759205) passes the call to its child. Only `RepoWithRegularRouting` acts on it (alarm of 5 units,
  S:1758102). `RepoWhileRoutingThrough`, `RepoTeleport` and `Leave` have no override [verified], so a reset there starts nothing:
  nudge C is needed for the first two.
- **New case C2**: a reset in the repo man's `Leave` **with** a mailbox also leaves him standing [inferred]. Nudge D then applies as well: child is the
  repo `Leave`, unchanged for the limit, queue empty, whether there is a mailbox or not.
- `RepoWhileRoutingThrough.CleanUp` clears `Repoman.NeedsSpecialRouting` (S:1758576), so setting the next state by nudge C leaves no flag behind [verified].
- `RepomanSituation.PostLoad` (S:1759224) only makes the reaction broadcaster again [verified].

## Build list
Rule: on the player's own lot nothing is faked, taken or settled by us; only nudges A-E (B, D and E as corrected in answers 7 and 8).

| Step | Can a builder start? |
|---|---|
| 1 pure core | **Yes, now.** Include nudge E, B's `HasBeenDefeated` test, D with or without a mailbox, and the exit order |
| 2 ask and handles | **Yes**, after 1 |
| 3 watch and nudges | **Yes**, after 2. All five nudges are specified; A does not depend on the open `ReactToFire` read |
| 4 burglar settle | **Yes**, after 3. `Exit()` is settled: goods, police, burglar (answers 6 and 7) |
| 5 repo settle | **Yes**, after 2 |
| 6 shared service file | **Join only**: package C's file |
| 7 queue | The file can be written after 5; running it waits for the join and a free machine |

1. `OsVisitCore.cs` (new, no game types). `OsVisitPlan(...)` returns live, nudge A-E, settle steps or hold. Scope first: `EffectiveHousehold`
   active or unknown = live, never settle. `OsFightChance(...)` = answer 4. Test: every row of the tables above; mutations: scope
   flipped, exit before goods, trait side swapped, body builder side swapped, martial arts added to p, a second roll, a refused object dropped.
2. `CloudedOtherSimsVisitors.cs` (new), switch `kCloudedOsVisitors` / `cloudedosvisitors`. Ask: read-only, logs
   `other-sims: <type> act=live why=household lot`. Resolve all reflection handles once; one missing = hold.
3. Same file, watch: remember child state and time per visitor (memory only, not in the save); on the limit run the nudge once per limit and log
   `act=nudge why=<A-E>`. Test: child changed, fight running, queue not empty, officer present each give no nudge.
4. Same file, burglar settle (lot household set and not active, not being fought, no steal interaction running), in this order:
   already in a leave state: finish that result, no new roll. Else occult or pet roll (design 3.3 step 1). Else alarm reaction running: he
   keeps what he has, no more theft. Else an officer with a body on this lot: one roll, burglar wins = keeps, loses = returns. Else theft goes on
   to EA's end (design 3.3 step 3), then keeps. Then the goods by answer 3, police `Exit` (only under the conditions of answer 7, else hold), burglar `Exit`.
   "Keeps" repeats per object: `CreateComeAndSeeObject(type 2)`, `Worker.ModifyFunds(value)`, `ComeAndSeeOutOfWorldObjects.Add`; at the end event
   `0x91` for each household Sim (S:701935-702012). Test: exception or refusal at object n leaves objects n and later in the list, none twice.
5. Same file, repo settle: `RescheduleRepossessionThenLeave()`; for a non-active household it only leaves and the debt stays (gate 3).
   Without a mailbox: nudge D.
6. `CloudedOtherSimsService.cs`: `OsServiceAsk` and `OsServiceLeave` hand burglar, repo man and police for a burglar to this package first.
7. Queue `othersims-visitors-1228`: design 3.5 (a)-(f), plus (g) fire during the burglary, (h) repo man on a lot without a mailbox,
   (i) burglar on another household's lot (pet call) settled.

## Built (steps 1 to 3)
**Decision (step 3): a household, unknown-scope or household-Sim visit is never touched.** Unknown scope counts as household, design 3.2
says "nothing is forced", and nudges A, B and E run EA steps that steal more or give goods back. So nudges A, B, C and E of the build
list are gone, not only A. The earlier choice (hold `Stealing` only, nudge the other unknown states) was wrong.
By EA's states, a no-household lot also had no safe nudge B: `ReturnStolenGoods` throws on a null household (answer 3).
Cost: a visit stuck in EA on such a lot (answer 1, table) keeps the lot loaded; it is logged, not fixed.

What step 3 does, inside `OsVisitorAsk` (burglar and repo man; police are carried by their visitor):
- remembers per Sim the visit, child state type and time, in memory only;
- after `kCloudedOtherSimsServiceLimitMin` (120 sim-minutes) logs `act=live why=<household lot|unknown household|household Sim there> stuck`;
- scope: a household Sim anywhere on the lot (`CqHousehold`) makes it a household visit, whoever owns the lot;
- another household's lot: only nudge D, the repo man's `Leave` stuck with an empty queue: `Exit()` on it, log `act=nudge why=D`.

**To run** (nothing was run for step 3, freeze measurement on the laptop):
1. compile for 1.67 and 1.69. [inferred] by reading only: `ss.Worker`, `Situation.Exit()` public, `lot.GetSims()`, `InteractionQueue.Count`,
   `Child` handle resolved on `BurglarSituation` usable on `RepomanSituation`;
2. `node tools/selftest/othersims/run.ts --mutate` (the visit mutants changed);
3. `othersims-mover`, `householdexempt`;
4. `node tools/setup/tuning-defaults.ts --self-test` (new tunable).
Also never done: selftest-all, gate, builds.json row, game run, push; refs-resolve-check skipped itself (no game-copy in the worktree).

- **Join:** `OsServiceAsk` calls `OsVisitorAsk(s, lot, out a)` first and returns `a` when true. `OsServiceLeave` must return false
  for these visitors. Nothing calls it yet, so the watch and D do not run before the join. `kCloudedOtherSimsServiceLimitMin` is new
  here; package C may add the same name.
- Step 4 needs: in `OsVisitWatch` fill `Fought` and `StealRunning`, act on `kSettle` (`Outcome`, `ActorWins`, `HandOver`, `Step`);
  child state to `kLeaveOk` / `kLeaveFailed`; handles `CreateComeAndSeeObject`, `Worker.ModifyFunds`, `ComeAndSeeOutOfWorldObjects`,
  event 0x91, officer's `mBurglar` compare. The scope test (lot household and household Sim on the lot) is already in `OsVisitScope`;
  repeat it in the tick that settles. `OsVisitCore.Ask` still answers "settle not built" for another household: change it.
- Step 5 needs: act on `kSettleRepo` (`RescheduleRepossessionThenLeave`, handle resolved). Nudge D is done. Nudge C is gone: the settle
  takes a routing state straight to `Leave`.

## Step 4 (burglar settle) built, not compiled or tested
`OsVisitSettle`, called from the watch when the plan is `kSettle` (another household, no fight, no steal running), one tick, no sleep.

| Order | Step | On refusal or throw |
|---|---|---|
| 1 | scope again (Sim, lot household, household Sim on the lot), `SituationExited` | nothing written |
| 2 | find the officer with `mBurglar` = this Sim; curfew call or teens = hold | nothing written |
| 3 | verdict: leave state > pet rolls > alarm reaction > officer on the lot (one fight) > theft; kept in memory per visit | nothing written |
| 4 | theft only: EA's `FindNextObjectToSteal`, then `Stealing.Steal`'s effects per object | taken objects are listed; next pass goes on. An object is listed only after it left the world |
| 5 | goods one by one (`HandOver`): return = family inventory; keep = come-and-see, list, pay; then event 0x91 | refused object and later ones stay listed; a listed object is not paid twice (a payment that throws is lost to the burglar NPC) |
| 6 | officer `Exit()` | goods already empty; next pass retries |
| 7 | burglar `Exit()` | goods empty, so nothing is lost |

Inferred (read from nowhere or only partly): `CreateComeAndSeeObject`, `IsBonehilda`, `IsBodyBuilder`, `ItemStolenCallback` are
callable as written; `Police`/`Conversation` tunables are the private statics `k...FightModifier`; the pet test is the trait
`0x6b79003c78c94d90` on any Sim on the lot (EA's `ReactToPet`, how EA picks the pet not read); `Exit()` and `RemoveFromWorld` do not
sleep; a paid object is recognised by `ComeAndSeeOutOfWorldObjects`; the verdict is not saved, so a load rolls again; the police
reward of `TalkToSim` is not paid by the settle.

Open checks: compile 1.67 and 1.69; `node tools/selftest/othersims/run.ts --mutate`; `othersims-mover`; `householdexempt`;
`tuning-defaults.ts --self-test`; selftest-all, gate, builds.json row, game run, push; docs/51 rows. Game: theft without a walk,
`Exit()` from the pass, police exit on the way.

## Step 5 (repo settle) built, not compiled or tested

`OsVisitSettleRepo`: scope again in the same tick (also `Lot.Household` = active refuses), `SituationExited`, then
`RescheduleRepossessionThenLeave`. `Plan`: held while a `RepomanSituation` interaction runs, unless the state is unchanged for the limit.

Read in the IL, 1.69 and 1.67 (instruction text of the whole `RepomanSituation` class is the same) [verified]:
- The call is `SetState(new RescheduleRepossession)`. Its `Init`, household not active: only `SetToLeave()`. No debt write, no
  message, no revisit alarm, no sleep or yield.
- Goods already taken stay taken: `Repossess.LoopDelegate` lowers `DelinquentFunds`, removes the object and lists it on
  `ComeAndSeeOutOfWorldObjects` of `Lot.Household` at the moment of taking. Nothing is pending to hand back.
- The call does **not** cancel a running interaction. A repo man stuck in routing is inside a `RepossessRoute` interaction, so the
  state changes but EA's `Leave` route is queued behind it, and D does not fire while the queue is busy. Earlier "covers stuck in
  routing" is therefore not shown [inferred: EA's own route fail ends it]. Check in the game.
- A callback of the dropped interaction may set a repo state again [inferred]; the next pass settles again.

Names and signatures that step 4 reaches by reflection or calls, both versions [verified, IL metadata]: all present and as used
(`CreateComeAndSeeObject(GameObject, ComeAndSeeType)`, 2 = `Burglar`; `SimDescription.IsBonehilda`; `Athletic.IsBodyBuilder()`;
`TraitFunctions.ItemStolenCallback(Household, Origin)`; the three fight modifiers are static `float32`; the two barking pet
chances; `Sim.ModifyFunds(int)`; `Household.ComeAndSeeOutOfWorldObjects`; `PoliceSituation.mBurglar`, `Teens`,
`IsCurfewSituation`; `LeaveOrStealMore`, `FindNextObjectToSteal`; `Situation.Child`, `SituationExited`). Nothing to correct.

Open: compile 1.67 and 1.69; `node tools/selftest/othersims/run.ts --mutate` (two new mutants); `othersims-mover`; `householdexempt`.

## Still open
None of these blocks a build step.
- `ReactToFire`: the early returns before its last step (last step S:2385067-2385079). Nudge A covers the result either way. Not read.
- `set_DelinquentFunds` caller S:1206312. It only decides how often the repo man's settle path is used. Not read.
- Guard tuning values (`kChanceToSpawnBurglar`, `kTimeDelayBetweenTryingToSpawnBurglar`). Not read.
- Whether a reset or a cleared queue runs an interaction's failure callback. If it does, some nudges never fire; none becomes wrong.
- The officer's `Leave` with the car stuck: vehicles lane.
- docs/51 has no rows for this read yet.

## For the join
- `CloudedOtherSimsService.cs` (package C's file): `OsServiceAsk` and `OsServiceLeave` must pass service types burglar, repo man, and police
  with a burglar on the lot to this package first; police without a call stay with C.
- `kCloudedOtherSimsHold` has no entry for them today, but `OsServiceAsk` in the base answers hold, so nothing leaves by accident.
- P2's situation table: branch `feature/clouded-situations-1228` did not exist when this was written; rows needed: `BurglarSituation`,
  `RepomanSituation`, and `PoliceSituation` when it came for a burglar, all "owned by P4".
