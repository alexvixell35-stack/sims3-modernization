# 12340: cooking and laundry: wet clothes at the laundromat, Born To Cook on the cutting board, food left on the stove

**Status:** built 2026-12-23 from code, forced repros written, NOT RUN in game. Source `mods/ts3fixes/src/CookLaundry.cs`
(`CookLaundryCheck run`, `result`). No tuning file changes. Counters are would (switch off) / fixed (switch on) / errors.
All hooks are always installed (`Fixes.Apply`) and read the switch per call.

## `wetpileowner` (default ON: EA bug fix; 117631-117633)

- **Player sees:** at a public laundromat a Sim takes his wet clothes out of the washer and drops them on the way to the dryer (order cancelled, no way, last dryer taken). Nobody can dry the heap on the floor, not even he.
- **Cause:** `WashingMachine.DryClothesBase.Run` clears the washer's owner and does not hand it to the pile. On a community lot `ClothingPileWet` lets only its owner go on. The sibling "toss clothes on the floor" does set the owner.
- **Fix:** when that order empties a washer on a community lot, the pile belongs to the Sim who carries it, as the dryer does when he fills it. EA lets a player's Sim take out the wash of his family; with the washer's owner on the pile he could not go on himself after a drop.
- **Downside:** when he took out somebody else's wash (family only), that other one can't go on, only he.
- **How long a heap lies:** the wet pile has no timer of its own. It goes with EA's magical clean-up of the lot (`Lot.MagicallyCleanUp`: maid, genie, wand, travel, and `LotManager.CleanUpLotsAndInventories`); when that last one runs was not followed.
- **Heaps already lying there** stay as they are: their owner is 0 and nothing else on them says whose they are.

## `borntocookboard` (default ON: EA bug fix; 117634-117636)

- **Player sees:** the reward trait Born To Cook gives nothing for dishes finished on the cutting board: sushi, veggie rolls, cheese plate, peanut butter and jelly (the recipes whose shipped data supports the process "Just Cutting Board").
- **Cause:** `CuttingBoard_Prepare.Process_Done` does not set the mark that stove, grill, bowl and microwave set.
- **Fix:** the mark is set before EA makes the finished dish; EA counts the points (15 in the shipped tuning) right after that.
- **No double bonus:** this step runs only when the dish is done on the board. A dish that goes on to a stove or bowl takes another path, and the mark is yes or no, not a sum.

## `stovetakeoff` (default ON: EA bug fix; 117637-117639)

- **Player sees:** a good cook leaves food done or burnt on the stove or in the oven. The others lack the skill for the recipe, get no entry for it, and can't cook on that stove either.
- **Cause:** `CookingProcess.InteractionTest` asks for the recipe's skill also when nothing is left to cook. The microwave has no such test.
- **Fix:** pot, pan and baking dish can be taken off once the food is done or burnt. Unfinished food keeps EA's test. The grill is not changed.
- **Who may:** teens and older, only by the player's order, never of their own accord. Not while the stove is in use or the cook has an order on this very food.
- **Credit stays with the cook:** name on the dish, quality, the marks for Born To Cook and Natural Cook, skill gain, recipe count, EA's event "cooked a meal", the topic "Thank For Cooking" and the roll for burning.
- **Cook not in the world** (moved away, dead): the quality is EA's sum with his skill and traits; no roll for burning, no skill gain, no event. The bonus of better equipment is missing then.
- **Who the cook is:** EA notes the cook only when the dish is made; until then the field in the pot is empty. The fix notes him in the same field when the food goes into the pot, pan or dish (`CookingProcess.MoveToNextStep`). When a second good cook goes on with unfinished food and leaves it too, the first one keeps the credit.
- **Unknown cook** (food that was on the stove before the fix, or cooked with the switch off): it can be taken off as well; nobody's name is on the dish, the quality is EA's sum without skill, and nobody gets a skill gain.
- **Left out for the Sim who takes it off:** the dish does not go into his pocket, and "make many" does not send him to cook a recipe he can't.
- **Downsides:** the counters go up each time the menu is opened. A perfectionist cook may show EA's reaction wherever he is. A hungry Sim who takes off a single serving eats it, as in EA's code. The Sim who takes it off starts the cooking skill, as at the microwave.

## Forced repros

Queue `tools/harness/queues/cooklaundry-1223.json`, save Baseline-BP-Spring, never save afterwards. Agent commands in `ForceCookLaundryHandlers.cs`
(`<switch>_force`, op start, step, read, undo), room from `FreeSpot.cs`. Each runs off (`verdict: BROKEN`), then on (`verdict: FIXED`). A line with "setup:" is no verdict.

| Repro | Case | Controls (no counter may move) |
|---|---|---|
| `wetpileowner-force` | EA's order "dry clothes" at a new washer on a public lot; the test marks the dryer as taken, so the order puts the pile on the floor; then he is asked to go on, and with the switch on he dries it. His own wash, then a relative's when he has one | another Sim tosses the clothes on the floor: EA notes the owner. In the case itself a stranger is refused in both arms |
| `borntocookboard-force` | EA's order at a cutting board with nothing left to cut (cheese plate), Sim with the trait: mark and food points of the dish | the same Sim before he has the trait |
| `stovetakeoff-force` | done food in a pot on a new stove, recipe of skill 3 or more, a Sim without the skill: known cook, then unknown cook; name on the dish and recipe counts of both | food still cooking; a Sim's own idea; his own dish; switch on: the cook has an order on the pot |

- **Not shown:** pan, baking dish and oven, burnt food, a cook who is away or dead, a whole meal cooked from the fridge on, the clothesline, a real laundromat, save and load.
- **Set by the test:** the state of washer and dryer, the pot on the stove, the board with its steps done, the cook's skill, hidden traits (Born To Cook; Natural Cook for the cook, so that EA rolls no burning). `wetpileowner-force` needs Ambitions (washer and dryer).
