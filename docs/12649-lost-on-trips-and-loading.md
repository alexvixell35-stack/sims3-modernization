# 12649. What a trip or a load forgets: Life Fruit days, wildflowers, guests (2026-12-31)

Status: proven in game 2026-12-31 (forced runs solo-2352c and solo-2352d, a real trip, a real save and load). Sources `mods/ts3fixes/src/LifeFruitTrip.cs`, `WildflowerTrip.cs` and `PartyListenLoad.cs`, each with its `...Checks.cs`. No tuning file changes.
Three bugs of the game. Mutation run: skipped.

| Switch | Default | Counters |
|---|---|---|
| `lifefruittrip` | on | 121218-121222: days lost (off) / set after an import (on) / errors / written / kept at home |
| `wildflowertrip` | on | 121224-121226: starts without the listener (off) / listener added (on) / errors |
| `partylistenload` | on | 121228-121231: dead listeners (off) / added again (on) / errors / cancel entries looked after |

## lifefruittrip

An elder who eats Life Fruit gets extra days (`AgingState.ElderLifeSpanExtensionInSimDays`). `AgingState.ExportContent` and `ImportContent` do not carry them, so the travelling copy has none, and `MergeTravelInformation` copies that 0 over the good value at home. A move to another town and a library copy lose them too.

The fix: the days are written into the Sim's stream under a key of this mod, only when there are any, and set after the import. When the stream has no key, the days at home stay. Nothing in the game ever takes such days away, so a 0 that comes home is never news.

**Without this mod** the entry is ignored: `PropertyStreamReader` looks entries up by the key it is asked for and leaves the stream by its stored end. This was read in the code, not tried.

Not covered: an elder for whom aging is switched off has no aging state after an import, so a move still loses the days.

## wildflowertrip

`Wildflower.PostWorldInit` starts listening for the change of season, but not while a trip is under way, and coming home still counts as under way. Until the next load the flowers do not react to a change of season. The fix adds the listener in a home town when it is missing.

## partylistenload

Every load begins with an empty event tracker. A listener kept in a field does nothing until somebody adds it again. Three situations add theirs only when they are made:

- an autograph session: the step after a fan's talk with the star, and the "cancel" entry on the building and the star,
- a vaccination session and the free clinic: treated patients are sent home,
- a slumber party: guests go home when the host ages up.

The fix: once after a load, the listener of a running situation is added when the tracker does not have it. A situation that has ended, or a party whose host has already aged up, is left alone.

## Test

`lifefruittrip-force`, `wildflowertrip-force` and `partylistenload-force`. The first imports a second copy of a townsperson for a moment. The third removes the listeners as a load does and then runs the step that follows a load.

## Result (2026-12-31, runs solo-2352a and solo-2352c)

Forced tests in game, Sunset Valley, simler90's core installed, each switch off and on in one game. All pass, no errors.

| Switch | Off | On |
|---|---|---|
| `lifefruittrip`, an elder with 5 extra days | 0 days there, 0 at home | 5 there, 5 at home. A Sim without extra days still has none |
| `wildflowertrip` | No listener after coming home | One |
| `partylistenload`: autograph session, vaccination session, free clinic, slumber party | Nobody listens after a load; the "cancel" entries are gone | One listener each, the entries are back; an ended one stays out |

The forced tests call the game's export, import and start-up steps themselves, and take the listeners out as a load does. Run solo-2352b stopped because the autograph session, begun from home, ended at once.

solo-2352d repeats `partylistenload` after a change: the "cancel" entries come back also when another fix has added the listener first. All pass.

## Real trip and real save

A real trip and a real save and load (31 Dec, a test build with this fix and others that are not merged yet, all switched on; there was no run with them off):

| Switch | What was done | Result |
|---|---|---|
| `lifefruittrip` | A family trip abroad and home, an elder with 3 extra days | 3 there, 3 at home |
| `wildflowertrip` | The same trip | Listener back after coming home |
| `partylistenload` | Saved during a slumber party and an open clinic, then loaded | One listener each, both added again |

Not tested in a real save: an autograph session and a vaccination session.
