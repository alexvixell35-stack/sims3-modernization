# 11600. Households split and merged in Edit Town (2026-12-22)

Status: `mergeproperties` off BROKEN, on FIXED in game (r22-rerun1a, 2026-12-23). `mergeguard` off BROKEN, on FIXED (r22-rerun1c, 2026-12-23), `binsplitpockets` not shown in game yet: the runs so far did not split a stored family (see Repros). Source `mods/ts3fixes/src/EditTownMoves.cs`, checks in `EditTownMovesChecks.cs`. A swap is installed, with an
original stub, only when its switch is on at load. No tuning value changes. All code claims are [verified, decompiled] unless marked
otherwise.

**Why the properties are handed over and not sold.** The lead proposed EA's `SellProperty`. Two reasons against it: EA sets the funds of both households after the merge to numbers it worked out before, so the money from a sale would vanish as well; and the player would still lose the home. EA's intent is visible in `FixupRealEstate`: before Island Paradise a second home was a deed in a Sim's inventory, went along with the Sim, and is entered for the household he lives in.

**What is not reachable.** A family stored together with its lot in the clipboard has no Split or Merge button (`ButtonsHouseholdLotClipboard`), so its pockets are safe.

| Switch | Default | Counters (would / fixed / errors) | What it does |
|---|---|---|---|
| `binsplitpockets` | on | 103000 / 103001 / 103002 | a family split or merged from the clipboard of Edit Town keeps what every Sim carries |
| `mergeproperties` | on | 103003 / 103004 / 103005 | a household that a move empties hands its venues, partnerships and second homes to the household it joins |
| `mergeguard` | on | 103006 / 103007 / 103008 | an Edit Town move that breaks off half way selects a Sim again, sets money and names when all Sims are in place and refreshes the lists |

103009-103029 are spare.

## binsplitpockets

- Cause: a household in the clipboard has one stored pocket per Sim, in member order. While it is split or merged the game takes each Sim off the member list, but takes his pocket off the other list only when something is in it. After the first empty pocket every later Sim gets the pocket of the one before him, and the rest is deleted.
- When: Edit Town, a family stored in the clipboard, and a member with an empty pocket (a pet, a baby, a toddler) listed before another one who carries something. What is lost is lost for good.
- When not: an empty pocket behind all full ones; no empty pocket; a family that lives on a lot or whose Sims are still in the world (EA then moves the living Sims with their pockets and never reads the stored ones). Fridge and family inventory are not affected.
- Fix: an empty pocket leaves the list together with its Sim, as a full one does (EA's own `RemoveInventoryIndex`). The place in the list then always belongs to the right Sim. Nothing is copied, so nothing can be doubled.

## mergeproperties

- Cause: the game merges the wardrobe, the fridge and the family inventory of a household that empties, and forgets the properties. The household is destroyed and they go with it, with the money that waits in them.
- When: A merge in Edit Town, the player marries and everybody moves in with the spouse, or any other move that leaves a household empty.
- Fix: just before the emptied household is destroyed, its properties change their owner: the same entries, with their level, their name and the money that waits in them. If both households own the same thing, the better one stays (the whole building beats a share) and the worth of the other is paid into the funds after EA has set them. The worth before and after is compared; a difference counts as an error. The home itself is left out: EA has already put its price into the funds. A death that empties a household is not a move and stays as it is.

## mergeguard

- Cause: the move first selects nobody, then moves the Sims one by one, and ends in a catch that swallows every error. After an error nobody is selected, and money, names and the lists of Edit Town are not set.
- When: Any error inside a split or merge, for example from a mod.
- Fix: when EA's move did not reach its end, the played Sim is selected again. If every Sim is in the household he belongs to, the money, names and descriptions are set as EA would. A new family without a lot goes into the clipboard, so it cannot get lost. The lists of Edit Town are refreshed. The stored pockets are not touched.

## Overlap

- `marrymoveinventory` (docs/2042, in the mod) does the same for the fridge and the family inventory. `mergeproperties` is called from its two hooks, `Household.HandleLastSimsDeath` and `GameplayMovingModel.Apply`; `moveapplyguard` (docs/2022) covers the live dialog, `mergeguard` Edit Town.
- simler90's core mod replaces `Household.HandleLastSimsDeath` and `GameplayMovingModel.Apply`. Both hooks run before or after whichever body is installed and correct no result of it; neither body handles properties. The other methods are not changed by that mod.

## Looked at and left alone

- The wishes "buy a property" are not fulfilled by a merge: nobody bought anything.
- A resort asks for a new name when it is bought; not here.

## Repros

`<switch>-force` (agent step `<switch>_force`, ops setup, trigger, read, undo), queues `force-<switch>-1222`. Expected: off
`verdict: BROKEN`, on `verdict: FIXED`, errors 0.

`edittown-savetest` (queue `edittown-savetest-1222`) is the save test this PR waits for: all three switches on, a family of three in the clipboard is made,
split, moved in with a household in town (the Sim who was split off too), saved and loaded; every step counts the items of each Sim, of the fridges and
the family inventories, and the worth of the partnerships. It needs no other repro before it. Expected: `verdict: ALL THERE` four times, "clipboard 0" after the move.

The save comes only when the clipboard is empty. EA does not save it (`Bin` has no persistent field and is made new with every world), and
`OptionsModel.SaveGameSynchronous` asks "Continue / Cancel" before a save while something is in it. r22-rerun1s (2026-12-23) saved after the split, with two families
in the clipboard: this question stood open for 300 s because the repro switches the autopilot off. Neither the switches nor memory held the save up. The agent's
`save_game` now refuses at once with the reason. NOT RUN in this form.

Earlier: r22-sv2-2345 (2026-12-23) says
nothing about the switches: the repro stopped at its first step, because the agent asked for an op `setup` that this repro does not have, and op `make`
would have cleared that mark again. Both are corrected. NOT RUN since.

r22-sv2b-0100 (2026-12-23), `binsplitpockets` off: pockets 0/0/0 of 0/2/3, would 0, NOBUG. The verdict rule is right: the switch had seen no shifted
pocket, so the loss cannot be put down to this fault. The setup was wrong: EA's window hands out the Sims last one first, so the Sim with three apples
moved out and not the one with the empty pocket, and after a full pocket nothing shifts. Where the apples went is not known. The step now moves the
Sim with the empty pocket by name, stores the family some ticks after it was made, and counts the stored pockets before the split; if they do not hold 0/2/3
it stops with "setup: ...". Looked at because of the
zeros: `Bin.UpdateOutOfWorldHousehold` destroys the Sims of the side that stays before `RefreshInventory` stores their pockets again. That order loses nothing:
`Destroy` only puts the object on a list, `Dispose` (which clears `CreatedSim` and empties the pocket) comes with the next script tick (docs/361, native step of
`Destroy`; for a Sim [inferred] from the same path), and there is no wait between the two calls. So this is no second fault, and no hook is needed. The zeros of
the two Sims with apples are therefore not explained by EA's split: either the clipboard held nothing before it (the step stored the family in the same tick it was
made), or the count of the step reads nothing. The new count before the split tells which: "empty" = not stored, "stored" with 0 = the count is wrong. `mergeproperties` in the
same run: off BROKEN, on FIXED.

r22-rerun1a (2026-12-23), `binsplitpockets` off: stopped in the setup, "0/0/0 of 0/2/3 (empty/stored/stored/stored/stored)", before EA's split ran. So this run says nothing about the
split or the fix. What it shows: EA did store an inventory for both Sims with apples, for the fridge and for the family inventory, and the count read no apple in the pockets. Whether the
stored inventories were empty or the count could not read them is NOT known. From the code: `Bin.StoreHousehold` stores the pockets (`HouseholdContents.CreateInventories`) before it
destroys the Sims, and storing and reading back give each item a new id, so an item that still exists is no obstacle [verified, decompiled and native `0x93A350`]. No line was found
that loses an apple on the way in; that is no proof that none does. The non-zero key alone proves nothing: EA stores an inventory also when an item in it could not be written.
The step now decides it: it counts the apples right before the family goes into the clipboard, reads the stored pockets into the pocket of a Sim (as EA does; before, into the family
inventory of a household just made), and stores and reads back two apples without any clipboard. "setup: the count of stored apples does not work" = the step is wrong. "setup: lost on
the way into the clipboard" = EA loses them earlier and this fix has to begin there. Not run since.

r22-rerun1c (2026-12-23), `binsplitpockets` off: stopped in the setup again: "before the clipboard the Sims carried 0/0/0", and the two apples of the control read back as 0. The step was
wrong, not EA's clipboard: the apples never lay in a pocket. `Inventory.TryToAdd` destroys an item and still answers yes when the owner of the pocket is a Sim nobody plays and the item is
not `INonPurgeableFromNPCInventory` (`AddInternal`, `testPurge`) [verified, decompiled]; the test family and the Sim that reads are such Sims. Fridge and family inventory belong to no Sim and
are not affected. A stored pocket is imported without that rule (`Inventory.ImportContent`: `testPurge: false`), so a family that was played keeps its things in the clipboard and in the
split. The step now adds the apples with `TryToAddTemporary` (the same without the rule) and stops when they are not there right after. Store and read back were called as EA calls them
and are unchanged. Whether the split loses pockets is still NOT shown in game; this step has not run since.

r22-rerun1d (2026-12-23), `binsplitpockets` off: "0/2/3 of 0/2/3", would 0, NOBUG. This is no proof that EA's split is sound: the family was not stored yet when the split began. `Bin.StoreHousehold`
puts the household on the list first, waits for its pictures and removes the Sims last; the log shows the task that stored the family still open when the split was started. For a Sim who is
alive `GameEntryMovingModel.Apply` takes its first branch (`AddSim`) and never calls `CreateSimInventoryFromHousehold`, so the hook was not reached (would 0) and every Sim kept his own pocket.

The whole path was read again for a family that is stored [verified, decompiled]. `Apply` makes each Sim, calls `CreateSimInventoryFromHousehold`, which takes the entry at the Sim's place in the member list
and removes it only when it is not 0, and then takes the Sim off the member list. A Sim who stays is taken off as well and added again at the end. `UpdateOutOfWorldHousehold` then deletes
every entry left in the list and stores the pockets anew. With three Sims (a model of these steps, not a game run):

| Pockets, in member order | Who moves out | Without the fix |
|---|---|---|
| empty, 2, 3 | the first | things are lost in any order |
| 2, empty, 3 | the first (full) | the third Sim's are lost if the Sim with the empty pocket is handled before him |
| 2, empty, 3 | the second (empty) | things are lost in any order |
| empty, 2, 3 | everybody (a merge) | lost if they are handled in member order |
| 2, 3, empty | anyone | nothing is lost |

With the fix the model loses nothing for any family of up to six Sims, any set of empty pockets and any choice of who moves, handled in member order or in reverse.

The step now does what was meant: it stores a family, waits until all its Sims are gone, splits it, waits again and counts, for three families in one run (rows 1, 2 and 5; row 5 is the control and must lose nothing in
both arms). Expected off: the first case loses apples, would 1 or more. NOT RUN since, so the loss is still not shown in game. The save test waits 30 s after storing and splitting for the same reason.

`mergeguard` in the same run (r22-rerun1c): off BROKEN (would 1), on FIXED (fixed 1, errors 0), and the played Sim was selected again after each arm. In r22-rerun1a: off BROKEN (nobody selected any more, would 1). The undo of the step looked for a household on the active lot and found none, so nobody was played, and the on arm
and every later repro failed. The undo now selects the Sim that was played before, removes the empty household the broken move leaves behind, and the step fails if nobody is played after it.
It still runs last or alone. Since then the undo goes through the agent's own household switch
(`switch_household`) and selects that Sim after it, because the agent refuses to select a Sim while no household is active (`tools/harness/select-guard.ts`). This form of the undo has not run in game yet;
the verdicts above are from the form before it, and the measured part of the step is the same. `mergeproperties`: off 15033 of 60110 BROKEN, on 60110 of 60110 FIXED, errors 0.
