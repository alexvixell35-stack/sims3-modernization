# 12500: moving into an apartment with residents

Status 2026-12-25: decompiled, built, NOT RUN. Code: `mods/ts3fixes/src/AptMove.cs`. Two switches, both default ON.

| Switch | EA | Now |
|---|---|---|
| `aptpushedout` | Part of a family moves into an apartment. For every Sim above 8, `Household.AddSelectableSimsToApartmentHousehold` takes a random resident out with `Remove` and sends him home. `Remove` sets his household to null, and nothing gives him a new one. | After EA's method every former resident without a household goes through EA's `RoommateManager.PutRoommateInTowniePool`, as in `Lot.MoveSelectableIntoRoommateLot`, EA's method for a whole family. |
| `aptfamilywarn` | A whole family moves into an apartment. `MoveSelectableIntoRoommateLot` takes every resident out of the household and the last one ends it. The dialog neither lists the residents nor says so. | If the player has played that household (`PlayedHouseholds.cs`), a question follows EA's `MoveConfirmDialog`. "No" is the same as "no" in EA's dialog: `OnCanceled`, back to the move dialog. |

## A Sim without a household, save and load

`SimDescription.OnWorldLoadFinished` goes through all loaded Sims. One who is alive, not travelling and has no household is disposed. Only a record for the family tree is kept, and only if he has relatives. The repair in `Household` (members whose household is null) looks at the member lists of households and does not find him: `Remove` took him off the list. So the next load deletes him, whether or not the save still holds him.

## aptpushedout

- EA's sibling also destroys the body of a Sim it puts into the pool. Ours keeps it: the Sim walks off as in EA, with what he carries.
- The pool household is the one EA noted last. If that one has a home by now, or is played, travelling or special, its id is dropped first and EA makes a new one. `towniepoolid` (#1903) does the same for all callers; this fix does not need it.
- The limit of 8 and the random choice are EA's and unchanged. EA counts the movers' pets against the 8, so a resident can be pushed out earlier than needed; not changed.
- When there are more places to clear than residents, EA's loop takes a Sim from an empty list and throws. Not changed; Sims pushed out before that get their household all the same.

## aptfamilywarn: what the move loses

Read in the code, for the household that lives in the apartment:

- **Money:** lost without a trace. `GameplayMovingModel.CalculatePlayerFunds` counts only what the movers have. In Edit Town, EA adds the funds of both households when everybody ends on one side (`GameEntryMovingModel.GetHouseholdFunds`). Not built.
- **Family inventory and fridge:** lost. `marrymoveinventory` hooks the same `HandleLastSimsDeath`, but its pair test (`MoveFixCore.OtherHousehold`) knows the moving and the preselected household as the emptied one, not the one on the target lot. EA's own Edit Town merge hands both on (`BinCommon.MoveInventoryInto`).
- **Properties:** lost. `mergeproperties` (#1861) uses the same pair test.
- **Members:** up to 8 together with the movers stay as roommates. EA puts the others into the townie pool and destroys their bodies.
- **Furniture:** stays on the lot.

The question is asked only on the branch that dissolves (`mSellHome`, the active household moves, apartment with another household). NPC families and EA's roommate households never played: no question. The list of played households is complete only with ts3native; without it, it holds the households of this session. The text is ours and English only; the text files of EA were not searched for a fitting one.

## Other mods

`docs/data/mod-method-diff.csv`: simler90's core changes `GameplayMovingModel.Apply` and `PutRoommateInTowniePool`, not the two hooked methods. `aptpushedout` sits on `Household` and calls the installed pool method. `aptfamilywarn` runs before `Apply`. If another `Apply` calls neither method, `aptpushedout` finds nothing to do and `aptfamilywarn` still asks.

## Save

No type or field of ours is stored. `aptpushedout` puts Sims into an ordinary EA household without a home. A real move with a save and a load was not tested.

## Tests

Queue `aptmove-1225`: `aptpushedout-force`, `aptfamilywarn-force`, off then on, both simulated with stand-in families on a free lot that counts as an apartment for one command. The dialog, the click, a real move, a save and a load are not covered.
