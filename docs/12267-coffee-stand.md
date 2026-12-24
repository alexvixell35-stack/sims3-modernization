# 12267. Coffee bar, coffee machine and festival stand (2026-12-23)

Status: built from code, NOT RUN in game. Source `mods/ts3fixes/src/CoffeeStand.cs`, checks in `CoffeeStandChecks.cs`. A hook is installed, with an
original stub, only when its switch is on at load. No tuning value changes. All code claims are [verified, decompiled] unless marked otherwise.

**Our numbers.** None. Prices, weights and limits are EA's.

| Switch | Default | Counters (would / fixed / errors) | What it does |
|---|---|---|---|
| `standemptytype` | on | 115646 / 115647 / 115648 | a Sim's own choice at a food stand draws only kinds of food that are on the menu now |
| `baristacancel` | on | 115649 / 115650 / 115651 | an order at the coffee bar cancelled while it is served is not paid |
| `coffeenorecipe` | on | 115652 / 115653 / 115654 | coffee from the machine always has a recipe, so the cup can get empty |

115643-115645 and 115655-115672 are spare.

## standemptytype

- Cause: `GetAutonomousFoodType` draws a kind of food by weight (festival 5, 2, 2, 5) without a look at the menu. Ice cream is not sold in winter, so with weight 5 of 14 the draw gives a kind with an empty list, and the Sim leaves with nothing.
- Case trace: guests queue at the festival stand in winter and some leave empty-handed.
- Fix: when the drawn kind has nothing on the menu, it is drawn again with EA's weights among the kinds that have. The food truck does it in this order too. A very hungry Sim gets food only, as EA wants. With nothing left to draw EA's result stands.
- Limit: the resort stand uses the same method; its shipped menu has all drawn kinds, so nothing changes there.

## baristacancel

- Cause: `BuyDrinkFromBar.Run` and `BuySnackFromBar.Run` take the money and look for a cancel afterwards. Cancelled in the few seconds of serving means paid, and nothing to drink or eat.
- Sibling: the professional bar pays only when the order goes on. That is followed here.
- Case trace: an order at the barista is clicked away while she serves it; the money is gone.
- Fix: when EA's method ends with "no" after the order was served and the cancel is set, the price is paid back. The snack that was not paid is taken from the hand; EA destroys the cup itself.
- Limit: only Sims the player controls. EA's event for game developers has gone out by then and is not taken back.

## coffeenorecipe

- Cause: `MakeHotBeverage` takes its drink from a field that is filled only when the row is named (pie menu, queue picture). The field has no start value and is not saved. Before the first naming in a session a cup gets no recipe; `IsEmpty` is then never true and the Sim drinks until something else ends it, without the moodlet.
- Case trace: the game is started, a townie makes coffee before the player saw a coffee row.
- Fix: an empty field is filled with this Sim's favourite before EA's code runs, which is what EA does when the row is named.
- Limit: how often it happens in play is not measured. A cup without a recipe that is already in a save is not repaired. Later cups hold the favourite of whoever was named last; that is EA's and stays.

## With simler90's core

| Switch | Works? |
|---|---|
| `baristacancel` | Stands down. His `BuyDrinkFromBar.Run` and `BuySnackFromBar.Run` have no cancel test after the payment, so the Sim drinks or eats on and nothing is lost. His class is told by the `Cleanup` he adds to `BuyDrinkFromBar`; the hooks for the cancel are then not installed and a line is written to the log. |
| `standemptytype`, `coffeenorecipe` | Work. He changes none of these methods. |

tiny-ui-fix changes `BaseFoodStand.ShowBuyFoodDialog`, which is not hooked.

## Overlap with other branches

- #1934 hooks `BuyAndEatFoodStandFood` and `CreateFoodAndPushConsumeOnSim`; #1798 hooks `ResortFoodStand.GetAvailibleFoodGuids`; `FoodFix.cs` filters the menu of the stand. None hooks `GetAutonomousFoodType`. This fix asks the menu as those hooks leave it, so they stack.
- `Batch582cLogic.cs` hooks `AddInteractions` of the two order definitions, another method.

## Looked at and left out

- A drink ordered by a click on the coffee bar is paid. `BuyDrink.Run` makes an order definition with cost 0, but `BuyDrinkFromBar.Run` gives the barista the linked order with the same definition; `InsertInteraction` tests it, `Definition.Test` writes the price into it, and the customer pays that. In a game run a drink shown for 9 took 9. The switch `baristapays` of this branch was taken out again.
- A tray of coffee is never cleared by anybody unasked: EA's tuning of that order has `DisallowAutonomous="True"`, so it is EA's choice.

## Repros

| Repro | What it does |
|---|---|
| `standemptytype-force` | Ice cream is taken off the menu, as in winter, and EA's draw is called 100 times. |
| `baristacancel-force` | The active Sim orders a snack; the cancel is set as soon as he is served. Needs a game without simler90's core mod: with it the setup stops, because his order has no such fault. The test notes each change of the family's funds by itself, so bills or wages in the same minutes do not count. |
| `coffeenorecipe-force` | SIMULATED: EA's order for coffee with no drink named yet is run in one command without a machine, so nobody walks. The drink then goes into a cup as EA does it, and EA is asked if the cup is empty after the last sip (off: never, on: yes). |

The bar repro uses a staffed coffee bar of the town. Where there is none, one is placed at home and a test Sim gets the role without its working hours; that is a test set-up, not play. The waits of 90 and 150 s are estimates.
Expected: off `verdict: BROKEN`, on `verdict: FIXED`, errors 0. A line that starts with `setup:` is no verdict. Money and menu are put back.
