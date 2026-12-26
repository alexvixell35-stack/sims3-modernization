# 2083: an object's error no longer jams the hand tool and the inventories

Switch `handtoolguard` (`kHandToolGuard`, default on). Files `HandToolGuard.cs`, `HandToolGuardChecks.cs`.

## Report

A player puts a canopic jar out of the family inventory on a shelf. The jar stands on the shelf and stays in the family inventory, greyed out. From then on nothing happens on a click on items in a Sim's inventory. It happens each time with that jar, the fifth of the set in the room.

## Cause

**The jam [verified, decompiled].** `World.OnHandToolEditCallback` and its siblings are listener chains. `LotManager`'s listener comes first and runs the held object's own code (about 320 overrides of `GameObject.OnHandTool*`). `SceneMgrWindow.HandToolEditHandler` comes later: it takes the object off `mDraggedObjectGuids` and ends the Buy mode drag. When the object's code throws, the later listeners do not run:

- the drag never ends, so `BuyController.OnGridDragEnd` does not take the item out of the inventory;
- `InventoryPanel` ignores clicks while `DraggedObjectsCount` is not 0.

**The relic [verified, decompiled].** When a whole relic set stands in a room, `CollectableRelic.OnHandToolPlacement` starts a broadcaster through `StopBroadcasterInRoom(lot, room)`. That loop reads `BroadcastingObject.LotCurrent` of every entry of `sCollectionReactionBroadcasters`, a `[PersistableStatic]` list. `ReactionBroadcaster.Dispose` sets that object to null, and `Lot.Dispose` disposes all broadcasters of the lot without touching the relic list, so an entry can stay behind dead. `HasBroadcasterInRoom` checks for that, `StopBroadcasterInRoom` does not.

How the reporter's list got its dead entry is not known.

The set need not be one of the held relic: `StartBroadcasterIfNecessary` looks for any whole set in the room. A second recording of the same player shows it with a Fu Dog in a room with a set of vases on the shelves.

**The grey stack [verified, decompiled].** `InventoryPanel` marks a dragged stack "in use" (`InventoryStack.InUse`: grey, not clickable) and takes the number of held objects off the shown count; the end of the drag undoes both. After a cut-off drag the stack stays grey, and because the UI still holds the earlier objects the count goes down to -1. `InventoryStack` is persistable, so the mark is saved and the stack is grey in every later session.

## Fix

- `CollectableRelic.StopBroadcasterInRoom`: dead entries leave the list first, then EA's loop.
- The 12 `LotManager.OnHandTool*` listeners: an exception of the object's code ends there and is written to the log with the object's class (the first 20). `ResetException` passes.
- Two more places have the same cut-off and the same guard: `ItemComponent.TriggerOnAddToInventoryEvent` / `TriggerOnRemoveFromInventoryEvent` (about 90 items run own code there; a throw kept `Inventory` from telling its windows, and Buy mode from hooking its update listener up again) and `LiveDragHelperModel.HandToolDropOnObject` (something dropped on an object).

- After a world load no drag is running, and only a drag marks a whole stack: the mark is taken off every stack in the inventories of all Sims and families. Chests and other objects with an inventory are not searched.

Counters: 2175 exceptions stopped, 2176 dead relic entries dropped.

## Test

Repro `handtoolguard-check` (`HandToolGuardCheck`): a set of jars around the selected Sim, the last one through the game's own listener chain while the UI holds it.

In game (Icopolis, five canopic jars in one room, the last one through the game's own listener chain while the UI holds it):

| case | switch off | switch on |
|---|---|---|
| relic list clean | placed | placed |
| a dead entry in the relic list | `NullReferenceException` in `CollectableRelic.StopBroadcasterInRoom`, the UI still holds the jar | no exception, jar placed, 1 dead entry dropped |
| a jar whose own code throws leaves the family inventory | still in the inventory, its window is not told | out, window told |
| a stack with the mark of a cut-off drag, after the pass of a world load | grey | free |

Not tested: the reporter's own save, a drag with the mouse, dropping something on an object that throws.
