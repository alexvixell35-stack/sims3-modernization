# 12259: who orders gets a meal, and pays what the menu says

**Status:** built 2026-12-23 from code, NOT RUN in game. Source `mods/ts3fixes/src/EatoutMeals.cs`, checks `EatoutMealsChecks.cs`,
repros `ForceEatoutMealsHandlers.cs`. No tuning value changes, no numbers of our own. Counters are would / fixed / errors.

| Switch | Default | Slots | What it does |
|---|---|---|---|
| `bistrochefloop` | on | 115460 / 115461 / 115462 | a guest who cancelled no longer keeps the chef of the store's industrial oven busy |
| `eatoutsidenotable` | on | 115463 / 115464 / 115465 | who finds no free table at the bistro eats standing and pays |
| `reviewgroupmeal` | on | 115466 / 115467 / 115468 | only an ordered review of a journalist counts as one |
| `dinerfreefunds` | on | 115469 / 115470 / 115471 | the price really asked decides whether a Sim can afford a restaurant |
| `bistrolastorder` | off | 115472 / 115473 / 115474 | the chef serves the orders he has taken before he goes home |

115475-115489 are spare.

## The store oven is not on the test machine

`bistrochefloop` and `bistrolastorder` need the industrial oven from the Sims 3 Store. The test machine has the game's store class (it is
part of the game's own code) but no store content, so a restaurant with chef and guests **can't be tested here**. The rule of
`bistrochefloop` has a forced repro with a stand-in model; `bistrolastorder` has none (exempt in `fix-repro-check.ts`).

## bistrochefloop

- Cause: `IndustrialOven.CollectOrders.Run` marks every undecided menu of a table with the chef and sets off. If the guest he walks to has
  cancelled meanwhile, it returns without `ClearAllTableMenusAsChefEnRoute`; the failed route right above it does clear. The other guest
  stays "deciding" with the chef's mark. `PeopleWaitingForFood` asks only for the mark, so the chef "serves" him.
  `DeliverFoodToMenuTable` gives food only to a menu that waits for food: nothing happens, the mark stays, and `PostureIdle` tries serving
  before asking for orders.
- Player sees: the chef carries a tray to the same table again and again, that guest gets nothing, other tables are not asked.
- Fix: when `PeopleWaitingForFood` comes back with a guest who is still deciding, the chef's marks on such menus go and EA's method is asked
  again. EA calls it only from the idle order and from serving, never while the chef walks to take orders, so such a mark is always a
  left-over. The next idle round then asks that guest for his order. A restaurant that is already stuck gets free the same way.

## eatoutsidenotable

- Cause: `EatOutside.SitAndEatAtTables` leaves at once when no table is empty, and stops when the tables run out. A table counts as taken as
  soon as one guest sits at it. The Sim himself is the last of the party, so he is the first to miss out.
- Player sees: he comes out of the bistro with a plate; no seat, no bill. He may still eat later on his own.
- Fix: after EA's `Run`, whoever of the party still holds a plate and has no order for it gets EA's own orders for a seated guest without
  the seat (`EatHeldFood`, `FinishEatingOutside`) and EA's bill (`ChargeForMeal`). `EatHeldFood` has a branch for a Sim who does not sit: he
  steps aside and eats standing. The events of a restaurant meal are sent for those who eat, and "with others" only if somebody else eats too.

## reviewgroupmeal

- Cause: `RestaurantInteraction.RouteNearEntranceAndIntoBuilding` turns "with others" without picked Sims into a review for every Sim in the
  Journalism career. In a date or group nobody is ever picked, the company comes from the situation. `EatHere.InRabbitHole` then books a
  review and skips the bill, the companion's moodlet and the friendship.
- Fix: before the meal, a review that was not ordered becomes a meal with others, or a meal alone when nobody came along. The menu entry
  "Review" works as before.
- To know: EA's line also turns "with others" without any company into a review. With this switch that is a paid meal too.

## dinerfreefunds

- Cause: the orders for a meal and for drinks inside pass the full price to `Restaurant.CanEatHere`; menu text and bill use
  `GetCostForSim` (0 for Discount Diner and owners, less for some chefs). The order for a meal outside passes the reduced price.
- Fix: a Sim turned away for the full price is let in when he has what the menu says; for a date or group that is EA's group price. It never
  turns anybody away whom EA lets in. The price of a meal outside is not reduced a second time.
- Side effect: drinks inside had the same fault and are covered too.

## bistrolastorder (off)

- Case: shortly before closing time the chef takes an order. `PostureIdle.Run` sends him home as soon as the hours are over, and
  `WaitForFoodLoop` cancels every guest who waits: no food, no bill, no message.
- Why off: EA closes on the minute; whether that is meant for open orders too is not clear from the code.
- With the switch: after closing time he serves guests whose order he has taken, takes no new orders, and goes home. Not when there is a
  fire, he was fired, or the oven is gone.
- Limit: a menu he could not reach is not tried again; he goes home then, even if another table still waits. So he can't be kept there.
- Guests who have not ordered by then are cancelled when he leaves, as in EA's game.

## Other work on the same code

- `eatoutsideevents` (#1804) replaces `EatOutside.SitAndEatAtTables`. `eatoutsidenotable` hooks `EatOutside.Run` around it and works with EA's
  body and with that one; the order of merging does not matter.
- `eatoutsidecount` (docs/569, off) hooks the follower counters of the same class, `ovenmenunull` (docs/587) the oven's food choice. No overlap.
- docs/data/mod-method-diff.csv lists none of the hooked methods, so simler90's core mod does not replace them as far as that list shows.

## Repros

`<switch>-force`, queues `force-<switch>-1223`.

- `bistrochefloop-force`: a menu in the state of the case; EA's method is asked. Objects of EA's classes with another model.
- `eatoutsidenotable-force`: simulated in one command. An NPC holds a plate, one chair per table of a real bistro counts as taken. EA's
  `SitAndEatAtTables` is called, then `EatoutStand`, the step the fix does after EA's `Run`. Orders and bill are read, then all is taken back.
- `reviewgroupmeal-force`: the state EA's way in leaves, then EA's `InRabbitHole` with a cancelled order. Bill, moodlet and friendship of a
  full dinner are not covered.
- `dinerfreefunds-force`: an NPC with Discount Diner and no money; EA's test is called and everything put back.

First game run (2026-12-23): `dinerfreefunds` proven. No verdict for the others, all faults of the test: the stand-in menu was asked for in
the tick it was made; a left-over exit reason let the cancelled review count as eaten, and EA then asked a Sim without that job for his reviews;
and `eatoutsidenotable` wanted "did not eat". The Sim had no seat and paid nothing, but his hunger rose during the four minutes of the test.
So the lasting loss is the bill, not always the meal.

Third look (2026-12-24): with the switch off the case was reached in both runs through EA's whole order (would 1 in r22-new5m and r41-big01).
r22-new5m showed no bill; r41-big01 showed less money four minutes later. EA's code has no bill on this way (`return false` before
`SitAndEatAtTable`, the only caller of `ChargeForMeal`), and household money can change for other reasons in that time. The test now reads the bill
in the same command. This form has not run in game yet.
