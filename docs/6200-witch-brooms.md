# 6200. Broom fixes (broomstandlink, arenabroomowner, arenatipowner, arenaswitchwatch, broomlotcount, witchcureclean, 2026-12-22)

Status: built from code, NOT RUN in game. Source `mods/ts3fixes/src/WitchBrooms.cs`, checks in `WitchBroomsChecks.cs`.
Each fix has its own switch, all default ON (EA bug fixes). A swap is installed only when its switch is on at load. No tuning
value changes and no player order is touched. They apply to all Sims (docs/1024). Code claims are [verified, decompiled].

| Switch | Tuning | Counters (would / fixed / errors) |
|---|---|---|
| `broomstandlink` | `kBroomStandLink` | 51000 / 51001 / 51002 |
| `arenabroomowner` | `kArenaBroomOwner` | 51003 / 51004 / 51005 |
| `arenatipowner` | `kArenaTipOwner` | 51006 / 51007 / 51008 |
| `arenaswitchwatch` | `kArenaSwitchWatch` | 51009 / 51010 / 51011 |
| `broomlotcount` | `kBroomLotCount` | 51012 / 51013 / 51014 |
| `witchcureclean` | `kWitchCureClean` | 51015 / 51016 / 51017 |

51018-51019 are spare.

## broomstandlink

`Sim.GetMostExpensiveUsableParkedVehicle` finds cars and bikes through what stands in the slot, but a broom only through
`BroomStand.mReservedBroom`. `MagicBroom.Park` also takes a stand as free when that field is empty.

Which loads lose the field:

| Path | Field |
|---|---|
| Save and load | kept: it is an ordinary persisted field |
| Lot placed from the library, lot moved with its furniture, object cloned | lost: these go through `ExportContent` / `ImportContent`, and neither `BroomStand` nor `MagicBroom` writes the link. The broom still stands in the slot |
| World shipped with a broom in a stand | lost [inferred: `ParkingSpace`, `BikeRack` and `MooringPost` each have a `PostWorldLoadFixup` that rebuilds the same kind of field] |

So nobody travels on that broom, and a second broom is parked in the taken slot. A broom destroyed by script also stays in the
field: `MagicBroom.Dispose` does not clear it, and the stand is blocked for good.

Fix: the stand takes its broom from the slot when its link is empty or names a destroyed broom. This runs at world load, before
EA looks for a parked vehicle on a lot, and before a broom parks there. That covers lots placed during play, which a load-time
repair alone would miss. A live linked broom that is not in the slot is out on a ride and keeps its place.

## arenabroomowner

`MagicBroomArena.GetMagicBroomToUse` skips a broom another Sim reserved when it is in the inventory. For brooms on the lot it uses
`CanUseBroom`, which tests only `InUse`, `PendingUse` and age. While a visitor rides it, the owner cannot use her broom. If she
leaves then, she takes another vehicle and `SetReservedVehicle` drops the broom, which stays behind.

Fix: the same reserved test in `CanUseBroom`. Without another broom EA falls back to the witch's hidden one, as before.

The lead said the rider keeps the broom. That is wrong in the usual case: the stand stays linked during the ride, so the broom
goes back into it.

## arenatipowner

`RideBroomArena.Cleanup` always calls `StopTipping`, which destroys the arena's tip jar and turns tips off. EA runs `Cleanup` for a
queued ride that is cancelled or fails its test as well. So a second ride in anyone's queue ends the running show's tips.

Fix: a ride that is not the one running on the arena, and did not start the tips itself, leaves them alone. If a save was made
during a ride, that ride is not known after the load and EA's behaviour applies until the next one.

## arenaswitchwatch

`Run` sets `mCurrentPerformer` for a stunt ride. `SetRideType` (the switch in mid-ride) does not, and on the way from tips to plain
stunts it clears it. `WatchStuntRide` needs a performer, so nobody can watch, and watchers leave. Fix: the rider becomes the performer.

## broomlotcount

`MagicBroom.OnRouteFinished` counts the destination for the "lots visited" challenge even when the flight failed or was cancelled.
`GetDestinationLot` can also be null. The null goes into the list, and `BroomRidingSkill.ExportContent` then throws on travel.

Fix: a flight counts only when EA's own `GetLotToParkAt` names a lot. That is the test that decides where the broom parks: route
success, no road left, not the world lot. The lead's `atDestination` is not used: it is false whenever the Sim walks the last part.
Null entries of old saves are dropped before an export. The `kRideBroomToLot` event is still sent for a failed flight (it is in the
same method; wishes read it).

## witchcureclean

`SimUpdate` adds and removes `AnimalFamiliar` only for a witch, the moodlet has no timeout, and `OccultWitch.OnRemoval` does not
remove it. A cured witch with a cat keeps the mood for good. `OnRemoval` also takes the hidden broom out of the inventory without
destroying it, so the object stays in the save.

Fix: both go with the occult. A pass at world load does the same for Sims that are no witches any more. A broom she is flying on at
that moment is left for the next load.

Dropped from the lead: "a witch cured while off-world keeps her broom". A Sim without a body has no inventory (`Inventory.Dispose`
destroys the items), and only a witch is given a new hidden broom.

## Siblings

- Tip jars: `DJTurntable.DoPlay.Cleanup` is covered by `DjBoothCleanup.cs`. `GraffitiSurface.Start` and `Continue` have the shape too:
  their Cleanup removes the painter and the jar whoever owns them, and `ConfigureInteraction` overwrites the painter. Their Test
  refuses a surface in use, so it needs two Sims sent before the first starts. Open follow-up.
- Vehicle holders: `ParkingSpace`, `BikeRack` and `MooringPost` are right.
- A Sim's own second ride that is cancelled during the first also takes the Sim off the broom's use list. Not fixed.

## Repros

`<switch>-force` with queue `force-<switch>-1222` and agent step `<switch>_force` (ops setup, trigger, read, undo).

Run r22-q4 (2026-12-22): `arenatipowner-force` and `arenaswitchwatch-force` stopped because nobody rode. For tips EA wants broom level 5 in the shipped tuning
(`kMinLevelForTips`; the code says 2), and the step gave 3, so EA refused that ride [verified, decompiled]. The joy ride was put behind whatever the NPC was
doing, with a fixed wait of 10 s [inferred]. The steps now take an NPC who is in no rabbit hole, order the ride once he is free, tell EA's reason when it is
refused, and wait up to 120 s for the rider. Not run since.
