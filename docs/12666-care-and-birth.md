# 12666. Sitter, litter and alien baby: three things that never come to an end (2026-12-31)

Status: proven in game 2026-12-31 (forced run solo-2376d). Sources `mods/ts3fixes/src/CareBirth.cs` and `CareBirthChecks.cs`. No tuning file changes, nothing new in a save. Mutation run: skipped.
Three bugs of the game.

| Switch | Default | Counters |
|---|---|---|
| `sitterchat` | on | 121580-121582: sitter called away for the impossible chat (off) / not called away for it (on) / errors |
| `litterbroken` | on | 121589-121592: mark left behind (off) / taken away (on) / errors / of these after a load |
| `alienbabyback` | on | 121594-121596: refused baby not sent back (off) / its way back made sure (on) / errors |

## sitterchat

Every few minutes the sitter looks at the children of the house, one after the other (`Babysitter.AttendToNeedsOfSim`). For a lonely child she drops what she is doing and has a chat, and the look round ends there. The game does not ask the age. Its own chat is only for children and older, so with a baby or toddler the order is refused. She has lost her work for nothing, and the children further down the list get no turn, so nothing is cooked for them. This repeats as long as the little one is lonely.

A baby or toddler is now passed over in that place, where this chat is all there is for them. So the look round goes on to the next child, and it now also reaches its end, as it always does when no child needs her. There the game has one more rule (see "Not covered"). Everything else that brings the sitter to a baby stays: her own choice of actions still looks for the best care. The same method serves the butler and Bonehilda. `butlercookpath` (docs/2493) hooks it too, for the butler's cooking; the two work side by side.

simler90's core mod has the same rule already. Beside it nothing is left to do here, and our part does nothing twice.

## litterbroken

The mark "visibly pregnant" of a pet is taken away only in the middle of the birth animation. If the mother is reset after the litter is there and before that point, the game's clean-up ends the pregnancy and forgets the mark. She counts as visibly pregnant until her next litter. The phone and computer then refuse a move to another town, because someone in the family is pregnant.

The mark now goes with the pregnancy. After a load every pet with the mark and without a pregnancy is put right once.

## alienbabyback

When the player says no to an alien baby, or the house is full, the father puts it down and it is beamed away. The game gives the order to send it back only for a put-down that ends well. If the put-down fails, is cut short, or can't be ordered because he no longer holds the baby (he was reset), the baby stays on the lot for good, and in his family tree.

The game's own order is now given in these cases too. Only for a baby of the alien household; a baby of his own family is never touched. `malebirthrepush` (docs/5002) covers a birth that is lost before there is a baby.

## Not covered

- A babysitter shall stay near the children. If she is in a room without any child, does nothing about food and is still at the same thing at the next look round, the game ends what she does. This is the game's rule for all children and stays. So her work far from a lonely toddler can still end there, but no longer at every look round, and not for the chat. The butler and Bonehilda don't have this rule.
- Bonehilda goes back into her coffin after four hours without work. The useless chat used to count as work, so one lonely baby or toddler kept her out. It alone no longer does: in a clean house she goes back, as she does for children who are not lonely.
- A birth reset during the naming windows, before the game has noted the new litter: the birth then begins again.
- An alien baby that already stays behind in an existing save, and one whose father's order is lost by a load.
- A father who can't put the baby down and still holds it: the baby gets the order, but must first be put down. The game then tries that again by itself.

## Looked at and left out: the repo man

From the code the repo man looked as if he could teleport to the same object for ever: a failed walk is a reason to stop, and he reports success. In the game it does not happen. With the walk made impossible (runs solo-2376b and c, no fix in effect) he had no reason to stop on him when he began, took the object, the debt was paid and he left. The switch for it was taken out again.

## Test

- `sitterchat-force`: a sitter, a lonely toddler and a lonely child made for the test, looked at one after the other as the game does. The rest of the look round, with the rule about rooms without a child, is not part of this test. With a core mod that has the rule already, the check says so and works the game's rule out itself; only our part answers then, which is a SIMULATED proof. It also makes sure that the real method leaves her alone there. For a real proof the test must run without that mod.
- `litterbroken-force`: two dogs, the game's own pregnancy and litter, then the clean-up of a birth whose animation has not run. A real pregnancy must be left alone by the repair after a load.
- `alienbabyback-force`: one refused baby not in his arms, one whose put-down is cancelled, and one of his own household, which must stay. Some seconds later the test reads who is still there.

## Result (2026-12-31, run solo-2376d)

Sunset Valley, simler90's core installed. No errors counted.

| Switch | Case | Off | On |
|---|---|---|---|
| `sitterchat` | The sitter looks at a lonely toddler (simulated, see below) | Work broken off, no chat can be ordered | Work goes on |
| `sitterchat` | The lonely older child further down the list | Gets no turn | Gets a turn |
| `litterbroken` | A dog's birth is broken off | Not pregnant, still looks pregnant, also after a load | Neither |
| `litterbroken` | A real pregnancy | Kept | Kept |
| `alienbabyback` | Refused baby that is not in his arms | Not sent back | Sent back |
| `alienbabyback` | Refused baby whose put-down is cancelled | Not sent back | Sent back |
| `alienbabyback` | 20 seconds later | Both still there | Both gone, also from his family tree |
| `alienbabyback` | His own baby | Stays | Stays |

`sitterchat` is a simulated proof: simler90's core has this rule already, so the check works out the game's own rule and only our part answers. The broken-off birth is the game's own clean-up, called directly. The repair after a load is the same step, called by the check, not a real load. Not seen in a natural run.
