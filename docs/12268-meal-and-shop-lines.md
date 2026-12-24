# 12268: the eighth Sim called to a platter of eight gets into the line, and a shop serves its customers in the order they came

**Status:** built 2026-12-23 from code, NOT RUN in game. Source `mods/ts3fixes/src/MealLine.cs`, checks `MealLineChecks.cs`,
repros `ForceMealLineHandlers.cs`. No tuning value changes, no numbers of our own. Counters are would / fixed / errors.

| Switch | Default | Slots | What it does |
|---|---|---|---|
| `mealeighth` | on | 115673 / 115674 / 115675 | a platter's line holds as many Sims as it had servings |
| `buyorder` | on | 115676 / 115677 / 115678 | a new sale goes behind the sales that wait already |

115679-115702 are spare.

## mealeighth

- Cause: the constructor of `ServingContainerGroup` makes its line with `NumInitialServings - 1` places. The Sim who takes his plate stays in
  the line until his order ends, so he counts too. Eight servings, eight Sims, seven places.
- `SimQueue.WaitForTurn` refuses a Sim whose place is not below that length: he shakes his head and his order ends. There is no second try.
- When: eight Sims reach the platter before the first has left it. A full household, a feast, a party. Not every time: somebody who
  arrives after the first has left finds a place.
- Fix: when a Sim asks for a platter's line and it is full at EA's length, the length is set to the number of servings the platter had.
  The number comes from the tuning EA's `NumInitialServings` returns (a cake's own slices). Until 2026-12-24 it was asked through a delegate bound to that
  getter; in game (r41-big01) our step threw at every question and changed nothing, probably there: Sims were then refused as in EA's game.
- **Where the number comes from:** EA's own serving count (`NumInitialServings`), without the "minus one". Shipped: 8 for a group meal,
  8 for a birthday cake, 12 for a wedding cake. A pizza box counts as a group meal.
- Only platters, pizzas and cakes. Other objects have a tuned line length (mostly 3); a full line there is EA's rule and stays.
- The waiting time stays EA's: 20 sim-minutes (shipped). In the runs for #1083, eight Sims at a platter on the ground waited up to 15.1
  sim-minutes, on a counter up to 20.8 with one time-out. So the eighth can still give up at a slow platter. On a counter more
  Sims went without a plate than the line explains; that is not this fault.
- A ninth Sim is refused as before.

**Saves:** the length is a saved field of the line. A platter that was full once keeps the higher value, also without the mod. It is gone with the
platter. Platters in old saves are covered, because the length is looked at when somebody asks.
- With `servingshare` (docs/686, on by default) Sims take their plates together and skip the line, so this fault shows only where that switch is switched off or does not apply.

## buyorder

- Cause: `ShoppingRegister.BuyWithRegister.Run` puts the seller's half of the sale into the seller's queue with `AddNext`. That is the
  place right behind the running action, in front of all sales that wait.
- Order in EA: 1 is served, 2 comes, 3 comes, then 3 is served before 2. A customer gives up after 30 sim-minutes (shipped
  `kNumMinToWaitOnPreSync`), so with enough people behind him he leaves with nothing.
- Fix: right after EA has added the sale, it is moved behind the last sale that waits. Nothing else in the seller's queue changes its order.
  Sales whose customer has gone don't count.
- **"Came first" means: gave his order first on that lot**, the moment EA adds the sale. Somebody who has a longer way to the counter keeps his turn,
  and the seller waits for him, as in EA's code.
- **The player's order** is never put behind somebody who came later. It is put behind customers who came earlier. In EA's code it went
  in front of them, so an order at a busy counter can take longer than before.
- Which shops: every register that uses EA's own way to the counter: general, book, comic, food, consignment, elixir and bot shops, and
  taking back consigned goods.

### Food stands are left out

At `ConcessionsStand` and `ResortFoodStand` the customer walks to one routing slot. When a Sim stands there, the walk ends like this
(`SimRoutingComponent.DoRoute`): the Sim on the spot is asked to step aside; a Sim in the middle of a purchase doesn't; the route is planned
again with standing Sims as obstacles; one slot leaves no other place; the walk fails, and with it the order. A second customer doesn't wait
there, so there is no line to put in order. The stands have their own `RouteCustomerToRegister`, so the hook never sees them.

At the other registers the goal is an area: 0.7 to 1.5 m from the register, a cone of 0.52 (shipped values). A second Sim can find a place in it.
How many fit was not measured. The wrong order also needs no crowd at the counter: a third customer who is still walking already has his
sale in front of the second one.

## Not built: `antsaway`

The lead said that ants can turn up on a picnic basket that is packed away. `picnicants` (docs/591, on by default) already does this: it removes the ant
alarm when the basket is packed up and disposes the effect. No second switch.

## Overlap

- `servingshare` (docs/686 §14, on by default): a sharing Sim is let past the line before this code is reached, so with both on nothing happens twice.
  `servingshareretry` (#1083) deals with sharing Sims whose walk failed.
- The line step is called from `FglBegin` (`FridgeBusy.cs`), which main's hook of `SimQueue.WaitForTurn` runs right before EA's wait. That hook
  body itself is not changed, because a Sim in a save may be asleep in it. #1879 hooks the same method around it, for other objects.
- `docs/data/mod-method-diff.csv` has no row for `SimQueue`, `InteractionQueue` or `BuyWithRegister`: simler90's core leaves them as EA made them.

## Test

Repros `mealeighth-force` and `buyorder-force`, queues `force-<switch>-1223`; off `verdict: BROKEN`, on `verdict: FIXED`, errors 0.

- `mealeighth-force` is SIMULATED: in one command it makes a finished meal out of the world, writes six, then seven, then eight Sims into its line, and
  one NPC asks EA's `WaitForTurn` for a place each time, with "never wait". Refused at the door leaves `ObjectInUse`; a place in the line that he may not
  wait in leaves `TimedOut` too. The seventh gets in and the ninth doesn't in both arms; the eighth is refused with the switch off and gets in with it on.
  `servingshare` is off for that command and then back as it was. Nobody walks or eats. EA's own order asks with "ahead of lower priorities", which is
  not shown. Still to do by hand: Call to Meal with a full household and `servingshare` off.
- `buyorder-force` is SIMULATED: in one command it puts the sales of three NPCs into the queue of a fourth the way EA's `Run` does (`AddNext`, then
  `RouteCustomerToRegister`, where the fix sits). The four have empty queues of the test's own for that moment; no register, no walk, no sale. The verdict
  is the order of the waiting sales (off 3,2, on 2,3). Still to do by hand: a real shop.
