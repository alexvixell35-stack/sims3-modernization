# 12750. Oil puddles, the resort buffet and the gnome's night (2027-01-02)

Status: proven in game 2027-01-02 (forced run multi-20a, multi-21b). Source `mods/ts3fixes/src/PuddleBuffet.cs`, check `PuddleBuffetChecks.cs`, one line each in `EaSpread.cs` and `CloudedDayReplay.cs`. No tuning file changes, nothing new in a save. Three bugs of the game. Mutation run: skipped.

| Switch | Default | Counters |
|---|---|---|
| `oilpuddle` | on | 124830-124833: looks at a puddle that was not taken for dirt (off) / that was (on) / errors / puddles faded out by the nightly cleaning |
| `vegbuffet` | on | 124840-124842: plates a vegetarian drew from a table with and without meat (off) / drawn among the meat-free dishes (on) / errors |
| `gnomenight` | on | 124850-124853: times a busy gnome was put off the game's way (off) / the fixed way (on) / errors / alarms brought back to the night |

## What happens

**Oil puddles.** A Plumbot with the Fear of Humans chip leaves an oil puddle when it trembles (`Sim.Tremble.SpawnOilPuddle`), up to once an hour near humans. `ServoBotOilPuddle` has an order to mop it and nothing else: no alarm, and no branch of `Lot.DoesObjectNeedCleaning` says yes for it. So the nightly cleaning leaves it, on every lot, and a maid who has nothing else to do goes home with the puddle on the floor. Often she mops it anyway, because its order is offered to maids.

**The buffet.** At a resort buffet the Sim gets a dish by chance (`ResortBuffetTable.DineHere.Run`), and another by chance for each further plate (`ConsumeMoreFood`). Neither asks for the trait Vegetarian, and the dish is not named in the menu. Of the shipped lunch 3 of 5 recipes have meat, of the dinner 4 of 6. With the shipped tuning a vegetarian who eats meat always gets Disgusted and Nauseous. The game's party buffet does ask (`BuffetTable`).

**The gnome.** A magic gnome has a daily alarm between 21:00 and 4:00. In an inventory it counts as busy, and `MagicGnomeBase.RescheduleTrickery` is to ask again 15 minutes later. By then the alarm has already been set for the next day, and the 15 minutes are added to that. So each night in a pocket moves it 15 minutes later for good, 5 hours after 20 nights. The test for "the night is over" compares the hour of the day with 28 and is never true.

## The fix

- `oilpuddle`: the puddle counts as dirt, after the game's own tests (rooms of the home, in use, blocked, junkyard). The nightly cleaning fades it out, also when `easpreadlots` does that cleaning in steps, and when `cloudedborn` (off by default) makes up for a night that a lot missed while it was not loaded. At the home of the played family the nightly cleaning leaves it, as it does with all dirt there.
- `vegbuffet`: a vegetarian draws among the dishes that have food left and no meat, for the first and every further plate, also as a guest of somebody else's order. Everybody else draws as before. If the table has no such dish (sushi, dim sum), the game's own draw stays. For a further plate the tables of the room come first, and the rest of the lot when none there has food.
- `gnomenight`: while the gnome is carried, its alarm stays. A gnome on a lot that is in use is asked again 15 minutes later in the same night, and when the night is over its next night is planned. When the alarm stands at another hour than the one the game has noted for it, it goes back to that hour. This also brings back gnomes of older saves, the next time their alarm rings. Angry gnomes are as before.

`buffetemptypick` (docs/587) has a hook on `ConsumeMoreFood` too. Where that fix makes the draw itself, because one table is empty, `vegbuffet` must be asked first, so `ApplyVegBuffet` stands after `ApplyBuffetEmptyPick`. The same goes for another fix on `DineHere.Run` that handles an empty table.

Not covered: a vegetarian at a table with meat only still eats meat.

## Test

`oilpuddle-force`, `vegbuffet-force` and `gnomenight-force`, Sunset Valley, with test Sims, puddles, a buffet table and gnomes that are taken away again.

- `oilpuddle`: four puddles, made without the Plumbot. One lies in the yard at home: is it dirt, is it in the list for a maid, and does the game build an order to mop it? The nightly cleaning is run on two quiet community lots, once the game's way and once in the steps of `easpreadlots`. A puddle in use and the one at home must stay. The `cloudedborn` case is not tested.
- `vegbuffet`: 40 first plates for a vegetarian, 40 for another Sim, 40 as a guest and 40 further plates, each read from the order and taken out again. An empty second table stands beside the first, so that `buffetemptypick` has its say. Then 5 from a table with sushi only. Nobody walks or eats.
- `gnomenight`: for one step the clock is put to 23:00 and to the end of the night, then back. The gnome's own alarm function is called, and the hour of its alarm is read.

## Result (2027-01-02, run multi-20a and multi-21b)

Sunset Valley, simler90's core installed, in one game together with other pull requests. No errors counted.

| Switch | Off | On |
|---|---|---|
| `oilpuddle` | An oil puddle is no dirt for a maid, and the nightly cleaning leaves it on community lots | It is dirt for a maid, and the nightly cleaning removes it on two community lots. One in use stays, and the one at home waits for somebody to mop it |
| `vegbuffet` | A vegetarian gets meat on the first plate, as a guest and on further plates | No meat in 40 draws of each. Another Sim gets both kinds, and a table with only fish serves as before |
| `gnomenight` | 20 nights in a pocket move a gnome's alarm by 5 hours, and a gnome that comes by day goes on doing so | Not moved, and back to the night. Angry gnomes as before |

Forced: the game's own steps with made puddles, a made buffet beside an empty one, and two made gnomes. Not shown: a maid who mops, a whole meal at a resort.
