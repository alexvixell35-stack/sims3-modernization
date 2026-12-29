# 2985: Edit Town keeps houseboats and lot types (`portkeepsboat`, `placelottype`)

2026-12-28, ts3fixes, default on. Decompiled code and forced tests on Isla Paradiso.

## What the player sees

A port is turned, moved, replaced from the Library or bulldozed in Edit Town. The houseboat at its dock is gone, or an empty hull
stands there. The family that lived aboard has no home. The boat of a family at **another** port can be gone too, without any warning.

A port, beach, diving lot, horse ranch or equestrian center that is placed from the Library is "No Visitors Allowed" afterwards. A
port with that type is no port for the game: no houseboat can dock there.

## Cause: the boats (`portkeepsboat`)

1. The engine keeps a list of objects per lot (the object manager that owns the object). `World.BulldozeLot` and
   `DownloadContent.StoreLotContents` work on that list, not on the place where an object stands.
2. A houseboat is created off all lots. When `Gangway.CreateAndDockHouseboat` sets it at the dock, it enters the list of that port.
3. After that, a docked boat never changes lists: `Object_SetOwnerRecursive` (`0xC8AF30`) and `SetPosition` leave an object with a
   steering component alone in the docked state. A boat that has moved to another port stays in the list of the old one.
4. Edit Town calls `Lot.Bulldoze` for each of these tools (`BinCommon.PlaceLotContents`, `BinCommon.BulldozeLot`). That destroys each
   boat in the list. `Houseboat.Dispose` then calls `World.DeleteHouseboatLot`: the home of the family is deleted.
5. The stored lot holds the hull, but not the home on it. So the turned port gets an empty hull that nobody can enter.
6. The Sims aboard keep a `LotHome` that is no longer in the town. Each full search for something to do then ends in a
   `NullReferenceException` in `Sim.RecalculateAllowedRoomsIfNecessary`.

In the Isla Paradiso save of the tests, 3 of 10 houseboats are in the list of a port where they are not docked.

## Cause: the type (`placelottype`)

`Lot.Bulldoze` sets a community lot to `kMisc_NoVisitors`. `EditTownModel.EndPlaceLotContents` sets the type of the new contents, but
only when `GetCommercialSubTypes(bIncludeAutoPlaceable: true, bFilterHouseboatLots: true)` holds it. The second argument leaves out all
types that are not allowed on a houseboat, and EA passes `true` for every lot. In EA's data (`CommuntiyTypes`, `HouseboatValid`) these are
`kBeach`, `kEP5_HorseRanch`, `kEP5_EquestrianCenter`, `kEP5_EquestrianCenterSmall`, `kEP10_Diving`, `kEP10_Port` and
`kEP11_DerelictFutureBeach`. The small equestrian center is one of the lots that the game places itself after an expansion is added.

## Fix (`PortKeepsBoat.cs`)

- Before a lot is stored or emptied, each houseboat with a home leaves the list of that lot and enters the list of the world.
  Only an object that gets a parent changes lists while it is docked. So the boat is attached to a new `DynamicSlot` object off all
  lots and detached at once, and gets its position back. The home lot is a child of the hull and stays as it is.
- `Lot.Bulldoze` notes which boat had the gangway of the lot. When the new contents are in (`BinCommon.PlaceLotContents`), that boat
  goes to the dock of the new gangway. When the move tool empties the old lot, the boat goes to the port on the new lot.
- A bulldozed port has no gangway. The boat stays where it is, with its family, and has no port. The family can sail it to a free port
  (`Houseboat.LeavePort` allows it without a gangway). A port that is placed on the same lot in the same session gets the boat back.
- A hull without a home belongs to the contents of the lot and is handled as before.
- `placelottype`: the houseboat filter is used only when the placed lot is a houseboat.

## Test

`portkeepsboat-force`: opens Edit Town and uses the calls of EA's own tools on ports of the town. After each step it asks for every
houseboat: is the home still there, does it have the right port, is it at the dock, and is there no extra hull? The placed port must
have the type of a port.

| Step | Switch off | Switch on |
|---|---|---|
| Turn a port with a boat | the home is destroyed | boat, home, port and dock kept |
| Place a port from the Library | the placed port has the type `kMisc_NoVisitors` | the port has its type |
| Replace a port that holds the boat of another port in its list | the home of the family at the other port is destroyed | kept |
| Bulldoze a port | the home is destroyed | the boat stays with its home, without a port |
| Move a port to another lot | not run | the boat goes to the port on the new lot |

In game on 2026-12-29, one job of 5.6 minutes, Isla Paradiso, with simler90's core loaded. A second job switched off only
`placelottype`, then both, on two other ports from the Library: `kMisc_NoVisitors` both times, and the right type with both on.

## Limits

- Homes that were destroyed before stay lost: the lot is not in the save any more.
- A turned port can have its dock over land. The boat goes there, as the hull did before. Turning the port again brings it back.
