# 2048: household moves that end in place or never end

2026-12-14. Static: decompiled game code (simler90's core; `MovingSituation`, `Situation`, `GoHereWithSituation`,
`InteractionQueue` are the same as EA's). Built, not run in game. Stacked on docs/2042 (`MoveFix.cs`).

Marks: **[verified]** = code read end to end; **[inferred]** = follows from the code, not checked in game. Line numbers
are those of the simler90 decompile. MS = `Sims3.Gameplay.Moving.MovingSituation`, GMM = `GameplayMovingModel`, GHW =
`Sims3.Gameplay.Objects.Vehicles.GoHereWithSituation`, IQ = `Sims3.Gameplay.ActorSystems.InteractionQueue`.

Switches: `movefinish` + `movefinishhh`, `movereachguard` + `movereachguardhh`, `moveflagkeep` (no hh switch), all default
on. The base switch never acts on a move with a household, selected or unknown-scope Sim in it (per Sim for the teleport
and the deleted-mover restore); the `hh` switch widens it. Most moves are the player's own, so in play the `hh` switches do
the work. Tunings `kMoveFinishMinutes` (240, section 1.3) and `kMoveFinishNearMeters` (15, section 1.1). Code:
`mods/ts3fixes/src/MoveHang.cs`, rules in `MoveHangCore.cs`. Self-check `tools/selftest/movehang` (44 rows), repro
`movehang-check`, status op `MoveHangCheck status`. Counters 23320-23359 (section 6), nothing saved, no save format change. Also here:
`automovelotpickhh` for docs/2042's `automovelotpick` (section 7).

Hooks (8 new swaps, none hooked before in ts3fixes or main): `MovingSituation.CleanUp`, `MovingSituation.OnParticipantDeleted`,
and six callbacks of its private child states: `ActiveSimsMovingToNPCLot.WaveFinished`, `.ReachedLot`, `.ReachedOffscreen`,
`SomeActiveSimsMovingToActiveLot.ReachedLot`, `AllActiveSimsMovingToActiveLot.ReachedLot`, `NPCsMovingToActiveLot.ReachedLot`.
There are four `ReachedLot` methods, not three as the static report said, so six callbacks. None is inlined (docs/293):
their IL is 34-171 bytes and none starts with `ret` [verified, `game-copy/assemblies` Sims3GameplaySystems]. Each hook
calls EA's method.

## How a move walks [verified]

- GMM's Apply starts one of four states on a new `MovingSituation` (MS :389-431). Its constructor (:345-361) gives each
  mover the role, `Autonomy.IncrementAutonomyDisabled`, `ShowSocialsOnSim = false`, `MovingToOtherLot = true` and sets
  the global `sbMovingInProgress` (a `[PersistableStatic]`).
- The state pushes one `LeaderGoHereWith` (MS :433-488: leader = the active Sim if moving and YA+, else the first human
  teen+; destination the lot; on failure `OnFailBehavior.Teleport` to the lot's mailbox). NPC-lot moves first make every
  mover wave (`TurnAndWave`, hidden, :65-89) and push the walk when the last wave ends.
- The walk's completion and failure callback is the state's `ReachedLot` (`ReachedOffscreen` for a move to no lot). Each
  ends with `Exit()`. `Situation.Exit` (Situation.cs :263-283) marks the whole chain exited, then runs `CleanUp` and
  `Dispose` from the leaf up. The root `CleanUp` (MS :376-387) gives back the four constructor fields and clears the flag.
- EA's Exit clears the callbacks of the situation's interactions (base `CleanUp` -> `ClearSituationSpecificInteractions`,
  :336, :368-388; the walk is added to the child's list by `ForceSituationSpecificInteraction`, :436-442).

## 1. `movefinish`

### 1.1 The move ends with the Sims where they stand [verified]

- A reset of the leader runs `InteractionQueue.OnReset` (Sim.cs :52544) before the send-home test (:52620-52630). OnReset
  stops the walk; the failure callback is `ReachedLot` (IQ :1197-1203), which ends the move: role gone,
  `MovingInProgressForSim` false, so the reset puts the leader in a safe spot where it stands (`sendHome: false`).
  `LeaderGoHereWith.Cleanup` (:173-181) then exits the GoHereWith and the followers stop (GHW :1869-1876), not teleported.
- The same with a player cancel, a script error in the leader's route, a failed replan after a load (GHW `PostLoad`
  exits; `Begin` with no leader fails), and a failed leader route (plan failure GHW :1031-1037, en route :1438-1444):
  `OnParticipantDeleted(leader)` releases each follower without teleport; only the GoHereWith timeout teleports.
- Player: the move counts as done (flag cleared, buffs, the old lot cleaned up) but the household stands on the street or
  at the old house. Triggers: a player or debug reset, ts3fixes' route-plan watchdog reset, island and houseboat lots
  with no route [inferred: how often].

Fix: `MovingSituation.CleanUp` hook, before EA's body. Each mover that is not on the move's lot (the lot exists, the Sim
is not in a rabbit hole, not dying, has no `Terrain.TeleportMeHere` queued, EA is not fading it out, and it is farther
than `kMoveFinishNearMeters` from the lot) gets EA's own timeout handling
(`HandleGoHereFailure` -> `GoHereFailureHelper.Callback`, GHW :2284-2306, :1580): `CreateTeleportInteractionInstance` to
the lot's mailbox (else the lot's position, as MS :484), High priority, `AddNext`. A toddler or baby that is not standing
gets EA's own case there: `PlaceSimInSafeLocation`. No fade before the teleport: `TeleportMeHere.Run` fades the Sim
itself (Terrain.cs, `fadeSim: true`). A normal arrival finds every mover on the lot and does nothing.

- Near the lot [verified helper]: EA's own `Lot.GetDistanceToLotBoundary` (Lot.cs :5589-5603, distance to the nearest
  lot edge). A mover within `kMoveFinishNearMeters` (15 m, never below 5) has arrived for the sweep: a follower that
  stands just past the lot line at a normal arrival keeps its place. Counted as `near-skips`.
- Faded out by EA [verified]: `GameObject.FadeOut` with a callback (:3090-3108) puts it on a Global alarm the Sim owns.
  A mover with such an alarm whose callback is `DestroyObjectOnFadeOutCallBack` (the to-bin and off-screen fades, a Sim
  leaving the world) or GHW's `GoHereFailureHelper` / `PlaceSimHelper` `Callback` (EA's own failure teleport or safe spot
  still to come) is left to EA. Read from `AlarmManager.mGameObjectIndex` / `mTimers` / `Timer.CallBack` (private, read
  only; the same in vanilla).

- [inferred] The leader in a reset: the teleport added during `IQ.OnReset` is stopped by its own loop (it runs up to 3
  times), which runs the teleport's failure callback, EA's `PlaceSimInSafeLocation` -> `SetToResetAndSendHome`: the
  leader is sent to its new home. The followers' queues are not reset; their teleport runs once the walk's cleanup ends
  the GoHereWith.

### 1.2 A move that never ends [verified code; triggers inferred]

- The walk has a timeout only once it exists (GHW 60 sim-minutes, x3 with a horse, mummy or swim group, :1971-1990;
  simler90's `FailedPickMemo.GoHereTick` restarts it on each 5 m of leader progress). Before that: the wave stage needs one
  wave per mover (`mNumSimsWaved`, MS :62, :74-77); a mover behind a MustRun that never ends, or a mover deleted before it
  waved (it leaves `MovingSims` but the counter is not lowered [inferred]), stalls the group. The waves are hidden and
  cannot be cancelled. A push behind a MustRun can stall the walk the same way (IQ :294).
- Exited, never cleaned up: `Exit` marks the chain exited first (Situation.cs :267-270); a child's `CleanUp` that throws
  (`AllActiveSimsMovingToActiveLot.CleanUp`, MS :195-204, `Lot.CleanUpForMoving` with CC objects) stops it before the
  root's `CleanUp` and `Dispose`. On load `Situation.PostLoad` (:177-180) drops it from `sAllSituations`, so movingflag
  (docs/574 §3) clears the global flag, but each Sim keeps the role, the autonomy count, hidden socials and the moving
  mark.
- Player: the Sims never act on their own, show no social menu, their inventory cannot be dragged; Build/Buy, Edit Town,
  travel, Move and Ask to Move In are refused; saving warns "Moving"; every reset sends the Sim home (Sim.cs :52627).

Fix: a watchdog alarm (`AlarmType.NeverPersisted`, every 30 sim-minutes, the first pass one sim-minute after each world
load). It collects every `MovingSituation` in `Situation.sAllSituations` and every one a Sim's role list still holds (the
only place a load-dropped one is left), and keeps when it first saw each one (this session only).

- Alive past the limit since first seen: the leaf state's own EA arrival, the callback the walk runs on completion and on
  failure (IQ :1197-1203), with EA's leader (MS :436-453): `ActiveSimsMovingToNPCLot.ReachedLot` (`Lot.MoveIn`) or, for a
  move to no lot, `ReachedOffscreen` (the fade to the bin); the `ReachedLot` of the three active-lot states (buffs, the old
  lot's cleanup). Each ends in EA's `Exit()`, and the `CleanUp` hook above teleports the movers off the lot first. It is
  run through its swapped method, so movereachguard guards it; a throw that still reaches the watchdog is logged the same
  way. EA's bare `Exit()` only when that arrival threw before exiting, or the move has no child state or no mover.
  Counted as `watchdog-arrive` / `watchdog-exit` (a throw the guard caught counts as an exit).
- Exited, never cleaned up: the root `CleanUp` body for each Sim that still holds the role (`RemoveRole`,
  `DecrementAutonomyDisabled`, `ShowSocialsOnSim = true`, `MovingToOtherLot = false`), the arrival sweep, `Dispose` (Exit's
  last step: out of `sAllSituations`) and the moveflagkeep flag rule (section 3). One the load dropped from the list is
  finished at the first pass; one still listed only on the second pass that sees it exited, so an Exit that is still
  running (a CC object that yields in `CleanUpForMoving`) is never touched. Only Sims that still hold the role are
  restored, so a root `CleanUp` that ran half way is not done twice.
- An `Exit` that throws leaves the move exited and listed: two passes later it is finished as above.
- [inferred] A move stuck in the wave stage gets its arrival without the walk: the movers are teleported to the new lot
  by the sweep, as EA's own timeout would have done after the walk.

### 1.3 The limit: `kMoveFinishMinutes` = 240

EA's longest walk timeout is 180 sim-minutes (60 x 3 for a horse, mummy or swim group, GHW :1977-1981); a group still
inside it is EA's to end or teleport. On top come the wave stage (one short animation per mover, at High priority) and the
walk's start (`kMinutesToStart`, 60): 60 sim-minutes of margin. `MoveHangCore.Limit` never lets the tuning go below
180 + 60 = 240, and a move is ended only when alive more than the limit since the watchdog first saw it, which is up to one
pass (30 sim-minutes) after it started; after a load the clock starts at the load. A move across town walks for well
under an hour [inferred], so 4 sim-hours is far past any walk that still progresses. simler90's progress restart of the
GoHereWith timeout means a group that keeps creeping 5 m at a time is never timed out by EA; the watchdog ends it at 4 h.

### 1.4 A deleted mover keeps its socials hidden [verified]

`OnParticipantDeleted` (MS :363-374) only removes the role and the Sim from `MovingSims`; the CleanUp fields are not given
back. `ShowSocialsOnSim` is saved on the SimDescription and EA resets it only in `ClearSpecialFlags`
(SimDescription.cs :5448); a mover deleted mid-move (NRaas / MasterController delete, story progression) later shows no
socials anywhere. Called from `Sim.Dispose` (Sim.cs :54361-54365) for every listed situation. Fix: before EA's body, a
deleted mover still in `MovingSims` gets `DecrementAutonomyDisabled`, `ShowSocialsOnSim = true`, `MovingToOtherLot =
false` (scope from its SimDescription).

## 2. `movereachguard`: an exception in an arrival or wave callback [flow verified, trigger inferred]

- `RemoveInteraction` takes the walk off the queue (IQ :1158), then `CleanupInteraction` calls its callback (IQ
  :1197-1203) before `i.Cleanup()`. A throw there leaves the move alive with no interaction left to end it (section 1.2).
  `WaveFinished` (MS :74-89) builds the walk after GMM's Apply returned, outside moveapplyguard (docs/2022).
- EA's own statements there are null-safe; a realistic trigger is a CC or mod object that overrides
  `ThrowAwayImmediately`, `ForceClean`, `ForceRepaired` or `Destroy` (`Lot.CleanUpForMoving` :8076-8121), or a mod's
  `VisitSituation` / carpool code [inferred].

Fix: each of the six callbacks runs EA's body in `try`. An exception is logged as moveapplyguard logs one: a head line
(`movereachguard: MovingSituation <state>.<callback> threw (n this session); EA's Exit() ends the move. state ..., lot
..., N movers, MovingInProgress ...`) into the recent log and the diagnostic log, the exception with every inner one in
470-character pieces (at most 24), and EA's own script error file (`ScriptError.WriteMiniScriptError`). It is not
rethrown (EA's queue then cleans the walk up as for a normal end); a `ResetException` is rethrown. In `finally`: EA's
`Exit()` when the callback did not return and the move has not exited. A `WaveFinished` that returns normally is left
alone (other movers may still wave). If that `Exit` throws, it is logged the same way and the move is left exited, not
cleaned up, for the movefinish watchdog. The code is our own copy of the format (`MvhText`); it does not use #1090's.

## 3. `moveflagkeep`: the marriage move's second group walks with the flag cleared [verified]

`DoMarriageMove` calls `DoMarriageMoveSituation` twice (GMM :749-750); each can start a `MovingSituation` (:777-790). The
first one's `CleanUp` sets `sbMovingInProgress = false` unconditionally (MS :385): Edit Town, Build and Move open while the
other group walks, and a second move drafts Sims still in a GoHereWith (`AddPerson` skips them silently, GHW :1899-1907).
Fix: after EA's `CleanUp`, the flag is set again while another `MovingSituation` that has not exited is listed. Low
impact; no hh switch (one global flag).

## 4. Not built: the automatic move's lot taken on arrival (report #9) [verified code]

The automatic move picks its free lot when Apply runs (MS :389-405, `automovelotpick` in docs/2042 adds EA's NPC
exclusions) but claims it only on arrival (`ReachedLot`, MS :93-96); `Lot.MoveIn` moves out whatever household story
progression put there during the walk (Lot.cs :5981-5984). A fix has to pick a new lot, re-route the group there (a new
walk: the situation's lot is the root's private `mLot` / `mLotId`) or fall back to EA's off-screen end, and keep the
arrival sweep and the guard in step; that is not a small change to `automovelotpick`. Follow-up: in the
`ActiveSimsMovingToNPCLot.ReachedLot` hook, when the lot has another household, run EA's `ReachedOffscreen` path for the
movers (they leave as EA's no-lot move does) instead of moving the other household out.

## 5. Saves and uninstall

Nothing of ours is saved: the alarm is `NeverPersisted` and started again at every world load (from
`UfTpCleanupWorldLoad`, the ride the other alarms use), the first-seen times are statics. What the fixes add to a save is
EA's own: `TeleportMeHere` interactions with their reserved tile, and the four fields back at EA's values. A save made
mid-move loads in the game without the mod as EA's save. Uninstalled, a move stuck in a save stays stuck as in EA.

## 6. Checks

- `node tools/selftest/movehang/run.ts`: 44 rows; the mutants are EA's behaviour (no teleport, no watchdog, flag cleared,
  no Exit after a throw) and the first build's watchdog (Exit without the state's arrival). `tools/selftest/movefix`: 44
  rows (one for `automovelotpickhh`).
- Repro `movehang-check` (any world): `MoveHangCheck status` with the switches off then on. Expect `hooks=8/8 missed=none
  alarm=on limit=240 errors=0/0/0 not-found=none`, `switches=01010` then `11111`.
- Status fields: `hooks` (swaps in place / 8 Patch calls), `missed` (each refused swap with Patch's reason), `alarm`,
  `limit`, `passes`, `moving` (MovingSituations listed now), `watched`, `teleported`, `placed` (toddlers),
  `near-skips`, `watchdog-arrive` (the state's own arrival), `watchdog-exit` (EA's bare Exit), `orphans` (root CleanUp bodies), `deleted`, `caught`, `guard-exits`, `flag-kept`, `errors` (movefinish/movereachguard/moveflagkeep), `last`.
- Counters (block 23320-23359, counter dump names `movefinish_*`, `movereachguard_*`, `moveflagkeep_*`): would (the case
  seen with the runtime switch off) / fixed: 23320/23321 movefinish, 23330/23331 movereachguard, 23333/23334 moveflagkeep;
  23322-23329 and 23332 the other status fields; 23335 `automovelotpickhh` acted; errors per fix 23336 movefinish, 23337 movereachguard, 23338 moveflagkeep.
  `MoveHangCheck "result
  [<switch>]"` writes one `<switch> result (switch on|off): would ..., fixed ..., errors ...` line per fix to ts3native.log.
- Forced repros `movefinish-force`, `movereachguard-force`, `moveflagkeep-force` (agent steps in `ForceMoveHangHandlers.cs`),
  queue `tools/harness/queues/force-pr1123-1221.json`: EA's own MovingSituation for NPCs, ended in place (1.1), a ReachedLot
  that throws (2), two moves with the first ended (3), each off then on. The watchdog (1.2) and `automovelotpickhh` have
  none; read their counters in play. Built from code, not yet run in game.

## 7. `automovelotpickhh` (docs/2042's `automovelotpick`)

Rule of 2026-12-14: every EA-bug fix also covers the player's household, as EA intended, with an `hh` switch that ships
on. `automovelotpick` acted on NPC households only: `MvfPickLot` returned and `MvfAnyLot` dropped the exclusions when a
mover was a household, selected or unknown-scope Sim. Both now ask `MvfLotPickOn` (`MoveFix.cs`): the base switch for NPC
movers, `automovelotpickhh` (default on) when one is a player Sim, the gate of the other `hh` partners
(`FamilyFixCore.Applies`). `MoveFixCheck status` prints two digits for it (`switches=` 16 digits); repro `movefix-check`
expects `0101010101010001` off and `1111111111111111` on. `kickoutofflot` is unchanged. Every action of `movefinish` and
`movereachguard` has its `hh` partner (default on); `moveflagkeep` acts on one global flag that every move, the
player's included, shares, so it has none.
