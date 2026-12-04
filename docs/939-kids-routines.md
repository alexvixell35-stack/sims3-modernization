# 939 Kids' daily routines: school bus, homework, toddlers (measured, 2 fixes built)

2026-12-04, contributor. Static (decompiled gameplay code, semgrep / ast-grep) and the existing run logs
(`ts3native.log` of ~1,260 phase runs, Nov 10 - Dec 3). Built from code, **not yet run in game**. Switches default off.
Counters 6840-6879 (docs/registry.md).

## 1. What the logs show

All counts are from `ts3fixes:` lines in the phase-run `ts3native.log` files (each run has a `ts3native-full.log` twin, not counted).

| Area | Measure | Result |
|---|---|---|
| School bus | home pickups (`gohere start` GetInCarpool CarBusSchool, Sim's home lot) followed by GoToSchoolInRabbitHole | 1,573 of 1,608 (97.8 %) reach school; 23 are followed by another home pickup and 11 by more than 300 log lines without school. Traced cases: the selected Sim's queue was redirected by facility or player actions after the pickup started. No EA wait or bus logic is at fault [verified, logs + decompiled] |
| School bus | GetInCarpool route failures of kids | 877 PlanFromPoint NoPath + 61 Replan (2-38 ms each) on 347 runs; the kid boards on the next plan in every traced case (the first plan starts inside the house). Not a stuck path |
| School bus driver | CarpoolWithDriver waits (`DoCarpoolPickupAndDropoff.Run`) | both waits are capped by `kExtraMinutesToWait` (15 sim-min); `WaitForCarpool` by `kMaxCarpoolRouteWaitInMinutes` (360) [verified, decompiled] |
| School door | `linewait` at the school rabbit hole | 546 waits: 32 < 1 sim-min, 448 1-5, 66 5-15, none longer; all "got turn" |
| Homework | GetHomeworkForDoWith route failures | 396 Teen NoPath + 194 PortalLocked + smaller; mostly a closed door or the helper moving (transient); the method itself costs 0-19 ms (sweep2) |
| Stuck rules | `stuck` / `npcstallend` / watchdog lines naming a school, carpool, homework or toddler interaction | 0 |
| Stand waits | `standwait` for the kid Sims | 186, all social (PortalLocked), handled by standwait |
| Toddlers | route failures | 1,744 (64 s of plans): SocialInteractionB 1,349 (being the target of a social: the initiator walks), **Play on DollHouse 361** |
| Repeat picks | household (Sim, object) pairs with >= 3 failed plans in one run, reactions excluded | 891 pairs, 3,522 failures past the second, 117 s of planning; kids (toddler / child / teen) 220 pairs, 1,052 failures, 48 s. Largest: toddlers Alex and Maria Best re-picked Play on one unreachable DollHouse 120 and 106 times in one Baseline-BP run (37-188 ms each); next UseToilet (transient: slot in use, privacy lock) |

Prior work not repeated here: `carpoolschoolskip`, `promcarpool`, `fieldtripadult` (docs/565 §2), `homeworkhelp`,
`homeworkskillbonus`, `homeworkcopyold`, `copyhomeworkfx`, `daycarelatealarm`, `daycarequit`, docs/890 (NPC car pool),
docs/958 `babywaitcap` and `siblingwaitcap` (which owns PlaypenClassic.TakeOut, PlaypenClassic.PlayWithOutsideSim and the
seesaw waits).

## 2. `penwait` / `penwaithh`: toddler waits on a dead Sim's flag (EA bug, Store objects)

### 2.1 Bug [verified, decompiled]
`PlaypenClassic` and `WalkerClassic` (Store) make the toddler wait in a bare `while (field) Simulator.Sleep(1u);` on a
field that another Sim's `Run` sets and clears:

| Site | Toddler waits in | Field | Set and cleared by |
|---|---|---|---|
| a | `PlaypenClassic.BeingPickedUp.Run` | `mToddlerBeingPickedUp1/2` (toddler id) | adult's `PlaypenClassic.TakeOut.Run` |
| b | `PlaypenClassic.PlayingWithOutsideSim.Run` | `mPlayingWithOutsideSim`, `mOutsideSim` | adult's `PlaypenClassic.PlayWithOutsideSim.Run` |
| c | `PlaypenClassic.PlaySocial.Run` (slave branch) | `mSyncing` | playmate's `PlaySocial.Run` (master branch) |
| d | `WalkerClassic.BeingPickedUp.Run` | `mToddlerBeingPickedUp` | adult's `WalkerClassic.TakeOut.Run` |

The fields are cleared only on the setter's own return paths; no `Cleanup` clears them, and they are saved. A reset of
the setter between set and clear (the stuck checker, a mod or player reset, an exception) leaves the toddler's
non-cancellable wait running for good. Afterwards: the walker's `TakeOut`, `LearnToWalk` and `Play` tests refuse while
the flag is set (the toddler sits in the walker until the object itself is reset); a stale playpen id blocks the
toddler's LearnToTalk / toys / play tests until another take-out; a stale `mSyncing` makes the next two playmates both
take the slave branch and wait on each other. Only an object reset (`DoReset` / `PreDispose`) clears the fields.
(e) `WalkerClassic.TakeOut.Run` also loops `do { RouteToSlot; CancelAllInteractions } while (busy || queued)` with no
yield of its own and no exit while the toddler keeps an interaction queued (a non-cancellable one): the same shape as
docs/958 §7.2 site 4 on the playpen.

### 2.2 Fix
`mods/ts3fixes/src/PenWait.cs`, rule `PenWaitCore.cs`. Each hooked method is EA's body with only the wait replaced:
EA's condition is read first, so while the setter runs the toddler waits exactly as long as in EA (no cap, no cancel).
When the setter no longer runs the interaction that clears the field (owner test below) for `kPenWaitGraceMinutes`
(1 sim-min) in a row, the wait ends and the stale field is cleared as the setter would have, then EA's body goes on.

| Site | Owner test |
|---|---|
| a | a Sim within 8 m runs `PlaypenClassic.TakeOut` on this toddler |
| b | the Sim `mOutsideSim` names runs `PlayWithOutsideSim` |
| c | the master registered by the hook still has its PlaySocial current; with no registration (it started with the switch off), the playmate runs PlaySocial and is not itself in the slave wait (`PenWaitCore.SocialOwnerRuns`) |
| d | a Sim within 8 m runs `WalkerClassic.TakeOut` on this walker |

(e) `WalkerClassic.TakeOut.Run` runs EA's first `PenWaitCore.kSpinPasses` (100) passes unchanged, then yields a tick per
pass and gives up at `kPenWaitCapMinutes` (30 sim-min, flag cleared, `false` as EA's other failure exits).
(f) `WalkerClassic.TakeOut.Definition.Test` clears a set flag when no Sim runs a TakeOut on that walker (the stale
flag with no toddler wait, or one loaded from a save) before EA's test reads it. Cost: one field read when the flag is
clear; an 8 m Sim query only while it is set.

Scope (`HhSharedCore.Scope` on the toddler): `penwait` = toddlers the player does not control, `penwaithh` = household
and selected toddlers, each alone. Only a dead setter's leftovers are acted on: no player order is moved or cancelled,
nothing teleports, no EA timing changes while the setter runs.

### 2.3 Proof status
Built from code, **not yet run in game**. Offline: `node tools/selftest/kids/run.ts` (grace, reset of the grace, EA's
end first, a stale field always ends, spin passes and cap, PlaySocial owner cases). Hook liveness: repro `penwait-check`
(`PenWaitCheck run`). Our test saves have no playpen or walker (Store content), so the logs hold no case: 0 evidence
rows. Saved stacks: the six hooks have stubs and swap-stack-audit rows.

### 2.4 Manual repro (Store playpen or walker needed)
Put a toddler in the walker, order an adult to Take Out, and reset the adult (debug "Reset") while it walks to the
walker. Off: the walker's Take Out stays grey for good (save and reload keeps it). On: Take Out works again at the next
pie menu. Playpen: same with Take Out after the toddler shows Being Picked Up, or reset the outside Sim during Play.

## 3. `objfailmemohh`: household autonomy re-picks an unreachable object

### 3.1 Finding [verified, logs + decompiled]
EA's autonomy keeps no memory of an autonomous pick whose route failed (`Autonomy` only counts `NumRouteFailsPerHour` for
debug output), so a Sim re-picks the same unreachable object as soon as its score wins again. `objfailmemo` (docs/650)
fixes this for NPCs only. Measured for household Sims in §1: 891 (Sim, object) pairs with >= 3 failures, worst a toddler
re-picking one DollHouse 120 times in a run.

### 3.2 Fix
`objfailmemohh` reuses objfailmemo's memo and its autonomy-candidate hook (`AutRoomMemo.cs` ArmPairHook, search type
Autonomy only: pie menus, pushes, buff solves and social searches never pass there, so a player order is never
refused). For household and selected Sims, a failure counts only when it is structural: `NoPathToDestination` with no
blocker named (`ObjFailMemoCore.HhCounts`; a Sim, object or wall blocker, no destination (slot in use) and a locked
portal (privacy, a player lock) never count). Objects a motive depends on are never blocked: toilets, showers, baths,
sinks, fridges, beds, cribs, high chairs and potties (a busy toilet must never turn into an accident). The block uses
objfailmemo's tunables (2 failed attempts within 2 sim-h block the pair for 1 sim-h). Scope by `HhSharedCore.Scope`:
`objfailmemo` keeps NPCs (it is ON), `objfailmemohh` adds household and selected Sims, each alone.

Effect: the toddler stops walking up to the doll house it cannot reach for an hour of sim time and picks another fun
action; when the way opens the block lapses. Player orders on the same object run EA's code.

### 3.3 Proof status
Built from code + log evidence (891 household pairs in 256 runs), **not yet run in game**. Offline:
`node tools/selftest/kids/run.ts` (HhCounts cases, scope, autonomy-only refusal) and `tools/selftest/objfailmemo`
(unchanged, passes). Natural repro `objfailmemohh-natural` (Baseline-BP, Best household).

## 4. Siblings

Rule `tools/static/kids-flag-wait.semgrep.yml` (`kids-flag-wait-no-exit`): a loop whose body is only
`Simulator.Sleep(n)` and whose condition is a bare field or flag (`!`, `== null`, `!= null` allowed). Run with
`semgrep --no-git-ignore` (game-copy is git-ignored) over Sims3GameplaySystems, Sims3GameplayObjects and
Sims3StoreObjects: 40 hits.

| Hit | Verdict |
|---|---|
| PlaypenClassic 1163, 1392; WalkerClassic 661 | fixed here (§2 c, b, d); PlaypenClassic 759 (site a) has a body, found by reading the same class |
| PlaypenClassic 677, Seesaw 748 | docs/958 `siblingwaitcap` |
| Household 2441-2573 (7) | docs/958 `hhcreatecap` |
| Homework 938 (`HelpingSim != null`) | safe: the helper's `Cleanup` clears it (docs/559) |
| ToyOven 487 (`servingContainer.Parent != null`, child's toy oven) | lead: ends when animation event 110 moves the plate; a reset mid-exit is the only way out |
| BabyBasket 47 (`!ExitBabyBasket`) | lead: set by the carrying interaction; same shape as §2 |
| PingPongTable 317, Shower 650 (WooHoo), TattooChair 198, DJTurntable 347, BarAdvanced 358 | leads, out of this topic: another Sim's flag, same shape as §2 |
| FairyHouse 1655, StageLightObject 820, NonAnimatedDoor 552, ElevatorDoors 1565/1596, BoxOfMystery 561 | animation flags of the object itself; leads only if a log shows a stall |
| PrivateEyeInteractions 1069, CareerSelectionModel (3), SimBuilderTask (2), SimBuilderTaskSculpture, SculptingStation, AgingState, CASLogic, PhotographySubjects, GreetingCardTakePhotoHelper, TravelUtil, GameStates | UI, loading or engine-side flags; not Sim waits |

## 5. Not built (leads)
- The 2 % of home bus pickups that do not reach school (§1) need a run with the `actdelay` queue trace on the kids; the
  traced cases are queue redirections, not an EA bug.
- Toddler SocialInteractionB route failures (1,349): the toddler is the social target; owned by the social routing
  switches (standwaitsocial, socialreach).

## 6. Unbounded worlds
Both fixes are per Sim and per object (no world-size constants); the owner test queries 8 m around the object.
