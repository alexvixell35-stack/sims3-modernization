# 12677. Toys that leave with a guest, and four more slips around the house (2027-01-01)

Status: proven in game 2027-01-01 (forced run solo-2389a, solo-2389d, solo-2389f). Source `mods/ts3fixes/src/HomeThings.cs` (checks: `HomeThingsChecks.cs`). No tuning file changes, nothing new in a save.
Five bugs of the game. Mutation run: skipped.

| Switch | Default | Counters |
|---|---|---|
| `toystay` | on | 121960-121963: toys lost to a guest (off) / put back (on) / errors / put into the family inventory for lack of room |
| `sellsculpture` | on | 121970-121972: sales without a walk or a piece (off) / refused (on) / errors |
| `nectartaste` | on | 121980-121983: tastings that lost the bottle (off) / kept it (on) / errors / bottles taken back after a broken-off tasting |
| `foodwaiter` | on | 121990-121992: orders lost though a waiter was there (off) / saved (on) / errors |
| `shylook` | on | 122010-122012: objects worth a look left out (off) / counted as for everyone else (on) / errors |

## toystay

To play, a Sim puts the hacky sack, the soccer ball or the catch ball into the own inventory (`HackySack.PlayHacky`, `PlayHackyWith`, `PlayCatchObject`), and there it stays after the game. Nobody asks whose it is, so a guest or a passer-by takes it home. A pet stone (`PetStone.Play`) is given to the player of the game at the end; the game destroys most things that go to a Sim who is not played (`Inventory.AddInternal`), so it is gone.

The fix lets guests play. When a Sim from elsewhere starts a game with a toy that lies on a household's lot, its place is remembered. At the clean-up of the action, which also runs when it is cancelled or the Sim is reset, a toy that is in his inventory goes back: to its old place if it stood on a table or shelf and that place is free, else on the ground near him, else near its old place, else into the family inventory.

While they kick the sack or ball it is in nobody's inventory. It already belongs to the guest's home then, and the game has taken it out of the world once. If the guest is reset in that moment, the toy gets its lot back and is put down in the same way. A toy he never picked up, or that somebody else has, is left alone.

A guest picks the pet stone up first and plays with it as from his own inventory, which ends without giving it to him again.

Left alone: what the player orders a Sim of his own to take, a guest's own toy, community lots, and the 10 percent chance that a pet stone breaks. With catch, the ball goes back after the game, or at once when no partner is found or the partner says no.

## sellsculpture

`SculptingStation.Sell` throws away the answer of its walk. Cancelled on the way, blocked or with the station in use, the piece is sold all the same. Now the order ends there, and also when the piece was sold or taken meanwhile, so a new one on the station is not removed.

## nectartaste

`NectarRack.TasteNectar` makes a copy of a bottle and gives it to the Sim, which destroys it for a Sim who is not played. The tasting that follows has no bottle. Now he gets it with the game's own way for such cases (`TryToAddTemporary`, as at the bar). If the tasting is broken off, the copy is taken away again.

## foodwaiter

`FutureFoodSynthesizer.SetupWaiterInteraction` draws as many times as there are machines, and may draw the same one again. With two machines and one waiter a quarter of the orders is lost after the Sim has sat down. Now it draws again when it hit only machines without a waiter. This sits beside `synthwaiter` (docs/12326), which is about the seat and the plate and does not touch this method.

## shylook

`LookAtManager.LookAtPriority` leaves out everyone who is not a friend of a Shy Sim. An object is nobody's friend, so a Shy Sim looks at no television, painting or fire. The rule for people stays; for objects the same number is worked out as for everyone else.

## Left out: a rider who chats with the back turned

Within 6 metres a rider starts a chat with the back to the other Sim, because `Sim.CanBeInSameGroupTalkAsMe` asks about the place of his own horse. A try to turn the horse first did not work in the game (run solo-2389d: the rider still looked away when the chat began), so it is not part of this change. Counters 122000-122009 are unused.

## Test

`toystay-force`, `sellsculpture-force`, `nectartaste-force`, `foodwaiter-force`, `shylook-force`. Each makes its own Sims, gives the game's own orders and reads what came of it. The case where a sale is cancelled by hand is not tested by itself: the check uses a station in use, which ends the walk with the same answer. The soccer and catch balls and a toy that stood on a table are not tested.

Repair to the test `nectartaste-force`: the rack is open for tasting only from the step that puts the bottle in until the clean-up. It used to be open without a bottle before and after that, and a Sim who chose to taste there got a script error (1 Jan 2027, proven in game, run multi-01a).

Not covered: a toy in a guest's hands when you save and load goes home with him. So does a catch ball that the game hands to another visitor because the first one left the world in mid-game. Toys already lost do not come back.

## Result (2027-01-01, runs solo-2389a, solo-2389d, solo-2389f)

Sunset Valley, simler90's core installed. No errors counted.

| Switch | Case | Off | On |
|---|---|---|---|
| `toystay` | A townsperson has played with the household's hacky sack, another with its pet stone; a third is reset in the middle of a game | The sack is in her pocket, the stone is gone, the third sack is no longer the household's | All three are on the home lot and still the household's |
| `sellsculpture` | The walk to the second piece fails | The piece is gone and the money came | The piece is there, no money |
| `nectartaste` | A townsperson tastes from a rack with one bottle | Nothing is poured | Nectar is poured, no bottle stays with her, the rack keeps its own |
| `foodwaiter` | Two machines, one of them with a waiter | The order is lost | It is drawn again and reaches the waiter |
| `shylook` | The game's number for every object in a room, for a Shy Sim | Nothing is worth a look | The same numbers as for a Sim without traits |

Forced. Not seen in a natural run.
