# 12677. Toys that leave with a guest, and five more slips around the house (2027-01-01)

Status: built from code, NOT RUN in game. Source `mods/ts3fixes/src/HomeThings.cs` (checks: `HomeThingsChecks.cs`). No tuning file changes, nothing new in a save.
Six bugs of the game. Mutation run: skipped.

| Switch | Default | Counters |
|---|---|---|
| `toystay` | on | 121960-121963: toys lost to a guest (off) / put back (on) / errors / put into the family inventory for lack of room |
| `sellsculpture` | on | 121970-121972: sales without a walk or a piece (off) / refused (on) / errors |
| `nectartaste` | on | 121980-121983: tastings that lost the bottle (off) / kept it (on) / errors / bottles taken back after a broken-off tasting |
| `foodwaiter` | on | 121990-121992: orders lost though a waiter was there (off) / saved (on) / errors |
| `rideface` | on | 122000-122003: chats with the back to the other Sim (off) / horse turned (on) / errors / horse not free or could not turn, chat as before |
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

## rideface

Before a chat the game asks whether the Sims face each other (`Sim.CanBeInSameGroupTalkAsMe`). For a rider it asks about the place of his own horse, which is always in view. So within 6 metres he chats with his back to the other.

The question itself also decides whether a running chat goes on, so it stays as it is. Instead the horse turns on the spot once, just before the chat, also for a rider who is spoken to. It gets the game's own order to stand still for that, but only when it has nothing else to do. As soon as that order runs it is cut loose from the chat, and it ends after the turn, so what happens to the horse no longer ends the chat.

The rider waits at most one Sim minute for a busy horse and one more for the order to begin, because whoever asked waits only 15 for an answer. If the horse is not free by then or cannot turn, they chat as before. There is no second try and no longer way.

## shylook

`LookAtManager.LookAtPriority` leaves out everyone who is not a friend of a Shy Sim. An object is nobody's friend, so a Shy Sim looks at no television, painting or fire. The rule for people stays; for objects the same number is worked out as for everyone else.

## Test

`toystay-force`, `sellsculpture-force`, `nectartaste-force`, `foodwaiter-force`, `rideface-force`, `shylook-force`. Each makes its own Sims, gives the game's own orders and reads what came of it. The case where a sale is cancelled by hand is not tested by itself: the check uses a station in use, which ends the walk with the same answer. The soccer and catch balls, a toy that stood on a table, and a rider who is spoken to are not tested.

Not covered: a toy in a guest's hands when you save and load goes home with him. So does a catch ball that the game hands to another visitor because the first one left the world in mid-game. Toys already lost do not come back.
