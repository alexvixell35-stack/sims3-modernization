# 909. ts3fixes' own world-lot timers: `HourlyPasses` and the PartnerPull pass (2026-12-05)

The world-lot split measurement (`worldlotsplit`, docs/358 §16.2 run 3 on the fork branch `feature/worldlot-split-1204`, not in main) ranks two of our own timers second and third among the world lot's no-owner timers: `Fixes.HourlyPasses`
(182 ms a wall minute in BP from 8 fires, 244 in SV from 13: 19-23 ms a fire) and the PartnerPull pass (164 / 139 ms from
1059 / 1654 fires: about 0.15 ms a fire). This doc says where the time goes and what was built. The costs in §1 are code reads plus the older
measurement named; the game runs are in §9.

## 1. The 21 hourly passes

One alarm (`ErrorTrapSims.cs`, 1 sim hour) runs `sHourlyPasses` in one callback. Per-pass cost, release defaults:

| pass | switch (release) | what one run walks | cost |
|---|---|---|---|
| `OutfitWaitSavedPass` | on | every entry of `ScriptCore.Simulator.mObjHash` (all script objects), a proxy cast and a reflection type test each | 12 ms [measured 2026-11-17, docs/617 §9; the walk is unchanged since] |
| `DreamNodeDeadSimPass` | on | every `EventTracker` listener of every event and key | 7 ms [measured 2026-11-17, docs/617 §9; the drop list is a `RefSet665` since] |
| `CelebDeadSimPass` | on | every `SimDescription` of every non-active household, two reflection reads each | 1-2 ms [inferred] |
| `DnpSubjectCachePass` | on | every `NodeSubject` key, one reflection read each | about 1 ms [inferred] |
| `ExitCbSweepPass`, `DnpRemovalKeysPass` | on | `Queries.GetObjects<Sim>()` (a native query each), 1-3 reflection reads a Sim | about 1 ms each [inferred] |
| `BuffStatePass` | on | every Sim: its alarm handles in the global manager's index | about 1 ms [inferred] |
| `ErrorTrapSimsPass`, `ErrorTrapLookupPass`, `ErrorTrapCtlPass`, `OverwatchDeadSimPass` | on | NRaas tables (one entry a Sim or less) | under 0.5 ms each [inferred] |
| `GhostReactDeadSimPass`, `FightOrphanPass` | on | every Sim, one field or the current interaction | under 0.5 ms each [inferred] |
| `TinyUiEventRegPass`, `CustomCtlSweepPass` | on | one native `IsWindowAttached` a registered window | under 0.5 ms each [inferred] |
| `StoreWorldEventsPass`, `CookClickPass` | on | three event lists; the noted cooking processes | under 0.1 ms [inferred] |
| `SeasonsDeadSimPass`, `CasUiHandlersPass`, `SimRefsDeadSimPass`, `DeadSimCountPass` | off | return at the switch test | 0 |

[measured] is the `hourlypass:` log of phase-20261117-1133 (47 fires of about 26 ms; only these two passes were at or
above the 3 ms line). 12 + 7 of today's 19-23 ms: the likely 20 ms is those two, and mostly the first.

## 2. Built: `outfitwaitsavedcache` (default off)

The pass needs the `AlarmOneShot` tasks whose callback belongs to a Magic Mirror makeover. [verified, decompiled
`AlarmManager`, and `managed-callgraph.ts callers`]:
- `AlarmOneShot` is built only by `AlarmManager.InvokeYieldingAlarm` (called only by `AlarmManager.Simulate`), which adds
  it to that manager's `mAlarmOneShotList`. It leaves the list when it ends (`AlarmOneShot.Simulate`), or is destroyed by
  `RemoveAlarm` (not started), `RemoveOneShotIfNeeded` or `AlarmManager.Dispose`.
- The list is not saved (`AlarmManager.Write` writes the timers only), so a task that resumes from a save is in no list.
- An `AlarmManager` is built only by `Lot`'s constructor; the global one is the world lot's.

So with the switch on the table is walked once per world load (that catches the saved tasks; their ids are kept and
dropped when the task ends), and a later pass reads only those ids plus the lists of `AlarmManager.Global` and of every
lot. Each id is looked up in the table again, must still be that `AlarmOneShot`, and goes through the old rule
(`OwSavedOne`: makeover callback, actor gone, household rule), so the same tasks end and the same counters move. Not
save data. `outfitwaitsavedcacheverify` (default off) also walks the table in a cached pass and judges the `AlarmOneShot`
tasks the cached set lacks (§8: their count 6203 is information; 6210 and 6211 must stay 0).

## 3. Built: `hourlyspread` (default off)

`DreamNodeDeadSimPass` has no cheap exact form: a listener can be added for a node whose owner is already gone, and
nothing counts listener adds or destroyed Sims, so a pass that skips "when nothing changed" cannot prove it. Walking only
the no-Sim key (where `ActiveDreamNode.ResetListener` puts a third-party trigger, and where a destroyed Sim's
`EventListener.Key` reads 0) would be about ten times cheaper but drops the old pass's reach into other keys; not built.
Instead the stop is cut: with `hourlyspread` on, the alarm starts a task that runs the same passes in the same order, one
a tick (`Simulator.Sleep(0)` between them), so the longest stop is the longest pass instead of the sum. The work is the
same, and it leaves the world lot's row (it is a task of its own), so read the `hourlypasses:` line, not the world-lot split's key.

## 4. PartnerPull: `partnerpullidle` (default off)

Each fire of the 0.5 sim-minute alarm reads the current interaction of every Sim in `LotManager.Actors` and keeps the
few that are a `Bed_ReadToSleep` or a `SocialInteractionA` whose linked half is still queued on the partner. That scan is
how a wait is found; no event or count says "nothing waits", so there is no identical early-out. The period is not
needed by the rule: the grace is 1 sim-minute, so a wait is pulled 1.0-1.5 sim-minutes after it starts. With
`partnerpullidle` on, while no wait is open only every second fire looks (1 sim-minute); with a wait open every fire runs,
so the grace is timed as before. A pull then comes 1.0-2.0 sim-minutes after the wait starts, and the idle cost halves.
`partnerpull` is on in release, so the pass cannot simply stop.

## 5. Names, counters, tests

| counter | meaning |
|---|---|
| 6200 `hpOwcCached` / 6201 `hpOwcWalks` | cached passes / table walks with the cache on |
| 6202 `hpOwcVerifySeen` / 6203 `hpOwcVerifyMissed` | `AlarmOneShot` tasks seen by verify walks / of those not in the cached set (information, §8) |
| 6210 `hpOwcVerifyEndMissed` / 6211 `hpOwcVerifyStale` | §8: tasks the full rule ends that the cached pass did not / ids outside the set on two passes in a row (both must be 0) |
| 6204 `hpSpreadRuns` / 6205 `hpSpreadBusy` | spread runs / hours left to a run still going |
| 6206 `hpPpIdled` / 6207 `hpPpIdleScans` | PartnerPull fires that did not look / that looked, switch on |
| 6208 `hpAqrRemoved` / 6209 `hpAqrQuits` | §7: our alarms removed at a world quit / world quits handled |

Log (switch `alarmtime`): `hourlypass: <name> <ms> ms` per pass of 3 ms or more as before, and one
`hourlypasses: <ms> ms, longest <name> <ms> ms, ticks <n>` per hour. Self-checks: `tools/selftest/hourly` (the walk rule,
verify, and a seeded model of 20,000 steps where the cached candidates equal the full walk on every pass, with a control
that verify reports a task outside every list; the spread order), `tools/selftest/alarmquit` (§7),
`tools/selftest/partnerpull` (the idle rule: every fire
with the switch off or a wait open, one in two when idle, a new wait seen within two fires). Queue
`perf-hourly-1205.json` (written, NOT RUN): BP 30 min natural, release defaults + `alarmtime` + `worldlotsplit`; arm A the
three switches off, arm B on, arm C on with verify. Build set `game-copy/perf-1205/`.

## 6. Found on the way, not changed

- [verified, decompiled] `OutfitWaitSavedPass` ends a task with `Simulator.DestroyObject`. For a task made in this
  session, EA's `mAlarmOneShotList` still holds the dead task (only `AlarmOneShot.Simulate` removes a started one), and
  through it the makeover and its gone actor, until the lot is disposed. A saved task (the pass's case) is in no list.
- 16 world-load starters call `AlarmManager.Global.RemoveAlarm(<static handle>)` with the handle of the world before:
  see §7. (The first version of this note said 17 and that the old handle needs no removal. Both were wrong: the
  17th, `EpBatch1bLogic.cs` `sEgStopAlarm`, already forgets its handle at world load, and the removal can be needed.)

## 7. A handle of the world before: `alarmquitremove` (default off when written, ON since v0.3.4)

2026-12-23: seven more handles were missing from the list below and are removed at world quit too (docs/12236).

`ErrorTrapSims.cs`, `PartnerPull.cs`, `CallCensus.cs`, `DeadRefs.cs`, `DishPileCap.cs`, `DormantProbe.cs`, `FireGreet.cs`,
`HiddenRoom.cs`, `HorseshoeSolo.cs`, `ModTime.cs`, `NpcStallEnd.cs`, `PcCheck.cs`, `ReactOverlay.cs`, `SaveCleanup.cs`,
`UnseenTeleportGoal.cs` and `VehicleLeaks.cs` each keep the handle of a repeating alarm on `AlarmManager.Global` in a
static and, at every world load, remove that handle before they add the alarm again.

**Is the manager per world, and are handles reused?** Read in the decompiled `AlarmManager`, `AlarmHandle`, `Lot` and
`LotManager`, with `managed-callgraph.ts callers`:
- [verified] A handle is `(lot id, ++mAlarmCounter)`, and two handles are equal when both parts are. The counter is a
  field of one manager: 0 in a new one, the saved value in one read from a save.
- [verified] A manager is built only by a `Lot`. `LotManager.AddLot` builds a new `WorldLot` at world load, and the saved
  world lot's manager then takes its place (`Lot.LoadSaveManager_ObjectGroupsPostLoad`). So `AlarmManager.Global` is a
  new object in every world, with its own counter: the same handle is issued again.
- [verified] Timers with one handle share one list, and `RemoveAlarm(handle)` clears the whole list.
- [verified] When a manager takes the global slot and the slot is not empty, it re-adds every live timer of the old
  manager under its old handle. `GameObject.Dispose` and a few others clear the timers they own; an ownerless timer, as
  all of ours are, is not cleared.
- [inferred] The slot is emptied only by `AlarmManager.ShutdownGlobalAlarmManager`. No script DLL calls it, and
  `LotManager.Shutdown` does not. Native code calls `LotManager.Shutdown` at world quit and may call this one too: the
  game binary was not searched. So our alarm is probably carried into the next world, but that is not proven.

**What can go wrong.** At the second world load of a process the starter removes the old handle from the new manager.
If our alarm was carried, that removal is needed. Either way it also ends every alarm of the new world that has the
same number: a saved one, or one added during the load. The plain case is the same save loaded twice with one more alarm
added before the starters the second time. The first starter's old handle is then the number of that extra alarm; the
starter ends it and takes the next number, which is the second starter's old handle; and so on down the line. In the
model all 16 starters end one alarm of the new world and 15 are left without their own. With the same load order both
times nothing is lost, which is why this went unseen. [inferred] No loss was reproduced in the game, and how often the
two counters meet in play is not known.

**Fix.** With `alarmquitremove` on, Instantiator's world-quit handler removes the 16 alarms from the manager that
issued their handles and sets the handles to the invalid one (`AlarmQuit.cs`). Nothing of ours is carried, and the
starters meet an invalid handle, as in a new process. It is right whether the slot is emptied or not. Two simpler fixes
are not: forgetting the handle without removing the alarm, and skipping the removal when the manager changed, both
leave the carried alarm running beside the new one. Off by default because it is not identical to the old code even
with no shared number: a carried alarm of ours can no longer fire between the quit and the starter.

**Self-check.** `tools/selftest/alarmquit` models the managers as read above and runs the old code, the fix and three
mutants over 1,080 scenarios (two and three world loads, nine save counters, five alarm counts during the load, the slot
never emptied / emptied before / after our quit handler). The fix: one live alarm per starter after every load, no
alarm of the loaded world ended. Where the old code ends no foreign alarm, the fix leaves the same alarms. The three
mutants are caught: the two above double the alarms, and "remove at quit but keep the handle" still ends foreign ones.
The model's saves hold an alarm on every second number, so its share of lossy scenarios says nothing about the game.
Not run in the game; a forced repro (two world loads in one process, one more alarm before the starters) is open.

## 8. Arm C failed: the verify counted ended tasks (2026-12-05)

Queue `perf-hourly-1205`, arm C (BP 15 min, seed 12345): `hpOwcVerifyMissed` 52 (wanted 0) over 127 cached passes, 41
walks and 207 tasks seen. Arms A and B passed.

**Cause.** [verified: decompiled `AlarmManager`, `OneShotFunction`, `Lot`, `LotManager`, `GameObject`; `managed-callgraph.ts
callers`; disassembly]
- No other owner exists. `AlarmOneShot` has one `newobj` site, `AlarmManager.InvokeYieldingAlarm`, which adds it to that
  manager's list. `AlarmManager` has one, `Lot`'s constructor (`LotManager.AddLot`: a `Lot` or the `WorldLot`).
  `LotManager.AllLots` holds every lot and `AlarmManager.Global` is the world lot's manager. Objects and Sims add their
  alarms to their lot's manager or to Global (`GameObject.AddAlarm`).
- Every path that takes a task off a list destroys it first: `AlarmOneShot.Simulate` (it runs after
  `OneShotFunction.Simulate`, whose `finally` calls `Simulator.DestroyObject`), `RemoveAlarm` (`TryDestroyIfNotStarted`),
  `RemoveOneShotIfNeeded` (`OnReset`, `OnDispose`) and `Dispose`.
- A destroy is deferred (docs/51 V-631-10): the id is queued and the script tick's drain takes it out of `mObjHash`
  (`Simulator.DerefObj`). The host's task lookup `0xD74240` reads the two handle maps (and the pending-add map), not that
  queue, so `HasBeenDestroyed` is also false until the drain.

So for the rest of its tick an ended task is still in the table and in no list. The verify walked the table and counted
it. The lists were complete; the count was the wrong test. [inferred] The 52 misses are such tasks: no line named them
(the log loss below), and the code leaves no other class. The new verify line names the callbacks.

**Outcome: none.** The rule ends only a makeover `ChangeOutfitCB` alarm whose actor is gone. An ended task is already on
its way out; the full walk would queue its id a second time and count [2083] once more. A live makeover task is always
in the set [verified]: `MagicalMakeover` adds the alarm with `Target.AddAlarm` (the mirror's lot manager, or Global), the
timer does not repeat, so it has left `mTimers` before the callback starts and `OnReset` / `OnDispose` cannot find it.
Only the end of `Simulate` or the lot's `Dispose` takes it off the list.

**Change (verify only; the cached pass without verify runs the same code).**
- [6203] is information.
- The rule now also judges the tasks outside the set and ends what it would end, so with verify on the pass does what
  the full walk does. [6210] `hpOwcVerifyEndMissed` counts those ends: must be 0.
- [6211] `hpOwcVerifyStale` counts ids outside the set on two verified passes in a row. An ended task is gone one tick
  later, so such an id is a live task the cache does not reach: must be 0.
- Either one makes the next pass walk. A count miss alone no longer does (arm C walked 40 times for nothing).
- The line goes to ts3native.log through `HcLine`, with the callbacks of up to four missed tasks.

Limits: [6210] also counts a makeover task with a gone actor that ended in the pass's own tick (harmless). [6211]
cannot see a live task outside the set that ends within the hour.

**Log loss.** `ShortcutLog` writes to `ts3fixes.recent`, a ring of 40 lines in memory. Only the agent's patch status
returns it; it never reaches ts3native.log, and trip shortcuts fill it in seconds. The verify lines went there. 38 other
`ShortcutLog` calls with a switch prefix (28 switches, 23 files, among them `vacexport`, `vacstoreguard`, `ageupswap`,
`outfitwaitsaved`) have the same limit; lines for ts3native.log need `DiagLine` / `HcLine`. Not changed here.

**Same blind spot elsewhere.**
- `hourlyspread`: no cache. It trusts a flag (`sHourlyRunning`) and not the task; the flag is cleared in the task's
  `finally` and at world load. No hit.
- `partnerpullidle`: its set is its own scan of `LotManager.Actors`, every second fire; no manager list. No hit.
- `mObjHash` has no other reader in ts3fixes.
- Passes that read `mTimers` / `mGameObjectIndex` (`DeadRefs.cs`, `SimResetAlarms.cs`, `BuffSharedState.cs`,
  `FightOrphan.cs`, `SandwichAlarm.cs`, `UpgradeFailAlarm.cs`) cannot see a running callback of a timer that does not
  repeat, for the reason above; the first three read Global only (where EA puts a Sim's alarms). Leads, not checked.

Self-check `tools/selftest/hourly`: 50 hours with one task ended in the pass's tick give 50 count misses and no fault;
the first verify's gate (the mutant) fails on the same history; a live task outside every list is stale on the second
pass. Queue `perf-hourly-1205b.json`: arm C only, set `game-copy/perf-1205/` rebuilt (the old packages are
`*.pre-owcfix`). Result in §9.

## 9. Results (2026-12-05)

All arms: Baseline-BP natural play, seed 12345, release defaults plus `alarmtime` and the world-lot split measurement
(`worldlotsplit`, fork branch `feature/worldlot-split-1204`), on the perf branch's build of that day.

Queue `perf-hourly-1205`, arms A (all three switches off) and B (`outfitwaitsavedcache`, `hourlyspread`,
`partnerpullidle` on), 30 min each: both PASS.

| | A (off) | B (on) |
|---|---|---|
| `hourlypasses:` per sim hour | 16 ms in 1 tick (longest pass 7.3 ms) | 10 ms over 21 ticks (longest pass 4.0 ms) |
| `Fixes.HourlyPasses` in the world lot's timers | 172 ms a wall minute | out of the top 10 |
| PartnerPull pass | 142 ms a wall minute | 88 ms a wall minute (fires the same, about 1320 a minute) |
| world lot's no-owner bucket | 2118 ms a wall minute | 1943 ms a wall minute |

The `hourlypasses:` line is per fire and the same in both runs. The ms a wall minute come from two separate runs on a
desktop that was not idle, so take them as a direction, not as a size.

Arm C (`outfitwaitsavedcache` + `outfitwaitsavedcacheverify`, 15 min): FAIL, `hpOwcVerifyMissed` 52 (§8: one-shot
alarm tasks outside the cached set that had already ended). After the fix in §8, queue `perf-hourly-1205b` (arm C
again): PASS in 22 min. The gates were `hpOwcCached` >= 10, `hpOwcVerifySeen` >= 1, `hpOwcVerifyEndMissed` 0,
`hpOwcVerifyStale` 0 and `hpSpreadRuns` 0.

`alarmquitremove` (§7) has its self-test only; no queue turns it on.

