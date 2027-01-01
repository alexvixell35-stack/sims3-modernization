# 12678. Things that vanish in the hand (2027-01-01)

Status: proven in game 2027-01-01 (forced run solo-2392a, solo-2392b, solo-2392c). Sources `mods/ts3fixes/src/HandKeep.cs` and `HandKeepChecks.cs`. No tuning file changes, nothing new in a save.
Six bugs of the game. Mutation run: skipped.

| Switch | Default | Counters |
|---|---|---|
| `paperread` | on | 122020-122023: newspapers lost (off) / kept (on) / errors / taken away after a reading that was broken off |
| `saleeat` | on | 122030-122033: pastries lost (off) / kept (on) / errors / taken away uneaten |
| `jailpockets` | on | 122040-122042: things lost (off) / given back (on) / errors |
| `rawpick` | on | 122050-122053: things lost (off) / kept (on) / errors / samples put back or remains taken away |
| `sculptworth` | on | 122060-122062: too cheap sculptures taken (off) / refused (on) / errors |
| `springbubbles` | on | 122070-122072: springs left still (off) / set going (on) / errors |

## The cause of the first four

`Inventory.TryToAdd` destroys most things that go to a Sim who is not played, and still answers that they were added. That keeps the pockets of townspeople empty. But some actions give a Sim a thing this way and then use it:

- **paperread**: `Sim.ReadSomethingInInventory` makes a newspaper for a townsperson in a park or salon, for a shopper, and for a suspect who is being watched. Nine times out of ten it is the newspaper and not a book. It is destroyed as it is made and the action ends in nothing.
- **saleeat**: `BakeSaleTable.PurchaseBakedGood`. Only Sims who are not played buy here, so every customer pays, and the pastry is gone before the order to eat it. In front of a house there is a second obstacle: a passer-by may buy there uninvited, but may not eat there on his own (`AllowNonGreetedSimsIfObjectOutside` in the tuning of `Eat` and `EatHeldFood`), so he puts the pastry down. The first test run showed it. He now gets the eating as an order, which the game allows outside. Vampires and robots keep their own rule.
- **jailpockets**: `PoliceStation.GoToJail` takes everything out of a Sim's pockets and gives it back at the end. If he is no longer played by then, all of it is destroyed.
- **rawpick**: raw food (werewolves), candy bar, candy and honey lying about, and the sample for an experiment at the science station. A visitor who picks one up goes on with nothing in the hand, and your sample is gone.

## The fix

One hook, on the private `Inventory.TryToAdd(IGameObject, bool)`. It only looks when a thing for a Sim who is not played is about to be destroyed. If that Sim is in one of the actions above and it is the thing of that action, it is added as by the game's own `TryToAddTemporary`. Everything else is destroyed as before.

What was kept must go again. Most of the time the game does it: the end of a reading gives the paper to the pocket the ordinary way, which destroys it, and food is eaten. For actions that are broken off, a look once a minute, only while such a thing is in use, finds things that no action of the Sim uses any more:

- a newspaper is taken away, from the pocket, the hand or the floor. A Sim with a paper in the hand gets ten minutes, as the game puts it away itself before his next action. Also after a save and load in the middle of a reading;
- a pastry still in the pocket is taken away. This is also what happens when the customer cannot eat it, such as a vampire;
- a sample or food from the house of a household goes back to where it was, else to free floor near there, else into the family inventory. So a visitor does not carry your apple home after the experiment, and a roommate you do not play does not keep it either. This also holds when he is reset while the sample is on the station. Only what was taken from a place without a household is destroyed.

If the Sim has become one you play, what he has stays his. Things from jail stay with him too: they were his before.

**With PR 2007 (`VenueOrders.cs`)**: it hooks `PurchaseBakedGood` to call off a sale that the buyer cannot pay. `saleeat` does not hook that method. When the sale is called off, nothing is given and there is nothing to keep; when it goes on, the pastry is kept. So the order in which the two are installed makes no difference. PR 2388 (`bakereason`) is about the text for a sale that did not happen.

`StackGuard.cs` (open PR) hooks `AddInternal`, the step after this one. They do not touch each other.

## The other two

- **sculptworth**: the request "Valuable Sculpture" (Ambitions) asks for a sculpture worth 3000. Its data is `Any,Any,3000`; the test reads material, kind, quality, worth, so the number is taken for a quality it does not know, and any sculpture will do. Now a number in the place of the quality is the least worth. The test is hooked, not the data, so a request already running in a save is right too.
- **springbubbles** (Island Paradise): the spring bubbles every few hours by an alarm. The number of the alarm is saved, the alarm is not. After a load the spring believes it still has one and never bubbles again. Now the number is forgotten first, and a cloud of bubbles saved in the middle is ended. `bubblingspringsreset` is about its moodlet after a reset.

Not covered: what a visitor's experiment makes when it turns into something else, or uses the sample up, as in the game. The end of the jail time uses the same rule as the tested clean-up, but the six hours themselves are not in the test. A pastry in a pocket at the moment of a save is not followed after loading. If the game is saved and loaded during a visitor's experiment, the sample is still lost, as before.

## Test

`paperread-force`, `saleeat-force`, `jailpockets-force`, `rawpick-force`, `sculptworth-force`, `springbubbles-force`. The first two and the fourth give the game's own orders to women made for the test, who are not played, and look what is in their hands. When the reading or the meal is broken off, the game itself removes the paper or food; so the test also puts a paper and a pastry in a pocket where no action uses them, which only the look once a minute takes away. For the experiment a second apple is used: the woman is reset while it is on the station. Not tested: a paper left in the hand, a roommate, a paper in the middle of a save. No real save and load is made for the spring: its alarm is removed and its number stays.

## Result (2027-01-01, runs solo-2392a, solo-2392b, solo-2392c)

Sunset Valley, simler90's core installed. No errors counted.

| Switch | Case | Off | On |
|---|---|---|---|
| `jailpockets` | Three things are taken from a woman on her arrest | None is given back | All three are given back |
| `paperread` | Two women who are not played take out a newspaper | Both papers vanish, nobody reads | Both read; no paper is left over |
| `saleeat` | A passer-by who was not asked in buys at a bake sale | The pastry is gone, she does not eat | She eats it |
| `rawpick` | A candy bar to eat and an apple for an experiment are picked up; then a second apple, and she is reset while it is on the station | All vanish | The bar is there while it is eaten, both apples are back in the house |
| `sculptworth` | The request for a sculpture worth 3000 | One worth 50 is taken | It is refused, one worth 3500 is taken |
| `springbubbles` | The step of a load for a spring | Its alarm is gone | It is there |

Forced. Not seen in a natural run.
