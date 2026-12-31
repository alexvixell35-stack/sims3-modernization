# 12652. Menu entries that are gone after loading, and Bonehilda who never starts (2026-12-31)

Status: built from code, NOT RUN in game. Sources `mods/ts3fixes/src/LoadMenus.cs`, `BonehildaSpawn.cs`, checks in `LoadMenusChecks.cs`. No tuning file changes, nothing new in a save, no game method is swapped: both run once after a world is loaded.
Code claims are read in the decompiled scripts. Mutation run: skipped (small fixes).

| Switch | Default | Counters (would / fixed / errors) |
|---|---|---|
| `loadmenus` | on | 121280 / 121281 / 121282, counts single entries |
| `bonehildaspawn` | on | 121290 / 121291 / 121292 |

## `loadmenus`

`GameObject.mInteractions` is `[Persistable(false)]`. After a load `OnStartup` and `Sim.AddInteractions` fill the menu again, but an entry that was added later, while the game ran, is gone unless its own load code adds it. All places that add an entry at run time were read. Most have such code: a burning, frozen or dried-out Sim, a broken SimBot, the lifeguard, daycare children, ghosts to banish, role Sims. These have none, and what they belong to is saved and goes on:

| Entry | On | Condition for adding it again |
|---|---|---|
| Receive Pizza | the deliverer | `PizzaDeliverySituation.Waiting`, not handed over yet |
| Chat, Dismiss, Chill Out | Bonehilda | `BonehildaSituation.Working` |
| Watch | a performer | a show is running (the broadcaster exists) |
| starting a show by himself (never in the menu) | a street performer | made by a performer service and still in the service household |
| Give Follow Up Exam | patient and doctor | a house call whose task is still open |

An entry that is there already (compared by type) is not added twice.

Lost too, but left alone: the reaper's chess offer lasts seconds inside a running action; the entries of the reaper on a dying Sim are not needed, he gets his order from the situation; short "watch" and "shoo" entries of a running action.

## `bonehildaspawn`

She comes out of her coffin with her autonomy off, and an alarm of three minutes (`BonehildaSituation.Spawn`, `AlarmType.NeverPersisted`) lets her begin. The alarm is not in a save, the step and the switched-off autonomy are. After loading she stands beside the coffin, has no Dismiss of her own, and no other Bonehilda comes. Dismissing her at the coffin and awakening her again helps.
Fix: after a load, when that step has no alarm left, she is made visible and goes on to the game's next step.

## Not covered

- A save made while the pizza is being handed over. It may leave the deliverer waiting for ever (`TimeToLeave` renews its alarm once `DeliveredPizza` is set). Not followed.
- `SimDescription.CreatedByService` and `PerformerSituation.Broadcaster` are not marked as unsaved, but that they come back from a save is not proven. If not, those two entries stay lost.

## Test

The checks bring a service Sim into the game's own situation, take the entries out as a load does and run the step that follows a load. They do not prove what a real load loses; that needs a save and load test.
- `loadmenus-force`: pizza, Bonehilda, street performer and show, then a house call.
- `bonehildaspawn-force`: Bonehilda in the first step with her alarm removed.
