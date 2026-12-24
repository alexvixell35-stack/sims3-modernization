# 12222. Death on a trip, and the pets' urns (2026-12-23)

Status: built from code, NOT RUN in game. Source `mods/ts3fixes/src/TripDeath.cs`, checks in `TripDeathChecks.cs`. A swap is installed, with an
original stub, only when its switch is on at load. No tuning value changes. All code claims are [verified, decompiled] unless marked
otherwise.

EA's way home: `GameStates.SwitchWorlds` packs the family (`Bin.ExportHouseholdForTravel`), the home town is loaded, the family is unpacked, and `GameStates.PostTravelingFixUp` handles the travellers who did not come back (`mDeadSims`). An urn in a pocket is imported with its Sim and becomes the urn of his description at home (`Urnstone.ImportUrnstone`). At the start of a trip `GameStates.LeavePetUrnstonesAtHome` puts the pets' urns down.

| Switch | Default | Counters (would / fixed / errors) | What it does |
|---|---|---|---|
| `tripgravehome` | on | 113000 / 113001 / 113002 | a Sim who died on a trip has a grave at home even if nobody pocketed the urn |
| `tripwidow` | on | 113003 / 113004 / 113005 | the spouse at home becomes a widow or widower |
| `tripdeadjob` | on | 113006 / 113007 / 113008 | he leaves his job, school and band at home |
| `peturnplace` | on | 113009 / 113010 / 113011 | a pet's urn without room by the mailbox at trip start goes to the family inventory |
| `peturnhome` | on | 113012 / 113013 / 113014 | pets' urns go back into the pocket or family inventory they came from after a trip |

113015-113029 are spare.

## tripgravehome

- Cause: only an urn in an inventory comes home. For a dead traveller without one, EA's last step of the way home finds no grave and deletes the Sim.
- When: A Sim dies in China, at university or in the future, and the family goes home without picking up the urn. Or all travellers die, and relatives are at home.
- Fix: two steps. Before the family is packed, the urn of each traveller who died goes into the pocket of a survivor, as "Pick Up" does it, and comes home in EA's own way. If it did not come along (all travellers died), a grave is made at home before EA's last step looks for one: by the family's mailbox, or in a mausoleum if nobody is left at home. A grave is made only if there is none, so there is never a second one. Only Sims whose travel record says dead count: not those lost by a failed import or given away.

## tripwidow

- Cause: one EA method gives the grief and ends the marriage. After a trip it is called only when a surviving traveller still grieves, because the rest of that grief is handed on; with no grief left, the marriage is not ended either.
- When: He dies early on a long trip, the urn comes home in the son's pocket after the travellers' grief has run out. His wife stayed at home.
- Fix: after EA's last step, a dead Sim who still has a partner gets the second half of EA's own method: marriage, engagement or relationship ended, wedding anniversary removed, partner cleared. No grief is added.

## tripdeadjob

- Cause: job, school and band are left in the copy of the town he died in only. At home the dead Sim stays on the list of workers, because that list drops only deleted Sims, and keeps one of the four places in the band.
- When: Any death on a trip after which the urn comes home. Colleagues get the dead Sim as boss or colleague, and a gig of his band calls him along.
- Fix: after EA's last step the dead Sim leaves job and school with EA's reason "died", leaves his band with EA's message to a bandmate in the family, and can no longer be called or married. These are the lines of EA's method for a death at home.

## peturnplace

- Cause: the urn is taken out of the inventory first, and is put on the lot only if there is room. Without room it is in neither, and no player can reach it again.
- When: only if EA's search finds no place outdoors in the whole world. Full surroundings of the mailbox are not enough: the last step of `FindGoodLocationNearby` looks everywhere and no longer asks for an empty or reachable spot. So this is a safety net for a case that no player is known to have met.
- In game: read in EA's code, not forced in game, and there is no forced repro. On the test map EA found room from all 625 points asked. Turning EA's search off for the test would only prove the test.
- Fix: an urn that is on neither the lot nor in an inventory after EA's method goes to the family inventory. If that refuses, it goes back where it was.

## peturnhome

- Cause: at the start of every trip all pets' urns are taken out of the pockets and the family inventory and put down by the mailbox, and nothing takes them back.
- When: Any trip of a family that keeps a pet's urn in an inventory: after each one the player finds it by the mailbox and picks it up again.
- Fix: the start of the trip notes which urn came out of which inventory. At the return an urn that still stands in the same place goes back there. It stays by the mailbox if it was moved, is in use, its ghost is out, its keeper is gone or the inventory has no room. The note is kept in memory only, nothing is added to the save: after a save and a restart abroad the urns stay by the mailbox, as in EA's game.

## Overlap

- simler90's core replaces `PostTravelingFixUp`. Its body also ends the marriage when no grief is left, so `tripwidow` finds nothing to do there and stands aside. Seen in game on 2026-12-24 with that core: switch off, the marriage was ended. `tripwidow-force` therefore calls only our own step, for a couple as EA's body leaves it (SIMULATED). It does not make a grave and does not touch the job or the band; the other switches wrap either body.
- fix/afterdeath1222 changes who mourns, not the urns. No method in common. No open branch swaps the methods used here.

## Looked at and left alone

- The family at home gets no message about the death, and grieves only as long as the travellers still do. EA hands on the rest of the grief on purpose; a message and full grief from the day of the return would be a new rule, so that is a decision for the player.
- The event "a Sim died" is not sent at home. Opportunities and story messages listen to it; the death was already reported abroad.
- An urn in the family inventory travels along and comes back, like every other item there. EA keeps pets' urns out of it, but losing the urn is worse.
- `KillSim.KillSimExecute` and `FutureDescendantService.KillDescendant` destroy a grave that a mausoleum refuses. Rare, not changed.

## Repros

`<switch>-force` (agent step `<switch>_force`, ops setup, trigger, read, undo), queues `force-<switch>-1222`. Expected: off
`verdict: BROKEN`, on `verdict: FIXED`, errors 0.

`tripdeath-trip` (queue `tripdeath-trip-1222`, steps `tripdeath_trip` start / kill / count) is a real trip to France and back with one or
two deaths. Expected at home: one urn per dead Sim, dead, out of the family, no partner, no job, and the pet's urn back in the pocket.
It has to pass before a merge. The forced repros count the urns before and after. `tripgravehome-force` runs the packing step alone, not
the packing itself, and calls EA's last step of the way home with made-up travel data; the import between them is covered by the trip only.
