# 12371: Drafting table, three things that forget when they are copied, a genie with a roommate

**Status:** built 2026-12-23 from code, NOT RUN in game. Source `mods/ts3fixes/src/DraftBlock.cs`, `mods/ts3fixes/src/MoveKeepsSmall.cs`, `mods/ts3fixes/src/GenieRoommate.cs`,
repro steps `mods/ts3agent/src/plugin/Handlers/ForceSmallBitsHandlers.cs`. No tuning value changes. One number is our own: the 2 older sheets in `draftblock`. Counters are would / fixed / errors. All switches are ON by default.

The three `keep` switches add what is missing to EA's export, under keys of our own. EA's reader only finds keys it asks for, so a game without the mod ignores them. An older export has none and loads as before. What an earlier move has lost cannot be brought back.

## `draftblock` (118651-118653, sold 118666)

- **Player sees:** on a drafting table away from home, somebody draws once. The finished sheet stays there and nobody draws again until the player takes it.
- **Cause:** EA's test forbids drawing while a finished sheet lies there. Taking it is forbidden to Sims acting on their own.
- **Fix:** a Sim nobody plays takes his own finished sheet along, right after drawing or when he wants to draw there again.
- **Who may take what:**
  - Never a sheet by a Sim of the played household. Never one at the household's ordinary home, base camp or a place it owns.
  - In the dorm the household lives in, an NPC may take his own sheet, because nobody loses anything. Sheets by anybody else stay there.
  - The painter may take his own. That also holds for a Sim you played earlier: he keeps it, but it is in his inventory and no longer on the table.
  - Somebody else may take it only when the painter exists nowhere any more: not alive, no grave, no ghost, not in another world. In another family's home only that family may.
- **Nothing is lost:** every sheet has a value, so it always goes into an inventory. EA's own order would destroy it there, because a Sim nobody plays is not allowed to keep what he is given.
- **No endless pile:** an NPC who was never played keeps 2 older sheets of his own beside the new one. If he has more, the oldest is sold when he takes a new one: at EA's value, to his household, the way EA's NPCs sell what they paint on an easel. The 2 is our number, not EA's. One sheet is sold for each new one, so a bigger old pile stays the same size.
- **Who never sells:** a Sim who is or was played. EA gives every human who becomes playable a midlife crisis record, saves it and never takes it away; without one he was never played. NPCs who marry get one too, so they also keep everything. Sims with lifetime points, Sims from another world and members of a household on our list of played ones never sell either.
- **Not certain:** a save last played before EA added midlife crises lacks the record. A Sim played only back then, without a single lifetime point, would count as never played.
- **Not changed:** a half-finished sheet still blocks the table for everybody but its painter.

## `fertilizerkeep` (118654-118656)

- **Player sees:** good horse or unicorn fertilizer is only normal after a trip, a packed move or in a library copy, and helps plants less.
- **Cause:** `HorseFertilizer` writes neither quality nor rarity.
- **Fix:** both are written and set again.

## `potionkeep` (118657-118659)

- **Player sees:** a half-made potion in the chemistry lab is gone after a packed move or in a library copy. What it cost is lost.
- **Cause:** `ChemistryLab` writes neither the kind of potion nor how far it is.
- **Fix:** both are written, and "Continue" is offered again. The flask on the table is not put back: things standing on a packed lab go into the inventory by themselves.

## `motorcyclekeep` (118660-118662)

- **Player sees:** a motorcycle with a tuned exhaust sounds normal again after a trip or in a library copy.
- **Cause:** `Motorcycle` does not write `HasBeenTuned`. A move in town is fine: EA moves the motorcycle itself.
- **Fix:** the mark is written, and the sound is set again as EA's tuning order does.
- **Repaired:** the sound was asked for with the method of `Bicycle`, so the copy got the sound of a bicycle until the next load. Now the motorcycle's own class is asked, so it gets its own tuned sound. For this `BodyOn` (`DelegateBind.cs`) compares the method and no longer the object that stands for it: the game gives another object for a method kept since its start, and the search then ended in an error. The same lines are in the repair of docs/12293. (1 Jan 2027, proven in game, run solo-2068r)

## `ensorcelroommate` (118663-118665)

- **Player sees:** the last playable Sim is a genie, controls somebody and dies while an NPC roommate lives in the house. The controlled stranger stays in the family for good, does nothing by himself, and the "last Sim died" ending never comes.
- **Cause:** EA gives controlled Sims back when nobody else is left, but counts roommates as somebody. Its next test, a few lines on, takes them off.
- **Fix:** right before that count the controlled Sims are released with EA's own step when only roommates are left. EA then goes on to its ending. Very rare.

**Downside:** NPCs who draw carry up to 3 sheets each, and the oldest is gone for good once it is sold. Married NPCs and Sims you once played sell nothing, so theirs still add up, one object in the save for each sheet (by the shipped tuning a sheet takes 240 minutes to draw). A packed lab shows no flask although "Continue" is there. Everything else: none known.

## Repros

- `draftblock-force`: an NPC draws the last part of his own sheet with EA's order. Off, it stays on the table; on, it is in his inventory. EA's test is also asked about old sheets. Controls: a sheet at the family's home, of a living painter, of the played Sim, the player's menu, an empty table; with the home counted as a dorm for one call, his own sheet may go and others stay. The painter carries three older sheets: with the fourth the oldest is sold and his household gets the money. A second run gives him the record of a Sim who was played: he keeps all four. Not shown: a real dorm, a Sim who really was played, that free will picks the table, and a Sim who clears an old sheet and then draws.
- `fertilizerkeep-force`, `potionkeep-force`, `motorcyclekeep-force`: EA's packing (not for the motorcycle) and the export and import of an inventory. Controls: the copy of a new thing and an export without our keys stay as new. Not shown: a real move, a real trip, a library file, finishing the potion. The motorcycle test also compares the name of the sound the copy was given with what its own class says for a tuned one; nobody has listened to it.
- `ensorcelroommate-force`: a real spell, then EA's step after a death. The rest of the family stands in the list of roommates for that one call. Controls: one more playable Sim, a living genie. Not shown: a real death, burial and ending.
- `smallkeep-save`: the three copies in the family inventory through a save and a load. It deletes its own save, also after a failure.
