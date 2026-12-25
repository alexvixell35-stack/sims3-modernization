# 9802. Opening, closing and the money of a resort (2026-12-22)

Status: built from code, NOT RUN in game. Source `mods/ts3fixes/src/ResortOpening.cs`, checks in `ResortOpeningChecks.cs`. A swap is installed, with an
original stub, only when its switch is on at load. No tuning value changes. All code claims are [verified, decompiled] unless marked
otherwise.

| Switch | Default | Counters (would / fixed / errors) | What it does |
|---|---|---|---|
| `resortcloseowner` | on | 85060 / 85061 / 85062 | closing the resort does not send the family that owns it home |
| `resortreopen` | on | 85063 / 85064 / 85065 | a resort that closed because its tower was gone opens again with a new tower, and the owner of a resort without a front desk is told |
| `resortvaluefresh` | on | 85066 / 85067 / 85068 | a tower upgrade counts in the sale price |
| `resortextendprice` | on | 85069 / 85070 / 85071 | "extend stay" shows and checks the price of everyone who checked in together |
| `resortnocapacity` | on | 85072 / 85073 / 85074 | no check-in at an open resort without a tower |
| `resortbuffetserved` | on | 85075 / 85076 / 85077 | the meal call sends guests only to tables with a menu |
| `towerpetals` | on | 85078 / 85079 / 85080 | the petals of WooHoo in the resort tower, and the broken board of the Store basketball hoop, stop when they are over |

85081-85099 are spare.

## resortcloseowner

- Cause: the setter of ResortManager.Closed sends every Sim home who is not staff, also the owner who has just closed it, although EA lets the owner use his closed resort (InteractionDefinitionUtilities.ResortTests).
- When: The player closes the resort to redecorate or to have it for himself: the whole family walks off. With #1150 this also happens at a bankruptcy.
- Fix: while EA's setter runs, Sims of the played household that owns this resort are left out of "send home". Guests, other Sims and an owner of another household go as before.

## resortreopen

- Cause: EA has two marks for "closed": one for a missing tower, which leaving build mode with a tower clears, and one for the owner and the bank. ResortManager.DoUpdate writes the second one for a missing tower. Without a front desk nobody clears either, and nothing is said.
- When: Replace the tower and let one night pass in between: the resort stays closed, and the only message was about the missing tower.
- Fix: the morning check writes EA's mark for the missing tower instead of the owner's mark, after EA's own closing (guests checked out and sent home). EA's desk clears that mark when build mode ends with a tower. The owner hears about the missing tower once per session, not every morning. A resort closed by the player or by the bank stays closed. Without a front desk, leaving build mode shows EA's text about the front desk.

## resortvaluefresh

- Cause: ResortTower.Upgrade raises the value of the tower, but the property keeps the worth of the lot from the purchase or the last visit to build mode, and SellProperty pays that number.
- When: Upgrade the tower twice (5,000 to 25,000 each) and sell from the real estate window: the money for the upgrades is gone. Open and close build mode first, and it is paid.
- Fix: after an upgrade EA's own UpdateCachedCost runs and the property takes the new worth, as leaving build mode does. Only upwards. The lot worth is counted in native code, so the repro logs the worth before and after (`worth_before`, `worth_after`, `sale_price`): **this one needs that look in game**.

## resortextendprice

- Cause: AskToCheckIn.Run multiplies the price by the number of Sims ExtendStay finds in the group; the name of the menu entry and the test for the money use the price of one.
- When: Four Sims, one more day: the menu says 100, 400 are taken. With 150 in the house the test passes, all of it is taken and the stay is extended.
- Fix: the name and the test for the money use the price of the group, counted as ExtendStay counts it, at the desk and from the map. What is paid does not change.

## resortnocapacity

- Cause: ResortManager.GetPricePerRoom divides the costs by the room for guests, which is 0 without a tower. The result as a whole number is about minus two billion.
- When: Only in custom worlds, where a resort can be saved open and without a tower: that price passes every test for the money, and a check-in for one day then sets the funds of the family to 0.
- Fix: the common check-in test says no when no tower has room; the menu shows "check in" greyed out with EA's text that nobody mans the desk.

## resortbuffetserved

- Cause: ResortManager.SendNPCsToFeed gives one household to every table on the lot, also to those with no menu set; that order fails its test at once, so those guests get nothing and stay where they are.
- When: A resort with two tables, one still without a menu: at each of the three calls the household that falls to it is not sent to eat, and the good table may get nobody.
- Fix: guests of a table without a menu stay where they are; if a table with a menu on the same lot got nobody, they go there.

## towerpetals

- Cause: ResortTower.TurnOffWooHooEffect only forgets the effect; the seven other buildings stop and free it. BBallHoop.BackboardVFXEnd has the same shape.
- When: The petals go on over the tower until the game happens to clean up its memory.
- Fix: the effect is stopped and disposed as in CityHall. Same for the hoop.

## Overlap

- simler90's core mod replaces none of these methods (docs/data/mod-method-diff.csv).
- `ResortManager.DoUpdate` and the `Closed` setter are also hooked by #1150 and by the door cache of the main package: the hooks chain. #1150 runs the clean-up after EA closes a resort; for a missing tower this branch does the same itself, so the order of the two does not matter. With #1150 a bankruptcy also sends everybody home; `resortcloseowner` leaves the family out there too.
- `Sim.MakeSimGoHome` has hooks in other branches: they chain, and this one acts only while a resort closes.
- `ResortBuffetTable.PushSimToEat` is also hooked by `mealcallbusy` (#1437): they chain. That one decides which guests may be called, this one which tables count.
- "Extend" for a stay with checkinnobody (#1435) and orderowncopy (#1741): different methods.

## Looked at and left alone

- "Set quality" on the tower in buy mode is free and has no owner test, while "Upgrade" costs money. It looks like a tool for world builders that was left in. Closing it would take something away from players, so it stays; documented only.
- Prices, wages and star rules keep EA's tuned values.
- A resort that was closed for a missing tower in an old save cannot be told from one the player closed: press "Open" once.
- The shifts of a second front desk are saved in a world file but not read back. World builders only.

## Repros

`<switch>-force` (agent step `<switch>_force`, ops setup, trigger, read, undo), queues `force-<switch>-1222`. Expected: off
`verdict: BROKEN`, on `verdict: FIXED`, errors 0.

## Another save in the same session

The note that the owner knows about the missing tower ends when the world is left. Before, the message stayed away in an earlier save loaded afterwards. After a trip it can come once more. Read in the code, not tried in the game.
