# 12652. Menu entries that are gone after loading, and Bonehilda who never starts (2026-12-31)

Status: proven in game 2026-12-31 (forced run solo-2357c, solo-2357e, tl-load3). Sources `mods/ts3fixes/src/LoadMenus.cs`, `BonehildaSpawn.cs`, checks in `LoadMenusChecks.cs`. No tuning file changes, nothing new in a save, no game method is swapped: both run once after a world is loaded.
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
- `SimDescription.CreatedByService` and `PerformerSituation.Broadcaster` are not marked as unsaved. The first came back in a real save and load. For the second, the running show, this is not proven; if it does not come back, Watch stays lost.

## Test

The checks bring a service Sim into the game's own situation, take the entries out as a load does and run the step that follows a load. What a real load loses is shown by the separate save and load run below.
- `loadmenus-force`: pizza, Bonehilda, street performer and show, then a house call.
- `bonehildaspawn-force`: Bonehilda in the first step with her alarm removed.

## Result (2026-12-31, runs solo-2357c, solo-2357e, tl-load3)

Sunset Valley, simler90's core installed.

| Switch | Case | Off | On |
|---|---|---|---|
| `loadmenus` | Receive Pizza; Bonehilda's Chat, Dismiss and Chill Out; street performer; Watch at a show | All gone | All back, each once |
| `loadmenus` | Follow Up Exam at a house call, patient and doctor | Both gone | Both back |
| `loadmenus` | Pizza handed over; a family Sim; no show yet; patient already examined | Nothing is added | Nothing is added |
| `bonehildaspawn` | Bonehilda in her first minutes, her alarm gone | Doesn't work, does nothing by herself, no Dismiss | Works, acts by herself, has Dismiss |

**Real save and load** (run tl-load3, switches on): saved while a pizza delivery, a working Bonehilda, one in her first minutes and a street performer were there. After the load the first step gave back 5 of 5 menu entries, and the second Bonehilda went to work. No errors.

The house call and Watch at a show were tested only in the forced run, not in the real save. Not seen in a natural run.
