# 986. Siblings of older fixes: six more bug shapes swept over the whole game (2026-12-05)

The question: which bug shapes behind the older fixes (proven in game, or ON by default) repeat elsewhere in EA's code?
The shapes already swept were left out: docs/905 (turn-queue head, re-pick with no failure memory, Cleanup skipping base,
world scan in a test, closest pick with no claim), docs/958 (loop logic, sleep loop with no exit, modify while iterating,
event listener with no remove), docs/967 (listener target) and docs/982 (null after a yield, Cleanup re-entry, exit
reasons cleared after a wait, Sim lists with no reset-safe remove).

Built on the Roslyn walker of docs/982 (branch `post/sib-1205`, merged here): `tools/static/sib-shapes/OldShapes.cs`
adds six rules. Fixes: `gnomegrabwalk`, `snoopleak` (household gate `oldsibhh`) and `disposebase2`,
**built from code, not yet run in game**. `gnomegrabwalk` and `snoopleak` are ON by default since docs/12341 (2026-12-23), with the
forced repros `gnomegrabwalk-force` and `snoopleak-force`; `disposebase2` is off. Counters 7440-7449.

## 1. Shapes chosen and where they come from

From `docs/registry.md` rows marked proven in game or ON by default (376 rows), grouped by what went wrong:

| Shape | Older fixes (seeds) | Effect |
|---|---|---|
| Handle field re-armed or replaced without releasing the old alarm / broadcaster / effect | sandwichalarm, serviceshowalarm, visitgreetalarm, tvsyncalarm, hottubseatposture, chocfountaingeyser, meltalarm, heartbrokenbcast, rummagebcast, playpentalkcast, spoilbroadcast, sciencefxstop, petharvestvfx, trashpileimport (13+) | duplicate alarms firing, leaked broadcasters and effects |
| Alarm handle thrown away (or never stored) while teardown removes a field nothing sets | (new, found by this sweep; the stored-alarm fixes above are its cousins) | the alarm cannot be cancelled and fires after its owner ended |
| Alarm kept in a field that no teardown removes | agingalarmcancel, butlerpayalarm, lifeguardsurvey, celebalarmnull, upgradefailalarm, weddingcancel | callback runs on an ended owner (script errors, wrong state) |
| `Dispose` override with no base call | disposebase (5 objects) | base teardown skipped: alarms, events, queued interactions, use lists stay |
| Random pick from a list that can be empty | prankditchempty, digsiteemptypick, spbucketindex | `ArgumentException("The list is empty.")`, the Sim is reset |
| Sim-level walk-style request never taken back | megaphonerun, dragoncurserun, vhomewalk, gohomewalk, turnrealwalk (5, three ON by default) | the Sim runs or sneaks for good (saved with the Sim) |

## 2. Rules and coverage [measured]

`dotnet run -c Release -- <out.tsv> <root>...` in `tools/static/sib-shapes` (output TSV kept outside git). Roslyn parses
9778 / 9778 decompiled files (0 with a parse error) and 868 / 868 `mods/` files, so every rule covers every file.

| Rule | What it matches | Hits EA / mods | Seed recall |
|---|---|---|---|
| `HANDLEREARM` | `F = AddAlarm*(..)` / `new *Broadcaster(..)` / `VisualEffect.Create(..)` into a field with no release, null-out or test of F before it in the method; tags `loop`, `multi` (another method assigns F), `never` (F never released in the file) | 1266 / 0 (alarm 622, vfx 483, bcast 161; `loop` 12, `multi,never` 15) | seed sites found: (Theatre/Stadium sandwich boards, VisitorWantsToComeIn, HotTubPosture, ChocolateFountain geyser, BuffHeartBroken/SocialCallback, TrashcanOutside rummage, PlaypenClassic, PreparedFood, ScienceResearchStation, ButlerSituation) |
| `ALARMDISCARD` | `AddAlarm*(..);` as a statement in a type that `RemoveAlarm`s an `AlarmHandle` field no AddAlarm ever sets | 19 / 0 | new rule; finds SnoopForClues (§3.2) |
| `ALARMNOTEARDOWN` | an alarm field whose owner argument is not `this`, in a type with teardown methods none of which (or their same-type helpers) removes it | 175 / 8 | AgingManager graduation alarms (agingalarmcancel), ButlerSituation |
| `DISPOSENOBASE` | `override` Dispose / OnDestroy / Destroy / OnDisposed / OnRemovedFromWorld / Shutdown with no `base.<same>()` | 58 / 0 | all 5 disposebase objects |
| `EMPTYPICK` | `RandomUtil.GetRandomObjectFromList(X)` or `X[0]` where the method never tests X's Count / Length / Any; tag `null-checked after` when EA tests the pick for null (EA expected "nothing" to give null, but the call throws) | 796 / 119 (20 tagged) | prankditchempty (`Door+PrankDoorbellDitch.Run`, tagged) |
| `WALKSTYLELEAK` | `<sim>.RequestWalkStyle(..)` (Sim or routing-component level; the interaction's own helper is released by its Cleanup) in a type with no `UnrequestWalkStyle` in a teardown or `finally` | 24 / 6 (mods: harness checks and interaction-level calls, no bug) | 4 of 5 (WakeWithMegaphone, PhantasmalCurse, GoToVirtualHomeInternal, GoHome; AcceptOfferToTurnReal is interaction-scoped) |

Real occurrences: the run logs (`~/dev/ts3-runs`, 1,309 phase dirs) record EA script errors only through ErrorTrap files
(44, all Motive / RequestState / ActiveTopic, none on these paths), and none of the fixed paths is logged by name. The
ranking below is by code reachability and effect, not by log counts.

## 3. Confirmed siblings, fixed (built from code, not yet run in game; the first two ON since docs/12341)

### 3.1 `gnomegrabwalk` (WALKSTYLELEAK; household with `oldsibhh`)

[verified, decompiled] `MagicGnomeBase.GrabAngryGnome.Run` requests Run for an on-duty firefighter, and its route event
`StartSneaking` requests Sneak. After the route EA takes back only the style the Sim walks in now:
`if (SimWalkStyle == Sneak) Unrequest(Sneak); else if (SimWalkStyle == Run) Unrequest(Run)`. A firefighter who also
sneaked keeps one of the two requests for good, and a Sim whose walk is set by something higher at that moment (a buff
or pregnancy walk) keeps Sneak; the request table is saved with the Sim. Fix as EA meant (release what Run asked for):
the Run swap counts Run and Sneak at Run start and, when Run ends (and in Cleanup for a reset, first one wins), releases
what Run added and did not take back. Uses `WsCount` of megaphonerun (WalkStyleLeak77.cs).
Counters: [7440] released, [7441] left (off / gate), [7442] errors.

### 3.2 `snoopleak` (WALKSTYLELEAK + ALARMDISCARD; household with `oldsibhh`)

[verified, decompiled] `PrivateEyeInteractions.SnoopForClues.Run` requests the snoop walk (Sneak) and takes it back only
after its `DoLoop`; a reset during the snoop leaves the Sim sneaking for good. Run also arms its "snoop finished" alarm
with `Actor.AddAlarm(..)` (AlwaysPersisted, on the Sim) and drops the handle; its Cleanup and loop call `RemoveAlarm()` on
`mSnoopDoneAlarm`, which nothing sets. When a snoop ends early (cancel, reset, or the loop's own timer first), the alarm
fires later and adds `ExitReason.Finished` to whatever the Sim does then, ending that interaction, a player's order
included. Fix as EA meant: when the snoop ends, the walk request Run added is released (as §3.1) and the Sim's pending
alarm whose callback is this interaction is removed (the alarm lookup of simresetalarms, `SraTimers`, SimResetAlarms.cs).
Counters: [7443] walk released, [7444] stray alarms removed, [7445] left, [7446] errors. A walk request left with the switch off counts in 7445 (until 12-24 it was counted in 7444 by mistake).

### 3.3 `disposebase2` (DISPOSENOBASE)

[verified, decompiled] Four more objects whose `Dispose` never calls the base: `MosquitoRepellent` (empty Dispose; the
can is destroyed when used up) and `FVShoppingRegister` (empty) skip `GameObject.Dispose`; `ClothingPedestal` skips
`ShoppingPedestal.Dispose` (its repeating on-sale alarm, then GameObject's); `PetBowlBottomless` skips `PetBowl.Dispose`
(the owner household's `HouseholdSimsChanged` handler stays on a dead bowl, then GameObject's). Fix: disposebase's
mechanism (Batch582eLogic.cs `DbRunBase`), one hook per target deriving from the target's base so `base.Dispose()` is
the base's. Object teardown, no Sim choice involved, so no household split (as disposebase).
Counters: [7447] base disposes run, [7448] seen with the switch off, [7449] errors.

Offline proof: `tools/selftest/oldsib1205` (11 checks of `OldSib1205Core`: who the fixes act for, how many requests are
left over), local build of ts3fixes with Roslyn on Linux and refs-resolve-check (0 unresolved). Harness check
`OldSib1205Check <switch> run|result` (repro `oldsib1205-check`): the pure rule with controls, and for the walk fixes a
live round trip on the selected Sim's request table.

## 4. Leads (not fixed)

| Rule | Where (decompiled) | Why not fixed |
|---|---|---|
| DISPOSENOBASE | `PinballMachine.cs:916`, `PinballMachineDecades.cs:916`, `BBallArcade.cs:533` | Dispose calls `base.Destroy()` instead of `base.Dispose()`; needs a read of what Destroy does from inside Dispose before choosing |
| DISPOSENOBASE | `ComboRabbitHole.cs:129` | skips `RabbitHole.Dispose`; combo buildings have their own mod area (ComboRabbitHole.cs); world objects, rarely deleted |
| DISPOSENOBASE | 19 `Buff*.Dispose(BuffManager)` | not a bug: `BuffInstance.Dispose` is empty |
| ALARMDISCARD | `GoboStageLight.cs:150` (`FireStageEvent`), `FishBowlBase.cs:935` (`OnStartup`, daily alarm), `SkillMeter.cs:376`, `Gig.cs:81`, `ResortManager.cs:1454-1459,2262`, `AgingState.cs:182` | owner is the object (purged at its Dispose) or a one-shot that only restores state; minor |
| HANDLEREARM | `Scarecrow.cs:270` (one alarm per bird, one handle), `Sim.cs:33724-33737` (GallopAround in a loop), `CareerEventManager.cs:158`, `AgingManager.cs:1769`, `BeekeepingBox.cs` Harvest.Run (`never`) | need caller reachability (does the method run twice before the first alarm fires); 1266 hits are mostly one-shot inits |
| ALARMNOTEARDOWN | `CelebrityManager` `mPaparazziCallOverAlarmHandle`, `Pregnancy` `PreggersAlarm` / `mContractionsAlarm`, `Theatre` show alarms | the owner argument of `GameObject.AddAlarm` overloads is implicit (`this`), which the rule reads as "not this": many hits are such; needs a semantic (typed) pass |
| EMPTYPICK (EA null-checks the pick) | `FutureDescendantService.cs:1860` (EP11 commercial lots may not exist), `DrillHole.cs:1163` (`objects[0]` on an empty array), `Teleporter.cs:805`, `StrayPets.cs:165`, `Sim.cs:3836/3874/4180` (GoShopping / GoToBookstore / GoToTheatre: the Test checks the count, so only a rabbit hole removed between Test and Run), `PetBed.cs:594`, `Recipe.cs:1067`, `NectarMaker.cs:757`, `BrainEnhancingMachinePro.cs:229`, `RoutineMachine.cs:1100,1193`, `RabbitholeFirefightingJob.cs:163`, `Sim.cs:59474,59866` | each needs a world where the list is empty; prankditchempty's catch-and-take-EA's-null-branch hook is the mechanism to reuse |
| WALKSTYLELEAK | `WalkerClassic.cs:396` (child Walk request, release not in the file), `LeadingHorsePosture.cs:253`, `BuffMalePregnancy.cs:70` | release may sit in another type (posture exit); swim requests (`SwimHere`, `EndScubaDive`, `Boat`, `Houseboat`, `WindSurfboard`) are released by `SwimmingInPool` [verified]; ghost / mummy / firefighter styles are permanent by design |

## 5. Rerun

```
cd tools/static/sib-shapes && dotnet run -c Release -- /tmp/hits.tsv <game-copy>/decompiled
dotnet run -c Release -- /tmp/hits-mods.tsv ../../../mods
grep -E '^(HANDLEREARM|ALARMDISCARD|ALARMNOTEARDOWN|DISPOSENOBASE|EMPTYPICK|WALKSTYLELEAK)' /tmp/hits.tsv
```
