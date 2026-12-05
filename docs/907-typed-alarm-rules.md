# 907. Typed alarm rules: the docs/986 alarm hits triaged, three stray-alarm fixes and disposebase3 (2026-12-05)

docs/986 swept the alarm / handler bug shapes of the older fixes with a syntax-only walker. Its three alarm rules left large
untriaged sets: `HANDLEREARM` 1266 EA hits, `ALARMNOTEARDOWN` 175, `ALARMDISCARD` 19. This doc makes the rules typed,
triages every hit with the tool, and fixes the confirmed reachable ones. Builds on PR #945 (branch `post/oldsib-1205`).
Fixes `alarmteardown2` (household gate `alarmteardown2hh`), `beehivealarm` and `disposebase3`, all default off, **built from code, not yet
run in game**. Counters 7520-7531 (range 7520-7559).

## 1. The typed pass [measured]

`tools/static/sib-shapes/TypedAlarms.cs`, run as
`dotnet run -c Release -- --typed <out.tsv> <decompiled-root> <game-assemblies-dir>` (about a minute). It builds one Roslyn
compilation of all 9778 decompiled files against the game's own mscorlib / System / System.Xml. 98.9 % of the
invocations resolve (313,575 of 317,165), so every `AddAlarm*`, callback and field becomes a symbol. On top of that it
builds a whole-program call graph (calls and method-group delegates, with virtual dispatch through overridden methods).
Facts per stored acquisition `F = AddAlarm* / new *Broadcaster / VisualEffect.Create`:

| Fact | How |
|---|---|
| owner | `GameObject.AddAlarm*` wrapper: its receiver (`this` when implicit); `AlarmManager.AddAlarm*`: the `objectRef` argument (`null` = global). A `this` owner on a GameObject type is purged by `GameObject.Dispose` (`AlarmManager.OnDispose`) [verified, decompiled] |
| repeat | `AddAlarmRepeating` / `AddAlarmDay` vs one-shot (`AddAlarmDayNonRepeating` is one-shot) |
| can the method run again while the old handle is live | `ctor`; `once` (all arming methods are lifecycle entries: OnStartup / OnLoad / PostLoad / Startup family, ctor or load, not both); `self` (reached only from the one-shot callback of an alarm stored in F: the old one fired); `inter` (an interaction's method, no loop, no other arming method: one run per instance); `released` (a helper called earlier in the method reaches a release of F, e.g. `RemoveAlarms()`); otherwise `may` |
| loop | assignment in a loop with no break / return after it and not on the loop's own element, or the method called in a loop on the same instance |
| selfrepeat | the callback of a *repeating* alarm kept in F overwrites F without releasing it (the repeating alarm can no longer be removed) |
| effect | what the callback reaches in 3 call levels: `ends` (AddExitReason / Cancel* / Exit on a Sim or interaction), `push`, `destroy`, `inst` (runs on the field's own object, not purged by its owner) |

New typed rule `WRONGMANAGER`: a field armed through the `GameObject.AddAlarm*` wrapper on an object that is not a Sim
(filed in the lot's AlarmManager when the object is on a lot) and removed with `AlarmManager.Global.RemoveAlarm`, or armed
on Global and removed through the wrapper. Handles are per manager (`new AlarmHandle(mLotId, ++mAlarmCounter)`, removal is
a lookup in the manager's own table) [verified, decompiled], so the remove does nothing and the alarm keeps running. It
came out of the BeekeepingBox lead.

`ALARMNOTEARDOWN` typed drops a field when every alarm stored in it is owned by `this` on a GameObject type (purged), when a
teardown of the type or its bases reaches a release of F in 3 levels (whole program), or when every alarm is a one-shot
whose callback clears F. `ALARMDISCARD` typed drops a discarded alarm owned by `this` on a GameObject type unless its
callback ends an action.

| Rule | Syntax (docs/986) | Typed rows | Dropped by type facts | Left |
|---|---|---|---|---|
| HANDLEREARM | 1266 | 1323 (fields reached through a qualifier now resolve) | 624: interaction once 263, lifecycle once 164, released by a helper first 124, ctor 42, self re-arm 31 | 699 (alarm 358, broadcaster 83, effect 258); `loop` 10; callback `ends`/`destroy` 58 |
| ALARMNOTEARDOWN | 175 (owner not `this`) | 818 alarm fields with a teardown | purged by owner 260, released by a teardown 435, one-shot clears itself 45 | 78 (6 in interactions) |
| ALARMDISCARD | 19 | 15 | purged by owner 5 | 10 |
| WRONGMANAGER (new, typed) | - | 16 | - | 16, 3 bugs (1 here §3.2, 2 in PR #947) |

## 2. Triage [verified, decompiled]

Ranked by effect: alarms that fire on an ended owner or end a Sim's current action first, then leaks that grow saves.

| Hit | Verdict |
|---|---|
| `MetaRabbitHoleInteraction.Run` `mNPCFinishedWaitingAlarm` (ALARMNOTEARDOWN, interaction) | **bug, fixed** §3.1: never removed; ends the Sim's later action |
| `EnterRabbitHoleWithDate.Run` same field (HANDLEREARM `multi,never`) | **bug, fixed** §3.1 |
| `EnterAndExitRabbitHole.InRabbitHole` `mFinishedAlarm` | **bug, fixed** §3.1 |
| `Sprinkler.PlayWithSprinkler.Run` `mJumpAlarm` (owner null, self re-arming) | **bug, fixed** §3.1 (reset path) |
| `PinballMachine` / `PinballMachineDecades` / `BBallArcade` `Dispose` (docs/986 lead) | **bug, fixed** §3.2 |
| `Crib_ReadToSleep.AlarmCallback`, `ElectroDanceSphere.Spin.Run`, `CaregiverRoutingMonitor.StartAlarm`, `AgeUpNpcSituation.Init`, `PlayDateManager` | not bugs: released by a helper / guarded by the caller / callback removes first (the typed `released` gate now drops the first kind) |
| `Sim.GallopAround.Run` stages / rider motives / follow broadcaster (docs/986 lead) | not a bug: armed only on the first loop pass (`flag2`), broadcaster disposed by `CleanupBroadcaster` every pass |
| `CareerEventManager.RollForEvent:158` (lead) | not a bug: `break` right after the assignment (typed loop fact now drops it) |
| `AgingManager.DayPassedCallback:1769` (lead) | not a bug: one field per AgingState of the loop (typed loop fact now drops it) |
| `Scarecrow.DoReactions:270` (lead) | one handle for N one-shot alarms owned by the scarecrow (purged at Dispose); every callback ends panic for all birds at once: harmless |
| `Sim.DescribeRadicalIdea.CreateSpeechBalloon` | not a bug: guarded by `mCurrentIcon == -1` |
| `Lot.UpdateCheckMailTimer` / `UpdateEmptyTrashTimer` / `UpdateGardenOutsideTimer` (`loop,multi`) | lot-owned one-shots re-armed from their own callbacks; purged with the lot; not reachable twice while live in the code read |
| `BeekeepingBox` Harvest (lead) | **bug, fixed** §3.2: the real fault is ProduceHoney's wrong-manager remove; Harvest then arms a second repeating alarm |
| WRONGMANAGER `BowlingLane.StopTimers`, `CrowdMonster.ProcessEvent` | bugs, fixed by `bowlcosmicalarm` / `crowdendalarm` in PR #947 (docs/926) |
| WRONGMANAGER `PushableStatue` Fade / DestroyDirectionIndicator, `CrowdMonster.CleanUpCrowd` | the one-shot alarm removes its own handle from inside its callback (it fired already): harmless |
| WRONGMANAGER in `Dispose` / `Destroy` (CityHall, ShowStage, RelicStoreRegister, CrowdMonster, RecycleBinOutdoor, RabbitHolePartnershipDeed) | owner `this`: `GameObject.Dispose` purges both managers (`AlarmManager.Global.OnDispose`, `mLotCurrent.AlarmManager.OnDispose`); `RabbitHolePartnershipDeed.ImportContent` re-arms on a fresh object: left |
| ALARMDISCARD `ResortManager.Startup:1454-1459,2262` (lead) | not a bug: once per world, on `AlarmManager.Global` (the world's manager, rebuilt per world) |
| ALARMDISCARD `GoboStageLight:150`, `FishBowlBase:935`, `Sim` idle timers | owner `this` on a GameObject: purged at Dispose (typed drop) |
| ALARMDISCARD `Commands.ShowSimStats`, `Sim.MakeWorldNpcSimsGoInsideHome` | cheat command; one-shot idle push for world NPCs: minor, left |
| `SkillMeter:376`, `Gig:81`, `AgingState:182` (leads) | no longer listed by the typed rules (owner purge or one-shot self clear) |
| `ComboRabbitHole.Dispose` skips `RabbitHole.Dispose` (lead) | not fixed: `RabbitHole.Dispose` calls `RealEstateManager.OnRabbitHoleDispose`, which force-sells every household's real-estate stake in that building (`SellProperty`, with a notice), and re-initialises `MetaAutonomyManager`. Whether a combo's `Dispose` also runs outside a player delete (world unload, travel) cannot be settled from the code, so even off by default the fix could sell a player's combo property on a path nobody has run. Needs an Edit Town plus travel run first |

All 58 `may` rows whose callback ends an action or destroys something were read (tool-pointed lines only). One more bug
(GypsyCaravan `ExitCaravanAlarm`, §3.1). The rest are not bugs: re-armed only from the alarm's own fired callback, guarded
by a state test the rule does not read (`IsTurnedOn`, `IsGatheringActive`, `mCurrentIcon`, `HasAutoDestroyAlarm`, a
`== kInvalidHandle` test elsewhere), set once per situation state or per object, released in a teardown, or the old alarm
is owned by an object the new path destroys (SculptureComponent melt: the sculpture is destroyed when it melts, which
purges its alarms). `PerformanceCareer.mGotoGigAlarm` keeps only the last gig's handle, but the earlier alarms are each
gig's own push and `PushToGigLocation` looks up today's gig, so nothing wrong happens. The other 641 rows (callbacks that
touch only the object's own state) stay ranked in the tool output (TSV outside git).

## 3. Fixes (default off, built from code, not yet run in game)

### 3.1 `alarmteardown2` (household gate `alarmteardown2hh`)

- `RabbitHole.MetaRabbitHoleInteraction.Run` (the meta-autonomy venue visits: AutonomouslyShopInRabbitHole, GoToCityHall,
  AttendShow, AttendGame, VisitHospital, GoForMealInRestaurant; and EnterRabbitHoleWithDate) arms
  `mNPCFinishedWaitingAlarm = Target.AddAlarm(hours, TimerFinished, DeleteOnReset)` and runs `DoLoop(ExitReason.Default)`.
  Nothing removes the alarm. When the visit ends early (a cancel, a higher-priority push, a reset), it fires hours later
  on the rabbit hole and `TimerFinished` adds `ExitReason.Finished` to whatever the Sim does then, ending it: the
  snoopleak effect (docs/986 §3.2) on every venue NPC.
- `RabbitHole.EnterAndExitRabbitHole.InRabbitHole`: the same with `mFinishedAlarm` (30 minutes, `TimeToLeaveCallback`).
- `Sprinkler.PlayWithSprinkler.Run`: `mJumpAlarm` on the lot's manager, owner null, removed only after `DoLoop` on the
  normal path; `JumpOverSprinkler` re-arms itself. A reset during the play leaves a timer re-arming every few minutes on
  the dead interaction for the rest of the session (NeverPersisted, so it does not grow saves).

- `GypsyCaravan.HaveFortuneTold.InRabbitHole` arms four alarms on Global (owner the Sim, AlwaysPersisted). Its normal
  end removes all four; its `Cleanup` (the reset path) removes three and forgets `ExitCaravanAlarm`, whose callback
  `Actor.AddExitReason(Finished)` then ends the Sim's next action (found by reading the action-ending HANDLEREARM rows).

Fix as EA meant: at the interaction's end (Cleanup runs on every end and after a reset) the stored alarm, if still pending
(`GetTimeLeft > 0`), is removed with EA's own call and the field reset. The generic `MetaRabbitHoleInteraction<,>` cannot
be swapped once for all closed types, so the check runs at the end of `InteractionInstance.Cleanup` (every override chains
to it). That method is already swapped by `cleanupvfx` (`B12CvHook`, Batch592Logic.cs), so the check is called from that
hook rather than from a second swap; it looks up the meta field once per interaction type (cached; `IImmediateInteraction`
skipped). The gypsy caravan hook is on `HaveFortuneTold.Cleanup` (household with the gate, like the rabbit holes). The sprinkler hook is on
`PlayWithSprinkler.Cleanup` (the pet variant chains to it) and acts for every Sim (nothing visible changes); the rabbit-hole
removal acts for NPCs, and for household and selected Sims only with `alarmteardown2hh` (a later order is no longer cut
short). Counters: [7520] rabbit-hole alarms removed, [7521] left (off or gate), [7522] errors, [7523] sprinkler alarms
removed, [7524] left (off), [7525] errors.

### 3.2 `beehivealarm` (WRONGMANAGER)

`BeekeepingBox.ProduceHoney` stops its repeating "Produce Honey" alarm with `AlarmManager.Global.RemoveAlarm` when the
store is full, but the box armed it through the wrapper (the lot's manager). The alarm keeps running; `Harvest.Run` then
arms a new one (`flag2`: the store was full). Every full-then-harvest cycle adds one more repeating alarm (AlwaysPersisted:
saved with the box), so honey comes N times as fast after N cycles: an EA bug, not a design. Fix as EA meant: the hook
reads the handle before EA's code and, when EA cleared it, removes it again through the box's own wrapper. Object timer,
no Sim choice: no household split. Saves that already hold duplicates keep them (no save work). Counters: [7529] old
alarms removed in the right manager, [7530] seen with the switch off, [7531] errors.

The same shape on `BowlingLane.StopTimers` (a saved cosmic on / off pair per lane reset) and `CrowdMonster.ProcessEvent`
(a show's crowd cleared mid-show, then a null dereference in the alarm callback) is fixed by `bowlcosmicalarm` and
`crowdendalarm` in PR #947 (docs/926), which also swaps those two methods; this PR leaves them alone so no method is
swapped twice.

### 3.3 `disposebase3`

`PinballMachine`, `PinballMachineDecades` and `BBallArcade` end `Dispose` with `base.Destroy()`: a non-virtual call to
`GameObject.Destroy` (unparent, destroy contained objects, then `ScriptObject.Destroy`: out of the object manager,
`Simulator.DestroyObject`). `GameObject.Dispose` never runs: Sims' queued interactions on the deleted machine are not
purged, alarms it owns (repair, `AlarmManager.OnDispose`) and its components stay, `kEventObjectDisposed` is never sent.
The `Destroy` call stays as EA wrote it (vanilla runs it, and an ordinary deleted object goes through Destroy then
Dispose); after it `GameObject.Dispose` runs, by disposebase's mechanism (Batch582eLogic). No Sim choice involved, so no
household split. Counters: [7526] base disposes run, [7527] seen with the switch off, [7528] errors.

Offline proof: `tools/selftest/alarmsib1205` (12 checks of `AlarmSib1205Core`: who the fix acts for, which handles count
as stray, when an old handle is removed again), local build of ts3fixes with Roslyn on Linux, refs-resolve-check (0 unresolved). Harness check
`AlarmSib1205Check <alarmteardown2|beehivealarm|disposebase3> run|result` (pure rule with controls; the meta field lookup on the live
types). No spool job: the stray rabbit-hole alarm needs a venue NPC cancelled mid-visit and a wait of hours, which the
harness cannot force yet.

## 4. Rerun

```
cd tools/static/sib-shapes
dotnet run -c Release -- --typed /tmp/typed.tsv <game-copy>/decompiled <game-copy>/assemblies
awk -F'\t' '$5=="keep"' /tmp/typed.tsv | sort -t$'\t' -k6,6nr | head -50
```
