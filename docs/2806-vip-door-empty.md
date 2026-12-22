# 2806. VIP check-in throws on a VIP room left without doors (vipdoorempty, 2026-12-22)

Status: built from code, NOT RUN in game. Switch `vipdoorempty` (tuning `kVipDoorEmpty`), default ON (crash guard).
Source `mods/ts3fixes/src/VipDoorEmpty.cs`, check `Fixes.VipDoorEmptyCheck run|result` (`VipDoorEmptyChecks.cs`), forced
repro `vipdoorempty-force` (queue `tools/harness/queues/force-vipdoorempty-1222.json`). Counters 30160-30169.

**Gameplay change, stated plainly:** none for a working resort. When a VIP room has lost all its doors, a VIP check-in no
longer ends in a script error: the stay stays booked and paid as before, the "checked in" notice now shows, and no walk to
a room door is pushed (there is no door). Inviting a guest to such a room no longer ends in a script error either.

## What EA's code does

- [verified, decompiled `ResortFrontDesk.AskToCheckIn.Run`] VIP branch: `CheckInSim` books every Sim of the group into the
  room, then `ResortManager.UpdateVIPCheckIn(actor, group, list)`. After that Run takes the money
  (`ModifyFamilyFunds(-price)` for a selectable Sim), plays the talk, and only then reads
  `FindVIPRoomData(group).DoorIds[0]` to push `Sim.RouteThroughDoor` to the room door (null door: no push). After the push
  comes the check-in notice (`ResortCheckInTNS`) and `return true`.
- [verified, decompiled `ResortManager.UpdateVIPCheckIn`] sets the room's owner, then walks `DoorIds` and removes every id
  whose `CommonDoor` no longer exists, but keeps the room when no id is left. EA's other two door paths remove a doorless
  room: `RemoveDoorFromVIPRoom` (`if (DoorIds.Count <= 0) VIPRooms.RemoveAt`) and `RefreshVIPRooms`; the save import also
  drops rooms without doors.
- So when every door id of the room is dead, `DoorIds` is empty at the read and `List.get_Item(0)` throws
  ArgumentOutOfRange. The booking, the owner and the payment are already done and stay; what is lost is the notice and the
  clean end of the interaction (a script error instead).

## How a VIP room loses all its doors while its data stays [verified, decompiled `CommonDoor`]

- `OnHandToolDeleted` and `Dispose` call `RemoveDoorFromVIPRoom` only while the door's lock type is still `VIPRoom`.
- `CommonDoor.LockDoor` (Lock / Unlock for everyone, household, ...) is offered on resort doors too (its resort test is an
  empty statement) and only calls `SetLockTypeAndOwner`; it never removes the door from its VIP room. Other lock writers
  (`LockTombDoor`, `OnLockBehavior` / `OnUnlockBehavior`, Door lock/unlock, the private-eye door) do the same.
- So: give a VIP door an ordinary lock, then delete it in build mode: its id stays in the room's `DoorIds` with no object
  behind it. With a one-door room, the next VIP check-in that gets this room (`GetOneAvailableVIPRoom` hands out free rooms,
  doors are not checked) prunes the list to empty and throws. The window lasts until the next `RefreshVIPRooms` (any
  check-out, closing the resort, a load), which removes the room. Low odds, player-made, but a real script error.

## Fix

- `UpdateVIPCheckIn` is wrapped: after EA's body, a room it left with no door is noted for the current script task
  (`Simulator.CurrentTask`) with the sim time.
- `FindVIPRoomData(ulong)` is wrapped: on the same task, for the noted room, still doorless, within 60 sim-minutes
  (Run's talk lies between the two calls), it answers null and drops the note. Null is EA's own "no room data" answer at
  that site (`if (vIPRoomData != null)`), so Run skips the walk push and goes on to the notice. Any other caller, task or
  room gets EA's answer; the note is used once. Nothing in the booking or the room data is changed (no repair: the next
  `RefreshVIPRooms` still removes the room as EA does).
- Rule (pure, `VdeNull`): null only for noted && same room && 0 doors && 0 <= age <= window && switch on.
- Why not a smaller site: `DoorIds[0]` is a `List<ObjectGuid>` indexer in the middle of a long Run; the two calls around
  it are the only EA methods on that path. `FindVIPRoomData(ulong)` alone would be wrong: `AddDoorToVIPRoom` (world-builder
  rooms start empty), `EvictVIP` and the check-out guest removal also call it, hence the per-task note.

## Siblings [verified, grep over the decompiled gameplay code: `DoorIds[` and `[0]` in the resort files]

- Fixed, same switch: `SocialCallback.InviteToVIP` (invite a Sim to one's VIP room) reads `vIPRoomData.DoorIds[0]` as its
  last step, after the guest is checked in and added; same state (the inviter's room left doorless by the check-in above).
  The wrapper repeats EA's room lookup (owner first, else a room the actor is a guest of); when that room has no door and
  the switch is on, it lets the ArgumentOutOfRange of that last read go (the step after it is the door walk push, which
  needs a door). Counters 30163 / 30164. Not forced by the repro (it would check a Sim into a real resort); code proof only.
- Guarded by EA already: `Sim.GoToVIPRoom` (`DoorIds.Count > 0` then a loop), the `RefreshVIPRooms` / `UpdateVIPCheckIn` /
  `EvictVIP` loops, the save export/import.
- Leads (not fixed here): `RefreshVIPRooms` removes inside its foreach (already `viproomrefresh`, docs/555 §3);
  `InviteToVIP` reads `lotCurrent.ResortManager` without a null test (part of the resort-manager null lead, another branch);
  `CommonDoor.LockDoor` leaving a VIP door in its room (the root of the stale id) is EA design territory, left alone.

## Counters (registry `fixes-30160`)

| slot | meaning |
|---|---|
| 30160 | would: the check-in read on a doorless noted room with the switch off at runtime (EA's throw kept) |
| 30161 | fixed: FindVIPRoomData answered null, walk push skipped |
| 30162 | errors in our code |
| 30163 | invite would (switch off, EA's throw kept) |
| 30164 | invite fixed (the last-step throw caught) |
| 30165-30169 | spare |

## Repro (`vipdoorempty-force`, agent step `vipdoorempty_force`)

On a `ResortManager` of its own (no lot holds it; EA's constructor only reads the lot's towers) with one VIP room whose
only door id names no object, the step runs EA's three calls in Run's order on one task: `UpdateVIPCheckIn(sim, group,
null)`, `FindVIPRoomData(group)`, and `DoorIds[0]` when the room data is not null. Off arm: the read throws (would 30160),
verdict BROKEN. On arm: the room data is null, nothing throws (fixed 30161), verdict FIXED. Errors 0. Nothing in the world
changes; `undo` drops the manager. The package must be built with the switch on (default) so the hooks are in.

## Efficiency

No clear waste on this path (a one-shot check-in; the door loop is EA's and runs once per check-in), so no efficiency switch.

## Unbounded worlds

Per-task note in a small dictionary, used once; nothing tied to world size.
