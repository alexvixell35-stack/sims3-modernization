# Handoff: save-alarms-1214 (review of the save name and saved alarm fixes)

Done in code, offline suites green (socialworker 145 checks, savenames 188 checks):

1. Social worker (`SwOnLot.cs`): the on-lot visit waits one sim-minute in EA's `WaitToRoute` on EA's own `TimeToRoute` alarm, always saved, marked as yielding (the mark is a bit of the saved timer [verified, IL]). `SocialWorkerWorldLoad` is gone. All four visit types, same IL in EA 1.69 and Steam 1.67 [verified]. EA's off-lot alarm is marked as yielding too. New compared with EA on the lot: `TimeToRoute` makes EA's off-lot checks, so an adoption or put-up visit waits again while no teen or older is home, and adoption and put-up visits end when the household is no longer active.
2. Visits already stuck in an old save are left alone: a `RouteToLot` whose Init never ran cannot be told from a running one without doubt for all four types.
3. Cut names (`<Outer>`) resolve by hook class only.
4. `SaveNames.Record` takes the owner from `Patch`'s target type.
5. `SwapDelegatesCheck run` prints three numbers: read back, found by our name table only (not read from a save), lost.
6. A refused formatter hook logs `savenames: formatter hook refused: <formatter>.<method>` and counts in `refused=` of the `savenames:` line.

## For the agent on test/save-removal-1214

- FAIL rule for the second queue: any line matching `savenames: formatter hook refused` fails the run.
- The check's line must end in `0 lost`; the middle number is not a read back.
- Packages: not registered yet. Do not fill `game-copy/PLACEHOLDER-savefix-*` from this branch before "Open" is done.

## Vacation (point 7, corrected)

During our 10-minute teen check EA's own return alarm is still in the save (`mNormalVacationLengthAlarm`, type AlwaysPersisted, owned by EA's situation code) [verified, IL]. It does not help when no teen is left: `ShowReminderAndWaitToBringParents` removes the alarms first and then asks a random teen for its gender, so an empty list ends in an error and the adults stay away [inferred: the list call is taken to give null for an empty list, not run]. With the mod, `VacationWorldLoad` brings them back (teens = 0). Without the mod such a save keeps EA's bug; that is the same as EA alone.

## Fifth agent: the wait on the lot

- `SwOnLot.cs`: when the minute ends our own alarm (`SwRouteStart.Run`, never saved) starts EA's on-lot step, without EA's off-lot checks, for all four visit types. EA's saved alarm (`TimeToRoute`, 30 sim-minutes) stays behind it only for a save made in that minute; it is known by `RepeatLength` = 1, a field EA does not read on an alarm that does not repeat [verified, IL]. `SocialWorkerWorldLoad` sets our alarm again, whatever the switch says. This replaces point 1 above where they differ.
- Left over: a save made in that minute and then played WITHOUT the mod. The visit goes on through `TimeToRoute` after up to 30 sim-minutes, with EA's off-lot checks (adoption and put-up types). Also, the visit starts one sim-minute later than EA's; that is the fix itself (#87).
- `SaveNames.cs`: plain `Patch` calls again, so that check-live-map and the swap audit see the four formatter hooks.
- Swap audit: eight rows added and read by hand (four waits, four formatter hooks).

## Plant growth alarms lost in older saves: built

`PlantAlarms.cs`, switch `plantalarmrepair` (`kPlantAlarmRepair`, on), called once at every world load; suite `tools/selftest/plantalarms/run.ts`.

- A plant whose handle is in no `mTimers` (the world's and every lot's) gets EA's alarm again, with the same values as `Plant.OnCreation`, and its last evaluation time is set to now. Growing, dead and harvestable plants and plants in an inventory alike; household plants too.
- Left alone: a plant with a known handle (also when the alarm is due now or is kept by another lot), the constructor's invalid handle, a destroyed plant.
- One log line with the number repaired and the number of errors; no line when every plant is healthy.
- Not proven: that `Queries.GetObjects<Plant>` returns plants in an inventory [inferred]. Lots that are parked at world load have no plants to repair; their plants are looked at in a later load where the lot is there. No game run yet.

What is known about the alarm:

- [verified, IL, EA 1.69] Only `Plant.OnCreation` makes the alarm (5:00 plus a random part of the variance, all days, type 0, `GameObject.AddAlarmDay`); nothing removes it. `CrystalPlant` calls it too; no other Plant subclass overrides it. So no Plant class goes without it by design; only the constructor's invalid handle means it was never made. `GardenStation` has its own field of the same name and is not a Plant.
- `mDailyEvaluatePlantGrowthAlarm` and `mLastEvaluationTime` are normal saved fields. Look the handle up in `mTimers` of the plant's lot AND of `AlarmManager.Global` (`MoveAlarms`).
- `OnCreation` also sets `mLastEvaluationTime` to now. A repair must do that too, or the first evaluation counts the whole lost time at once (docs/593 G2).
- EA drops a repeating alarm whose callback threw, so a missing alarm is not proof that our mod lost it. The repair sets it again at the next load in both cases.

## Open

- **Next (sixth agent stopped at its context limit, 635bafc8e):** the plant repair is not compiled against the game's assemblies yet, and none of its 16 mutants was run. Offline suites pass: plantalarms 81 checks, savenames 194. The two old survivors below now have cases (read with the switch off; two overloads of one hook class), their mutants were not run again.
  1. Wait until the checks of `bugfix/vninst-stack-1214` and the gate of `test/save-removal-1214` are done (they go first) and no timing job runs.
  2. `bash <scratchpad>/sal/line.sh pb.sh` (free slot, capped): both builds to the new folders `game-copy/save-alarms-1214b-ea169` and `-steam167` (stops when one exists), suites, mutants of the four files, `selftest-all.ts`. Results in `sal/pb.log`.
  3. Check that `git status` shows no leftover mutant. Register both packages in `builds.json` as `ts3fixes.package.save-alarms-1214b-<edition>` (`sal/reg.mjs` did it for the old names), then commit and push with `sal/push.sh`. The packages of 1f392bf6b stay as they are: a game test uses them.
- Packages from 1f392bf6b: `ts3fixes.package.save-alarms-1214-ea169` (sha256 1487176ba5f6, build name in the tuning `save-alarms-1214-ea169`) and `ts3fixes.package.save-alarms-1214-steam167` (sha256 bff0ed3c34c4, build name in the tuning `save-alarms-1214-steam167`). They replace the "Open" builds above; the version line is that build name.
- Mutants: SwOnLot 24 of 24 killed, SaveNames 19 of 20, SaveNamesCore 20 of 21. Two survivors, not judged yet: "reader drops the result of the game" and "old name by the game's types only". Each needs a case or a proof that it changes nothing.
- `selftest-all.ts` was not run on this state. The four visit types have no forced repro in the game.

---

# Earlier handoff (before the review; points 1 to 7 above replace it where they differ)

# Save alarms: handoff (2026-12-14, third agent)

State: the code for one general rule is written. **Not compiled against the game, nothing run in the game.**

## What is there
- `mods/ts3fixes/src/SaveNamesCore.cs` (no game types): `Record` keeps the game's class, name and parameter types of every method `Patch` is asked to hook, before the first swap (first owner wins). `ForSave` gives the writer a `SavedMethod` (derives from `MethodInfo`), or the method itself on any error. `Resolve(class, name, types)` finds the hooked method by a hook class or by the game's class.
- `mods/ts3fixes/src/SaveNames.cs`: hooks on `Write` and `Precreate` of `DelegateFormatter` and `MulticastDelegateFormatter`. The reader runs the game's own read first and reads again only when a delegate is missing. `SnRetired` keeps six names whose hook was merged or moved after a release.
- `SdClassRefHook` is gone. `Patch` uses the recorded first owner (two hooks on one method).
- `tools/saved-hook-names.ts` and `docs/data/saved-hook-names.txt`: 1418 (hook class, method) names from the sources of tags v0.3.0 to v0.3.4, 0 lost now. Run `--add <tag>` at each release.
- Switch: `swapdelegates` (on), for writing and reading.
- Counts are fields of `SaveNames`, printed by `swapdelegates result`: the maintainer counter blocks are full, `registry.ts reserve` refused 4 slots. They count per session, not per save.

## Verified by reading the IL
- The serializer classes and both formatters are the same in Steam 1.67 and EA 1.69 (method bodies compared).
- The writer takes the wrapper: type code 24 is given to any class assignable to `MethodInfo` that is no enum, array or value type. It reads `DeclaringType`, `Name`, `GetParameters` and `IsGenericMethod`.
- Object entry 24: class reference, name reference, types reference, generic arguments. Entry 26 (a type): compressed class index plus 1.

## Done by the fourth agent
- Suite `tools/selftest/savenames/run.ts`: 178 checks pass (fakes of the game's reader and writer; not the real ones).
- 33 mutant lines in the two source files, **not run yet**.
- `tools/saved-hook-names.ts` and the suite are entered in `selftest-all.ts` and `selftest-pure.txt`.
- One log line per save and per load (`SaveNamesLog`), only when something was counted.
- Alarms that call our code: EaFixes `later` and EaVacation `f` were saved, now `NeverPersisted`; `SocialWorkerWorldLoad` and `VacationWorldLoad` set them again. EaSpread `change` calls the game's own Lot.ChangeSeason: no change needed.

## Open, in this order
1. Results of the line `sal/line.sh b-ea.sh b-steam.sh`: `sal/b-ea.log`, `sal/b-steam.log` in the scratchpad. The code has not compiled against the game's assemblies before that.
2. Mutants: `bash sal/line.sh mut.sh`, result in `sal/mut.log`.
3. `selftest-all.ts --only` for the suites of swapped delegates, Patch and saving, then all.
4. `SocialWorkerWorldLoad` has no self test and no game run: it takes an empty interaction queue at world load as the sign of a stuck visit [inferred].
5. `docs/index.md`, `PLAN.md`, README line.

## Can still be lost
- Saved in the minute before a deferred social worker visit, or while a vacation check waits, and then played without the mod: that visit or trip stays stuck. With the switch `vacstoreguard` off, the teen check is not set again at load.
- Alarms already dropped by an earlier load and save.
