# 2180. Punishment listeners after a save is loaded (sneakoutload, 2026-12-22)

Status: built from code, NOT RUN in game. Switch `sneakoutload` (tuning `kSneakOutLoad`), default ON because it restores
EA's intended behavior. Source `mods/ts3fixes/src/SneakOutLoad.cs`, shared helper `LoadRelisten.cs`, check
`Fixes.SneakOutLoadCheck run|result` (`SneakOutLoadChecks.cs`).

**With this switch on, a grounded Sim's sneak-out still ends properly after a save and load.** In the unpatched game a
Sim who snuck out before the save is never seen coming home: the Snuck Out moodlet is not removed and the misbehavior is
never counted. A Sim saved while sneaking off the lot can never complete a sneak-out again.

## What EA does

- [verified, decompiled `EventTracker`] `EventTracker.PreWorldStartup` builds an empty tracker at every world load. A
  saved `EventListener` is alive after a load only if load-time code hands it to `EventTracker.AddListener` again.
- [verified, decompiled `Punishment`] Three instance listeners are saved fields: `mSimsChangedLotsListener`,
  `mSneakingFromHomeLotListener`, `mSneakingOnHomeLotListener`. `Punishment.OnStartup` (called from the Sim's startup when
  `CanBePunished`) calls `EventTracker.AddListener` only for `mSimsChangedLotsListener`.
- [verified] `mSneakingOnHomeLotListener` is set by `ApplySnuckOutMoodlets`; its callback `ReturnHomeFromSneakOut` removes
  Snuck Out and applies the `SnuckOut` misbehavior when the Sim is back on the home lot.
- [verified] `mSneakingFromHomeLotListener` is set by `SneakOut()` only `if (mSneakingFromHomeLotListener == null)`; its
  callback `SneakOutSuccess` clears the field. Dead after a load, it is never cleared, so every later `SneakOut()` of that
  Sim skips the registration too.
- [verified] `sSimMissedWorkListener` (static) is made in `OnStartup` only when null, and set to null only by
  `GameStates.ClearStaticsOnReturnToMainMenu`. [inferred] A world change without the main menu (travel) keeps the static
  and starts a new tracker, so skipping work or school is not seen for the rest of that session.

## Fix

A swap of `Punishment.OnStartup` (method-body swap with an original stub). After EA's body, each of the three listeners
(the two sneak-out fields, the static one) that exists, has not completed and is not in this session's tracker
(`EventTracker.ContainsListener`) is registered again with EA's own `EventTracker.AddListener(EventListener)`: the call
EA makes in the same method for `mSimsChangedLotsListener`.

- Shared helper `LoadRelisten.cs` (`LrNeedsReadd`, `LrStale`, `LrReadd`): `permazombiemoon`'s `PzRearm` rule plus "a
  listener was saved and has not completed". Same file as in `buffloadlisten` (docs/2171).
- Private fields are read by reflection; the two sneak-out fields reuse `sneakoutlistener`'s handles (`sSoFrom`, `sSoOn`).
- With the runtime switch off the hook only counts (`would`).
- The swap goes in only when the switch is on at load.
- Scope: all Sims, household included. EA's own punishment logic; no teleport, fake or save change.
- Cost: once per child / teen per load, three tests.
- Save data: nothing new is saved. The listener objects were already in the save.
- Unbounded worlds: per-Sim work at that Sim's startup; nothing tied to world size.

## Counters

| Slot | Meaning |
|------|---------|
| 29380 | listeners registered again after a load |
| 29381 | would: a dead listener seen with the switch off (left dead, as vanilla) |
| 29382 | errors (also: a field not found at install, then no swap) |

## Overlap

`sneakoutlistener` (GenerationsLogic.cs) hooks `SneakOutSuccess` and `ApplySnuckOutMoodlets` for a different bug (school
and work trips counted as sneaking, leaked listeners). It does not touch load. Both can be on.

## Siblings looked at

- `mSimsChangedLotsListener`: EA registers it again itself.
- Punishment's reaction broadcasters and alarms: not event listeners, not this shape; not looked at further.

## Proof status

Forced repro `sneakoutload-force`, queue `tools/harness/queues/force-sneakoutload-1222.json`. The agent step
`sneakoutload_force` gives one child or teen NPC EA's snuck-out state (`ApplySnuckOutMoodlets`), takes the come-home
listener out of the tracker while the field keeps it (the state a loaded save holds) and runs EA's `Punishment.OnStartup`.
Off must show the listener dead and `would` 29381 up; on must show it registered and `fixed` 29380 up; errors 29382 at 0.
A real save and reload is not part of the repro: it adds two full loads per arm and produces the same listener state. The
mid-sneak listener and the static missed-work listener run through the same loop but are not forced.
Built from code, not yet run in game.
