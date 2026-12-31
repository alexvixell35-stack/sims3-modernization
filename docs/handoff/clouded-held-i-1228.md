# Package I (homeless Sims with items, ordinary ghosts): ghost rule written, item stash waits for the id probe

2026-12-28. Branch `feature/clouded-held-i-1228` from `6e82d30a5`. The builder reached its context limit during the
reading. No code, build, selftest, queue, game run, gate or push. Design: sections 3.1 to 3.5 of
`docs/handoff/clouded-held-sims-1228.md` on branch `docs/clouded-held-sims-1228`. S = `game-copy/il-ea169/Sims3GameplaySystems.il`.
Marks: [verified] = read here or in the named doc; [inferred] = not read.

## 1. Object-id check: NOT settled for inventory items

- Objects in a lot's object list keep their id: the save writes it and `LotObjects_LoadFromStream 0xC70320` passes it to
  `ObjectService_CreateFromStream 0x939B60` (docs/344 §2.2 and V-613-3 [verified there]).
- `docs/2016` already stores object ids in the per-save played file and asks for them after a load. Whether a game run
  proved that for things inside an inventory was not looked up.
- `Inventory.PostLoad` (its last instructions, S:2213474-2213492) adds the inventory to a list; no object is created in
  the part read. The code that later works through that list was not read.
- Not read: that an item inside a `SharedFamilyInventory` is in one of the lot lists (probably the world lot's)
  [inferred]. `Inventory.ImportContent` (ends S:2218737) is the path that gives new ids (docs/344 §2.2, "catalog /
  inventory import"); that a normal load does not use it is also [inferred].

Settle this first. Cheapest: one harness check that prints the object ids in one family inventory, saves, loads and
prints them again. Static: the callers of `ImportContent`, the reader of the `PostLoad` list, and which objects
`Lot_SaveObjectGroup 0xC6F520` lists for the world lot. If the ids change, stop: do not build the rows.

## 2. The design's file does not work for this

`FarSidecar.cs` cannot carry the rows: `[Far] Sidecar` is 0 by default, it runs only with the far-object switches, and
ts3native gives back only yes/no answers and the seed bits. There is no read-back of lines [verified].

Pattern to copy instead: the played store (`native/ts3native/played.cpp`, "played: " lines, op 6), always written per
save, with a mark of the saved `.nhd` (`ownput` / `ownend` / `ownhas` / `ownsame`). Proposal, not built:

- Native, new file `stashrows.cpp`: own text file per save key; lines `stash: open`, `put <object> <owner>`, `end`,
  `same`, `has <object>`; a new op returns the 64 owner bits of the last `has` (as op 51 does for the seed).
- At load, only when `same` says yes: for each item in each non-household family inventory ask `has`, then
  `sUdStash.Note(owner, description, inventory, item, sUdStashOps)`. The book is then as before the save, so `UdRestore`,
  `HouseGone` and the second load need nothing new.
- After a save that returned true: write all rows of the book. `StashBook` needs a read-only list of (owner, object).
- File missing, older or of another save: no rows are used, items stay in the shared inventory, one log line.
- No match by type name: with a stable id it is not needed, and it could take a wrong item.

## 3. Facts for the homeless rule

- `UdKeepState` (`UnloadDesim.cs:350`) cannot be used as it is: it force-removes items in use and leaves a refused item
  with the Sim. This rule must put everything back and hold when one item is refused.
- It uses `TryToAdd` into the family inventory; `UdStashOps.Put` uses `TryToAddTemporary`.
- `OsOnlyInitialItems` passes only an empty inventory. EA's starter items are not listed yet.
- Exit: `Sim.MakeSimGoHome(s, false)`. No household at all: hold.

## 4. Facts for the ghost rule

- `Urnstone.AlarmCallbackReturnToGrave` (S:1292282): does nothing without `MyGhost`, or when the ghost has motive
  `0x126b27b` (name not looked up); else it queues `ReturnToGrave` with `AddNext` [verified]. It ignores the `AddNext`
  result, so our caller must check the queue or rely on the exit time-out. Access modifier not read.
- The player's ghosts: `CqRecord` (`CloudedScope.cs:95`) looks at the grave and the original household id, not the
  ghost's present household; its comment says no grave found = the player's. `CloudScopeCore.Record` itself was not
  read. Keep `CqHousehold` first in both the question and the act, and add a selftest for a player ghost in the NPC household.
- `OsType` has no ghost type. A ghost in the NPC household is in a special household, so today it comes out as "not one
  of these types" unless an earlier test matches.

## 5. Calls the join must add (when the code exists)

| File | Call |
|---|---|
| `CloudedOtherSimsCore.cs` | types `homeless-items` and `ghost` with their names; ghost tested before homeless |
| `CloudedOtherSims.cs` | `OsType` sets the two types; `OsAsk` and `OsLeave` send them to this package's file |
| `CloudedOtherSimsMover.cs` | `kHomeless` belongs to package M: agree who answers when the inventory is not empty |
| `DisposeSpread.cs:201-204` | write the rows after a save that returned true |
| world load, beside the played store's open | read the rows |
| `native/ts3native/userdiag.cpp:797` and its op switch | "stash: " lines and the new op (reserve it in `tools/registry.ts`) |
| `tools/setup/build-fixes.ts`, `Instantiator.cs` | new files; switches, default off |

## 6. Next, in this order

1. Settle section 1. 2. Ghost rule: it does not depend on section 1 and can be built now. 3. Rows and their selftest.
4. Homeless rule. One mutation per condition. 5. Both types in the hold list until game proof.
Still held and not part of this package's work so far: homeless Sims in a situation, tomb mummies.
This worktree has no `game-copy` link; it is needed for compiling. PLAN.md, docs/index.md and docs/51 were not changed.

## 7. Coordinator's addition (2026-12-28, after the reading): homeless leave rule stays held

From `C:\ts3wt\_selftest-logs\clouded-other-sims-1228-reads-ce.md`, point 4 (reported by the coordinator, not read here):
our `GoHomeHook` does not handle homeless Sims; EA sends them to `GoToVirtualHome`. Open point: does EA soon give a
homeless Sim a body again on the same far lot (a remove-and-return loop)? Another agent reads `FakeMetaAutonomy` and
appends the answer to that file.

- Build the item stash and the owner rows as briefed (after section 1 is settled).
- Keep the homeless leave rule held, with its own hold name and log line, until that answer is in. This replaces
  step 4 of section 6. While it is held, no items are stashed for it either.

## 8. Ghost rule: written, called by nobody until the join

Files: `mods/ts3fixes/src/CloudedGhostReturnCore.cs` (rule), `CloudedGhostReturn.cs` (game side), selftest
`tools/selftest/ghostreturn` (20 checks; `--mutants`: 17 of 17 killed). Switch `kCloudedGhostReturn`, off until game proof.

- Leave only when: switch on, a ghost that is not playable, a grave is found, the grave is not the player's, not
  destroyed, not carried, its lot is not clouded, its `MyGhost` is this Sim, the Sim is not `BeAngryGhost` (that is motive
  `0x126b27b`) and has a queue. Everything else holds, each with its own reason.
- A carried grave holds because `ReturnToGrave` puts it down on the lot and destroys it when there is no room [verified,
  EA 1.69 `Urnstone/ReturnToGrave`]. Playable ghosts are not of this type: `ReturnToGrave.Run` makes them unselectable [verified].
- The exit calls `Urnstone.AlarmCallbackReturnToGrave` and then looks for `ReturnToGrave` in the ghost's queue, because the
  callback drops the `AddNext` answer. Log: `ghostreturn: sim= lot= grave= act=return|hold why=`.
- The player's dead: `CqHousehold` names them `record` through the grave and the original household id, also when the ghost
  is in the NPC household; the rule asks the grave again itself, for ghosts in any other household. No grave found = the player's.
  The selftest covers the pure part (`CloudScopeCore.Record` and `Decide`), not `CqRecord`'s reads of the game.

The join must add (shared files, not changed here):

| File | Change |
|---|---|
| `CloudedOtherSimsCore.cs` | `kGhost = 14`, `kTypes = 15`, name `GhostReturnCore.kTypeName` ("ghost") at the end of `sTypes`; `Type(...)` gets a `ghost` argument, tested after `onDuty` and before `genie` |
| `CloudedOtherSims.cs` `OsType` | pass `OsIsGhost(d)` |
| `CloudedOtherSims.cs` `OsAskBody` | `type == kGhost ? OsGhostAsk(s, lot, type)` before the role slot |
| `CloudedOtherSims.cs` `OsLeave` | `a.Type == kGhost ? OsGhostLeave(s, lot)` before the role slot |
| `Instantiator.cs`, `build-fixes.ts` | add `ghost` to `kCloudedOtherSimsHold` |

Game proof still needed: a town ghost on a far unseen lot returns, its grave and `SimDescription` stay, and the same ghost comes out again later.

The ghost files compile against the EA 1.69 assemblies (`TS3_REF_DIR=<main checkout>/game-copy/assemblies-ea169`, no link
needed). The `refs-resolve-check` was skipped (no `game-copy` here); no build is registered.

## 9. Item id probe: BUILT, not run (docs/12392 section 14)

Queue `itemid-saveload-1228-ea169`, repro `itemid-saveload-bp`, package `ts3fixes.package.clouded-held-i-1228-ea169`, native
`follow-up-fold-1224-ea169`. Left out: the ids of all other family inventories. Next: gate, run, then decide the
homeless leave rule. The text below is the plan it was built from.

No existing agent command lists the ids in a family inventory: `LcInventories` (`InventoryCensus.cs`) only counts,
`belong_seed` fills Sims, `place_objects` uses the family inventory only of the active household and only when the lot is full.

1. New file `mods/ts3fixes/src/ItemIdCheck.cs`, `public static string ItemIdCheck(string mode)` in `Fixes`, called with
   `reflect_call {"path":"Ts3Fixes.Fixes.ItemIdCheck","args":["put"]}`. Test only, no switch, no agent build.
   - `put`: first household that is not active, not special, has `LotHome` and a `SharedFamilyInventory`; add with
     `TryToAdd` a goldfish, an emerald, a book and a phone (`BoMake` in `BelongingsHandlers.cs` shows the calls).
     Refuse the active household. Remember household id, type and object id of each item in a static list.
   - `print`: one `DiagLine` per item of that household, then `itemid: load kept=N lost=N new=N`. The static list should
     outlive a world load in one process [inferred]; if it is empty, print `itemid: no list`, so the job fails, not passes.
   - Print also the ids of all other non-active family inventories: they are items the test did not make itself.
2. Repro in `tools/harness/repros.json`. Shape to copy: `cas-accept-save-sv-1128` (`save_game` with a new `name`, then
   `load_save` with `"reload":true` and an `until` on `game_state`); add the `save_in_progress` wait of `start-new-save-reload`.
   Steps: put, print, save as `ItemId1`, load it, print, save as `ItemId2`, load it, print. `mustMatch` on the step
   result wants a result line with kept above 0. Changed ids are a valid answer, so do not fail the job on them.
3. Queue: copy the head, pins and forbid rows of `tools/harness/queues/archive/clouded-lot-visitors-1227.json`: asi and ini
   `follow-up-fold-1224`, agent `ts3agent.package.follow-up-fold-1224`. NOT checked: that this asi holds the string
   "supports EA app 1.69.47 only"; check before use. The `ts3fixes` package is a new EA 1.69 build of this branch, to be registered.
4. `docs/data/gameplay-preconditions.csv` already has a `reflect_call` row (line 139); nothing to add unless the gate asks.
5. The `game-copy` link: `preflight` in `tools/harness/night-plan.ts` makes it (`symlinkSync(..., 'junction')`), and `queue.ts`
   passes a link function to its own preflight. The queue dry run is the first thing to try. Not made yet.
