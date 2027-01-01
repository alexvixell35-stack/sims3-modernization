# 12683. Four orders the game gives and then refuses itself (2027-01-01)

Status: proven in game 2027-01-01 (forced run solo-2398a and solo-2398c). Sources `mods/ts3fixes/src/OrdersRefused.cs` and `OrdersRefusedChecks.cs`. No tuning file changes, nothing new in a save.
Four bugs of the game. Mutation run: skipped.

| Switch | Default | Counters |
|---|---|---|
| `litterrefuse` | on | 122310-122313: orders refused (off) / orders made here (on) / errors / cats that turned away without the need |
| `sandplay` | on | 122320-122322: children who could have played (off) / started here (on) / errors |
| `meteorlook` | on | 122330-122333: showers nobody away from home reacts to (off) / showers with the lots allowed (on) / errors / orders refused to Sims indoors on another lot |
| `waitercomes` | on | 122340-122342: rounds with a waiter elsewhere (off) / sent to the cafeteria (on) / errors |

## What happens

Every order is tested when it enters a Sim's queue, against its tuning and its own test. In four places the code makes an order that this test can never pass.

- **A cat at a dirty litter box** (`LitterBox.UseLitterBox`). A cat that finds the box too dirty is to go on the floor beside it, as the comment on EA's own tuning value says. So is a skittish cat that was scared there. The order, `CatPeeStart`, gets the "by itself" mark of the visit, and its tuning forbids use by itself. That mark alone refuses the order, also for a cat in real need. The cat shows its dislike and leaves, still in need. (`CatPeeStart` and the `CatPee` it leads to are also refused while the bladder is above -40. That limit is right: a neat cat also visits the box for its trait alone, without any need.)
- **Children in the sand** (`Terrain.AutonomousPlayInSand.Run`). On a beach lot children choose to play in the sand on their own. The order `PlayInSand` gets the "by itself" mark, and the first line of its test refuses that.
- **A meteor shower away from home** (`MeteorShower`, Into the Future). The tuning of `ReactToMeteorShower` allows no lot. The game's rule for that lets a Sim react on his own lot, and one who is inside a building on the shower's lot, but not one in the open there, who can see it; the tuning for the older single meteor allows all. Sims in the open on a community lot or at somebody else's home do not look up or run. Shortly before the hit, those below it lose all their orders first and then stand there.
- **The cafeteria waiter** (`FutureFoodSynthesizer.PushRoleStartingInteraction`). A waiter on another community lot is given `WaitTables` as if by the player, which its tuning forbids. Every half hour the same order is refused again.

## The fix

- `litterrefuse`: the act itself, `CatPee`, is ordered directly when the game's own order did not go in. Its tuning allows use by itself. The game's limit stays for every cat: before the bladder is down to -40 it still just turns away, also when the player sent it.
- `sandplay`: when the code as it stands did not start the play, the order is made again without the mark. simler90's core repairs the same line; with it this fix finds nothing to do. Off the sand nothing happens, as before.
- `meteorlook`: when a shower starts, the loaded tuning of this one definition gets "allowed on all lots", in memory only, and only when it allows no other lot. With the switch off it is taken back at the next shower. The shower calls everybody within 20 m, through walls too, and who reacts runs to within 1.5 to 7.5 m of the place of the hit, where everybody outside is singed. A Sim inside a building on the shower's lot reacts already in the game, and still does. One inside a building on another lot did not, and the test of the definition keeps it that way as long as the lots are allowed by this fix. A shower on the street asks no lot rule, as before. Sims in the open run there and can be singed, as at home; that includes those who work there.
- `waitercomes`: the waiter gets the order to visit the cafeteria's lot, with the game's priority for this push, so it waits behind what matters more, and once only. There the game's own round of the role puts him to work. `WaitTables` itself does not walk: merely with the right mark he would serve where he stands.

Not covered: a cat whose bladder is still above -40 turns away from a dirty box as before. Pets do not react to a meteor shower even at home, their ages are missing in the tuning. Right below the shower, a Sim indoors away from home still loses his orders, as before (`meteorindoors` is the fix for that). A child on a beach lot who stands on grass or on the pier when choosing the sand still does nothing.

## Test

`litterrefuse-force`, `sandplay-force`, `meteorlook-force` and `waitercomes-force`, with test Sims that are taken away again. The first lets three cats walk to real boxes and waits for the end: two in need, and a neat one without need that must not go beside the box. `sandplay` makes the game's own order as it is without a core mod, then the fix, so that it shows the case with simler90's core too; what that game does by itself is printed behind it. `meteorlook` uses a real shower, with one woman in the open and one indoors on the same lot, who reacts with and without the fix; `waitercomes` the game's round of the role.

## Result (2027-01-01, runs solo-2398a and solo-2398c)

Sunset Valley, simler90's core installed. No errors counted.

| Switch | Case | Off | On |
|---|---|---|---|
| `litterrefuse` | A proud cat in need at a very dirty box, a skittish cat in need that a clean box scares | Both orders are refused, both stay in need | Both go, and are relieved |
| `litterrefuse` | A neat cat without need at a very dirty box | Turns away | Turns away, as in the game |
| `sandplay` | A child on sand chooses to play | Nothing happens | Starts to play, one order |
| `meteorlook` | A woman outdoors on a lot that is not hers during a meteor shower | Does not react | Reacts; the woman indoors reacts in both |
| `waitercomes` | A cafeteria waiter on another community lot, two rounds of the role | Gets no order | Gets one order to come, not two |

In run solo-2398a the litter box test gave no verdict: the family cleaned the box and kept the cats busy. The test now keeps the family still; the fix was not changed.

Forced: made Sims and pets, orders given by the test. Not seen in a natural run.
