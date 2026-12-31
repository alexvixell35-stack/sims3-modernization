# 12663. Strays in the family (2026-12-31)

Status: proven in game 2026-12-31 (forced run solo-2373a). Source `mods/ts3fixes/src/StrayFamily.cs`, checks in `StrayFamilyChecks.cs`. No tuning file changes, nothing new in a save.
Two bugs of the game. Mutation run: skipped.

| Switch | Default | Counters |
|---|---|---|
| `roommatebin` | on | 121500-121502: roommates written as never selectable (off) / as ordinary members (on) / errors |
| `ensorcelhome` | on | 121504-121506: locals taken along (off) / given back (on) / errors |

121503 and 121507-121519 are spare.

## roommatebin

`RoommateManager.AddRoommate` makes an NPC roommate a member of the household and sets `IsNeverSelectable`. Edit Town's "save to library" and "share" write every member,
and `SimDescription.ExportContent` writes that flag. A placed copy gets new Sim ids, so the roommate list, which goes by id, does not know him.
Nobody can select him, "Dismiss" is not there, and he holds a place in the family for good. `Household.ExtractRoommateSims`, which would take roommates out, is never called.

Fix: while `HouseholdContents.ExportContent` writes the family, the flag is down on members who are NPC roommates. It is set again right after, also when writing fails.
The copy then has an ordinary member who can be played or moved out. The family in the town keeps its roommate as he was.

The hook is not on `Bin.ExportHousehold`, because that method sleeps while the family is in the world. Writing the family does not.

Left as they are:
- a trip (`GameStates.IsTravelling`): the Sims keep their ids, so the flag is right.
- a move to another town (`GameStates.IsMovingWorlds`) from a house: `moveroommate` (docs/12485) lets the roommates go before it. With that switch off the move stays as in the game.

A move to another town from an apartment is covered here: the game allows it with roommates (`RoommateManager.CanMove`), `moveroommate` leaves it alone, and the Sims get new ids.
So the flag is down for that move too, and the roommate arrives as an ordinary member. The game itself does the same when a family in an apartment is evicted (`MakeAllRoommatesSelectable`).

## ensorcelhome

`BuffEnsorcelled` puts a local into the genie's household for four hours and gives him back in `OnRemoval`. `GameStates.ReturnFromVacationWorld` takes the whole household home, with him in it.
The spell is not stored for Sims who did not travel, so it never ends, and he stays in the family for good. His own family abroad has lost him.

The World Adventures towns are safe: Ensorcel is barred there, and `TravelUtil.GatherReturnHomeAttributes` ends the spell before everybody leaves. Neither covers the university or Oasis Landing.

Fix: before EA's method runs, the spell is ended with EA's own `RemoveElement`, which sends the local back to his family. A member of the played family who is under the spell is left alone.

Two cases need care:
- The genie is dead or has left early. `OnRemoval` then selects the first playable Sim it finds, which can be another local under the spell. Here a member who stays takes the genie's place in the moodlet first.
  So if the local is the selected Sim, that member is selected, and the played family stays the active household.
- Nobody else in the household can be played (only roommates or other locals under the spell are left), or no Sim is selected. Then nothing is changed. Giving the locals back would leave
  the household without a Sim of its own, or send the wrong family home.

`ensorcelhomekeep` (docs/7201) keeps the home of a local who lives alone while he is under the spell. The two do not depend on each other.

## Not covered

- `ensorcelhome`: locals under the spell (one or several) when no other playable member of the family is left at the end of the stay, for example after the genie died or left early. They are taken home, as in the game.
- Library copies made before this fix, and Sims already taken home. The game uses the same flag for other Sims, so they cannot be told apart safely.

## Test

- `roommatebin-force`: a family of two made for the test, one of them a roommate by the game's own `AddRoommate`, is stored and read back with the game's own code, without a package file. A second copy is made as for a move to another town by a family without an apartment and must keep the flag. The move from an apartment is not tested.
- `ensorcelhome-force`: a local made for the test gets the moodlet. First he is put alone with a Sim nobody can select: the step must leave him there. Then, back in the family, he is the selected Sim and the genie is gone from the moodlet, and the step runs again.
  This shows the step only. With the switch off the step does nothing, so BROKEN means "nobody gave him back before the way home", not that the game was seen taking him along.
  That the game takes him home, and that the hook runs on a real way home, is read from the code.

## Result (2026-12-31, run solo-2373a)

Sunset Valley, simler90's core installed. All checks passed, no errors counted.

| Switch | Case | Off | On |
|---|---|---|---|
| `roommatebin` | A family of two with an NPC roommate, stored for the library and read back | One member can never be selected, and nobody knows him as a roommate | All members can be selected |
| `roommatebin` | The same family stored for a move to another town, from a house | Keeps the mark | The same |
| `ensorcelhome` | A local under the spell on the way home, family of 6 | 7 go home, the local among them | 6 go home, the local is back with his own family |
| `ensorcelhome` | Only the local is left to play | Nothing is changed | The same |

The roommate at home stays a roommate in both. Forced: the family is stored and read back without a library file, and only the step that gives the local back is run, not a real way home. A move from an apartment is not tested. Not seen in a natural run.
