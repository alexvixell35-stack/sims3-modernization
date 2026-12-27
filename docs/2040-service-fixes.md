# 2040: six EA service NPC defects

2026-12-14. Static: decompiled game code (the same in simler90's core). Four fixes have an in-game result
(section 12), the others are built and not run in game. Section numbers 2, 6 and 9 are not used.

Marks: **[verified]** = code read end to end; **[inferred]** = follows from the code, not checked in game.

Switches, one per fix; the four that can act on the played household have an `...hh` switch:

| Switch | Default | `hh` switch | Acts on |
|---|---|---|---|
| `policeprank` | on | `policeprankhh` (on) | the prankster, the victim household |
| `burglarcriminal` | on | `burglarcriminalhh` (on; the in-game check does not name the household) | the burgled household |
| `maidactiveonly` | **off** (design) | `maidactiveonlyhh` (off; no effect on the maid since 2026-12-14) | the maid's visit to another household |
| `repoarrivesettle` | on | `repoarrivesettlehh` (on; the in-game check does not name the household) | the household in debt |
| `carpoolreset` | **off** (no in-game run) | none | a maid (service NPC) |
| `maidbonehildaquit` | **off** (no in-game run) | none | a maid (service NPC) |

The base switch never acts when a household, selected or unknown-scope Sim or household is involved; the `hh` switch
widens it to them. A household is the player's when it is the active household; with no household or no active
household its scope is unknown. Burglars, repo men and police pranks on a home only reach the active household, so
for `burglarcriminal`, `repoarrivesettle` and `policeprank` the `hh` switch does the work. With `burglarcriminalhh` or
`repoarrivesettlehh` off that fix changes next to nothing in play. Each fix keeps EA's own path. Code: `mods/ts3fixes/src/ServiceFix.cs`, rules in `ServiceFixCore.cs`, self-check
`tools/selftest/servicefix` (44 rows), repro `servicefix-check`, status op `ServiceFixCheck`. No counter slots, nothing
saved, no save format change.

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
- At curfew hours `RoundUpTeens` takes its curfew branch: nobody is picked up, the officer leaves, and nobody is charged.
- Scope: the prankster and the victim household; the victim is always the active household, so `policeprankhh`
  carries it.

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
- `maidactiveonlyhh` has no effect on this fix (decision 2026-12-14): unknown scope (no active household, a lot
  without one) counts as household and never waits, also with that switch on; the active household's own maid is never
  held either. The switch stays readable so old inis load. The status count is per check held (EA asks every assignment pass).
- **The wait has a maximum** (2026-12-14): `kMaidActiveOnlyCapHours`, 72 Sim hours (game clock: it scales with game
  speed and stops while paused; untuned or <= 0 gives 72). The first held check of a lot starts its wait (per lot, in
  memory only, never saved). At the cap the hook stops holding and EA's `NeedsAssignment` decides, on every pass, until
  it says a maid is needed (the visit goes out); the next held check then starts a new wait. Status `maidactiveonlycap`
  counts the waits that reached the cap. A lot that stops waiting (played again, request gone, move-in, out of scope,
  switch off) drops its wait.
- Why 72 Sim hours **[inferred]**: the maid comes once a Sim day **[community]**, so a cap under a day would let nearly
  every visit through and the switch would do little; 72 hours still holds about two visits in three while an unplayed
  home is never left without EA's cleaning for more than about three Sim days plus one visit window. It also bounds the
  hold when our household test is wrong for a lot (an active household change we do not see).
- Household and selected Sims: the active household's home never reaches the wait (`MaidWaits`), and with
  `maidactiveonlyhh` on or off neither does a lot of unknown scope (`ServiceFixCore.MaidApplies`), so for them EA's
  method runs as in vanilla. The cap's own way out is EA's method too. Only a known home of another household, with an
  active household known, waits.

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

## 7. `carpoolreset`: a second maid re-arms the first maid's finish alarm [verified; DEFAULT OFF]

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

## 8. `maidbonehildaquit`: a maid who quits over Bonehilda skips the hand-off [verified; notice order inferred; DEFAULT OFF]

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

## 10. Dropped: `curfewnoactor`

- `RoundUpTeens.Init` sets `Leave` with no active Sim and goes on to `Sim.ActiveActor.Household` (NRE at curfew
  hours). Verified, but already fixed: `roundupreturn` (docs/593 V3, B13 §15, default on) returns after EA's `Leave`.

## 11. Looked at, not built

- The multi-worker route reset (section 7): a generic method.
- The Bonehilda quit order (section 8): needs a look in game.
- EA's day branch with a prankster who has no home: `BringTeensHome` throws on `LotHome`. The new path here requires a
  home; EA's own day branch is unchanged.

## 12. Checks

- `node tools/selftest/servicefix/run.ts`: 44 rows (household gate, prank test, maid rule and its cap, EA's settle
  twice, kept alarm, EA's behaviour as mutants). The maid cap rows run the hook's rule
  over ten Sim days with a model of EA's daily visit window. Mutants: `// mutant:` lines in `ServiceFixCore.cs` (the
  wait without a limit, the cap off by one, untuned cap 0, a released wait held again, the clock going back, the active
  home held, the hh gate opened to household Sims); `node tools/harness/gate-check.ts --run-mutants
  mods/ts3fixes/src/ServiceFixCore.cs --check "node tools/selftest/servicefix/run.ts"`.
- Repro `servicefix-check`: base switches off (`hh` on), `ServiceFixCheck status`, switches on, `status`. Expected: `hooks=6/6
  errors=0 not-found=none`, switches `0101010100` then `1111111111`.
- `ServiceFixCheck status`: per fix, how often it acted this session.
- In game (contributor's forced repro on Baseline-BP-Spring, PR #1115, switch off against on; it shows the outcome, not a
  counter): `policeprank` in the daytime, a townie requests the police at the played household's home: off the officer
  lectures, on he picks the prankster up (this run needs `policeprankhh`). `burglarcriminal`: off the burglar is sent, on
  he is not and the request is gone. `repoarrivesettle`: off debt 500, on debt 0. The last two results do not name the
  household; their `hh` switches are on since 2026-12-15. `carpoolreset`, `maidbonehildaquit`, `maidactiveonly`: no result.

## 13. Still inferred

- The in-game effect of `carpoolreset`, `maidbonehildaquit` and `maidactiveonly`.
- Sections 3, 5 and 7's player-visible effects; section 8's notice order.
- That the prank sites are the only police requests with `bImmediate` (all callers in the decompiled core were read;
  another mod may call it).
- Maid cap: that a `NeedsAssignment` true is followed by an assignment (section 3: `FindSimForAssignment` makes a new
  maid when the pool has none), and that EA says false while the maid is on her way, so a new wait that starts then
  holds nothing EA would send. That the statics outlive a load is not checked: an old entry only brings the cap sooner.

Pre-mortem (maid cap): (1) EA says true but no maid is assigned: the next check starts a new wait and that visit waits
up to another 72 Sim hours; bounded. (2) EA's second-maid case (15 dirty objects, a maid on the job) is held again by a
new wait; fewer visits, bounded. (3) The clock jumps back after a load: the wait restarts (`MaidStart`). (4) A lot ID
reused by another save of the same world: the cap only comes sooner. (5) The tunable read as 0 or negative: 72 hours,
never a wait without a maximum. (6) A lot of unknown scope (no household, or no active household, e.g. right after a load or
in Edit Town) never waits, `maidactiveonlyhh` on or off (`MaidApplies`): EA's method, as vanilla.
