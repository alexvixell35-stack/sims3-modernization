# 889. Stuck-loop sweep: waits, retries and flags that leave Sims stuck; `waitbound`

2026-12-11, branch `fix/stuckloops-1211`. Decompiled gameplay code (Roslyn walker) + the 12-11 trouble rank logs.
**Built from code, default off, NOT RUN in game.** Counters 6867-6877, ledger §952.

## 1. Rules (rerun free)

`tools/static/sib-shapes/StuckLoops.cs`, one rule per shape, syntax only, every hit needs a hand check:

```
cd tools/static/sib-shapes && dotnet run -c Release -- --stuck <out.tsv> game-copy/decompiled   (or mods/)
```

| Rule | Shape | Hits EA (9,778 files, 0 parse errors) | Hits mods (1,004 files) |
|---|---|---|---|
| `WAITNOBOUND` | 1: Sleep / Yield loop with no counter, exit reason or clock. Tags `other:<name>` (2: exit depends on another object), `event-only` (5: the awaited field is written in callbacks only), `guarded`, `jump` | 259 (162 gameplay, 36 Store, 61 UI / core) | 12 |
| `WAITEXITNARROW` | 5: `WaitForExitReason(float.MaxValue, ..)` | 3 | 0 |
| `RETRYNOCAP` | 3: plan / route / push in a loop with no counter | 31 (26 read an exit reason) | 0 |
| `RUNREPUSH` | 3: Run that pushes its own Singleton with no counter | 90 | 0 |
| `FLAGSTALE` | 4: `F = true` (or `F++`) .. yield .. `F = false`, not in a finally, no cleanup clear | 80 | 2 |
| `FOREACHMUT` / `FIRSTRET` | 6: mutate while iterating / first-item return | 1 / 0 | 0 / 1 |

Older rules cover parts of the same shapes (`ea-loop-logic.semgrep.yml`, `situ-stuck.astgrep.yml`,
`kids-flag-wait.semgrep.yml`, `inuse-siblings.semgrep.yml`); semgrep parses about a quarter of the decompile, this
pass parses all of it.

## 2. Log ranking

`npcstallend` lines of every `phase-*/ts3native-full.log` (8,980 lines). "cancel did not take" = EA's cancel reached a
Sim that sits in a wait with no exit test:

| Interaction | cancels that did not take | Wait found |
|---|---|---|
| WorkOut Strength | 344 | none by the rules (no hit in `AthleticGameObject`); lead, needs a step log (trouble rank 12-11) |
| Jam (Guitar 255, Piano 59, Drums 33, Bass 31) | 378 | `JamController.RemoveJammer` (§3.1) |
| SocialInteractionA/B | 44 | lane / door families (other branches) |
| TrashcanIndoor.EmptyTrash | 16 | `RouteToBestTrashCan` is bounded (one try a can); no wait found |
| Computer, Stereo, VisitCommunityLot, FollowerMeetUpAtPoint (7) ... | <= 14 each | `GoHereWithSituation` leader waits (§4) for the last |

## 3. Hits, hand-checked

Reachable = a path exists in ordinary play. Fixed = a switch on `upstream/main` (v0.3.4 default) or a fork branch.

### 3.1 Shape 1 / 2 / 5: waits

| Site | Wait | Reachable | Fixed | Impact |
|---|---|---|---|---|
| `JamController.RemoveJammer(Sim, true)` | `while (state != Playing)`, `while (state != Exited)` | yes: the update runs only for `mJammers[0]`'s play loop; a jammer reset inside the wait stays listed (callers null the instrument's controller first, so `Cleanup` skips it) | partly: `bandjam` (ON) stops one cause (Sweet Move on a leaver); `jamexitstuck` (fork branch `fix/jam-exit-1204`, not merged, not run) sweeps every 10 sim-min. **Built here: `waitbound`** | 378 failed cancels |
| `JamController.AddJammer` | `while (state == ReadyToPlay)` (reads the exit reason) | yes: two joiners alone after the first jammer was removed with no update | no. **Built here** | household Sims stand until cancelled; NPCs until npcstallend's 3 h |
| `Sim.ExtinguishSim.Run` | `while (!beExtinguished.OutfitReady)` | yes: the burning Sim's `BeExtinguished` ends first (reset, exit reason before `BeingPutOut`); the extinguisher is not cancellable then | no. **Built here** | rare, permanent (fire scenes: 9,515 routefail lines in 55 runs) |
| `ToyOven.Bake`, `BabyBasket`, `PingPong` B, `Shower.TakeShower`, `TattooChair`, `DJTurntable` | flag waits | yes | `flagwait` ON | - |
| `BarAdvanced.PutDownCarriedObjectHelper.Wait` | `while (!mHasExecuted)` | yes | `barputdownwait` ON | - |
| `Sim.SwitchOutfitHelper.Wait` | `while (!mReady)` | yes | `outfitwait*` | - |
| `BowlingLane`, `BoxOfDanger` statue line, `PicnicBasket.AsyncCleanup`, `Homework.GetHelpWithHomework`, `Stairs.OnPortalStart`, `Shower.WaitToLeaveShower`, `Pregnancy.HaveBabyHospital` | various | yes | `bowlinglane`, `statueline`, `picnicexit`, `homeworkhelp`, `stairdup82`, `showershare`, `birthroute` | - |
| `GoHereWithSituation.Pre{Car,Boat,HoverTrain}RouteCallback` | leader sleeps `while (mInteractionsLeft > 0 && Parent.IsRunning)` | yes when a follower's interaction leaves its queue with no callback | no (lead, follower / strand family owns `FollowerMeetUpAtPoint`) | 7 failed cancels, 32 stalls |
| `Counter.Clean` | `while (pet has JumpOffObject queued)` | yes with a cat on the counter whose queue does not advance | no (lead) | not seen in logs |
| `SpaceSimulator.WaitToLeaveSpaceSimulator` | `while (slot obstructed)` | yes (sibling of the shower wait) | no (lead) | not seen |
| `HackySack` (`UseCount > 0`), WooHoo in `TimeMachine` / `Sarcophagus` / `BoxOfMystery` / `BotMakingStation` (`UseCount > 1`) | wait for the partner to let go | only if the partner never leaves (a reset clears use lists) | no (lead) | not seen |
| `Hospital.CreateBabyWith.MakeBaby` / `AfterExitingRabbitHole`, `MagicianStageTricks`, `SocialWorker.ShiftKids`, `Seesaw`, `KaraokeMachine`, `MinorPet.Carry` | wait on another Sim's queue / state | not checked by hand | no (lead) | not seen |
| `ElevatorDoors.Open/Close`, `NonAnimatedDoor.AnimateDoor` | `while (mIsAnimating)` / `while (mIsMoving)` | no: both clear the flag in a `finally` | - | - |
| CAS / dialog waits (`Mirror`, `Dresser`, `Styling`, `ClothingPedestal` ..., 20 hits), `Household.Create*Household`, tasks (`Simulate`) | UI or world state | by design | - | - |

### 3.2 Shape 3: retries

`RETRYNOCAP` 31: 26 read an exit reason in the loop; the 5 others are `Terrain.GoHere` / `SurveyBeach` / `Lifeguard.Rescue`
(`while (mRoute != null)`: a tone change by the player sets a new route, by design) and `Trashcan.RouteToBestTrashCan`
(one try a can). `RUNREPUSH` 90: 12 sampled by signature, all partner-side pushes or next-item chains; none confirmed.
The confirmed retry bugs of older sweeps are fixed (`horsejumploop` ON, `subroutefail`, `autonomyfailcooldown`,
`objfailmemo`). **No new reachable uncapped retry found.**

### 3.3 Shape 4: flags

| Site | Flag | Reachable | Fixed |
|---|---|---|---|
| jam controller `mJammers` entry of a Sim reset inside `RemoveJammer(sim, true)` | listed for good | yes (§3.1) | **built here** (root: the entry is dropped when the call ends by an exception) |
| `Lot.PlanRouteIntoLot` entry cache | stale entry | yes | `intolotcache` (fork branch `intolotcache-1211`) |
| `FoosballTable` `IsYielding[]`, `SwitchTeamIsInProgress`, `NumSimsRoutingToTable` | gate tests only (no wait), reset by `CleanupTable` when the table empties | no stuck Sim | - |
| `GenericPrivacySituation.mWaitingForShooedSimsToLeave`, `Vehicle.PutIn` `SimIsGettingIn`, `Homework` | - | yes | `privacyshoo` (off), `boattrip`, `homeworkhelp` |
| 60+ interaction-local flags (`mAddedMotiveDelta`, `mIsInWardrobe` ...) | die with the interaction | no | - |
| object flags not checked by hand: `Whiteboard.PresentationInProgress`, `InventionWorkbench.mIsMakingFrankensim`, `ChocolateFountain.mBeingCleaned`, `MoodLamp.mFairyUsingLamp`, `Door.IsUpgrading`, contest `mSomeoneIsRoutingCount`, `AlarmClock.IsRinging` | may stay set after a reset | not checked | lead |

### 3.4 Shape 6

`FOREACHMUT` 1: `ResortManager.RefreshVIPRooms` (fixed, `viproomrefresh` ON). `FIRSTRET` 0 in EA.

### 3.5 Our mods

`WAITNOBOUND` 12 after the clock words (was 33: 21 were real-time capped): 9 task loops (`Simulate`, generation
tested), `RouteBackoff.StepAside` (real-time cap in the body), `CastFillRun` (EA's own `IsProcessing` wait, CAS only),
`UfBreakDrain` (drains a queue). `FLAGSTALE` 2: `EpBatch4Logic` (a mirror of EA's body), a test handler. `FIRSTRET` 1:
`CloudedMapTag.MtProbe` (a probe). One flaw found and fixed:

- **`FlagWait.cs` `sFwRunning`** (shape 4, our own): the watcher task clears the flag in its `finally`; a task
  destroyed with its world may never run it [inferred: FlagWait's own comment notes finally blocks that do not run],
  after which no watcher starts again in that session and flagwait is dead without a sign. Fix (no switch, our own
  code, same results while the watcher lives): each pass stamps the sim clock; a registration that finds the stamp
  older than 600 ticks, or ahead of the clock (another world), starts a new watcher, and a generation number ends
  the old one if it still runs. `WaitBoundCore.WatcherDead`, shared with `waitbound`.

## 4. `waitbound` / `waitboundhh`

Files `WaitBound.cs`, `WaitBoundCore.cs` (pure rules). Tunables `kWaitBound`, `kWaitBoundHh` (both False),
`kWaitBoundJamMinutes` 20, `kWaitBoundExtinguishMarginMinutes` 15, and flagwait's `kFlagWaitGraceMinutes` 1.
Hooks (installed from `ApplyTuned` only when `waitbound` is on at load): `JamController.RemoveJammer(Sim, bool)`
(chains over bandjam's hook), `JamController.AddJammer`, `Sim+ExtinguishSim.Run`. EA's bodies stay; the wrappers
register the wait with one watcher task (every 30 ticks, alive only while a wait is registered).

| Wait | Watcher acts when | Action (EA's own exit path) |
|---|---|---|
| jam leave | the update cannot run for 1 sim-min (first entry dead, or not in its play loop), or the wait held 20 sim-min | a dead first entry is dropped as `RemoveJammer(sim, false)` does (Exited, off the list, sound stopped with the last), so the next jammer's events run the update; otherwise the leaver gets the update's write (PendingExit -> Exited, sweet move -> Playing) |
| jam join | same test, for a joiner in ReadyToPlay with two or more listed | dead first entry dropped; a joiner that is first gets `SetToPlaying` (EA's lone-jammer exit), the others then get EA's update |
| extinguish | the burning Sim no longer runs its `BeExtinguished` for 1 sim-min, or `kTimeToExtinguishSim` (EA, 15) + 15 sim-min since `BeingPutOut` | `OutfitReady = true` (the one-shot's write) |
| leaver reset inside the wait | `RemoveJammer(sim, true)` ends by an exception (or the watcher finds the registration orphaned) | that Sim's entry is dropped (the removal EA's code makes after the wait) |

Dead entry (`WaitBoundCore.Ghost`): Sim gone; or, past the gig set-up states, its Sim runs something else; or it
plays that instrument in another jam. Never: a registered leaver, a set-up state (Routing, WarmingUp, RequstIdle),
a loop-state entry still in its jam (a leaver resumed from a save has no registration).

**Timeouts.** EA has no bound on these waits. Nearest EA values: the play loop that normally ends the jam waits (one
event 200 a loop), `kTimeToExtinguishSim` (used as the base of the extinguish cap), and
`Tuning.LongestWatcherWaitTimeMinutes` (120, the listeners' wait that follows `StopPlaying`; not reused: a state the
update writes within one loop is not a 2 h wait). Grace and jam cap are flagwait's and jamexitstuck's values.

**Where results differ from EA.** Only in states EA never leaves: a leaver, joiner or extinguisher that would stand
for good goes on with EA's code after the loop (exit animation, removal, exit reason). A dropped dead entry no longer
counts in `NumJammers` and no longer holds the jam sound.

**Movement rules.** No route, teleport, clip, lock or order is touched; nobody is moved.

**Works with.** bandjam (hook chained, its sound stop still runs after ours); jamexitstuck (its 20 sim-min sweep
finds nothing once the wait ended; both write the same values); npcstallend / npcloopexit (their cancel now takes:
the jam head leaves); flagwait (shared `FlagWaitCore.Step`, grace tunable and watcher liveness rule); outfitwait
(the burning Sim's outfit helper has its own bound).

### 4.1 Pre-mortem

| Failure | Guard |
|---|---|
| A live jammer taken for dead and dropped: it would hang in its own later leave | ghost rule needs the Sim running something else / another jam, for the whole grace, and only the first entry in front of a registered waiter is ever dropped; registered leavers (in scope or not), set-up states and resumed leavers are exempt; a dropped Sim's `RemoveJammer` returns at once (EA: `jamInfo == null`) |
| Writing Exited while EA's update also runs | same value EA writes; the loop only compares |
| `SetToPlaying` on a joiner while another jammer plays | only for the first entry (nobody plays before it) or at the cap |
| Hook cost on every jam | one small entry a call; the watcher sleeps 30 ticks and ends with the last entry |
| Reset inside our wrapper: finally may not run | the watcher drops an orphaned registration after two passes and the entry with it |
| `OutfitReady` written early | only at the cap or with the writer gone; EA then switches the outfit without the prepared one (its own `SwitchToOutfitWithoutSpin`) |
| Saved game with a Sim inside the wait | hooks yield: stub remap rows in `swap-stack-audit.csv`; a resumed wait is not registered (runs as EA) |
| Enum values differ in another game version | checked against `JamInfo.PlayState` at patch time, else not patched |

### 4.2 Static review

- Selftest `tools/selftest/waitbound`: a model of EA's controller (list, update tied to the first entry's play loop,
  the two loops) run with and without the watcher: EA alone hangs in every stuck state and the watcher is silent in
  every live one; 22 hand mutants of `WaitBoundCore`, all caught.
- `check-live-map` (892 hooks), `refs-resolve-check` (0 unresolved), `tuned-gate-check` (0 gated installs outside
  ApplyTuned), `swap-stack-audit`, `fix-repro-check` pass.
- Not covered offline: the glue in `WaitBound.cs` (reflection on `mJammers`, `SetToPlaying`, `StopSoundArray`,
  `kTimeToExtinguishSim`; `CurrentInteraction.Target == instrument` as the "still in its jam" test).

### 4.3 Proof status

Built from code, not yet run in game. Repro `waitbound-check` (hooks live, rule, counters). No forced repro: the
stuck state needs a jammer reset inside a wait that normally lasts one play loop. Held jobs (Isla Paradiso soak
pair, npcstallendlog on): `stuckloops1211off` / `stuckloops1211on`; judge by `cancel did not take` Jam lines off
against on, the waitbound counters and errors 0.

## 5. Leads (not built)

1. WorkOut Strength "cancel did not take" (344): no unbounded wait in `AthleticGameObject` by these rules.
2. `GoHereWithSituation` leader waits (`mInteractionsLeft`, `mSimsRouting`): bound by `Parent.IsRunning` only.
3. `Counter.Clean` pet wait, `SpaceSimulator.WaitToLeaveSpaceSimulator`, `UseCount` waits (HackySack, WooHoo objects).
4. Object flags of §3.3 last row.
5. A forced jam repro: two jammers, the first one's instrument controller nulled and the Sim reset (the end state of
   a reset inside the wait), then the second cancelled: off hangs, on drops the entry. Needs an agent handler that
   starts a real jam; not written (cannot be checked without a game run).
