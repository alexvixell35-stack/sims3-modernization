# 994. Repick memo: autonomy picking the same action again right after it failed

2026-12-04. Sources: the run logs (972 `ts3native-full.log` files, `routefail:` and `routefail job:` lines), the counter
snapshots of 745 runs (`leak-N.json`), decompiled Sims3GameplaySystems / Sims3GameplayObjects. Built, default off, not yet
run in game (switches `repickmemo`, `repickmemohh`, `rolerepush`; counters 6760-6799; branch `post/repick-1204`).

## 1. What EA remembers, and what we already added

[verified, decompiled] EA's only failure memory is per object, shared by every Sim:

- `InteractionQueue.ShouldUpdateBlockTime(i)` = target valid, not cancelled, and an `ExitReason.CausesBlocking` bit set
  (0x10687: TimedOut, FailedToStart, RouteFailed, ObjectInUse, CanceledByScript, FailedToRemoveFromInventory,
  NullValueFound). Only then `GameObject.UpdateBlockTime` stamps `mLastBlocked`.
- `GameObject.IsBlocked`: `InteractionDefinitionUtilities.CommonTests` refuses autonomous tests for
  `kBlockingTimeToTestOut` = 1 sim-minute. `GetBlockingScore` then scales the autonomy score from 0 back to 1 over
  `kBlockingTimeToLowerScore` = 30 sim-minutes (`Autonomy` line ~1860, `Sim` line ~4682).
- A failed `RunTest` or posture path sets no exit reason, so nothing is marked. A multiplier does not stop a pick that
  is still the best one left. An NPC whose autonomous action failed runs autonomy again at once
  (`Sim.CanRunAutonomyImmediately`).

Already in the repo (not duplicated here): `autonomyfailcooldown` (ON; NPC route failures per Sim × definition ×
target; never counts a failure within 10 sim-minutes of a locked door; never household), `objfailmemo` (ON; NPC route plans
to objects), `autonomyfailblock` (posture failures get EA's 1-minute mark), `autonomyinuseblock` (ON; in-use returns get
EA's mark), `poolfailmemo`, `paparazzicooldown` (docs/648: the paparazzi re-follow of one celebrity), and on open PRs
`lockvisit` (#922, locked lots), `reachskip` (#889), `replanmemo` (#920), `repickhh` (#910, idle gaps; a different
topic).

## 2. Evidence

Plans of one Sim to one goal (same Sim, interaction, target type, result, goal rounded to 2 m) seen 3 or more times in
one run; "repeats" counts the plans after the first. Plans include EA's replans of one attempt.

Household Sims (`routefail:` lines; ts3fixes logs these for the active household only): **12,472 repeated plans**.

| interaction > target, result | repeats | runs | max per Sim in a run |
|---|---|---|---|
| ReactToFire > FireSource, PortalLocked | 2,967 | 4 | 130 |
| SocialInteractionA > Sim, PortalLocked | 702 | 61 | 26 |
| MopPuddle > Terrain, NoDestination / PortalLocked / NoPath | 609 / 466 / 147 | 32 / 45 / 23 | 30 |
| ServingContainer_CleanUp > Plate, PortalLocked | 462 | 35 | 32 |
| Play > DollHouse, NoPath | 323 | 5 | 116 |
| UseToilet > ToiletCheap / Expensive, NoDestination | 321 / 148 | 41 / 25 | 13 |
| AutonomousSplashInPuddle > Sim, NoDestination | 301 | 34 | 11 |
| UseDishwasher > DishwasherCheap, NoDestination | 268 | 26 | 13 |
| ParticipateInBirthdayCelebration > Sim, NoDestination / PortalLocked | 171 / 130 | 11 / 9 | 15 |

Every Sim (`routefail job:` lines, follower id): 107,566 repeated plans, mostly trips (GoHere, GoToLot, GoHome,
VisitCommunityLot: owned by the trip switches, lockvisit, replanmemo). Role pushes: Bartender `Tend` on
BarProfessionalPub / Lounge 292 repeated plans in 48 runs (max 15), PianistPerform 46 (handled by autonomyfailcooldown).

Counter snapshots, 745 runs: autonomyfailblock [2531] 62,936 autonomous failures it left alone (an exit reason set, the
test now failing, or a Sim target), [2530] 6,857 posture failures marked; autonomyfailcooldown [1364] 984 household route
failures not recorded, [1374] 9,675 failures of a head not made by an autonomy search (script / role pushes), [1368] 479
not counted after a locked door. The paparazzi example (one photo target re-picked up to 25 times) matches the household
`SocialInteractionA > Sim, PortalLocked` row (max 26) and the role re-push shape; `paparazzicooldown` already owns
FollowCelebrity.

## 3. Fixes (RepickMemo.cs, RepickMemoCore.cs)

One memo core (`RepickMemoCore`): a row per (Sim, interaction definition type, target), `kRpmFails` 2 failures within a
window block the same pick for a short time. A row is dropped when the pick succeeds, when the target changes (stamp:
position to 0.25 m, level, room, lot, in world, and for objects whether another Sim holds it; for a Sim target only its
room and lot), when the Sim gets a player order (a non-autonomous UserDirected entry reaches
`InteractionQueue.InsertInteraction`), at build/buy exit (`LotManager.ExitingBuildBuyMode`) and at world quit. No new
method swap: the code rides `AibHook` (InteractionQueue.DeQueue), `AutonomyFailCooldownHook`
(InteractionObjectPair.TestAndCalculateScore) and `CcQueue` (InteractionQueue.InsertInteraction). Rows are recorded with
the switches off as well (the "would" counters); only the switch refuses.

### 3.1 `repickmemo` (NPCs) and `repickmemohh` (household, selected, unknown scope)

- Counted: a failed head (DeQueue(false)) that an autonomy search picked (search type not None), Autonomous, not Hidden,
  not cancelled, no `CancelExternal` exit bit, target not Terrain or a Lot (`RepickMemoCore.Classify`):
  - a failure that is not a route failure (in use, failed to start, test failed at run, posture, null value, timed out,
    Run returned false), for both;
  - a route failure, for household Sims only; for NPCs only a social to a Sim right after a locked door (all other NPC
    route failures stay autonomyfailcooldown's);
  - never a route failure to an object within 10 sim-minutes of a locked-door plan (a privacy-locked bathroom clears on
    its own; autonomyfailcooldown's rule).
- Window 30 sim-minutes, block 20 sim-minutes.
- Refused: only scoring calls with the Autonomous flag and without UserDirected; pie menus and player orders never pass,
  so a player order is never refused or redirected. `repickmemohh` is needed to refuse a household Sim's offer.

### 3.2 `rolerepush` (NPCs with an assigned role)

[verified, decompiled] `Bartending.SimulateRole` calls `BarAdvanced.PushRoleStartingInteraction` (Tend, CriticalNPCBehavior,
not autonomous) on every role pass while the bartender is off the bar's lot, with no memory of a failed trip. Fix: a role
push (search type None, the Sim has an assigned role, not household) whose route failed twice on one target within
60 sim-minutes: further pushes of the same (definition, target) are refused at `InsertInteraction` for 30 sim-minutes,
the way EA refuses a push whose Test fails (`CallCallbackOnFailure`, false). PianistPerform is left to
autonomyfailcooldown (`Pianist.TakeABreak`).

### Counters (6760-6799)

| slot | meaning |
|---|---|
| 6760 / 6761 | failures recorded, NPC / household |
| 6762 | blocks started |
| 6763 / 6764 | NPC offers refused / would be (repickmemo off) |
| 6765 | rows dropped: target changed |
| 6766 | rows dropped: player order |
| 6767 | memo cleared at build/buy exit |
| 6768 | rows dropped: pick succeeded |
| 6769 | NPC route failures left to autonomyfailcooldown |
| 6770 | autonomous failures skipped (cancel, hidden, Terrain / Lot, locked door to an object) |
| 6771 | errors |
| 6772 / 6773 | household offers refused / would be (repickmemohh off) |
| 6780 | role-push route failures recorded |
| 6781 | role blocks started |
| 6782 / 6783 | role pushes refused / would be (rolerepush off) |
| 6784 | role rows dropped: target changed |
| 6785 | errors |
| 6786 | role pushes of household Sims left alone |
| 6790-6796 | firereplanmemo (docs/995) |
| 6774-6779, 6787-6789, 6797-6799 | spare |

Log: `repickmemo: npc|household <Sim> <interaction> on <type> 0x<id> failed N times within 30 sim-minutes (last <why>),
autonomous offers refused|would be refused (switch off) for 20 sim-minutes`; `rolerepush: ...`; first 200 lines.
Agent read-back: `repickmemo_*`, `repickmemohh_*`, `rolerepush_*`. Self-check: `node tools/selftest/repickmemo/run.ts`.

Proof status: built from code + log evidence, compiles (Roslyn), self-check passes; not yet run in game.
Forced repros (2026-12-21): `repickmemo-force` (NPC off / on, household with repickmemohh off / on) and `rolerepush-force`
(NPC off / on), queue `tools/harness/queues/force-pr926-1221.json`, agent steps `repickmemo_force` / `rolerepush_force`.
Each fails one pick or role push twice at the queue head, then asks autonomy's score or pushes again. `Fixes.RepickMemoCheck
result` logs `repickmemo result` (would 6764 / hh 6773, fixed 6763 / hh 6772, errors 6771) and `rolerepush result`
(would 6783, fixed 6782, errors 6785). Built from code, not yet run in game.
Test plan (planned, runs s1980-s1981, not queued yet): one household storm save with a privacy-locked bathroom and a blocked room, OFF then ON
(`repickmemo`, `repickmemohh`, `rolerepush`); expect `routefail:` repeats per (Sim, goal) to drop towards 2 per block,
6762 > 0, 6772 > 0, no Sim left without a toilet or bed for long, and 6766 > 0 after a player order.

## 4. Siblings

Rules: `tools/static/repick-siblings.semgrep.yml` (run with `--no-git-ignore` over the decompiled code and `mods/`).

- `repick-role-repush` (a Role subclass pushes an interaction with no failure memory): 18 hits. Pianist (fixed before,
  autonomyfailcooldown), RolePaparazzi (paparazzicooldown), Bartending (rolerepush, evidence above). The same
  `PushRoleStartingInteraction` path: BaristaBarTender, Bouncer, CafeteriaWaiter, KissingBoothAttendant, Proprietor,
  Tattooing are covered by rolerepush's generic rule (role push, route failed twice) but have no repeats in the logs
  (TendBar on BaristaBar: 9 plans): leads, no separate code. FutureHobo / RoleExplorer / TimeTravelerRole /
  RoleLocationMerchant push VisitCommunityLot / GoToLotThatSatisfiesMyRole (Lot targets: trip switches and lockvisit).
  NPCAnimal pushes wander routes to points (Terrain): left out.
- `repick-roomchanged-replan` (a RoomChanged route callback plans to the same goal again): 1 hit,
  `ReactToFire.RoomReplan` (FireSource.cs). Evidence: 2,987 PortalLocked plans of ReactToFire to one FireSource, up to 302
  per Sim in one run, mostly household. Built as `firereplanmemo` / `firereplanmemohh` (docs/995): the repeats are new ReactToFire Runs,
  each planning twice, so the memo sits in `PlanToNearestFire` (both callers) and reuses EA's own locked-door failure while
  nothing changed.
- `mods/`: no hits.
