# 8302. Hidden islands and treasure chests (2026-12-22)

Status: built from code, NOT RUN in game. Source `mods/ts3fixes/src/IslandFixes.cs`, checks in `IslandFixesChecks.cs`. A swap is installed, with an
original stub, only when its switch is on at load. No tuning value changes. All code claims are [verified, decompiled] unless marked
otherwise.

`chestrefill`, what the refill hangs on in EA's code: the handler is named `OnHouseholdChanged`, its listener `sHouseholdChangedEventListener`, and there is no tuning value, timer or comment for any other refill. The event it hears is also sent by `PlumbBob.ForceSelectActor` for the same household. In that same PlumbBob method EA asks three times whether the household really changed (`sCurrentNonNullHousehold != newHousehold`) before the work that belongs to a change; the chests are the part that lacks the question. The other listeners of the event are harmless on a repeat.

| Switch | Default | Counters (would / fixed / errors) | What it does |
|---|---|---|---|
| `islandresortevent` | on | 70060 / 70061 / 70062 | the Grand Explorer wish sees the resort island, islands that were bought back, and old saves |
| `islandfogfade` | on | 70063 / 70064 / 70065 | the fog of the last hidden island fades like the others |
| `chestmapfrag` | on | 70066 / 70067 / 70068 | a map fragment from a chest counts for the map fragment wishes |
| `chestrefill` | on | 70069 / 70070 / 70071 | chests refill when another household is played, not when the same one is selected again |

70072-70089 are spare.

## islandresortevent

- Cause: the five-star award uses the overload of DiscoverByType for a household, and only the overload for a Sim sends kDiscoveredUnchartedIsland; that event is the only trigger of the wish.
- When: Earn five stars as the last discovery: the household owns all islands and the lifetime wish is never paid. The same when the last missing island is bought back after a sale, because the wish is tested only at a discovery.
- Fix: after an island goes to a household, the same event is sent as for a Sim. When the active household gets a property, and once after a load, an open Grand Explorer wish is tested again with EA's own test and completed with EA's own code. Old saves in which all islands are owned get the wish.

## islandfogfade

- Cause: right after the last discovery CheckIfAllMarkersDiscovered destroys every marker, also the one whose five-minute fade has just begun.
- When: The fog of the last island pops away under the camera that has just flown there.
- Fix: markers whose fade is running are left to EA's fade, which destroys them at its end. All others go at once, as before.
- Read in EA's code, not forced in game: EA's check destroys every marker of a hidden island it finds, so the test took the world's real ones with it. No repro.

## chestmapfrag

- Cause: the bottle path sends kFoundMapFrag after the fragment, the chest path does not.
- When: "Find a Map Fragment" and "Find 3 Map Fragments" stay open when the fragments come from chests. With a full inventory the chest also lists a fragment it has just destroyed.
- Fix: after a chest has given a fragment the same event is sent. A fragment that found no room is not listed. A bottle inside a chest sends its own event, so nothing counts twice.

## chestrefill

- Cause: the handler OnHouseholdChanged refills every chest at each kHouseholdSelected, which PlumbBob also sends when the same household is selected again by force.
- When: A birthday of the selected Sim, a move or a visit to Edit Town closes and fills every treasure chest in the world.
- Fix: the chests stay as they are when the household of the event is the one that was played until now. Playing another household and coming back still refills them.

## Overlap

- None of the swapped methods is in docs/data/mod-method-diff.csv for simler90's core mod. Tiny UI Fix changes the picker of `TreasureChestEP10.AssignTreasure`, a build mode tool.
- The wish fixes of #1655 and later touch other wishes; `wishnodelife` and `wishmgrswap` do not swap these methods.

## Looked at and left alone

- The Hidden Island Map reward makes the same painting without `kReconstructedAMap`: it uses no fragments, so this looks intended.
- `Discover` builds its event after the marker's type is already None. No shipped listener reads the type.
- `DiscoverAllUnchartedIslands` is a cheat.

## Repros

`<switch>-force` (agent step `<switch>_force`, ops setup, trigger, read, undo), queues `force-<switch>-1222`. Expected: off
`verdict: BROKEN`, on `verdict: FIXED`, errors 0.
