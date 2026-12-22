# 4600: tomb and hidden-room room state: Adventuring buff origin, UnfogRoom guard, unfog by the active household

Date: 2026-12-22. Status: built from decompiled code, self-checks pass, NOT RUN in game. Code: `mods/ts3fixes/src/TombRoomState.cs`,
check `TombRoomStateChecks.cs`, agent step `tombroom_force`, repro `tombroomstate-force`, queue `force-tombroomstate-1222`.
Counters 41200-41219 (docs/registry.md).

Scope: lots with a `TombRoomManager` (World Adventures tomb lots, Bridgeport apartment buildings with `HiddenRoomMarker`
units, lots with placed tomb markers). Related: docs/4601 (`fix/tombfogcache`, fog speedups; no shared hook), docs/3201
(`tombfogskip`, PR #1458), docs/2062 (`fix/tombs-1215`, traps and jars), docs/552 (hidden-room NPCs).

## Switches (all ON by default)

| switch | lead | why ON |
|---|---|---|
| `tombadvbuff` | A1 | restores EA's intent: the tomb takes back only the buff it gave |
| `tombunfogguard` | A5 | script-error guard |
| `tombunfogactive` | A3 | restores EA's intent: fog is per household; another household's walk no longer shows the player a room that stays fogged in logic |

## Findings [verified, decompiled TombRoomManager, TravelUtil, DrillHole, Windows]

- A1. `OnSimsRoomChanged` (called by `Sim` on every room change on a lot with a manager) removes `BuffNames.Adventuring` on
  every step into a room outside the tomb table. The tomb branch adds the buff with `Origin.FromTombRoom` (Adventurous
  Sims, timeout -1, so EA must take it back on exit). The same buff also comes from `TravelUtil.AdventurousTraitBenefit`
  (`Origin.FromTravel`, first visit to a destination) and from a good `DrillHole` outcome; both are lost the first time
  the Sim steps outside on a pyramid lot or in a Bridgeport apartment building. Fix: during the exit branch the removal
  is skipped when the Sim's buff has another origin. Mechanism: a pre-step on `OnSimsRoomChanged` marks the Sim's
  `BuffManager`; a hook on `BuffManager.RemoveElement(BuffNames)` (chained with `buffremovenoop`'s, docs/95 §5.5) skips
  `Adventuring` for that manager only, for the length of the call (no yield in it). A tomb-given buff (refreshed on each
  tomb room entry) is still removed. `RemoveTombRoomBuff`'s four buffs are added only by the tomb branch: unchanged.
- A5. `UnfogRoom(short, Sim)`: when `IsRoomFogged` is false it reads `mTombRoomInfoTable[roomId]` with no check, and
  `IsRoomFogged` is false for every room outside the table, so such a room throws `KeyNotFoundException`. Reachable from
  `Windows.LookThrough`: its test passes on any tomb-manager lot that has a sliding bookcase, even when the window joins
  two rooms outside the table, and `Run` then calls `UnfogRoom(adjoining room, Actor)`. A null Sim (`UnfogRoomContaining
  Object` passes `PlumbBob.SelectedActor`) throws too. Fix: return false (nothing to unfog).
- A3. `UnfogRoom(short, Sim)` runs for every Sim on the lot (tomb branch of `OnSimsRoomChanged`, `UnfogAdjacentRooms`
  through arches and open doors, `NotifyDoorChanged`, window looks). For a room fogged for the active household it fades
  the room in (`UnfogRoom(short)`), counts the walker's `TombStats` and records the visit for the walker's household
  only. A mummy, a sneaking NPC or a Sim of another household thus shows the player a room that `IsRoomFogged` still calls
  fogged (objects greyed, doors forbidden in route plans, camera level blocked) until the next refog. Fix: for a Sim
  outside the selected Sim's household the visit is recorded for its own household (as EA does) and the room stays
  fogged. The player's Sims (and any case with no selected Sim) run EA's body. Buffs, awe reactions, sneak situations
  and events stay as EA wrote them.
- Not done: `OnSimsRoomChanged`'s final-room credit loop (`actor.Household.Sims`) throws for a Sim with no household;
  guarding it needs a rewrite of the method. Rare (a Sim with no household in a final tomb room); listed as a lead.

## Household Sims

`tombadvbuff` keeps a buff on any Sim (nothing taken, nothing faked); `tombunfogactive` changes nothing for the player's
household. No teleport, no save-format change.

## Proof status

Not run in game yet. Forced repro `tombroomstate-force` (Baseline-BP-Spring): off arm buff lost, throw, room faded in
(BROKEN, would counters); on arm buff kept, no throw, room left fogged (FIXED, fixed counters); errors 0. Undo removes the
added buff, unmarks the NPC household's visit and refogs the lot with EA's `RefogAppropriateRooms`.
