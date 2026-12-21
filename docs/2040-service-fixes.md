# 2040: eight EA service NPC defects

2026-12-14. Static: decompiled game code (the same in simler90's core). Built, not run in game.

Marks: **[verified]** = code read end to end; **[inferred]** = follows from the code, not checked in game.

Switches, one per fix; the five that can act on the played household have an `...hh` switch:

| Switch | Default | `hh` switch | Acts on |
|---|---|---|---|
| `policeprank` | on | `policeprankhh` (on) | the prankster, the victim household |
| `policeprankcurfew` | on | `policeprankcurfewhh` (on) | the prankster |
| `burglarcriminal` | on | `burglarcriminalhh` (on) | the burgled household |
| `maidactiveonly` | **off** (design) | `maidactiveonlyhh` (off) | the maid's visit to another household |
| `repoarrivesettle` | on | `repoarrivesettlehh` (on) | the household in debt |
| `butlerweeklyactive` | on | none | a notice for a household not played |
| `carpoolreset` | on | none | a maid (service NPC) |
| `maidbonehildaquit` | on | none | a maid (service NPC) |
| `firefightercharge1` | on | none | a firefighter (service NPC) |

The base switch never acts when a household, selected or unknown-scope Sim or household is involved; the `hh` switch
widens it to them. A household is the player's when it is the active household; with no household or no active
household its scope is unknown. Burglars, repo men and police pranks on a home only reach the active household, so
for `burglarcriminal`, `repoarrivesettle` and `policeprank` the `hh` switch does the work; each is an EA bug and the
fix keeps EA's own path. Code: `mods/ts3fixes/src/ServiceFix.cs`, rules in `ServiceFixCore.cs`, self-check
`tools/selftest/servicefix` (39 rows), repro `servicefix-check`, status op `ServiceFixCheck`. Counters in slots 23000-23031 (would / fixed / errors per fix,
see §12); nothing saved, no save format change.

Tunable values are the shipped tuning where named, else the C# defaults **[inferred wherever a number matters]**.

## 1. `policeprank`: a prank on the active household's home charges the victim [verified]

- Egg throwing (`Door`), the flaming bag and the stink bomb call `Police.MakeServiceRequest(Prankster.LotCurrent,
  true, Prankster.ObjectId, bImmediate: true)` when a Sim catches the prankster.
- `Police.InternalCreateSituation` sets `bCurfewSituation` only when the lot is not a home the active household owns.
  On the active household's home it is false, and `RouteToLot.RouteDone` (no burglar) takes `DontPlayWithThePhone`:
  the path for a Sim who called the police for nothing.
- `DontPlayWithThePhone` lectures the requester when on the lot, else the nearest household adult, shows the prank-call
  lecture with the fine, and calls `ChargeForService`, which takes the police fee from the lot's household (the
  victim) or sends the officer to steal an object when funds are short.
- The prank branch exists: `RoundUpTeens` outside curfew hours adds the requester, marks `mPickingUpPrankster`, shows
  "CaughtPrankster", drives the prankster home and lectures them there (`PoliceLectureTeenPrank`, Generations
  punishment `CopPickupPrankInTown`). It never charges.
- Fix: a hook on `PoliceSituation.LectureSim.Init`. For `DontPlayWithThePhone` and a prank request the officer is set
  to EA's `RoundUpTeens` instead. A prank request: the situation's `Immediate` (the request's `bImmediate`, which only
  the four prank sites pass), a live requester (not destroyed, has `Autonomy`), not of the lot's household, with a
  home (`BringTeensHome` reads `LotHome` without a null test). The curfew check and the phone pass no `bImmediate`
  and keep EA's path.
- At curfew hours `RoundUpTeens` takes its curfew branch; section 2 covers that.
- Scope: the prankster and the victim household; the victim is always the active household, so `policeprankhh`
  carries it.

## 2. `policeprankcurfew`: at curfew hours the prankster goes free [verified]

- `RoundUpTeens.Init` takes the prankster branch only when `!IsTimeBetweenTimes(TeenBreakCurfewHour, TeenEndCurfewHour)`
  (23:30 to 6:00, C# defaults). At curfew hours it adds only unsupervised teens of the active household on the lot
  (`IsSupervised` is true for young adults and up). An NPC prankster, a young adult or adult prankster, or a
  supervised teen goes free and the officer leaves.
- Fix: `B13RuHook` (roundupgone / roundupreturn, Batch593Logic.cs) already swaps `RoundUpTeens.Init`; it now calls
  `SvfNightPrank` before EA's Init. At curfew hours, for a prank request (section 1) whose requester EA's curfew loop
  would not take, EA's day branch and the end of `Init` run as EA has them: `AddTeen(requester)`,
  `mPickingUpPrankster = true`, `CallOverTeens` with `OnCalledOver` (reflection: a private nested class and method).
  Every other case runs EA's Init (and roundupgone / roundupreturn) unchanged.
- "Would not take": not (a teen of the active household who is not supervised). A teen of the active household who
  is unsupervised but off the lot is left to EA as well.
- Not merged with `policeprank`: the two hooks are different methods either way, so a merge would save only the
  switch rows. Kept apart, the night pick-up (the larger behaviour change: it also picks up young adult pranksters,
  through EA's teen-made `GetRoundedUp`, as EA's day branch already does) can be turned off alone. Both use the same
  prank test.
- Scope: the prankster.

## 3. `burglarcriminal`: a Criminal's household is burgled anyway [verified]

- `Burglar.CanSimBeAssignedToLot` returns false for every burglar when any Sim of the lot's household has the Criminal
  career (the BurglarsFriends and liking >= `kRelationshipToNotRobHouse` (75) tests are per burglar).
- `Service.FindSimForAssignment` collects the pool Sims that pass; with none it calls `CreateNewNPCForPool(lot)` and
  returns that Sim without the test. `CheckForBurglarSpawn` and `BurglarSpawnHelper.SpawnBurglar` never check it.
- Seen in play **[inferred]**: a Criminal household is burgled as often as any other, by a new burglar each time (the
  burglar pool grows by one per visit).
- Fix: a hook on `Burglar.NeedsAssignment`. When EA's method says a burglar is needed and EA's own household test
  finds a Criminal, the request is dropped with EA's `ClearServiceForLot` and no burglar comes. Covers every spawn
  path (the sleep check, the pet guard situation, a direct request).
- Not changed: the per-burglar exemptions fall back to a new burglar the same way; a stranger coming instead reads as
  intended.
- Scope: the burgled household (the active one: the burglar spawn helper requires it).

## 4. `maidactiveonly`: the maid visits homes of households not being played [verified; DEFAULT OFF]

- `Maid.NeedsAssignment` has no active-household test and `Service.FindAssignment` walks every lot. The request of a
  household the player switched away from stays (only moving, Edit Town and import call `ClearServicesForLot`), so the
  maid keeps coming.
  Mail and the newspaper do test for the active home. The visit is free: `ChargeForService` charges only the active
  household.
- Fix: a hook on `Maid.NeedsAssignment`. A requested visit to a lot whose household is not the active one waits (EA's
  method is not asked); the request stays and the maid comes when the household is played again. A move-in scenario
  (rodents) stays EA's.
- **Default OFF**, both switches: a design call. A player who rotates households may want the other household's maid
  to keep cleaning.
- `maidactiveonlyhh` widens it to unknown scope (no active household, a lot without one); the active household's own
  maid is never held. The status count is per check held (EA asks every assignment pass).

## 5. `repoarrivesettle`: the repo man keeps the rest of the debt [verified]

- `Bill` adds an unpaid bill to `Household.DelinquentFunds` and requests the repo man (active household only).
- `RepoWithRegularRouting` leaves through `SetStateToLeave`. `CheckIfRepossessedEnough` and `CheckIfUberRoutingNeeded`
  call `CheckIfHouseholdIsPathetic` first: the rest of the debt comes from the funds when they cover it ("money taken"
  notice), else "you suck", and the debt is set to 0. `Init`'s "nothing to take" branch calls `SetStateToLeave`
  directly.
- That branch is not rare: `RepoWhileRoutingThrough` and `RepoTeleport` go back to a new `RepoWithRegularRouting`,
  whose `Init` searches again, so every visit whose last object went through them ends there.
- Effect **[inferred]**: the remainder stays in `DelinquentFunds`, the next unpaid bill adds to it, and the next repo
  man takes objects for both.
- Fix: a hook on `SetStateToLeave` calls EA's `CheckIfHouseholdIsPathetic` (reflection, private) first when a debt is
  left. On the two callback paths EA's own call came first and the debt is 0, so nothing happens twice (self-check).
- Scope: the household in debt (the active one).

## 6. `butlerweeklyactive`: the butler's weekly notice for any household [verified]

- `ButlerSituation.OnArriveOnLot` adds a persisted weekly `PayButler` alarm. `ChargeForServiceWhileActive` charges
  `Lot.Household` and always shows "WeeklyPayment:Butler"; with too little money the butler quits (`SetToFire`).
  The base `ChargeForService` and `NPCLeavingMessage` test for the active household; this method does not.
- Effect: a household the player switched away from pays its butler, and the active player sees that notice.
- Fix: `ChargeForServiceWhileActive` is replaced by EA's body with the notice left out when the butler's household is
  not the player's (as defined above). The charge and the quit are EA's.
- **Design call, not built**: gating the charge too (an unplayed household would then keep its butler for free).
- Scope: the notice only; no `hh` switch.

## 7. `carpoolreset`: a second maid re-arms the first maid's finish alarm [verified]

- `Maid.NeedsAssignment` sends a second maid the same day when one is on the job and the lot has
  `kDirtyObjectsForSecondMaid` dirty objects (15 in the shipped tuning).
- `ServiceSituation.RouteToLot<,>.OnRouteSucceeded`: `ShouldMultipleWorkersRouteTogether` is true for every service,
  so the arriving worker sets every worker of that service on the lot to the next state, working ones included.
- For the maid that is `StartCleaning`, whose `OnStartCleaning` overwrites `mTimeToFinishHandle` with a new alarm and
  resets the start time. The old alarm stays live; `CleanUp` removes only the new one. When the new one fires first
  the old one fires later on a situation that has ended **[effect inferred]**.
- Fix: a hook on `MaidSituation.OnStartCleaning`. When the finish alarm still runs (time left > 0) it and the start
  time are kept; EA's `StartCleaning` then goes on to `Cleaning` as before. A first start, or a maid whose alarm fired,
  runs EA's method.
- Not fixed: the reset itself. `RouteToLot<,>` is a generic class with one method instance per service; hooking it
  would be a first for this repo. A firefighter already at work is still sent back to `StartBusinessOrChargeFine` when
  another arrives, and a maid already leaving is pulled back to cleaning.
- The name is the one asked for (workers routed as a pool). Scope: the maid, a service NPC.

## 8. `maidbonehildaquit`: a maid who quits over Bonehilda skips the hand-off [verified; notice order inferred]

- `MaidSituation.QuitCauseOfBonehilda.Init` queues `QuitBecauseOfBonehilda`, calls `ClearServiceForLot` and
  `Service.EndService(desc)`, then queues `DriveAwayInServiceCar`.
- `EndService` ends the situation (the maid's `EndService` turns off destroy-on-exit) and removes her from the pool.
  EA's other ways out (`NPCIsFired`, `CheckIfSimsShouldBeRemovedFromPool`) also call `FireSim` or its two steps:
  `RemovePreferredSim` and `FakeMetaAutonomy.AssignOwnership` for a service-household Sim. The quit does neither: the
  household's preferred maid entry stays, and the maid is a service-household Sim with no service and no owner.
- Fix: after EA's `Init`, when EA's quit ran (her description has no service any more), EA's `FireSim` runs for her
  through the maid service she had. `FireSim`'s pool removal finds nothing to do.
- Not built: the order of the two pushes. Both use `AddNext`, so the drive-away lands ahead of the quit animation and
  its notice; whether the notice still shows is not checked **[inferred]**.
- Scope: the maid, a service NPC.

## 9. `firefightercharge1`: a false alarm runs the firefighter's callback twice [verified]

- `FirefighterSituation.ChargeForService`: for the last firefighter on a lot with no valid request (a false alarm) it
  calls `base.ChargeForService(callback)`, which runs the callback (or keeps it for after the steal when funds are
  short), and then falls through to its own `callbackOnCompletion?.Invoke`.
- The caller is `LeaveLot.Init`: `OnServiceDone` runs twice and the leave is pushed twice; with short funds it runs
  before the steal, then again after it.
- Fix: `ChargeForService` is replaced by EA's body with its last line skipped when the base charge had the callback.
  The hook class derives from `LimitedAutonomyServiceSituation` (never instantiated) so `base.ChargeForService` is
  EA's base charge called directly, as in EA's body. The private `SetStateExtinguishSim` and the internal
  `Lot.RemoveAllFires` go through reflection.
- Scope: the firefighter, a service NPC.

## 10. Dropped: `curfewnoactor`

- `RoundUpTeens.Init` sets `Leave` with no active Sim and goes on to `Sim.ActiveActor.Household` (NRE at curfew
  hours). Verified, but already fixed: `roundupreturn` (docs/593 V3, B13 §15, default on) returns after EA's `Leave`.

## 11. Looked at, not built

- The multi-worker route reset (section 7): a generic method.
- The Bonehilda quit order (section 8): needs a look in game.
- The butler charge for an unplayed household (section 6): design.
- EA's day branch with a prankster who has no home: `BringTeensHome` throws on `LotHome`. The new paths here require a
  home; EA's own day branch is unchanged.

## 12. Checks

- `node tools/selftest/servicefix/run.ts`: 39 rows (household gate, prank test, night rule, maid rule, EA's settle
  twice, butler notice, kept alarm, callback count, EA's behaviour as mutants).
- Repro `servicefix-check`: switches off, `ServiceFixCheck status`, switches on, `status`. Expected: `hooks=9/9
  errors=0 not-found=none` (8 swaps here plus `B13RuHook`).
- `ServiceFixCheck status`: per fix, how often it acted this session.
- Counters (slots 23000-23031, `fixes-23000`): per fix would (case seen, switch off, EA's code ran), fixed (npc / hh for the
  five hh fixes) and errors. `ServiceFixCheck "result <switch>"` writes one `<switch> result (switch on|off): ...` line to
  ts3native.log; the counter dump names them `<switch>_would` / `_fixed` / `_fixed_hh` / `_errors`.
- Forced repros (queue `force-pr1115-1221`, agent steps in `ForceServiceFixHandlers.cs`): `burglarcriminal-force`,
  `maidactiveonly-force`, `butlerweeklyactive-force`, `carpoolreset-force`, `firefightercharge1-force`. Each calls EA's
  hooked method on a built case, switch off then on. Built 2026-12-21 from code, not yet run in game. Not forced yet:
  `policeprank`, `policeprankcurfew`, `repoarrivesettle`, `maidbonehildaquit` (need a live police, repo or maid situation).

## 13. Still inferred

- The in-game effect of all eight fixes: nothing was run in game.
- That each hook goes in (`hooks=9/9`): the targets resolve at build time, the swap itself runs in game.
- Sections 3, 5 and 7's player-visible effects; section 8's notice order.
- That the prank sites are the only police requests with `bImmediate` (all callers in the decompiled core were read;
  another mod may call it).
