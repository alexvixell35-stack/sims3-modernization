# 12221. What is lost when a family ends (2026-12-22)

Status: built from code, NOT RUN in game. Source `mods/ts3fixes/src/LastSimUrns.cs`, checks in `LastSimUrnsChecks.cs`. A swap is installed, with an
original stub, only when its switch is on at load. No tuning value changes. All code claims are [verified, decompiled] unless marked
otherwise.

**What an urn is.** The dead Sim lives in his urn. `Urnstone` deletes his description when the object is destroyed (unless his ghost is out at that moment), so an urn that goes with somebody's pocket takes the dead Sim out of the save. EA has a method for urns without a home (`GrimReaperSituation.AddGraveToRandomMausoleum`) and uses it for travellers who die abroad.

**Where the urns go.** To a random mausoleum in town, by EA's own method. When there is none, or it takes nothing, the urn is put on the ground at the mailbox of the home. The same object is moved and no copy is made.

| Switch | Default | Counters (would / fixed / errors) | What it does |
|---|---|---|---|
| `lasturnkeep` | on | 112700 / 112701 / 112702 | when a family ends, the urns in the last Sim's pocket and in the family inventory go to the graveyard |
| `swurnkeep` | on | 112703 / 112704 / 112705 | urns in the pocket of a child whom the social worker takes are kept |
| `lastsimhomelot` | on | 112706 / 112707 / 112708 | when the last Sim dies away from home, his home is tidied and not the place of death |
| `swabsentkids` | on | 112709 / 112710 / 112711 | when the social worker ends a family, children who are not in the world get a new family too |
| `swkin` | off | 112712 / 112713 / 112714 | brothers and sisters whom the social worker takes come into one family |

112715-112729 are spare.

## lasturnkeep

- Cause: the last Sim has nobody to hand his things to, so EA destroys them with him, and the family inventory with the household. An urn that is destroyed also deletes the dead Sim in it.
- When: A lone Sim who carries the urns of his ancestors, or keeps them in the family inventory, dies. The same happens when he is a playable ghost and goes back to his grave.
- Fix: before EA destroys the last Sim, the urns leave his pocket; before EA destroys an empty household, they leave the family inventory. A playable ghost who returns to his grave with no family left is the same loss at a third place and gets the same treatment. On a trip and in Edit Town the family inventory is not touched, because there the household is only put away.
- Marriage and merge (repaired 2026-12-24): `marrymoveinventory` (docs/2042) hooks the same method and hands the family inventory to the other household. Both ask the same helper (`MvfHeir`); when it names a household, the urns stay in the inventory and go along. If any are still in the emptied one after EA's method (the hand-over failed), they are saved then: EA's `Destroy` only asks for the end, so they live a moment longer. That last step is read in code and has no repro.
- Not touched by a marriage or merge: the pocket steps (`LastSimCleanup` is the reaper's only, `DestroyGhost` ends the ghost's own object) and `swurnkeep` (the social worker's own move of a child). `marrymoveinventory` moves no pockets.

## swurnkeep

- Cause: a dead parent's things, urns too, go to the oldest child, and EA destroys that child's object with its pocket when the social worker takes him.
- When: The last parent dies and the social worker comes for the children.
- Fix: before the child is moved, the urns leave its pocket: to the family inventory when a teen or an older Sim stays in the family, otherwise to the graveyard. When the last member goes, the family inventory is emptied of urns too.

## lastsimhomelot

- Cause: EA tidies the lot where he died: service requests, bills, trash and broken things there are removed or repaired, and his home keeps all of it for the next owner.
- When: The last Sim of a family dies on a community lot or at a friend's house.
- Fix: the home is noted before EA empties the household, and EA's tidying gets that lot in place of the lot of death. When he dies at home nothing changes, and on trips the fix stands aside.

## swabsentkids

- Cause: EA collects only the children who have a Sim in the world. It has a way for the others (GatherPlaceholderKids), but does not use it when the family ends, so they stay in a household without anyone.
- When: The last adult dies while one child is at home and another one is away, for example with a caregiver or at boarding school.
- Fix: after EA has moved the children it found, its own method for placeholders runs, and then each child still left in the household goes through the same move as the others. A pupil is taken off the boarding school first. Nothing happens while a teen or an older Sim is left.

## swkin

- Cause: EA invents a new family of up to seven Sims for every single child, so brothers and sisters are split up.
- When: The social worker takes two or more children from one family.
- Fix: the second child joins the family the first one got, up to eight Sims. The first invented family is made small enough for all the children who are left. Off by default, because it changes who the new families are.

## Overlap

- simler90's core mod replaces `Household.HandleLastSimsDeath`, `ReturnToGrave.DestroyGhost`, the inner `HouseholdCreationSpec.Instantiate` and `MoveSimDescriptionToNewHousehold`. None of these bodies keeps the urns. The fixes run before the installed body and then call it, so both work with his and with EA's.
- `fix/afterdeath1222` (docs/12220) hooks `Urnstone.Mourn.Cleanup` and gives stranded ghosts their household back at a load. No method in common: `DestroyGhost` and `LastSimCleanup` are hooked only here. Merge in any order; both add lines to the same lists (`kCounterSlots`, registry, repros).

## Looked at and left alone

- Other things in the pocket of the last Sim are still lost, as EA wants it. Only urns hold a Sim.
- Things a pupil left at the boarding school are not given back when he has no Sim in the world at that moment; EA's method hands them only to a Sim who is there.
- Deaths by story progression (`KillSim`, `KillRoommate`), and a Sim outside the active family who is fetched by the reaper: EA hands their things on only for the active household. Same loss, other place. Open.
- A child of a townie family without an object in the world is never fetched after a story death. Open.
- A grave that travels forgets when its Sim died and that the ghost has aged out. Open.
- Children go to strangers although the other parent or a grandparent lives in town. A list of relatives would be a new rule. Open.
- Graves on the lot stay behind when a family moves, and each family ghost wakes the sleepers anew. Open.

## Repros

`<switch>-force` (agent step `<switch>_force`, ops setup, trigger, read, undo), queues `force-<switch>-1222`. Expected: off
`verdict: BROKEN`, on `verdict: FIXED`, errors 0.

`lasturnkeep-merge-force`, queue `force-lasturnkeep-merge-1224` (SIMULATED move): a family with an urn in the family inventory is emptied into a second family. Expected: with `marrymoveinventory` off (control) the urn is saved but not with the family, with both on it is in the second family's inventory; urns lost 0 in both.

`lasturnkeep-ground`, queue `lasturnkeep-ground-1222`: The last Sim of a family dies with two urns while every mausoleum in town refuses new urns; then the game is saved and loaded. Expected: all_on_ground true, then same true after the load.

`lasturnkeep-save`, queue `lasturnkeep-save-1222`: The last Sim of a family dies with two urns; then the game is saved and loaded twice, and every urn and every dead Sim in town is counted before and after. Expected: same true after both loads: as many urns and dead Sims as before, none of the test urns lost.
