# 1016. Our hook frames on saved Sim stacks: removing and updating the mod

2026-12-14. Static only: no game run, no build. Builds on docs/242 (saved stacks), docs/293 (frame layout) and docs/576 (saved delegates). Ledger: docs/51 §952.

Marks: **[verified]** = read in the game's managed code or our source, or measured in the named run; **[inferred]** = our reading.

## 1. Answer

- A save does hold names of our hook classes, for Sims that sleep inside a hooked method. It holds no object of ours from that [verified for the frame record; locals with our own types were not searched for].
- Removing the mod: the save loads, but each Sim saved inside such a method is reset once. Its stack is thrown away, household Sims included: the load code has no exemption [verified].
- Measured once, on the 2026-11-06 package: 35 refused tasks on BP and 12 on IP, one household Sim on each (docs/242 §7) [verified].
- v0.3.4 and the v0.3.5 branch are expected to be much worse. `VnInst.RunHook` (CloudedVenues.cs) wraps `InteractionInstance.RunInteractionWithoutCleanup`, which the interaction queue calls for each interaction it runs. The hook is installed even with `kCloudedVenues` off [verified]. So nearly every Sim who is doing something when the player saves would be reset after removal [inferred, not measured].
- Delegates are a separate risk: §5.

## 2. What the game writes and reads

`TaskStateCollection`, `SavedTaskContext`, `TaskControl`, `TaskFrame`, `PersistWriter`, `PersistReader`, `ScriptObjectGroup` and the delegate formatters have the same lines in the Steam 1.67 and EA 1.69 ScriptCore (compared class by class, member order ignored) [verified]. Everything in this section holds for both.

- Per frame: an index into a method table, five offsets (instruction, stack, value stack, return value, arguments), `this`, arguments and locals as typed fields, the evaluation stack.
- Per method in the table: declaring type, name, parameter types, and a checksum of the IL.
- `SwapMethod` keeps the target's name but copies our class word, so a hooked method leaves two bad records:

| Frame | Written as | Checksum |
|---|---|---|
| hook body | our class + the game's method name | our IL |
| stub (the game's IL) | our class + our stub name | the game's original IL |

- At load, one frame without a method discards the whole task. The proxy's `PreSimulate` then resets the object. `InteractionQueue` clears its list in its own reset, so the running interaction and the queued ones are lost [inferred: the path from the object reset to the queue reset was not followed].

| Load with | Result |
|---|---|
| the same version | hook frames resolve, or `savedstacks` remaps them; run to run 4-16 tasks refused on BP, no household Sim on the final package (docs/242 §7) [verified 2026-11-06, not repeated since] |
| a newer version, hook body unchanged | as the same version [inferred] |
| a newer version, hook body changed or hook gone | those Sims are reset once (28 on BP, 4 on IP, one household Sim on BP) [verified 2026-11-06] |
| without the mod | every Sim with a frame of ours is reset once; the save loads, no new script errors [verified 2026-11-06; save portability arm D 2026-11-19 loads and plays 10 min, resets not counted] |

## 3. Which hooks

`docs/data/swap-stack-audit.csv`: 918 of 1,518 swaps in v0.3.4 and 950 of 1,570 on `release/v035` are marked "can yield". That is an upper bound: the reach is wide on purpose, and some of these swaps are installed only with a switch. The ones that matter:

| Hook | Target | First release that has it (of those checked) | A Sim asleep inside |
|---|---|---|---|
| `VnInst` | `InteractionInstance.RunInteractionWithoutCleanup` | v0.3.4 | always, while an interaction runs |
| `LoopIdleHook` (earlier `LoopIdleBridgeHook` and others) | `Sim.LoopIdle` | v0.3.0 | often |
| `BuRouteHook` | `SimRoutingComponent.DoRoute` | v0.3.2 (an earlier logging hook sat there up to v0.2.9) | often |
| `FvRouteHook` | `SimRoutingComponent.DoRouteWithFollowers` | v0.3.4 | often |
| `SfHook` | `InteractionInstance.WaitForSyncComplete` | v0.3.0 | often, socials |
| `SyncWaitHook`, `ReceiveHook` | the social sync wait and receive | v0.3.0 | often, socials |
| `SrSetupHook`, `SwStepHook` | `SocialInteraction.SetupTwoPersonSocial` | v0.3.0 / v0.3.2 | rare to often |
| `RwRadialHook` | `Sim.RouteToObjectRadialRange` | v0.3.3 | often |
| the remaining rows | single interactions, tests, cleanups | various | rare |

The likelihood column is [inferred] from the targets. `WpSimHook` (`DoInteraction`, `WaitForExitReason`) and `LsWaitHook` are not in the list: their switches are off by default and then nothing is installed [verified in source]. docs/242 removed the logging hook on `DoRoute` for this very reason; `BuRouteHook` put a hook back there.

NRaas and other script mods: not compared. Their source is not on the machine this was written on. docs/24 only records that no mod was found that keeps a saved frame across a method swap.

## 4. What we promise players

README "Save safety", docs/FAQ.md and docs/PLAYERS.md say three things:

- "Nothing of ours is stored in your saves": not strictly true. Names of our hook classes are stored, in stack frames and in saved delegates [verified]. No data of ours is stored through them.
- "Your saves keep loading": still true by every test so far, but the last test was v0.3.0, before `VnInst`.
- "Remove it any time ... and play on": leaves out that Sims busy at the save start over once.

Corrected in v0.3.5 (2026-12-14): the three files now say that no data of ours is in a save, but that names of our functions can be. First suggestion: "Your save keeps loading. Sims who were in the middle of something when you saved may stop and start over once, after you remove the mod and sometimes after an update."

## 5. Saved delegates (docs/576): check this too

A saved alarm whose callback is a hooked method also names our class. `swapdelegates` repairs that at load, but only while the mod is installed. Without it the type is not found, the delegate loads as null and the alarm is dropped for good, not just once [inferred from docs/576 §1, whose steps are verified]. docs/576 calls `Pregnancy.HaveTheBaby` safe through inheritance, and that needs our class to exist. Whether the game sets that alarm again after a load without the mod was not checked. It should be checked before anyone repeats "remove it any time".

### Answer (2026-12-14): proven loss, static plus real saves, not yet run in the game

- **What is stored** [verified, IL, EA 1.69 and Steam 1.67]: `DelegateFormatter.Write` stores target and method; `PersistWriter` stores the method as `DeclaringType`, name and parameter types. `SwapMethod` copies the hook's class word, so the class stored is ours and the name is EA's. The save classes and `Pregnancy` are the same in both versions.
- **Load without our class** [verified, IL]: no type, no method, `Precreate` returns null without an exception, and `AlarmManager.Read` skips a timer with a null callback. Removing the mod, or an update that renames or drops the hook class, ends the same way.
- **Real saves** [verified]: `SaveReload-BP-earc-v035` and `Repro-MbxS-1` hold our class names in the class table, among them `B13PtHook`, `GoToWorkStaleHook`, `SpbSpoilHook` and `W86TimerHook` (the second also `AsHoneyHook`). `Baseline-BP` (vanilla) holds none. The names alone do not say whether a delegate or a frame put them there.

| Hooked alarm | First release | Lost without the mod | Set again by EA |
|---|---|---|---|
| `Plant.EvaluatePlantGrowth` | v0.3.0 | the daily growth check of every plant in the save, household gardens included | no: set only in `Plant.OnCreation`; a load runs `OnLoad` instead [verified] |
| `Pregnancy.HaveTheBaby` | v0.3.0 | the birth, only if saved in the 1-minute retry window | not at load; `Continue` sets it when the Sim is created again |
| `PreparedFood.ForceSpoil` | v0.3.0 | that food does not spoil | not at load |
| `ActiveTimerNode.TimerCallback` | v0.3.0 | the timer of that wish | not at load |
| `Occupation.RegularWorkDayGoToWorkHandle` (through `Career`) | v0.3.0 | one trip to work or school, if saved between the 2-hour notice and the trip | yes, next work day |
| `BeekeepingBox.ProduceHoney` | v0.3.4 | honey of that box | at harvest, char change or reset |
| `Career.SkippingWorkCallback`, medical and police beeper alarms | v0.3.4 | one skipped-work check or beeper event | next work day [inferred] |
| NPC trick-or-treaters, NPC holiday party, `Gig.PrepareVenueForShow`, visitor, picnic, snoop and sandwich-board alarms | v0.3.0 to v0.3.4 | that one event | not checked one by one |

No aging or bill alarm came up in the cross-match of our `Patch` calls with `docs/data/alarm-callback-census.csv`. The match reads literal method names only, so a hook installed from a list could be missed.

**Pregnancy.** The hourly alarm (`HourlyCallback`) and the contraction alarm are not hooked, so they survive. The last hour calls `HaveTheBaby` directly. A `HaveTheBaby` alarm exists only for one sim minute: after a birth interaction ended without a baby (`HaveBabyHospital`, `HaveBabyHome`, `HaveLitter` `Cleanup`), or when `Continue` runs at full term. `HaveTheBaby` has removed the other two alarms by then, so a save in that minute, loaded without the mod, leaves the Sim pregnant until she is created again. `PetPregnancy.HaveTheBaby` is its own method and is not hooked.

**Fix** (branch `test/save-alarms-1214`, written, not built, not run): `PersistedClassDB.GetPersistedClassRef` gets EA's class for every hook class that `swapdelegates` already maps, so the save names EA's method. Saved frames use the same record plus an IL checksum, so a frame in a hook body is still refused without the mod, as today. Hook classes that `swapdelegates` leaves alone stay unfixed; that list still has to be read from a run. Saves made before the fix need one load and save with the fixed build before the mod is removed.

## 6. Options

| # | Option | Price |
|---|---|---|
| 1 | Move `VnInst` off the yielding method: page in from a method that returns before the interaction runs. Candidate: `InteractionInstance.CallCallbackOnStart`, called just before in the queue (its body, inline shape and nested callers must be checked). Or install the hook only while `kCloudedVenues` is on | about 1 h with build and self tests, one ~15 min run. Back to the v0.3.3 level, not clean |
| 2 | The same for the hooks in §3, one by one | hours; some need their after-work and cannot move |
| 3 | Native call patch without a managed frame | per hook and per game version; high risk |
| 4 | Unwind our frames before the write | changes running tasks while the player plays on; not advised |
| 5 | Write the game's own names. Stub frame: write the game class and method name; its checksum is already the original. Hook frame that only calls the stub: leave it out and let the stub frame take its return and argument offsets. Delegates: write the game class | about half a day to a day plus the save matrix. One place, covers every pass-through hook and §5. Hooks that run a changed copy of the game's code cannot be mapped and keep today's reset |

Recommended: 1 now, 5 as the real fix. With 5 the save holds what the game would have written, updates stop resetting Sims, and our own load already handles such frames (`savedstacks` points a game method with the original checksum at the stub).

Open for 5: whether the argument and return offsets are relative to the frame or absolute, and where the arguments live (`TaskControl_GetTaskContext` `0xD83DD0`, `TaskControl_SetTaskContext` `0xD84360` on 1.67; no 1.69 rows yet). If leaving a frame out is not safe, 5 fails for hook frames and only helps delegates.

It would touch `SavedStacks.cs`, `SwapDelegates.cs` and the swap record in `Fixes.cs`, plus a new hook on the save's task writer. The running game must not change: only the written record.

## 7. Proof

1. One save at a busy moment with v0.3.4 (BP and IP), one without the mod at the same point.
2. Load each without the mod. Count refused tasks, and reset Sims split into household and others. The job type exists: `ss-*-c-removed` against `ss-*-c-vanilla` in `saved-stacks-matrix2.json`.
3. Pass for option 1: no more refused than v0.3.3. Pass for option 5: the same count as without the mod, 0 household Sims, and no class name of ours in the method table.
4. A pregnancy and one fading object saved with the mod and loaded without it (§5).

About 4 to 6 short loads, roughly 30 min of game time per world.

## 8. v0.3.5

Not new in v0.3.5: the kind of reset is in every release that hooks a yielding method, and the big step (`VnInst`) is in v0.3.4. `CloudedVenues.cs` and `SavedStacks.cs` are the same in v0.3.4 and `release/v035` [verified], so updating between the two adds no reset from `VnInst`. v0.3.5 does not have to wait for option 5. Recommended before release: option 1, the text in §4, and the pregnancy check in §5. If that check shows a lost birth, it should block.

## 9. Both fixes together (branch bugfix/v035-saves-1214, 2026-12-14)

Offline checks only, no game run.

- **Frames** (option 1): `VnInst` left `RunInteractionWithoutCleanup`. The page-in sits on `InteractionQueue.PushRunningInteraction` (`VnRun`) and, for immediate interactions, on `InteractionInstance.get_StandardEntryCalled` (`VnImmediate`). Neither has a path to a yield in the call graph [verified], and both are installed only with `kCloudedVenues` on. The class `VnInst` stays as a landing place with the same IL checksum (`0xb74c8414`), so frames of v0.3.4 saves still resolve.
- **Clouding integration (R12, 2026-12-15):** `integration/clouding-1216-main` put a venue gate back on `RunInteractionWithoutCleanup` (`VnRunGate`). `redemptor/venue-gate-1216` moves its refusal before Run, to the queue insert and `InteractionQueue.RunTest` (`VnTestGate`, nothing of ours after EA's body), keeps `VnRun` and `VnImmediate` for the page-in, and leaves `VnRunGate` as a fallback behind `kCloudedVenueRunGate` (default off): docs/370 §237 (PROPOSED number). Repro `venue-gate-save`, verdict `save-stackmap-verdict.ts --gate`.
- **Delegates** (§5): the save names the game's class and method (`SaveNames.cs`). The merge needed one addition: nothing hooks `RunInteractionWithoutCleanup` now, so `VnInst` is listed with `SnRetired`. No game code makes a delegate of that method (call graph of the 1.67 assemblies) [verified], so this is a safety net. `tools/saved-hook-names.ts`: 1418 names of v0.3.0 to v0.3.4, 0 lost.
- **windowreachmemo hooks** (`WrmHook` on `Windows.PlanRouteToExtinguish` and `TestCanBeSetOnFire`): the table said they cannot yield, which was wrong. There is a path: `GameObject.CreateRoute` > `SimRoutingComponent.SetRouteOptions` > `Sim.GetOwnedAndUsableVehicle` > ... > `StateMachineClient.RequestState` [verified, call graph 1.67]. The `reachmemofire` and `reachmemodish` hooks have the same one. A second path goes through `Stroller.GetStroller` and the `InUse` overrides. Both run through overrides the graph adds for every class, so whether either ever waits in play is not known. Both hooks have a stub, so a load with the mod goes on. If the game saved during such a wait, a load without the mod resets that one task (a firefighter's, or the fire alarm's) [inferred].

### Pre-mortem (offline, 2026-12-14)

Suppose a player reports a broken save after v0.3.5. The likely causes, and what stands against each:

| What went wrong | What guards it | Still open |
|---|---|---|
| The save names a game method that the game cannot find, so a timer is lost although the mod is installed | The reader tries the game's lookup first and then our own table; a lost name is logged | a save written and loaded in the game |
| A name of an old release no longer maps after a later hook move | `tools/saved-hook-names.ts` checks the 1418 names of v0.3.0 to v0.3.4 and fails on a lost one | must be kept up for every new release |
| The delegate reader stops in the middle of a record, and everything after it is read wrong | every record knows its end; the reader seeks there on an error and counts it | a large old save |
| The plant repair gives a plant a second growth timer | it only acts when no timer manager knows the plant's handle | a save with plants that were already repaired |
| Venue lots are not brought back before a visit, because the hook moved | installed only with `kCloudedVenues` on, which ships off | a run with the switch on |
| A Sim resets after removal although we said timers are fixed | the stack frames are a separate part and still carry our names (§3); CHANGELOG says so | option 5 in §6 |

### Static review (2026-12-14, read in the source)

- `SaveNames.cs`: the writer and the reader both follow the switch `swapdelegates`. With it off, the writer names the method as it is and the reader returns what the game's own reader found. A formatter that is not found is logged, not patched blind. After the review (docs/handoff/duet-timers-1214.md): a delegate list without one of our methods is written by the game's own Write; an error in any entry also gives the whole list to the game; a name of ours is only written when the game's own lookup finds it.
- `CloudedVenues.cs`: `ApplyVnInst` returns at once when `kCloudedVenues` is off. Both hooks call the original, and an exception in our part is caught before or after that call. `VnInst` is never installed; its names and body must not change, because old saves check them.
- `SwOnLot.cs` replaces our own closure by the game's saved alarm. The old code saved a delegate of our class, which is the loss described in §5. It applies only with `socialworkeronlot`. The repair at load starts a visit again only when its `RouteToLot` state never ran `OnServiceStarting` (`mbServiceStarted` false), and it takes only the alarm of a `WaitToRoute` state.
- `EaVacation.cs`: with only `vacteendelete` on, a load sets the teen check again for a trip with no teen left. A teen deleted while the parents were still leaving looks the same in the save, so there the parents come back earlier than in the game without our fix.
- `PlantAlarms.cs` skips a plant that never had a timer. It covers household plants on purpose: it puts back what the game had set, and does nothing else.
- Not proven by reading: the order of the load steps in a real game, and the size and time of a large save. The save matrix (`save-matrix-v035-saves-1214.json`) has to answer that. It has not run.

## 12. savestackmap: who it applies to, and what is skipped (2026-12-14, not run in the game)

**No household exemption, on purpose.** The exemption protects controlled Sims from results that differ from vanilla. Here vanilla is the target for everyone: the map gives the save the stack the unmodded game writes for the same Sim. Leaving household Sims out would keep the fault (the Sim starts over at a load without the mod) for exactly the Sims the player cares about most. The running stacks are not touched, so nothing changes in the session that saves.

**What a load with the mod skips, once per mapped stack.** The Sim wakes up in the game's body and returns to the game's caller. The rest of the hook, after the game's body, does not run that one time. Per allowed class [read in the code]:

| Hook | Skipped once | Meaning |
|---|---|---|
| `VnInst`, `FvRouteHook`, `RwRadialHook` | nothing | none |
| `SfHook` | a log line, only with `synctime` | none |
| `LoopIdleHook` | error fallback, `QwIdleAfter` | one idle round without our queue wake; the next round has it |
| `SrSetupHook` | our second placement after a failed one | that social fails as in vanilla |
| `ReceiveHook` | `ActSync` end mark, `RfReceiveDone` | a failed receive ends as in vanilla |
| `SyncWaitHook` | `ActSync` end mark, a log entry | none; a wait with a callback of ours is not mapped ("object of ours") |
| `BuRouteHook` | the `RouteEnded` fallback | a blocked route ends as in vanilla; not mapped while `Route.DoRouteFail` is false, because the hook must put it back; mapped only when `RouteHook` itself runs the body (see below) |

`ActSync`: the open marks live in our own memory and `ActDelayWorldLoad` clears them at a world load (`ActDelay.cs`, `UserDiag.cs`); an end mark without a start does nothing (`ActDelayCore.SyncEnd`) [read in the code]. So both hooks are on the list. Every other hook class: "hook not reviewed", the stack is written as before.

**Helpers between the hook and the body (review F1, 2026-12-14).** A helper of ours between the hook frame and the game's body is left out only for hooks on `sSmHelpers` (`SaveStackHooks.cs`): `SyncWaitHook` (`WaitFixes` passes the hook's own arguments on, except the pet callback of `PpwCallback`, which is ours and refused as "object of ours", and returns the body's answer as it is) and `ReceiveHook` (`RecvFixes`, no arguments) [read in the code]. Every other hook with a helper between is written as today ("our helper calls the body"). `BuRouteHook` is not on it: its rules run DoRoute's body from helpers on a route of their own (`RouteUse`, `RouteSnap`, `RouteReach`, `RouteReach2`, `RouteView`, `RouteSocial`, `RouteStuck` in `BlockedUse.cs`) and act on that walk's answer, so the save would hand another walk's answer to DoRoute's caller. The same rule removes the three restores after a helper's body (`SjcUnignore` in `RouteJig`, `BuRestoreOptions` in `RouteUse`, `RaRestore` in `RouteReach2`, review F2): their stacks are never mapped. A stack is mapped under `BuRouteHook` only when `RouteHook` runs the body itself; nothing of ours runs after it there but the `RouteEnded` fallback and the `DoRouteFail` restore ("hook holds a change").

`VnInst` is on the list but is no longer installed since v035-saves2-1214: the class is only the landing place for saves by v0.3.4 and older, and the venue hook now sits on two methods that cannot yield. The map therefore never names it, and a stack that still holds an old `VnInst` frame is not mapped [read in the code].

## 13. More hooks on the reviewed list (2026-12-14, branch `duet/stack-map-hooks`, static, not run in the game)

Answers the gaps table of our answer 7701942153 (gaps 1, 2, 4, 5). The rule is the one of §12: a mapped stack resumes in EA's body and returns to EA's caller, so the hook's lines after the body do not run that one time, after a load with the mod. A hook class joins `sSmAllowed` only when those lines do nothing that matters for a household Sim. As before, a helper of ours between the hook and the body refuses the stack (none of the classes below is on `sSmHelpers`), and a by-reference argument that points into the hook's frame refuses it ("reference into a left-out frame"). Statics of ours are never written into a save (none of those below has `[PersistableStatic]`) [read in the code]. Every proof below is [read in the code] unless marked.

### 13.1 Gaps 1 and 2: every walk, Tend Garden

| Hook (target) | After EA's body | Household Sim |
|---|---|---|
| `UfFinishActionHook` (`FollowSubPathRouteAction.PerformAction`) | `sUfFinishing.Count == 0 ? r : UfFinishPlace(this, r)`; `UfFinishPlace` acts only on a route action in `sUfFinishing` | never in that list: entries come only from `UfFinishCheck`, for records of `sUfFinish`, made only for Sims in `sUfFinishFlagged`, flagged only with `UfWhy` 0; `UfWhyBody` gives `kHousehold` for `IsPlayerSim`, and `UfFinishCheck` asks `UfWhy` again before the kill. The lists are cleared at each world load (`UfFinishReset` from `StartUfSitesPush`), so after a load the hook's own line returns `r` for every Sim: skipping it is what the hook does anyway |
| `SflRouteHook` (`FollowRouteAction.PerformRoute`) | nothing: `return PerformOrig(flags)` is the last statement | the flag change (no stop animation) happens before the body, and only for actions `SflBefore` marked (household only with `stairflowhh`); the body's frame holds the flags it was given |
| `TsRouteHook` (`Plant.DoPlantRouteAndCheckInUse`) | two counters (tendclip would / exempt) and `TsAfter`: tendskip's memo (`sTs`), keyed by Sim, the running Tend Garden interaction and the plant | `TsBefore` gives `kExempt` for household Sims with `tendskiphh` off, so the memo is never used for them; for any Sim a missing entry means the plant is planned again, as EA does. tendclip's `TcRoute` runs `DoRoute` from a helper, not `RouteOrig`: that stack is refused (case and mutant) |

**`UfFinishActionHook` is installed only with `unseenfbfinish` on at load** (`ApplyUfFinishHook`, from `ApplyTuned`, so the package tuning is read; default off). With it off a walk has no frame of ours under `PerformAction`. Builds up to v0.3.5 had the hook in always, so their saves hold its frame: `ApplyUfFinish` (from `Apply`) now only enters `FollowSubPathRouteAction.PerformAction` as a landing place (`VnOldFrame`, as for the venue hooks), and `SaveNames.cs` lists the class with `SnRetired`. Class name, method names and body stay unchanged. Switched on later in a session, the finish stays inert (`UfFinishable` needs the patch) and ts3native holds nobody, since only flagged Sims are held [inferred from `UfSitesPush`].

### 13.2 Gap 4: doors, stairs, lanes

| Hook (target) | After EA's body | Household Sim |
|---|---|---|
| `LaneSnapHook`, `LaneSnapTraversalHook` (`PortalAction.PerformAction`, `PortalTraversalAction.PerformAction`) | `LaneSnapAfter`: only on `ContinueAndPopPathAndReplan` with `unseenlanesnap`; snaps or keeps the path | `LaneSnapUnseen` is false for `IsPlayerSim`: counters only |
| `PortalAdaptorHook` (`PortalAnimateThroughAction.DoPortal`) | `StpKilled` (counters, a log text), `SflAfter` (stairtimelog record; `sSflUseOf` is cleared at world quit), portaladaptorleak's unsubscribe of the adaptor DoPortal made | skipped once, that one callback stays on the Sim, EA's own leak (the opt-in save cleanup, step (d), removes stale ones); the rest is logs |
| `ShlLaneHook` (`PortalComponent.GetFreeRoutingLane`, `WaitForLaneAndPlantToItRouteInterruptCallback`, `GetPathToLane`) | lane sharing after EA refused a lane; `LwsAfterWait` (lanewaitspot); nothing after `GetPathToLane` | sharing and lanewaitspot reach household Sims only with their hh switches (`ShlScope`); skipped = EA's refusal and EA's walk to the waiting spot. angleentry's changed lane copy is a local of the hook frame passed by reference: that stack is refused |
| `ShlAcquireHook` (`PortalComponent.AcquireLaneRouteAction.PerformAction`) | `ShlWaitEnd` (log, counters), `LwsWaitEnd` (counters) | logs only |
| `LdsQueueHook` (`SimQueue.WaitForTurn`) | `LswEnd`, `SflLineGot`, `OjsLineWaitEnd` (records, logs, counters), fridgeline's retry (`FglRetry`), `FglEnd`, `LstGranted` and `UnsSlideGranted` (memos of the line's head) | the retry runs only for a Sim in `sFglWaits` with a soft fail (fridgeline / fridgelinehh), a static cleared at world quit (`UserDiag.cs`), so after a load the hook itself would not retry either; a missing memo leaves that line to the game |
| `SwePortalHook` (`StairsPortalComponent.OnPortalStart`) | `finally`: removes its two alarms (stairwaitend, stairreset), both `AlarmType.NeverPersisted`; `SnrCameraAfter` only when the body threw (a reset) | after a load those alarms do not exist; nothing else |
| `LkpHook` (`PortalAnimateThroughAction.ForceReplan`) | nothing: `ForceOrig(load)` is last | none |
| `SnrBlockedHook` (`PortalComponent.IsFullyBlocked`) | stairobjpass may answer "not blocked" | household only with `stairobjpasshh` (`SnrDecide`); skipped = EA's answer |
| `PortalReplanHook` (`PortalRouteThroughAction.ForceReplan`) | nothing: every path ends with the body or does not call it | none |

### 13.3 Gap 5: trips

| Hook (target) | After EA's body | Household Sim |
|---|---|---|
| `VisitLotHook`, `GoToLotHook`, `GoToCommunityLotHook` (`Run`) | nothing: `return RunOrig()` is last | none (the shortcut before it is for unseen townies only) |
| `VisitCommunityLotHook` (`VisitCommunityLot.Run`) | visitwalkfinish's arrival tail when the trip finished on the lot; `finally` `VisitTripEnd` forgets our trip records | `VisitTripBegin` returns no trip for `IsPlayerSim`, so the tail never runs for them; `Arrive()` runs the body from a helper: that stack is refused |
| `VclSubHook0` to `VclSubHook5` (another mod's `VisitCommunityLot` subclass `Run`, at world load) | nothing: `Shortcut(); return RunOrig();` | none; the map writes the mod's own `Run`, which a load without our mod finds |

### 13.4 Not on the list (one line each)

- `SlrSlotsHook`, `SlrPartsHook` (slotretry, ON): they hold a change, `PlayRouteFailFrequency = NeverPlayRouteFail` during the body, put back in `finally`, then retry the other slots, household included. A mapped stack would leave the Sim without route-fail balloons for good. Also a finding: a save written while such a body sleeps holds the changed field whatever the map does; it is put back only when the frame resumes with the mod [inferred: that the field is saved is not read].
- `GoHomeHook` (always): gohomewalk (ON, every Sim) releases after the body the walk style EA's `Run` requested and never releases; skipped, that Sim keeps it (runs) for good. `HgrAfterGoHome` (houseboat rescue) also runs after it.
- `PwHook`: our own wait, own-waits (docs/1019 row 22).
- `RouteBackoffHook` plan hooks: our own sleeps under the hook (`AsyncWait`, `StepAside`), gap 3: design in `docs/handoff/stack-map-plan-waits-1214.md`; `docs/data/swap-stack-audit.csv` now marks the four as yielding.
- `BuRouteHook` with woohoosnaphh / pairsnaphh: the near walk runs from `RouteSnap`, a helper; gap 6: proposal in the same handoff.
- Hooks of `duet/own-waits-6` that will sit above EA's sleeping body (`FwBasketHook`, `PenPickHook`, `PenPlayingHook`, `PenSocialHook`, `PenWkPickHook`, `BCsHook`): not on this branch, reviewed when it merges.

### 13.5 Tests and what is not known

`tools/selftest/savestackglue` (`Reviewed`): each class of 13.1 to 13.3 is mapped with EA's body asleep under it and refused with a helper of ours between; `SlrSlotsHook`, `GoHomeHook` and `RouteBackoffHook` stay "hook not reviewed"; a walk under two reviewed hooks (`UfFinishActionHook` above `SflRouteHook`) is mapped. Mutants in `SaveStackHooks.cs`: one per list entry, two that put `TsRouteHook` / `VisitCommunityLotHook` on `sSmHelpers`, three that list the refused classes. Not known: whether the position and twin checks pass for these hooks on real stacks (a `savestackdump` run), and the frames of the household stack that was refused in the 05:30 save.

## 14. The EA laptop's dump: ten more hooks, the held routes, hooks that share a method (2026-12-14, branch `duet/stack-map-hooks-2`, static, not run in the game)

Answers items 2 to 4 of the request after the 2026-12-14 run (`written=124, mapped=5, no hook frame=86, hook not reviewed=25, hook holds a change=8`). Rule and checks as in §13. Every line is [read in the code] unless marked.

### 14.1 The ten unlisted hooks

| Hook (file:line, target) | After EA's body | Verdict |
|---|---|---|
| `GoHomeHook` (`Fixes.cs:3696`, `GoHome.Run`) | `finally`: gohomewalk (ON) releases the walk style EA's `Run` requested; `HgrRun` (houseboat rescue) | out, as in §13.4: skipped, that Sim (household included) keeps running for good |
| `BouncerRunHook` (`RouteSources.cs:348`, `VelvetRopes+WatchDoor.Run`) | nothing: bouncerplace runs before, `return RunOrig()` | **on the list** |
| `VlGetInCarHook` (`VehicleLeaks.cs:378`, `GetInVehicleRouteAction.PerformAction`) | `VlGiExit` / `VlGiLeft`: vehgetinleak's count in `sVlGiActive` (our memory, keyed by this session's Sim object) and its fix task, never for a player Sim | **on the list**: after a load the hook's own lines find no entry and do nothing either |
| `VehicleLegHook` (`RouteSources.cs:218`, `VehicleFollowSubPathRouteAction.PerformAction`) | `CtAfter` (cartrip: `CtBegin` tracks no `IsPlayerSim`), `LegEnd` (legreplanskip / unseenlegsnap on `ContinueAndPopPathAndReplan`; the snap is `LaneSnapUnseen` only) | **on the list**: skipped = EA's leg result and EA's replan; an unseen NPC's cut drive keeps the car where EA stopped it |
| `RouteBackoffHook` (`RouteBackoff.cs:31`, `Route.Plan`, `Replan`, `PlanFromPoint`, `ReplanFromPoint`; `BlockedUse.cs:94-95`) | our own sleeps under the hook (`AsyncWait`, `StepAside`) | out: our own wait, design only (`docs/handoff/stack-map-plan-waits-1214.md`) |
| `PpcHook` (`PaparazziCooldown.cs:105`, `FollowCelebrity.Run`, `PaparazziLoopCallback`) | `Run`: `PpcAfterRun` starts the cooldown, never for an exempt pair; the callback: nothing | **on the list**: skipped, that NPC pair gets no cooldown once (EA's behaviour) |
| `VirtualHomeHook` (`RouteFixes.cs:56`, `GoToVirtualHomeInternal.Run`) | `finally`: `VfwLeave` (vhomefadewalk memo), `VhRelease` (vhomewalk's walk-style release) | out: the same loss as `GoHomeHook` when vhomewalk is on, and `WalkStyleLeak77.cs` names an active-household return through this `Run` |
| `SvcRunHook` (`UnseenService88.cs:457`, `BarAdvanced+BarInteraction.Run`) | the answer of an order our code served (`sSvcDone`, our memory; tier 0, never a player's order) | **on the list**: `sSvcDone` is set right before `Run` returns, so an asleep body has no entry, and a load finds none [the "returns right after" is from our comment, inferred] |
| `SncPlayHook` (`ShuffleboardNpcCap.cs:116`, `Shuffleboard+Play.Run`) | nothing: the cut runs before, `return RunOrig()` | **on the list** |
| `PrHook` (`PaparazziRadius.cs:41`, `FollowCelebrity.RouteCloseToSim`) | nothing: `return RouteOrig()`; the switch path walks our own copy from the hook (no body under it: "another method between" or "our code sleeps") | **on the list** |

None of the seven has a helper between the hook and its stub, a by-reference argument, or a `[PersistableStatic]`; none goes on `sSmHelpers`. Stays out: `GoHomeHook` and `VirtualHomeHook` (the walk-style release must run after the body; moving it to the interaction's `Cleanup`, which runs whether or not our frame is there, would let both join: about 1-2 h with suites, one save run), `RouteBackoffHook` (our own sleeps, gap 3). §15: `GoHomeHook` and `VirtualHomeHook` joined, with the release handed to the interaction at a save.

### 14.2 The 8 stacks that hold a change

"hook holds a change" has one source: `SmValues` marks the top frame of a target that carries `BuRouteHook` (`SimRoutingComponent.DoRoute`) when its `Route` argument has `DoRouteFail` false. So all 8 are `DoRoute` frames under `BuRouteHook`, and every hook frame above them on the stack passed (the plan walks the frames from the outermost, the first refusal decides). The frame list sent does not name `BuRouteHook` [open: was it left out of the list?].

Which flag: the rule before this branch held every route with the flag off, but only one case of ours puts it back after the body: `BuRouteHook`'s quiet walk (viewlenient, a failed plan: `r.DoRouteFail = false` around `RouteOrig`, back in `finally`). The game clears the flag itself (its fail-path plan, `FailReplanBoat.cs` comment; VisitLot's mailbox route had it off, docs/783), and our `ReachCache` (`RcActed`) and failreplanboat clear it for good on the game's route; no other code of ours clears it on the game's route and puts it back [read in every `DoRouteFail =` of `mods/ts3fixes/src`]. A quiet walk needs a failed plan and sleeps only through the fail behaviour, so most of the 8 are likely flags the game cleared [inferred].

| Case | Save writes EA's value? | Finish before the save? | Now |
|---|---|---|---|
| the game's own cleared flag, ReachCache, failreplanboat | already EA's value (nothing of ours to undo) | nothing to finish | **mapped** (code below) |
| `BuRouteHook` quiet walk | possible: set `show` back during `TaskStateCollection.Write` and clear it again after, only if the `Route` is written inside `Write` [not known] | no: the body is asleep | stays "hook holds a change"; design about 1 h plus one save run that reads where the route is written |

Code (2026-12-15, branch `test/stack-map-round2-1215`; the first version recorded the route in `RouteHook` and is gone): nothing is recorded. `SmValues` reads `RouteHook`'s own frame: the stack is held when the route's flag is off and a bool local of the frame is true. While the body is asleep `show` is true only in the quiet walk; the other bool holds the return value and is set only on the way out [read in the code; the frame's locals are `Int32, Boolean, Boolean` in all 62 dumped frames, verified]. The IL of `RouteHook` is the v0.3.5 one: checksum `0x5b1b0574` in both packages and in the dump [verified], so a save of v0.3.5 finds the frame of every walking Sim. A quiet walk that came with a loaded save is known too. No stack is held that the rule before did not hold. Suite cases: a flag the game cleared is mapped, a quiet one is held, one whose flag is set again is mapped.

Checked the same way: every method of the v0.3.5 package (`429e60cb16`, 14674 methods) against this build, checksum as the game's (no metadata tokens). Of the hook classes only `BuffAddHook` differs and the `Bfx*` / `Svf*` hooks are missing: this branch starts before `BuffFix.cs` and `ServiceFix.cs`, nothing of the stack map work. Against the build of the 2026-12-14 run no hook method differs.

### 14.3 Hooks that share a method

`SmRecord` marks a method not reviewed when any hook on it is unlisted. From every `Patch(...)` of the mod, the methods of listed hooks that carry a second hook:

| Method | Listed | Unlisted | Installed |
|---|---|---|---|
| `SocialInteraction.SetupTwoPersonSocial` | `SrSetupHook` | `SwStepHook` (`SyncWaitLog.cs:87`, from `ApplySocialReplanLog`, `Fixes.cs:231`) | always: every stack asleep in a two-person social setup was "not reviewed" |

Every other listed target, the seven of 14.1 included, carries one hook of ours. `SwStepHook` logs the receiver's step after the body (`SwStep`: socialreplanlog's trail and synctime's step record, our memory, 200 Sims at most): it joins the list, which reviews `SetupTwoPersonSocial` and its three log-only targets (`SimsNeedToRoute`, `SetupGroupSocial`, `PlaceSocial`). Not seen by this search: hooks swapped without `Patch` (they are not recorded by `SmRecord` either).

So the pairs do **not** explain the stacks with `LaneSnapHook` or `VclSubHook0`: `PortalAction.PerformAction` and the other mod's `VisitCommunityLot` subclass `Run` carry one hook each. Those stacks were decided by an unlisted hook on another method of the same stack [inferred from the counts: trips in a car pass `VlGetInCarHook` and `VehicleLegHook`, 3 frames each, now listed; walks home pass `GoHomeHook`, 9; plans pass `RouteBackoffHook`, 2]. The per-stack log line (item 1, another branch) names the deciding hook.

## 15. GoHomeHook and VirtualHomeHook join the list: the walk style handed to the interaction (2026-12-14, branch `duet/stack-map-gohome`, static, compiled for EA 1.69 on 2026-12-15, not run in the game)

Answers item 2 of the request after round 2. Rule kept: **no IL change in a hook method that can sleep on a saved stack**. `GoHomeHook.RunHook` and `VirtualHomeHook.RunHook` are byte-identical to `release/v035-final-3` (checked with a source diff of both classes up to `RunOrig`); so are `GhWalkCount`, `GhWalkRelease`, `VfwEnter`, `VhRelease` as names and signatures (their bodies are helpers, never on a saved stack). Marks as in §13.

### 15.1 What has to be released, and by whom

- `GoHome.Run` and `GoToVirtualHomeInternal.Run` call `Actor.RequestWalkStyle(style)` on the Sim and never release it [verified, decompiled, docs/560 §2, docs/608 §4]. The count is saved with the Sim [verified, decompiled, docs/608 §2]. `Sim.DoReset` and `SimRoutingComponent.OnReset` leave the counts alone; an interaction's own request (`InteractionInstance.RequestWalkStyle`, its helper) is released by its `Cleanup`, which a reset runs through `InteractionQueue.OnReset` and a queue removal through `CleanupInteraction` [verified, docs/950 §2 s1351/s1352, docs/608 §2].
- Today the hooks' `finally` takes back the one request Run added (gohomewalk, vhomewalk). A mapped stack loses that `finally` once.

### 15.2 Design (`WalkHand.cs`, rules in `WalkHandCore.cs`)

| Step | Where | What |
|---|---|---|
| record | `GhWalkCount` (called by `GoHomeHook.RunHook` before EA's Run), `VfwEnter` (called by `VirtualHomeHook.RunHook` right after its count) | the Sim's count before EA's request, only with savestackmap on (a Run started with it off is never handed: held, as before); our memory, cleared at world load and quit, at most 256 |
| hand-over | `CbSaveFlush`, the prefix of `LoadSaveManager.SaveGame` / `SaveTravel` (every save path, before anything is written), savestackmap on only | a Sim whose running interaction is that Run, whose count went up (EA's request is made) and whose interaction does not hold it yet: `run.RequestWalkStyle(style)` then `sim.UnrequestWalkStyle(style)`. The count stays the same, so the walk does not change (household included); only the holder changes, and from now on EA's `Cleanup` releases it |
| finally | `GhWalkRelease`, `VhRelease` | handed in this session (our memory) or held by the running Run's helper (EA's state, also after a load): leave it to `Cleanup`, release nothing |
| map | `SaveStackHooks.cs` `SmFrames` (`SmWalkFree`) | a frame of either hook is left out only when its Run asked for no walk style or the request sits on the interaction; else "hook holds a change" by `GoHomeHook` / `VirtualHomeHook`, written as today |
| load | `WalkHandWorldLoad` (world load finished) | Sims whose running Run holds a handed request are noted again; the line `walkhand: load: handed found gohome=N vhome=M` |

Idempotent by record, never by a second release: the hand-over refuses a Run whose helper already holds the style (a second save), the `finally` refuses a handed one, and the map refuses one that was not handed.

### 15.3 Every case

| Case | Who releases | Once? |
|---|---|---|
| normal end, no save in between | the `finally`, as today | yes |
| a save handed it, then normal end or cancel in the same session | `Cleanup`; the `finally` sees "handed" | yes |
| reset (in the session) | `Cleanup` through `OnReset`; the `finally` sees our memory even if the queue dropped the running interaction first | yes |
| Sim destroyed | nobody: the count goes with the Sim object; `GhWalkRelease`/`VhRelease` return on `HasBeenDestroyed` | nothing to release |
| mapped stack, load with the mod | `Cleanup` (the save held the request on the interaction) | yes, if the helper is saved (15.4) |
| stack written with our frame, load with the mod | handed: `Cleanup`, the `finally` finds the hold (load note or the running Run); not handed: the `finally`, as today | yes |
| mod removed between save and load | nothing of ours runs. Mapped (always handed): EA's `Cleanup` releases it. Written with our frame: the task is dropped, the Sim reset, `Cleanup` runs: handed = released, not handed = EA's request stays, exactly vanilla (EA's own leak: vanilla never releases it either) | released or vanilla |
| gohomewalk off at the Run's start, or vhomewalk off at the save | no hand-over, the frame is held: as today | as today |
| household, selected or unknown-scope Sim (`IsPlayerSim`; EA laptop 2026-12-15: household Sims stay as they are; not `HouseholdExempt`, since this changes what the save holds and HouseholdToo never lifts save changes) | no hand-over, the frame is held (old rule), the `finally` releases as today | as today |
| Run with `AutoSelect` | nothing requested; mapped | nothing to release |
| GoHome run inline by another interaction (not the running one) | no hand-over, held: as today | as today |

`tools/selftest/walkhand` models all of these (4864 scenarios: household or not, leaked request before or not, switch, style, request before or after the save, savestackmap, one or two saves, session / load with / without the mod, helper saved or not, normal / cancel / reset / reset that drops the running interaction / destroyed, load note before or after the task resumes) against an oracle written from the promise: never below the count before Run, exactly once where our code runs, vanilla where it does not.

### 15.4 Not known, and the one save run that answers it

- **Is the interaction's walk-style helper saved?** Yes by its attributes [verified, EA 1.69 metadata and IL]: `InteractionInstance`, `WalkStyleRequestHelper` and `PairedListDictionary` are `[Persistable]`, and `mWalkStyleRequestHelper` and `mWalkStyleRequests` carry no exclusion. `GoHome.Cleanup` and `GoToVirtualHomeInternal.Cleanup` both end in the base `Cleanup`, which calls `CleanupWalkStyleRequests` (one release per held style, then an empty list). `Sim.RequestWalkStyle` always adds one, the helper asks once per style. Open until a run: `node tools/harness/save-stackmap-verdict.ts --walkhand <on make ts3native> <on kept ts3native>` compares `walkhand: save: handed ...` with `walkhand: load: handed found ...`; exit 2 = nobody walked home, not covered.
- **Order at a load** [guess]: the note runs from `OnWorldLoadFinished`, assumed before the loaded tasks resume. If a task resumed first, the `finally` still finds the hold on the running Run; only a reset that clears the running interaction before that `finally`, in that window, would release twice (the model leaves this one corner out on purpose).
- **`GoHome.WalkStyle` / `GoToVirtualHomeInternal.SimWalkStyle`**: public fields [verified, EA 1.69 metadata]; compiled for EA 1.69 on 2026-12-15.
- **A household Sim walking home at the save is not covered by any test.** Such a stack stays unmapped by design, and the verdict (which wants every household Sim mapped) is not loosened for it. In the repro one household Sim walks on the home lot and one gardens, so both must be mapped.
- `HgrRun` (houseboatgangwayrescue, never `IsPlayerSim`) and `VfwLeave` (vhomefadewalk's memo, cleared at world quit) are skipped once on a mapped stack: NPC-only or nothing.

Save run (about 15 min): savestackmap on, a busted party or `gohome-walkstyle-left`, save while a guest runs home, look for `savestackmap stack: ... hooks=...GoHomeHook... result=mapped`, reload with the mod: `walkhand: load: handed found gohome=1` and the guest walks after arriving.

Counters: hand-overs count into gohomewalk's 2477 and vhomewalk's 3402 (released or handed), errors 2478 / 3404; own slots are asked for. Default unchanged: nothing happens with savestackmap off.

## 16. The next deciding hooks, and the two held routes of round 2 (2026-12-15, branch `duet/stack-map-hooks-3`, static, not compiled, not run in the game)

Answers the first part of the request after round 2 on EA (2fd696d8b: 124 stacks, 15 mapped, both household Sims among them). Rule as in §13-15: a hook joins `sSmAllowed` only when nothing after EA's body is lost when its frame is dropped, a household Sim loses nothing, nothing of ours is saved (none of the files below has a `[PersistableStatic]`), and no helper of ours sits between hook and body (none goes on `sSmHelpers`). No hook body changed: `tools/selftest/hookbodies` now compares 3242 methods (9 more, the new classes) with `release/v035-final-3`, only the two known `BuffAddHook` diffs. Every line is [read in the code] unless marked.

### 16.1 The six deciding hooks (and the one that shares a method)

| Hook (file:line, target) | After EA's body | Verdict |
|---|---|---|
| `CpExitHook` (`CrowdPort.cs:324`, `RabbitHole.AnimateExitRabbitHole`, 5 arguments) | nothing: every path ends `return ExitOrig(...)`. crowdport's NPC exit wait (`CpExitWait`, our own `Simulator.Sleep`) runs before the body, then the body gets `skipWait` true; a Sim asleep in that wait has no body under the hook ("our code sleeps"). Household only with crowdporthh | **on the list** |
| `RheEnterHook` (`RhEntry627.cs:166`, `RabbitHole.RouteNearEntranceAndEnterRabbitHole`) | with rhentryrelax (ON) and a failed body: `Relaxed`, an unseen NPC's route-less or alternate-slot entry; it returns false for `IsPlayerSim` and the selected Sim before it acts. Skipped = EA's failure (exit reason RouteFailed, false). `EnterPre` (rabbitholedirect, the rabbithole shortcut) runs before the body | **on the list**. With rhentryrelax on and a `beforeEntering` delegate the body's argument is our wrapper (a closure of ours): that stack stays "object of ours" [inferred: most rabbit hole interactions pass one, `RabbitHoleDirect.cs` comment]. Mapping it would mean writing EA's delegate in place of the wrapper's argument value: about 1-2 h plus one save run, not built |
| `CbTruckHook` (`CloudedBorn.cs:1370`, `FoodTruckBase.OneShotRouteToLot`; `IceHook` on the `IceCreamTruck` override) | nothing: `PageDest(); RouteOrig();` (the page-in runs before). A truck's task, no Sim | **on the list** |
| `IceCreamHook` (`IceCreamDirect.cs:41`, `IceCreamTruck.OneShotRouteToLot`, went in before `CbTruckHook`'s `IceHook`) | nothing: both paths end `OneShotOrig(); return;`; the direct skip (`IcFinish`) runs EA's after-drive steps with no body under the hook | **on the list** (the second hook on the ice cream truck's method; without it that method stays "not reviewed") |
| `SlrPartsHook` (`SlotRetry.cs:158`, `SimRoutingComponent.RouteToUnusedPart`) | `finally` puts `PlayRouteFailFrequency` back after the first try (slotretry ON: `NeverPlayRouteFail` during the body), then up to 2 retries, every human Sim, household included | **out**, as §13.4: a mapped stack leaves the Sim without route-fail balloons for good. The save holds the changed value whatever the map does [inferred: that the field is saved is not read]. Fix without a body change: read the hook frame's `freq` local and write it to the Sim at the save's start, set it back after; needs where the Sim's field is written (in or outside `TaskStateCollection.Write`) [not known]: about 1-2 h plus one save run |
| `DanceFloorDiagHook` (`DanceFloorDiag.cs:40`, `DanceFloor.FindAndRouteOntoADanceFloorWithFollower`) | switch path off (dancefloorlistguard and -diag off): counters only (`c[893]`, and `c[894]` on EA's own throw) | **on the list**, but in the default (dancefloorlistguard ON) the hook never calls EA's body: `DfGuard` runs EA's steps over a snapshot and calls `RouteOntoADanceFloorWithFollower` itself, so the stack is "our helper calls the body" with `by=DanceFloorDiagHook`. There is no EA frame of this method to write; a household Sim dancing with a follower keeps that stack: **open** for the household list (the guard is an EA bug fix; only a load with the mod resumes it) |
| `EpkApproachHook` (`ElevParked.cs:48`, `ElevatorDoorsPortalComponent.OnApproachingPortalObject`) | on success, `sEpkCarAt[column] = doors` (where the car stopped, our memory) and a counter | **on the list**: skipped, the memo keeps the column's older stop. The next boarding at these doors waits EA's 7 minutes (EA's behaviour); one at the older stop with an empty car gets the doors opened at once, for NPCs, household only with elevparkedhh (off). Finding, not from the map: `sEpkCarAt` is never cleared at a world load, so after any load in the same session it holds the old session's stops; the file's comment ("after a load the position is unknown") holds only if object ids change at a load [inferred]. Fixed on `redemptor/stack-map-hooks-3`: cleared on `World.OnWorldLoadFinished` [not compiled] |

Same method, second hook (`SmRecord` marks a method not reviewed when any hook on it is unlisted): `AnimateExitRabbitHole`, `RouteNearEntranceAndEnterRabbitHole` (`RabbitHoleHook.EnterPre` is a call, not a hook), `FoodTruckBase.OneShotRouteToLot`, `RouteToUnusedPart`, `FindAndRouteOntoADanceFloorWithFollower` and `OnApproachingPortalObject` carry one hook of ours each; `IceCreamTruck.OneShotRouteToLot` carries `IceCreamHook` and `CbTruckHook`, both listed now. The round-2 stack named `CbTruckHook` on `FoodTruckBase.OneShotRouteToLot`, so it was a food truck. Hooks on callees that may decide these stacks next: `RabbitHoleHook.OutsideHook` (`RabbitHole.RouteOutside`, EA's entry retries: nothing after the body, `return OutsideOrig(...)`) and `RxsSlotHook` (`RabbitHole.GetExitSlot`), both unlisted, not reviewed here.

### 16.2 BuRouteHook "holds a change", two stacks, under the round-2 rule

Round 2 (`test/stack-map-round2-1215`) holds a `DoRoute` frame when the route's `DoRouteFail` is off and a bool local of `RouteHook`'s frame is true (`show`, or the return value's local). `show` is set only in the quiet walk: `RouteBlocked` returned `kStQuiet`, which only `RouteView` gives, only before a walk, only when `VlBegin` found a view kind (`ViewLenientCore.Kind`: Contemplate, ViewObjects, a performer's Watch, WatchTV, WatchTheStars) as the Sim's running interaction.

| Stack (hooks) | Quiet walk? | A route of ours? | Most likely [inferred] |
|---|---|---|---|
| `VclSubHook0`, `FvRouteHook`, `VlGetInCarHook`, `BuRouteHook` | no: the running interaction is a visit trip (another mod's `VisitCommunityLot` subclass), not a view kind | no: `VclSubHook0` only shortcuts before `RunOrig`, `FvRouteHook` passes the follower list on, `VlGetInCarHook` counts; none walks a route of its own | a walk to or into the car whose flag EA's get-in step cleared [guess: not read], read as held because a bool local was true outside the quiet walk |
| `PpcHook`, `PrHook`, `SflRouteHook`, `BuRouteHook` | no: `FollowCelebrity` is no view kind | no: `PrHook`'s own copy (paparazziradius, off) walks by `actor.DoRoute` with no body under `PrHook`, and `SaveStackMap.Body` would refuse it at `PrHook` ("another method between") before `DoRoute` | EA's own `RouteCloseToSim` route, which sets `DoRouteFail = false` itself (our copy keeps EA's step order); held because a bool local was true |

So neither hold is a change of ours: the save already writes EA's value, and nothing has to be finished before the save. Both are NPCs (both household Sims of the run were mapped). Why a bool local reads true without the quiet branch is not known. Candidates: the frame's locals were not cleared on entry (mint clears `RuntimeMethod +0x3C` bytes when flag `0x800` is set, docs/130; whether the swapped header brings `RouteHook`'s size and flag is not read) [guess]; or the Sim whose `DoRoute` runs is not the one whose interaction is on the stack (a follower) and its running interaction is a view kind [unlikely]. Our branch's rule (`sSmQuiet`, noted by `VlQuietEnd`) never noted these routes, so it maps both [inferred].

For the merge (no code here: the round-2 `SmValues` is not on this branch, and no sleeping body changes): hold only when the frame read says quiet **and** the Sim's running interaction is a view kind (`VlKindOf`, read only), or the route was noted this session; and print the route flag and the three locals in the held stack line. About 45 min with suite cases, one save run (the same make-on job) to see the values. A real quiet walk (viewlenient on, NPC only unless viewlenienthh) stays held; writing EA's flag for it needs the `Route` to be written inside `TaskStateCollection.Write`, so `SmWriteHook` could set it before `WriteOrig` and clear it in its `finally` [not known], about 1 h plus a save run.

### 16.3 Tests

`tools/selftest/savestackglue` (`Reviewed`): each of the six new classes is mapped with EA's body asleep under it and refused with a helper between; `SlrPartsHook` stays "hook not reviewed"; `IceCreamHook` under `CbTruckHook` on one method is mapped through both stubs. Mutants in `SaveStackHooks.cs`: one per new entry, one that lists `SlrPartsHook`, one that puts `DanceFloorDiagHook` on `sSmHelpers`. Not known: the position checks of these hooks on real stacks (a `savestackdump` run), and the round-2 bool values of the two held frames.

## 17. Household stacks: every hook that can sleep (2026-12-15, branch `duet/stack-map-hooks-3`, static, not run in the game)

Answers the second part of request 7715970837: every hook of ours that can sleep on a household Sim's stack, seen in a dump or not, with a verdict. **We cannot say "household never restarts" yet**: 157 hook classes have a real path to a wait, run for household Sims in the v0.3.5 tuning and are not on `sSmAllowed`. Marks as in §13; most verdicts here come from a scan, so read the limits in 17.6. Likely the most frequent of them [inferred from the targets, not measured]: `AutMetaHook` and `AutLocalHook` (AutShadow, installed always, pass-through while `autshadow` is off) sit on `Autonomy.ScoreInteractionsForMetaAutonomy` / `ScoreInteractionsOnObjects`, which sleep in `YieldIfPossible` during every autonomy pass of a household Sim with free will.

### 17.1 Counts (hook classes)

| Verdict | Classes | Of these |
|---|---|---|
| listed (`sSmAllowed`) | 35 | `VclSubHook0`-`5` counted once; `VnInst` is on the list but never installed (§12) |
| in review (G) | 7 | `CpExitHook`, `RheEnterHook`, `CbTruckHook`, `SlrPartsHook`, `DanceFloorDiagHook`, `EpkApproachHook`, `BuRouteHook` (listed, its held stacks in review) |
| not needed | 411 | 300 cannot yield (swap table); 53 not installed with the v0.3.5 tuning; 27 UI, CAS, save, spawner or story-progression targets; 22 NPC or no-Sim roles read by hand; 9 other mods' own tasks |
| **open, strong path** | **157** | 28 nothing of ours after the body, 3 a helper calls the body, 126 code of ours after the body |
| open, weak path | 555 | the call graph reaches a yield only through an unrelated override or a long chain [inferred: most never sleep in play] |
| not classified | 1 | `AutLocHook` (`Localization.LocalizeString`, weak): its install path was not found by the scan |

Outcome of §16 (same branch): `CpExitHook`, `RheEnterHook`, `CbTruckHook`, `EpkApproachHook`, `DanceFloorDiagHook` and `IceCreamHook` (second hook on the ice cream truck's method; "not needed" in the CSV) joined the list, so listed is 41 now; `DanceFloorDiagHook` stays open for household stacks while dancefloorlistguard runs EA's steps from a helper; `SlrPartsHook` stays open (route-fail frequency put back after the body); `BuRouteHook`'s two held stacks are NPCs (§16.2). The CSV is not regenerated for this.

1,166 hook classes in `docs/data/swap-stack-audit.csv`, 866 of them with a swap that can yield. Hooks swapped outside that table: 17.5.

### 17.2 How each verdict was reached

`tools/static/household-sleep-hooks.ts --write` writes the full table, one row per hook class, open first, to `docs/data/household-sleep-hooks.csv` (columns: verdict, yield strength, reason, shape, install path, targets). Per class:

1. **Can sleep**: the swap table's `yields` column (managed call graph of the 1.67 assemblies, every override of a virtual call followed) [verified for the path, not for play]. A path is **strong** when it reaches a waiting EA method (animation, route, sync, loop, `Simulator.Sleep`) before any hop through an unrelated class's override, or the row was written by hand; else **weak** (paths through a buoy's state machine, a skill meter's `Dispose`, a posture idle, `Localization`, getters) [inferred].
2. **Installed in v0.3.5**: the `Patch` call (or a wrapper such as `Hook(failed, ..)` and AutShadow's helper) and every caller up to `Apply` (C# defaults, docs/124 §17.8), `ApplyTuned` (package tuning) or the world-load handlers in `Instantiator`. Gates are `if (..) return;` before the call and `if (..)` / `else` around it; only conditions made of switch reads are evaluated, with `TUNING_XML` of `origin/release/v035-final-3` (`tools/setup/build-fixes.ts`), else its `[Tunable]` default [verified by reading for the 16 switches of the not-installed hooks, all False in the release]. The scan agrees with §3 on `WpSimHook` and `LsWaitHook`.
3. **On a household stack**: a hook installed for a Sim method runs for every Sim; an `IsPlayerSim` or `HouseholdExempt` early-out does not help, because the hook frame stays under EA's body either way. So only the target's role can rule a household Sim out: UI, CAS, save and spawner targets by name, and the 22 read by hand below [inferred].
4. **What blocks an open one** (the hook method's own text around the stub call): nothing after the body (`return Orig(..)` last, no `finally`), a helper of ours calls the body, or code of ours after it. Not checked by the scan: by-reference arguments into the hook frame, changes held during the body (`SlrSlotsHook`, §13.4), our own waits.

### 17.3 Open, strong path (157)

Sorted by what blocks them: the first 28 are the cheap ones (review as in §13: a by-reference argument, a change held during the body, our own wait). "Apply" = installed always, pass-through while its switch is off: the frame is there anyway.

| Hook | Target (EA method) | What blocks it | Installed (v0.3.5 tuning) |
|---|---|---|---|
| `B12LvHook` | SocialComponent.LeaveConversation | nothing after the body: review to list | Apply |
| `B13MfHook` | Fishing.HaveFishMounted.RunFromInventory | nothing after the body: review to list | Apply |
| `BBsHook` | BoatMultipleOccupancy.OnRouteStarted | nothing after the body: review to list | Apply |
| `BBsfTubHook` | Bathtub.DoTakeBathPreLoop | nothing after the body: review to list | Apply |
| `BCgHook` | CatJungleGym.WatchCatJungleGym.Run | nothing after the body: review to list | Apply |
| `BSt1PkHook` | PokerTable.WaitForPlayersToCompleteAction | nothing after the body: review to list | Apply |
| `BSt1SmHook` | SlotMachine+PlaySlots.Run | nothing after the body: review to list | Apply |
| `BTgHook` | AthleticGameObject.TrainSim.Run | nothing after the body: review to list | Apply |
| `BoatRouteNullHook` | Vehicles.Boat.RouteBoatToLandOnWayToPosition | nothing after the body: review to list | Apply |
| `BpwWaitHook` | BarAdvanced+PutDownCarriedObjectHelper.Wait | nothing after the body: review to list | Apply |
| `BrcRunHook` | Boat.BoatAround.Run | nothing after the body: review to list | Apply |
| `BridgeGuardStanceHook` | Socializing.SocialComponent.GoToStance | nothing after the body: review to list | Apply |
| `CarryHook` | CarrySystem.EnterWhileHolding | nothing after the body: review to list | Apply |
| `CdHook` | Toilet.Clean.Run | nothing after the body: review to list | Apply |
| `CfReactHook` | Celebrity.OnEntered | nothing after the body: review to list | ApplyTuned if !(!kCelebWaitReact && !kAutographFan) & kCe... |
| `E500BindHook` | VoodooDoll+Bind.RunFromInventory | nothing after the body: review to list | Apply |
| `EskSkipHook` | ElevatorDoors.ElevatorDoorsPortalComponent.TryTeleportSkip | nothing after the body: review to list | ApplyTuned |
| `FlowersInUseHook` | Socializing.SocialInteractionA.Cleanup | nothing after the body: review to list | Apply |
| `LswExitHook` | SimQueue.WaitForExitReasonOnSim | nothing after the body: review to list; lineswitch, our own wait step | ApplyTuned |
| `PeBreakHook` | PrivateEyeInteractions.BreakIntoHouse.Run; PrivateEyeInteractions.BreakI... | nothing after the body: review to list | Apply |
| `PetPuddleHook` | Terrain.DrinkPuddle.Run; Terrain.PlayInPuddle.Run | nothing after the body: review to list | Apply |
| `RabbitHoleHook` | RabbitHole.RouteOutside | nothing after the body: review to list; `OutsideHook`: counters and rhoutside before, `return OutsideOrig(..)` last; frames seen in the EA laptop dump (docs/1018) | Apply |
| `RideRunHook` | Sim.Mount.Run; Sim.Dismount.Run; Sim.BeingDismounted.Run | nothing after the body: review to list | Apply |
| `SlHook` | BoxOfDanger.DoTrick.Cleanup; BoxOfDanger.DoTrick.LowLODPose; BoxOfDanger... | nothing after the body: review to list | Apply |
| `SrfPlayHook` | SimQueue.PlayRouteFail | nothing after the body: review to list | Apply |
| `UnsBookHook` | Bookshelf_ReadSomething.Run | nothing after the body: review to list | ApplyTuned |
| `VfwFadeHook` | GameObject.FadeOut | nothing after the body: review to list | ApplyTuned if vhomefadewalk |
| `WsrHook` | WeatherStone.AnimateChangeWeatherStoneState | nothing after the body: review to list | Apply |
| `AutLocalHook` | Autonomy.Autonomy.ScoreInteractionsOnObjects | a helper of ours calls the body; autonomy scoring yields (`YieldIfPossible`): every household Sim with free will | Apply |
| `MotivesUpdateHook` | Motives.UpdateMotives | a helper of ours calls the body; motive update on the Sim's update | Apply |
| `RouteBackoffHook` | ScriptCore.Route.Plan; ScriptCore.Route.Replan; ScriptCore.Route.PlanFro... | a helper of ours calls the body; our own sleeps under the hook (gap 3, §14.1) | Apply |
| `AutMetaHook` | Autonomy.Autonomy.ScoreInteractionsForMetaAutonomy | code after the body; as AutLocalHook | Apply |
| `B12EpHook` | CatHuntingComponent.PetEatPrey.Run; CatHuntingComponent.PetEatPrey.Share... | code after the body | Apply |
| `B12FfHook` | TraitFunctions.FearOfHumansFaint.Run | code after the body | Apply |
| `B12FtgHook` | CookingFoodTray_Prepare.BringTrayToGrill | code after the body | Apply |
| `B12IlHook` | Terrain.MakeIgloo.Run | code after the body | Apply |
| `B12LbHook` | Environment.LeafPile+Burn.Run | code after the body | Apply |
| `B12MtHook` | MagicianCareer.MagicianSocialTricks.Run | code after the body | Apply |
| `B12PdHook` | SleepAndNapOnObject.SleepLoop | code after the body | Apply |
| `BBtTipHook` | MagicBroomArena.RouteToTipJar | code after the body | Apply |
| `BCgtHook` | Computer.PlayComputerGames.Run | code after the body | Apply |
| `BE2Hook` | ElevatorInterior.ElevatorPortalComponent.OnPortalStart | code after the body | Apply |
| `BEp2BaHook` | HobbiesSkills.MagicBroomArena+RideBroomArena.AfterRouteRun | code after the body | Apply |
| `BEp3BmHook` | BoxOfMystery.WooHooInBoxOfMystery.Run | code after the body | Apply |
| `BEp3BsHook` | Rewards.BodySculptor+ChangeShape.Run | code after the body | Apply |
| `BEp4BpHook` | AcademicBusinessPlanner.UseBusinessPlanner.Run | code after the body | Apply |
| `BEp4DsHook` | DoggySwimHere.RouteActorToDestination | code after the body | Apply |
| `BEp4FrHook` | TombFragmentedObject+Reconstruct.RunFromInventory | code after the body | Apply |
| `BEp4JgHook` | JungleGymLookOutTower.RouteOutOfJungleGym | code after the body | Apply |
| `BEp4TpHook` | TeenParty.BreakUpParty.Run | code after the body | Apply |
| `BEp5SpHook` | ActorSystems.BuffSoakedPet+ShakeWaterOff.Run | code after the body | Apply |
| `BFbHook` | SocialInteractionA.Cleanup | code after the body | Apply |
| `BGgHook` | HobbiesSkills.Guitar+Play.Run | code after the body | Apply |
| `BHcHook` | Miscellaneous.Homework+CopyHomework.LoopDel | code after the body | Apply |
| `BMsHook` | OccultMermaid.SummonShark.Run | code after the body | Apply |
| `BPdHook` | Door+PrankDoorbellDitch.Run | code after the body | Apply |
| `BPgRunHook` | ActorSystems.Pregnancy+InternalHaveBabyHome.Run | code after the body | Apply |
| `BScHook` | ScavengerOpportunity.OnAdded | code after the body | Apply |
| `BSt1HtHook` | Hypnotizer.PerformTrick.Run | code after the body | Apply |
| `BSt1StHook` | SaunaClassic+BatheInWater.Run | code after the body | Apply |
| `BbHook` | BubbleBar+BlowBubbles.Run | code after the body | Apply |
| `BfRunHook` | BonFire.SpiceItUp.Run | code after the body | Apply |
| `BkRouteHook` | BedMakeBed.Route | code after the body | ApplyTuned if !(!BunkMakeBedCore.Install(kBunkMakeBed, kB... |
| `BlLaneHook` | BowlingLane.RouteToBowl; BowlingLane.EndBowlerTurn | code after the body | Apply |
| `BoatLandStuckHook` | Boat.GetOutOfBoat.Run | code after the body | Apply |
| `BoatLegHook` | BoatFollowSubPathRouteAction.PerformAction | code after the body | Apply |
| `BookCarryHook` | Book.StopUsingBook | code after the body | Apply |
| `CareerSkillNullHook` | Careers.Career.GiveCareerLevelSkills | code after the body | Apply |
| `CfBasketHook` | PicnicBasket.CleanUp.Run | code after the body | Apply |
| `CfPitHook` | FirePit+PutAway.Run | code after the body | Apply |
| `DrPinBonehildaHook` | BonehildaCoffin.SpawnBonehilda | code after the body | Apply |
| `DrPinCoopHook` | ChickenCoopClassic+HarvestEggs.Run | code after the body | Apply |
| `DrPinFvHook` | FVShoppingRegister+TendRegister.Run | code after the body | Apply |
| `DrPinIceCreamHook` | IceCreamMaker+MakeDeepFriedIceCreamFritter.Run | code after the body | Apply |
| `DrPinLemonBuyHook` | LemonadeStand+Purchase.Run | code after the body | Apply |
| `DrPinLemonHelpHook` | LemonadeStand+GetPsychiatricHelp.Run | code after the body | Apply |
| `DrPinLemonSellHook` | LemonadeStand+Sell.Run | code after the body | Apply |
| `DrPinPicnicHook` | PicnicBasket+SitDown.Run | code after the body | Apply |
| `DrPinPlaypenHook` | PlaypenClassic+InPenIdle.Run | code after the body | Apply |
| `DrPinStoneHook` | PhilosopherStone+TransmuteGold.Run | code after the body | Apply |
| `DrPinTeppanyakiHook` | TeppanyakiGrill+TGCook.Run | code after the body | Apply |
| `E500LotEntryHook` | Lot.PlanRouteIntoLot | code after the body | Apply |
| `E500OutsideHook` | PlaypenClassic+PlayWithOutsideSim.Run | code after the body | Apply |
| `E500SocialHook` | PlaypenClassic+PlaySocial.Run | code after the body | Apply |
| `E500TakeOutHook` | PlaypenClassic+TakeOut.Run | code after the body | Apply |
| `Ep2CaveHook` | sEp2Cave.Run | code after the body | ApplyTuned |
| `Ep2PingPongHook` | sEp2PingPong.Run | code after the body | ApplyTuned |
| `Ep2SerenadeHook` | sEp2Serenade.PerformSetup | code after the body | ApplyTuned |
| `Ep2SnuggleHook` | sEp2Snuggle.Run | code after the body | ApplyTuned |
| `EskRideHook` | ElevatorInterior.ElevatorPortalComponent.OnPortalStart | code after the body | ApplyTuned |
| `EventCrowdRingHook` | CityHall.RouteToGatheringArea | code after the body | Apply |
| `EventRouteRetryHook` | CityHall.GiveAward.Run | code after the body | Apply |
| `FcpRemoveHook` | ExtinguishBase.RemoveFire | code after the body | ApplyTuned if !(sFcpHooked || (!kFireClip && !kFireClipHh)) |
| `FfHaveHook` | Fridge_Have.Run | code after the body | ApplyTuned |
| `FgpPoolHook` | GlobalFunctions.PlaceObjectOnLot | code after the body | Apply |
| `FskHook` | Fridge.RouteToOpen | code after the body | ApplyTuned if kFridgeSkip |
| `FwBasketHook` | BabyBasket.InBabyBasket.Run | code after the body; flagwait / penwait: our own wait above EA's body (§13.4, own-waits) | Apply |
| `FwDjHook` | DJTurntable.DoPlay.Run | code after the body; flagwait / penwait: our own wait above EA's body (§13.4, own-waits) | Apply |
| `FwOvenHook` | ToyOven.Bake.Run | code after the body; flagwait / penwait: our own wait above EA's body (§13.4, own-waits) | Apply |
| `FwPingHook` | PingPongTable+PlayPingPong.Run | code after the body; flagwait / penwait: our own wait above EA's body (§13.4, own-waits) | Apply |
| `FwShowerHook` | Shower.TakeShower.Run | code after the body; flagwait / penwait: our own wait above EA's body (§13.4, own-waits) | Apply |
| `FwTattooHook` | TattooChair+GiveTattoo.Run | code after the body; flagwait / penwait: our own wait above EA's body (§13.4, own-waits) | Apply |
| `GbHook` | OccultGenie.RemoveSim.Run | code after the body | Apply |
| `HandsetResetHook` | Phone.ReplaceHandset | code after the body | Apply |
| `MbRunHook` | BedMakeBed.Run | code after the body | ApplyTuned |
| `McRunHook` | Terrain.Mopping.Run | code after the body | Apply |
| `MopRunHook` | Terrain.Mopping.Run | code after the body | Apply |
| `NapSeatHook` | Nap.Run | code after the body | Apply |
| `OjsRhHook` | RabbitHole.WaitForEnterSlot | code after the body | ApplyTuned |
| `OjsServeHook` | ServingContainerGroup.RunBodyForGrabAServing | code after the body | ApplyTuned |
| `OsGrabRunHook` | sOsGrab.Run | code after the body | ApplyTuned |
| `OsSnoopRunHook` | sOsSnoop.Run | code after the body | ApplyTuned |
| `OutfitWaitHook` | Sim.SwitchOutfitHelper.Wait | code after the body | Apply |
| `OwRunHook` | Actors.Sim+ChangeIntoOuterwear.Run | code after the body | Apply |
| `PbHook` | PhotoBooth.TakePhoto.Run; PhotoBooth.TakePhotoWith.Run | code after the body | Apply |
| `PdHook` | ChildUtils.PutDownClass.PutDownChild | code after the body | Apply |
| `PduSurfaceHook` | PutDown.TryToPlaceOnSurface | code after the body | Apply |
| `PeGarbageHook` | PrivateEyeInteractions.SearchThroughGarbage.Run | code after the body | Apply |
| `PeMailHook` | PrivateEyeInteractions+LookThroughMail.Run | code after the body | Apply |
| `PenPickHook` | PlaypenClassic+BeingPickedUp.Run | code after the body; flagwait / penwait: our own wait above EA's body (§13.4, own-waits) | Apply |
| `PenPlayingHook` | PlaypenClassic+PlayingWithOutsideSim.Run | code after the body; flagwait / penwait: our own wait above EA's body (§13.4, own-waits) | Apply |
| `PenSocialHook` | PlaypenClassic+PlaySocial.Run | code after the body; flagwait / penwait: our own wait above EA's body (§13.4, own-waits) | Apply |
| `PenWkPickHook` | WalkerClassic+BeingPickedUp.Run | code after the body; flagwait / penwait: our own wait above EA's body (§13.4, own-waits) | Apply |
| `PenWkTakeOutHook` | WalkerClassic+TakeOut.Run | code after the body; flagwait / penwait: our own wait above EA's body (§13.4, own-waits) | Apply |
| `PetSleepHook` | GeneticsPet.SleepIfPossible | code after the body | Apply |
| `PrsJigHook` | SocialJigTwoPerson.PlanRouteToJigA; SocialJigTwoPerson.RouteToJigB | code after the body | ApplyTuned |
| `PwHook` | RoutingComponent.PushSimsStatic | code after the body; our own wait (docs/1019 row 22, §13.4) | Apply |
| `RaFridgeHook` | Fridge.RouteToOpen | code after the body | ApplyTuned if reachuse2 |
| `RaSynthHook` | FutureFoodSynthesizer.RouteToOpen | code after the body | ApplyTuned if reachuse2 |
| `ResumeTnsHook` | CollegeGraduation.GraduateInPlace.Run | code after the body | Apply |
| `RovHook` | Sim.PlayReaction | code after the body | ApplyTuned |
| `RxsSlotHook` | RabbitHole.GetExitSlot | code after the body | ApplyTuned |
| `ScChairHook` | ChairDining.RouteToForSitting | code after the body | Apply |
| `ScStoolHook` | ChairBarStool.RouteToForSitting | code after the body | Apply |
| `SdiHouseStaticsHook` | Household.Cleanup; Household.Startup; Household.Shutdown; Household.Dest... | code after the body | Apply |
| `SfwCleanHook` | ServiceSituation.CleanUp | code after the body | ApplyTuned if servicefadewalk |
| `ShsRouteHook` | SimRoutingComponent.RouteToSlotAndCheckInUse | code after the body | ApplyTuned |
| `SimFestKeepHook` | ShowStage+EmceePresentSimFestAward.Run | code after the body | Apply |
| `SlrSlotsHook` | RoutingComponent.RouteToSlot | code after the body; holds a change during the body (§13.4) | ApplyTuned |
| `SnfWashHook` | Sink.WashDishes.Run | code after the body | ApplyTuned |
| `SocialNoEffectHook` | Socializing.SocialInteractionA.GetStateMachine | code after the body | Apply |
| `SrHook` | BedSleep.LoopHandler | code after the body | Apply |
| `SsHook` | SpaceSimulator.RideWith.Run | code after the body | Apply |
| `SvcEnqHook` | BarAdvanced.EnqueueInteractionAndWait | code after the body | Apply |
| `TbHook` | AthleticGameObject.TrainSim.Run | code after the body | Apply |
| `TgNauseaHook` | BuffNauseous.ThrowUpOutside.Run | code after the body | Apply |
| `TgRainbowHook` | BuffWretchingRainbows.VomitRainbow.Run | code after the body | Apply |
| `UfaHook` | UpgradableComponent.StartUpgrade; UpgradableComponent.GetUpgradeResult | code after the body | Apply |
| `VenuePickHook` | Lot.MakeSimDoSomethingAfterArrivingAtVenue; Autonomy.Autonomy.FindBestAc... | code after the body | Apply |
| `VfwLotHook` | RoutingComponent.RouteToLot | code after the body | ApplyTuned if vhomefadewalk |
| `VfwShellHook` | ShellWithDoor.RouteInsideShell | code after the body | ApplyTuned if vhomefadewalk |
| `WeddingArchRouteHook` | WeddingArch+RouteToWeddingArchSlot.Run | code after the body | Apply |
| `WfRunHook` | FireSource.WatchFire.Run | code after the body | ApplyTuned |
| `WooHootyWaitHook` | Phone.SendWooHootyText.GoToLotSuccess | code after the body | Apply |
| `WsCurseHook` | BabyDragon+PhantasmalCurse.DoAnimation | code after the body | Apply |
| `WsMegaHook` | Sim+WakeWithMegaphone.Run | code after the body | Apply |
| `WwWatchHook` | WhackASupernatural.Watch.Run | code after the body | Apply |

### 17.4 Not needed

- **Not installed with the v0.3.5 tuning (53)**: `AdOutfitHook`, `AdStartSyncHook`, `MtSaveHook`, `RhHhFilmHook`, `VnServiceSit`, `HcInstHook`, `HcProtectHook`, `HcResetHook`, `HcTailHook`, `HbwHook`, `LsWaitHook`, `NpcPopTaskHook`, `PcgHook`, `PcgPaperHook`, `PcgWatchHook`, `WpSimHook`, `AdInstHook`, `AdRouteHook`, `AdSmcHook`, `MtHooks`, `MtShellHooks`, `RhHhBeepLawHook`, `RhHhBeepMedHook`, `RhHhBegHook`, `RhHhCareerHook`, `RhHhCarMenuHook`, `RhHhCarpoolDbgHook`, `RhHhCostHook`, `RhHhFixUpHook`, `RhHhManagerHook`, `RhHhOppHook`, `RhHhOppMgrHook`, `RhHhPhoneHook`, `RhHhRepairHook`, `RhHhRoutineHook`, `RhHhSchoolHook`, `RhHhSchoolLeaveHook`, `RhHhSimHook`, `RhHhStartHook`, `RhHhStaticHooks`, `RhHhTeleHook`, `RhHhWorkHook`, `VnGig`, `VnQueue`, `VnRealEstate`, `VnService`, `VnSim`, `NpcPopRoleHook`, `PtHook`, `RmFireHook`, `SwCheckHook`, `VenueScoreHook`, `WpLotHook`. Each is installed only with a switch that is False in the release tuning (actdelay, clouded venues, clouded rabbit-hole household, clouded map tags, hitchcause test hooks, wake hooks, unseenloopskipstep, posturecastguard, npcpopcensus, houseboatwait, petidletrace, reachmemofire, venuememo). A player who turns one on gets these frames: they then count as open.
- **Never on a Sim task, by the target's name (27)** [inferred]: `BjHook`, `BSpTryHook`, `CastFillHook`, `CtKeepSaveHook`, `CbSaveHook`, `MtkCtlHook`, `BOtHook`, `BSpCollectHook`, `BuffGridTickHook`, `BilHook`, `CasHairHook`, `CasMakeupHook`, `CasOccHook`, `CasPropHook`, `CrlCategoryHook`, `CrlRowHook`, `CmlHook`, `DisposeSaveHook`, `FglHook`, `SpawnFixHook`, `GfRecalcHook`, `GfSpeedHook`, `HskHook`, `HudUnsubHook`, `MapViewKeepHook`, `PlayHooks`, `BuffGridHook`.
- **Another mod's own task (9)** [inferred], installed only when NRaas Overwatch or ErrorTrap is in the game: `EtdHook`, `ErrorTrapSpreadHook`, `HcOnPerformHook`, `OwResetHook`, `OwPostPlanHook`, `OverwatchSpreadHook`, `OwAlarmHook`, `OverwatchSelectHook`, `OverwatchStuckHook`.
- **Never on a household stack, read by hand (22)** [inferred from the role]:

| Hook | Why |
|---|---|
| `ElHooks` | build/buy exit and lot placement of objects: build mode and lot setup [inferred] |
| `BNcHook` | an NPC car with no driver: the car's own task |
| `BCsHook` | the carpool driver's run (an NPC); riders wait in their own interactions |
| `CompactSaveTaskHook` | OptionsModel.SaveGameTask is the save task itself, not a Sim |
| `DestroyMyselfHook` | Sim.DestroyMyself: pushed on NPCs that leave the world |
| `TrafficReleaseHook` | an NPC car driving off and released: the car's own task |
| `AgeUpAbortHook` | AgingState.PreInstantiateSim: Sims that are not in the world; the active household is [inferred] |
| `BEp4FdInfoHook` | future descendant households built at world load (no Sim task) |
| `HrCreateHook` | Service.CreateSim: the service creating its NPC |
| `IceCreamHook` | the ice cream truck's own route task (G reviews the food truck's CbTruckHook) |
| `IpAgeHook` | AgingState.PreInstantiateSim, as AgeUpAbortHook |
| `NpcPopSendHook` | SendSimHome: role Sims (bartenders, staff) whose role ends; household Sims hold no role [inferred] |
| `NpcPopServicesHook` | Services.Simulate: the services manager's task |
| `BouncerHook` | the bouncer NPC's door watch (BouncerRunHook on its Run is listed) |
| `UsfRunHook` | the unicorn spawn function (world), not a Sim |
| `SlkHook` | selection-change handlers of the HUD, camera and trackers: the UI task |
| `MtkVisHook` | the map tag visibility task (UI), not a Sim |
| `SwAbuseWaitHook` | a social worker situation state (NPC), started from the situation, not a household interaction |
| `SwAdoptWaitHook` | a social worker situation state (NPC) |
| `SwPetAdoptWaitHook` | a social worker situation state (NPC) |
| `SwPutUpWaitHook` | a social worker situation state (NPC) |
| `WlsHerdHook` | the wild horse herd callback (NPC horses) |

- **Cannot yield (300)**: every swap of the class has `yields = no` in the swap table (no path in the call graph; delegates are not followed).

### 17.5 Outside the swap table

| Swap | Can sleep | Household stack | Verdict |
|---|---|---|---|
| CompatResolve `kCrHooks` (`CompatResolve.cs`), installed at world load on other mods' copies of EA methods, only when such a mod is in the game | Cleanup, SurveyLot, PortalStart, HarvestCopy, OccultAdd, OccultRemove, BoatRun, BirthHave, BirthCleanup, BreakRun, BreakCleanup, WooHootyWait: yes or likely, as the EA method each copies [inferred]; QuitGuard, RouteOpts, WishCopy, ElevReset, CasAdd, CasRow: no or not a Sim task [inferred] | yes for the first group when the mod's interaction runs for a household Sim | **open** for the first group (only with that mod), not needed for the second; none is in the swap table, so `tools/swap-stack-audit.ts` does not see them either |
| `CopyStub` (`UiCaches.cs`: `MotiveBarHook.ArrowOrig`, `BuffGridHook.TimeoutsOrig`) | UI methods | no (UI task) | not needed |
| `VirtualSwap.cs`, `SavedStacks.cs` test swaps | test targets of our own | no | not needed |
| `VnInst` | landing class only, never installed (§9) | none | listed |

IL patches (`mods/ilpatch`) change EA's own methods and are not hooks; they are not covered here.

### 17.6 Limits, and what it takes to say "household never restarts"

- The scan is static and reads text: a gate written in another form (a field set elsewhere, a non-switch condition) counts as "installed"; a caller reached only through a delegate or reflection is not followed ("not classified" when no caller is found). The shape is read for the first yielding method of a class only.
- Weak paths are a judgement on the call graph, not a proof. To close them: rerun the call graph with the unrelated overrides cut, or the dump.
- Roles are read from names and purpose comments [inferred]; no target was read in the game's code for this section.
- Steps, cheapest first: (1) review the 28 pass-through hooks of 17.3 and list them (about 1-2 h with suites, as §13); (2) the 129 others one by one, or move their after-work into the interaction's `Cleanup` as §15 did (hours per group); (3) a `savestackdump` / `savestackmap` run with `scope=household` lines (docs/1018), which names the hooks that really sleep under household Sims, whether this table calls them strong, weak or not needed.

## 18. Lambdas and closures of ours in a save (2026-12-15, static on EA 1.69 plus one real dump)

The compiler numbers its names (`<EnterHook>b__3ad`, `<>c__DisplayClass3ad`), and the numbers shift with every build. A save can name both: the dump of the 2026-12-14 run holds two frames of `RheEnterHook.EnterHook` with a `<>c__DisplayClass3ad` local and its delegate [measured]. This build calls that class `3ae`.

EA's own save code does not use the numbers [verified, IL]:

- **Method** (frame or delegate): `PersistWriter` cuts a name that starts with `<` after its first `b` (docs/576 says at `>`, which is wrong). `PersistReader` takes the one method of the class that starts with that text; two matches give none. A frame must also match the IL checksum; if not, `savedstacks` looks for a unique checksum.
- **Closure class**: `PersistedClass.ReadEncodedType` resolves a compiler-made class to the only nested class of its outer class whose name starts with `<`. If the outer class has several, `PersistedClass.Init` does not save it at all, in any version.

So renumbering alone loses nothing. What would: a hook class that goes from one closure to two or back, or a method that gets a second lambda. Against v0.3.5 (EA, `bf61e2cb4389`) no class changes its closure count. Against v0.3.4 only `Fixes` itself (never saved, it has over 100) and the social worker classes `Sw*Hook` / `Sw*WaitHook` differ. No saved alarm of ours holds a lambda [source search: ours are `NeverPersisted`]. Not run in a game: a v0.3.5 save with such a frame loaded by this build.

## 19. Hook frames that make a task unsavable (2026-12-20, branch `bugfix/unsavable-frames-rc4-1220`, built, not run in the game)

Handoff with the order of work: `docs/handoff/unsavable-frames-rc4-1220.md`.

### 19.1 Cause

The game saves every sleeping script task with the values on its stack frames. One value it cannot write fails the whole task: the save keeps a failed entry for it, and at every load of that save the Sim is reset [verified in the managed code; the failed entries are measured in saves]. Several hooks of ours held such a value while they waited: a record of our own class, or the compiler's closure class of a lambda. The check is on the value, not on later use, so a local that is no longer needed still fails the task while it holds its object [inferred: no liveness test was seen].

Measured on Steam, saves with at least one failed task: 3 of 30 without mods, 16 of 30 with v0.3.5, 18 of 30 with rc4b. The fault is older than v0.3.6. That these hooks explain the difference is [inferred] from an offline scan of failed saves; the run in 19.6 tests it.

### 19.2 Fix pattern

No object of our own classes in a frame that waits. The record stays in its static table; the waiting frame keeps a flag, primitives and game types. After the wait a helper looks the record up again, and "not there" is a valid answer (after a load, a world change or a cleared table). Closures are created in a helper that returns before the wait. Our types do not get `[Persistable]`: that would write them into saves, and removing the mod would then break them.

RecordSkip gates (2026-12-25, static, not run in game). `RsGateId` sleeps for move-in, resort conversion, venue buy and lot
buy/build/bulldoze, and held closures and delegates there. Now the delegates live in `RecSkipEnsureCore`'s static table and the
sleeping frame holds only the lot id, a `long` token, ints, bools, the name string and base-library lists. The token starts at the
process's clock and only grows; the lot id is compared too; world quit and load clear the table. A gate resumed from a save finds
no entry and refuses the action (message "still loading, try again"), except the free venue buy, which never blocks. Move-in no
longer sleeps: it pages one step, lists the lot for the value refresh, and the drain finishes. An entry whose Sim is destroyed is
dropped by the next gate after twice the timeout. `HlPageSync` and `CbFirst` do not sleep in our code. The audit now also checks
helpers that sleep for a hook.

### 19.3 Hooks changed

| Place | Held before | Now |
|---|---|---|
| `SeatClash.cs` `ScChairHook.RouteHook`, `ScStoolHook.RouteHook` | `ScRun` across the walk | flag; `ScBegin` / `ScEnd` look the run up |
| `SeatClash.cs` `ScPushHook.PushHook` | `ScRun` across the push wait | flag; `ScPushedAt` looks it up; released body kept as `PushHook_v035` |
| `SeatClash.cs` `ScTakenEarly` | the other Sim's `ScRun`, an enumerator | lookup in `ScOtherOn` |
| `NextPlan.cs` `NpPass` | `NpGap` across the game's autonomy pass | `NpPassPre` holds it and returns primitives |
| `TendSkip.cs` `TcRoute`, `ClipEngine.cs` `CcPlan` | closure of the target test, across the grace sleep | `target` argument and static `CcIsTarget` |
| `StairDup82.cs` `SwePortalHook.StartHook` | closure of the deadline alarm, across the stair walk | `SweArmDeadline` creates it and returns the handle |
| `VenuePickTime.cs` `VenuePickHook.PickHook`, `FindHook` | `VpPick` across the game's pick and search | flag; the open pick is found by task |

No switch, tuning value or household rule changes. `BuRouteHook.RouteHook` and `LdsQueueHook.WaitHook` were read and hold only game types, primitives and base library lists; not changed.

### 19.4 Static check `waitinglocals`

`tools/waiting-hook-locals.ts` reads the local signatures in the built `Ts3Fixes.dll`, compiler temporaries included, and fails when a method listed in `tools/selftest/waitinglocals/waiting-hooks.txt` has a local of our own class, a closure, a delegate or an enumerator. `tools/selftest/waitinglocals/run.ts` runs it in the selftest. Limits: it covers only listed methods, so a new hook that waits must be added by hand; it looks at locals, not at arguments or values on the evaluation stack. `--discover` lists every method that calls an `*Orig` method and has such a local (244 rows, most not triaged; many may never wait).

### 19.5 Static review and pre-mortem

Static review (2026-12-20, diff against d928468ec0 read in the source): each helper leaves its table as the old code did on the normal exits. Differences found, all accepted: a pick nested in a pick is closed by the inner one and the outer one finds none; `ScEnd` without a record only releases the seat after a failed walk and skips one statistics row.

Pre-mortem, what could still go wrong:

- Another waiting frame of ours holds an unsavable value and the rate stays high. Known gap: the rule frames under `BuRouteHook` (`RouteBlocked` and its rules, up to three frames deep) are not triaged.
- A save made by an older version, with a Sim asleep in a changed body, resets that Sim once at load. Only `PushHook` had a common healthy old frame, and its old body is kept.
- A failed entry that is already in a save stays there; the fix only prevents new ones.
- A record is gone after the wait (table limit or world load): the seat hold is released on failure, otherwise one statistics row is lost.
- A later edit brings a closure back through a hidden compiler temporary: the check reads the built DLL for that reason, but only for listed methods.

### 19.6 How the 30-save test is read

Queue `srm3-fixarm-1220`: a smoke job, then `srm3-sf-fix-steam`, 30 saves with the same steps as the earlier arms. The job's own PASS only says that the saves were made. The result is the number of saves with a failed task: `node tools/harness/srm3-scan.ts --prefix SvFail-fix-`.

| Arm | Saves with a failed task |
|---|---|
| no mods | 3 of 30 |
| v0.3.5 | 16 of 30 |
| rc4b | 18 of 30 |
| rc4b plus this fix | not run |

Close to 3 of 30: the fix removes our part of the fault. Close to 18 of 30: the cause is elsewhere, start with the `BuRouteHook` rule frames. In between: part of it is fixed; name the hooks on the remaining failed tasks before deciding. With 30 saves a difference of a few saves is chance. Fewer than 30 saves scanned, or a failed smoke job, is no result. Steam only: the EA set is built, without a queue.

## 20. SafeSpot route check asleep during a save (2026-12-28, branch `bugfix/safespot-asleep-save-1228`, built, not run in the game)

Ours, on by default in v0.3.7. Order of work: `docs/handoff/safespot-asleep-save-1228.md`.

### 20.1 Cause
- [verified, `waiting-hook-locals.ts --discover`] `SemRoutable` (`SemLot`, `SemEntry`) and `RoutableCheck` (`SpotVerdicts`) held our classes on a frame that can sleep.
- [verified, EA 1.69 IL] EA `Sim.IsPointInLotSafelyRoutable` holds a `RadialRangeDestination` (no `[Persistable]`) across the plan.
- [inferred] which value the save writer refuses first, and that it refuses the destination type.

### 20.2 Fix
`EaCheck` (SpotEdgeMemo.cs) replaces EA's check with the same order and answers, written from the behaviour; the sleeping frames hold no objects of ours.
[verified] the EA 1.69 and Steam 1.67 IL of the check are identical. Another mod's hook on the check is still called (memo off, one log line).
`waiting-hook-locals.ts` now treats callers of the check and of `Route::PlanFromPoint` as sleeping frames and refuses `RadialRangeDestination`. Mutants: 4/4 killed.

### 20.4 Rule review (2026-12-28)
- Our structs (`VerdictKey`, `RouteProfile`) on the sleeping frames would be written into the save by type name [verified, static, docs/51 I-873-2]; now in a held record, the frame keeps its number. Load without the mod: the frame is of our method, so the task is dropped and the Sim reset anyway (section 2) [inferred for these two frames].
- The audit refuses our structs. 46 older methods with one are in `known-offenders.txt`; not fixed, not examined for sleeping.
- `finally` around the sleeping calls drops the record: handlers come from the method, the saved stack keeps an instruction offset [inferred; the game test covers it].
- The memo diagnostic compares with EA's body again (`RoutableOrig`, planned sync).

### 20.3 Static review and pre-mortem
- Unproven: the Callback arguments of `CreateTeleportInstanceToPosition`, frames further up than EA's 25 direct callers.
- Open: `AttemptToPutInSafeLocation` (HssRun) and the NRaas ResetTask call (HssOwReset), both diagnostics, reach the check while their frames hold our objects.
- Pre-mortem: a save during a sleep inside another mod's hook on the check still fails; `EaCheck` differing from EA's in an untested case (no basement case, no `why` output) would pick a different spot; a game patch changing the check is not followed.
- The test-only hold (`SafeSpotHold ["arm"]`, never armed by the game, skips household Sims, 120 s cap) sits after the plan, so it proves the check's frames, not the job-in-flight state of the async wait.
- Game test: queue `safespot-asleep-save-1228-ea` (HOLLOW without a `safespothold: holding` line and `routable_waiting` of 1 or more). Hitch comparison against the current build: not designed, not queued.
