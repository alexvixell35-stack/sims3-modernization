# Package RS: a role without a body keeps its role in a load without the mod (handoff)

2026-12-28. Branch `feature/clouded-role-save-1228` from RH's `8c861fcc5`. Design: `clouded-movers-design-1228.md` section 4.
Off with `kCloudedOtherSims`. Nothing was run in the game. S = `Sims3GameplaySystems.il`, C = `ScriptCore.il`, both EA 1.69.

## Gates

1. **Does a pending `OneShotFunction` survive a save? The object: yes [verified by reading]. Its start after the load: open.**
   - The class is `[Persistable]`, `ShouldSaveStack` is true and its constructor attaches it to the global object group
     (`AttachToPersistGroup`). The group writes its objects, their object ids and task state indexes (C:30911-31113).
     `Role.mStartRoleOneShot` is an ordinary field.
   - After a load without the mod `IsTryingToStartRole` should be true, so EA's pass skips "no body in role hours" until EA's
     own `StartRole` has run [inferred from the above].
   - **Closed by reading (2026-12-28, Steam 1.67): a one-shot that has not started is written as "no state", not as "invalid", and it
     runs from the top after the load.** See "Saved state of a pending one-shot" below. No change to `OsRhBeforeSave` is needed.
     The game test stays: nothing was run.
2. **Givers on a clouded lot:** RH's finding closes the known gap by reading. Givers on community lots stay live and `InWorld`, so
   EA's start can be asked for at the save. A giver that is not `InWorld` gets no start; EA's pass removes that role in the
   running game too.
3. **`StartRole` can sleep:** `SwitchIntoOutfit` runs after the instantiate, and the start alarm is marked `AlarmWillYield`. The
   design's direct call in the pre-save frame was therefore **not built**, and neither was the wait of up to 2 seconds.
4. **`RoleManager.Load`:** see RH gate 3.
5. **1.67 against 1.69:** `StartRole`, `StartRoleWrapper`, `get_IsTryingToStartRole`, `OnLoadFixUp`,
   `UpdateAndGetRolesThatNeedPeople`, `OneShotFunction.Simulate`, `Init` and `get_ShouldSaveStack` have the same IL text (hash
   compare) [verified], and so has `StartRoleAlarmHandler`.

## Built: the safe alternative

`OsRhBeforeSave` asks EA's `StartRoleAlarmHandler` for every role in role hours without a body (the types RH opens). It only queues
EA's one-shot: no body, no sleep, no frame of ours. New against RH:
- One role that throws costs one log line; before, it cost all roles after it their start.
- A start field whose task is gone is cleared first (only at a save), because EA's handler does nothing while it is set.
- The start is checked after the call. Line per save: `other-sims: type=rolehours act=presave roles=N failed=M us=T`.
- The bodies are made after the save, by EA. They can fade again after RH's rest time.

## For the join

1. Call `OsRhBeforeSave()` right **after** `DsBeforeSave` returns (`CloudedSaveBarrier.cs`, the `noSim = DsBeforeSave(..)` line),
   not before it: a body still fading there counts as a body, and `DsBeforeSave` ends it. This replaces point 5 of RH's list.
2. `sOsRhStartSafe = sOsRoleHooked;` where R's pick hook goes in (RH's point 7). Until it is set, only roles RH ended itself
   get a start at a save.
3. R (`clouded-other-r-1228`) hooks the lot pick, not `StartRole`, on purpose. Do **not** add the `StartRole` hook that RH's handoff
   asks for ("Shared helper"): our frame would be on a sleeping stack that a save can write.

## Not covered

- A role that is **active** without a body (taken by another path, or `DvBeforeSave` armed it and made no Sim): EA's `StartRole`
  returns at once when `mIsActive` is set, so a pending start does not help. Whether that state reaches a file was not traced.
- RH's `EndRole` one-shot still pending at a save: EA's end then runs after the load, with the body there. Not traced further.
- Types RH holds (tourist, travel, special merchant, animals).

## Tests

`node tools/selftest/othersims-rolehours/run.ts --mutate`: 74 mutants, 0 survived. `othersims`: ok. `othersims-mover` is not on this
branch. The household inventory lacked RH's scope lines; they are listed now with this package's changed line.

Game test to write (none is queued): fade a role Sim in role hours, save, read the `act=presave` line, then load **without** the mod.
Check that the same Sim holds the role, that it gets a body, and that it starts again the next day (gate 1 is proven by reading only).

Compiled: 1.67 exit 0; 1.69 exit 0. `householdexempt --quick`: ok (the full run was cut off by a 100 s limit).

## Saved state of a pending one-shot (static, Steam 1.67)

Save, task that never started:
- `OneShotFunction.Init` returns `Threaded` (3). Adding a `Threaded` task only puts it in the host's ThreadedObjects map
  (`+0x16C0`, dispatch `0xD74A54`-`0xD74ACA`). It gets no script context there [verified].
- The context is made at the first run, in the ThreadedObjects stage `0xD7F8B0` (lookup `0xD7FA55`, insert `0xD7FABF`, allocation
  `0xD7FAEC`) [verified].
- `TaskControl_GetTaskContext` `0xD83DD0` looks the context up in `+0xB88` through `0xD75E80` with "create" = 0. No context: it
  returns true with every field zero, so `mFrames` is null (`0xD83E29`-`0xD83F14`) [verified].
- `TaskStateCollection.WriteTask` answers 1 for null frames, and `Write` stores offset **-1** and no bytes. A failed task gets
  offset **0** [verified, `ScriptCore`].

Load:
- `Read` turns offset 0 into `InvalidSavedTaskContext` and leaves the slot of offset -1 null. For a null slot `TakeState` returns
  false and `LoadObjectStack` returns true **without** setting `mResetSavedObject` [verified].
- `ScriptProxy.PreSimulate` then has nothing to reset or restore, and `Simulate` calls `OneShotFunction.Simulate` from the top:
  EA's start runs [verified for the code path; that the loaded object is back in the ThreadedObjects map before the first
  simulation step is inferred from the group load].

Task that is asleep at the save (it has a context):
- Its frames are written and the load puts it back at its sleep. It becomes invalid when it sleeps without end and has no valid
  native call, when its native call cannot be saved, when a reference or frame cannot be written, or when the load refuses a frame
  [verified]. It is also written as invalid if the task being saved is the running task itself (`0xD83E0A`-`0xD83E17`) [verified].
- Invalid means: `mResetSavedObject`, reset, the function is never called. `mStartRoleOneShot` then stays set, which is the feared
  case. It needs a start that already ran and sleeps at the save, so not the start `OsRhBeforeSave` has just queued, as long as
  no simulation step runs between the queueing and the write of the global object group [inferred; the game test must show it].
- A start asleep in a method our mod swaps can be refused in a load without the mod (docs/1016). EA's own starts have this risk too.

EA 1.69: the 12 managed methods of this path have the same IL text (hash compare) [verified]. The native part has no known 1.69
addresses and was not read.

What the game test must show: a save made with the start still pending (paused, or `act=presave` right before the write), loaded
without the mod: the role keeps the same Sim, the body appears after the first simulation steps, `mStartRoleOneShot` is empty
again, and the Sim comes to work the next day. Second case: save a few ticks after the queueing, so that the start can be asleep.
