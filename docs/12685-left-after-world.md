# 12685. State that outlives its world, and a lifetime wish that is not paid (2027-01-01)

Status: proven in game 2027-01-01 (forced run solo-2399a). Source `mods/ts3fixes/src/LeftAfter.cs` (checks: `LeftAfterChecks.cs`). No tuning file changes, nothing new in a save.
Five bugs of the game. Mutation run: skipped.

| Switch | Default | Counters |
|---|---|---|
| `scavengerage` | on | 122430-122432: loads with a listener that hears nothing, and grown Sims on the list (off) / registered again, taken off (on) / errors |
| `deadlisteners` | on | 122440-122442: loads with a mosquito listener that hears nothing, and worlds left with a wedding listener kept (off) / put right (on) / errors |
| `consigntrip` | on | 122450-122452: shop lists left behind when a world is left (off) / emptied (on) / errors |
| `problemchildgone` | on | 122460-122462: problem child ids kept when a world is left, or found after a load with no daycare that looks after the child (off) / forgotten (on) / errors |
| `madethemost` | on | 122470-122472: fulfilled wishes left open (off) / paid (on) / errors |

## What happens

- **Scavenger hunts** (`ScavengerManager`). One listener for birthdays is added when its static is empty. A trip makes a new event tracker and leaves the static, so after it nobody listens. A child who grows up stays on the saved list and is called for a hunt every 4 to 8 days, as a teen and as an adult: the alarm asks for no age. A toddler who becomes a child gets on the list only at the next load or change of household.
- **Mosquitoes and magic gnomes** (`InsectSpawnerMosquito.sFireLitListener`, `MagicGnome.sSimsGotMarriedListener`). The same, and the main menu does not clear these two either, so a second save in one start of the game is deaf too. A newly lit fire no longer drives off mosquitoes that are already there, and a wedding no longer lets a household with one grown magic gnome get a toddler gnome.
- **Consignment** (`ConsignmentRegister`, `PotionShopConsignmentRegister`, `BotShopRegister`). What is on sale is a saved static. A world file sets only the statics it names, and the files of France, China and Egypt do not name this one. On the first visit the list from home is still there, and the daily sale at 17:00 finds the traveller by the same id. Whether it then pays for goods that are gone, or stops with an error, is for the test to show. On the way home `OnPreReturnHome` also puts those gone goods into the inventory.
- **Problem child** (`DaycareChildManagerProblemChild.ProblemChildSimDescId`). One saved static for the whole game. A new game in a town whose file does not name it keeps the id of the save played before, and the daycare asks only whether the id is 0. So no problem child ever comes, and the id is saved with the new game. In a new game of the same town a resident may have that id, because the residents that come with a town have the same ids each time.
- **Made the Most of My Time** (Into the Future). The wish asks for a visit to the dystopian and the utopian future and for a time statue. Its only event is sent on arrival in the future. A Sim who earns the statue last has done everything and is not paid until the next trip to the future.

## The fix

- `scavengerage`: after a load the listener is registered again when the event tracker does not know it. In the first minute of play, entries of Sims who are teens or older are taken off the list, with their alarm. A child, a Sim without a body and a Sim who is not found stay on it.
  The entry keeps the number of its alarm, and such a number belongs to one world. In a world whose file does not name the list, the number from home may be another Sim's alarm, and a birthday the game hears again would remove that one. So the numbers are forgotten when a world is left (its save was written before and has them), and a number in a save that does not lead to the entry's own alarm is forgotten in the first minute of play. These two are not counted.
- `deadlisteners`: the mosquito listener is registered again the same way. The wedding listener belongs to a gnome of the old world, so it is forgotten when a world is left, and the first magic gnome of the next world adds its own.
- `consigntrip`: when a world is left, the three shops get empty lists, as at the start of the game. The save of the world was written before, and brings its own goods back.
- `problemchildgone`: the id is forgotten when a world is left, and in the first minute of play after a load when no daycare owner in the played household has that child as an unsolved problem child. The game sets the id only together with such an entry, and clears it when the child is solved, leaves, or the owner is no longer played. Where the child lives, or whether he is away, does not matter. The load step does not run on a trip (France, China, Egypt, university, the future).
- `madethemost`: after a Sim got a time statue the wish's own event is sent once more, and in the first minute after a load for the played household. Only for an open wish whose own check says it is fulfilled.

The quit step runs on a trip, on the way to the main menu and before another save. A trip and a second save were not played for this.

It works with `consignlistnull` (pull request 1897), which fills an empty static after a load, with `consignreturnhh` (1191), which concerns goods left disabled, and with `scavengeragain` (docs/8702), which sets the alarm of a child again.

## Not covered

- A child abroad whose entry came from home gets no hunt calls there, as in the unchanged game.
- Money already paid twice, and gone goods already in an inventory.
- A Sim who grew up and is not on a lot during the first minute of play: the next load looks again.
- Mosquitoes that come with a save right after the game was started: the game listens for fires only after the first new one.

## Test

`scavengerage-force`, `deadlisteners-force`, `consigntrip-force`, `problemchildgone-force` and `madethemost-force`. No world is left. What the game drops when it leaves one is dropped by hand, then the quit or load step is called, then the game's own next step. For the birthdays only the age of a grown Sim is changed, for the moment of one call, and the game's own handler is called when the event tracker knows it; another alarm gets the entry's old number, and it must still run afterwards. For the problem child a daycare job with that child is put on a grown Sim for the moment of the calls. For the sale a chair is handed in, is destroyed, and the game's own daily sale runs with a sure chance. What it paid or threw is printed after the verdict; the numbers are read from the run.

## Result (2027-01-01, run solo-2399a)

Sunset Valley, simler90's core installed. No errors counted.

| Switch | Case | Off | On |
|---|---|---|---|
| `scavengerage` | After a trip a child grows up, and a toddler becomes a child | The first stays on the hunt list, the second does not get on it | The first leaves it, the second gets on it; also a grown Sim from an old save is taken off |
| `deadlisteners` | A fire is lit near mosquitoes, a wedding is held, both after a trip | One mosquito stays, the wedding is not heard | None stays, it is heard |
| `consigntrip` | Goods handed in at all three shops at home, then the next world | Still listed there; the daily sale there paid 1526 | Not listed; it paid 0 |
| `problemchildgone` | A problem child from before, one nobody looks after, one who does not exist | The daycare still believes it has one | It does not; one who is in care is kept |
| `madethemost` | The time statue completes the lifetime wish | Not paid | Paid once |

Forced: the steps of leaving and loading were called, no real trip was made. Not seen in a natural run.
