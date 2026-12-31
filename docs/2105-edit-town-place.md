# 2105: lots placed, turned or moved in Edit Town

Two faults when Edit Town puts a stored lot into the world: `placelotobjects` (ts3fixes, C#) and `[LotEdge]` (ts3native). Both default on. Turning or moving a lot uses the same way as placing one from the Library: the lot is stored, the plot is emptied, the stored lot is built up again.

## `placelotobjects`: the trash can and the job board disappear

Switch `placelotobjects` (`kPlaceLotObjects`, default on). File `PlaceLotObjects.cs`.

[verified, decompiled] `Lot.EnsureLotObjects` adds and removes the things a lot must have for its type: a trash can for resorts, a trash can and a job board for dormitories, fraternities, sororities and base camps.

1. `Lot.Bulldoze` sets a community lot to `kMisc_NoVisitors` before the new contents come in.
2. `Lot.ImportContent` ends with `EnsureLotObjects(true, true)`. The type at that moment wants no trash can and no job board, so those that were stored with the lot are destroyed.
3. `EditTownModel.EndPlaceLotContents` sets the right type afterwards. It asks for the missing objects only when `mPlaceContentsWereLoaded` is true, which means that the Library entry was in memory before the placing began. That is so from the second placing of one entry on, not at the first.
4. `EditTownModel.EndMoveRotateLotContents` never asks.

The lot stays without them until the save is loaded again.

The same flag decides whether the Library entry leaves memory after the placing. `false` also stands for "was not loaded before, is loaded now", so the entry stays in memory.

Fix:

- no `EnsureLotObjects` from the import while the lot is the one Edit Town is placing and its type is still `kMisc_NoVisitors`;
- `EndPlaceLotContents`: the flag says whether the entry is in memory now, so EA's own line frees it; then one `EnsureLotObjects()`;
- `EndMoveRotateLotContents`: one `EnsureLotObjects()` at the end.

Not `EnsureLotObjects(true)`: a new game places its required venues with the same `EndPlaceLotContents`, and the placement re-check
of `true` builds a list with `Lot.GetObjects`. There the game crashed (`0x00E56370`) at every start of a new Sunset Valley game.

Only community lots, only in Edit Town. Nothing runs at other times. Existing saves: a lot that lost its trash can gets it back at the next load, as before. No saved data changes.

### Test

Repro `placelotobjects-force` (`placelot_force`): stores a resort of the town in the Library, places it, then turns the lot. The job deletes its Library entry and empties the plot at the end.

In the game (`plo-1228c`, 2026-12-28, Bridgeport):

| | trash can after placing | trash can after turning | Library entry |
|---|---|---|---|
| off | none | none | stays in memory |
| on | there | there, at the turned place | freed |

Controls, the same with the switch off and on: the same entry placed a second time keeps its trash can; a lot of another type gets none.

## `[LotEdge]`: a floor on the border of the lot comes back bent

File `native/ts3native/lotedge.cpp`. `Enabled=1` (default) = on, 0 = not installed.

[verified, capstone] `0x00A99190` builds the floor heights of a lot that is put back. It first gives every corner of every level the height "ground + 3 m for each level". Then `0x00A8D600` writes the stored heights, but only for corners with 0 < x < width and 0 < z < depth. Corners on the border of the lot are left out on every level.

For the ground that is right, because it has to meet the terrain around the lot. For the levels above it is not: a floor that is not at a multiple of 3 m over the ground, for example beside a foundation (0.75 m), comes back with its outer side 2.25 m too high.

### Does it happen?

Yes. The foundation tool stops one tile before the border, but the floor tool goes to the border at the height of the foundation, and so do the floors above it. None of the 71 community and home lots of Bridgeport that were tried has such a floor, so it shows on lots that players build up to the edge.

In the game (`plo-1228d`, 2026-12-28, Bridgeport, a foundation with a floor to the border of the home lot, built with the player's tools; the lot stored and put back in the same place; a local probe read the heights):

| | stored | put back |
|---|---|---|
| off | 10.831 | outer corners 13.058, the tiles stand up like a ramp |
| on | 10.831 | 10.831, level |

With the fix on, the lot was also turned by 90, 180 and 270 degrees: all 4244 corners under the upper floors have the stored height at the turned place.

### Fix

EA's function runs first. Then every corner on the border gets its stored height too, on all levels but the ground, and only where the stored height is not "ground + 3 m for each level". So a border where nothing was built stays as EA leaves it. Refused unless the first 9 bytes of `0x00A8D600` are EA's. The only caller is `0x00A99190`. EA 1.69 has no confirmed address, so it stays off there.

Existing saves: a lot that already came back bent stays bent. Take the floor tiles away and lay them again.

Selftest: `TestLotEdge` (lot of 3 by 2 tiles, straight, turned by 90 and by 180 degrees; fails without the fix).

## Not a fault

A lot that lies lower or higher after turning on sloping ground: `0x00AC44C0` picks the height that fits the ground along the border best.
