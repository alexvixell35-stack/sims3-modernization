# 12666. Sitter, repo man, litter and alien baby: four things that never come to an end (2026-12-31)

Status: built from code, NOT RUN in game. Sources `mods/ts3fixes/src/CareBirth.cs` and `CareBirthChecks.cs`. No tuning file changes, nothing new in a save. Mutation run: skipped.
Four bugs of the game.

| Switch | Default | Counters |
|---|---|---|
| `sitterchat` | on | 121580-121582: sitter called away for the impossible chat (off) / not called away for it (on) / errors |
| `repostuck` | on | 121584-121587: object not taken (off) / taken or given up (on) / errors / of these given up |
| `litterbroken` | on | 121589-121592: mark left behind (off) / taken away (on) / errors / of these after a load |
| `alienbabyback` | on | 121594-121596: refused baby not sent back (off) / its way back made sure (on) / errors |

## sitterchat

Every few minutes the sitter looks at the children of the house, one after the other (`Babysitter.AttendToNeedsOfSim`). For a lonely child she drops what she is doing and has a chat, and the look round ends there. The game does not ask the age. Its own chat is only for children and older, so with a baby or toddler the order is refused. She has lost her work for nothing, and the children further down the list get no turn, so nothing is cooked for them. This repeats as long as the little one is lonely.

A baby or toddler is now passed over in that place, where this chat is all there is for them. So the look round goes on to the next child, and it now also reaches its end, as it always does when no child needs her. There the game has one more rule (see "Not covered"). Everything else that brings the sitter to a baby stays: her own choice of actions still looks for the best care. The same method serves the butler and Bonehilda. `butlercookpath` (docs/2493) hooks it too, for the butler's cooking; the two work side by side.

simler90's core mod has the same rule already. Beside it nothing is left to do here, and our part does nothing twice.

## repostuck

The repo man walks to an object, then walks through walls, and at last is put next to it. After that he still tries a short walk to between 2 and 4 metres from it. In a very small room there is no such spot. The failed walk stays on him as a reason to stop, and `RepossessTeleport.GetValidExitReasons` counts it. So he stops before he takes anything, reports success, and the same object is chosen again without any limit.

In this last way the failed walk is no reason to stop any more: he stands beside the object and takes it. If he leaves the same object behind twice in a row for some other reason, it goes on the game's own list of objects that could not be taken, and he goes on to the next one or leaves.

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

## Test

- `sitterchat-force`: a sitter, a lonely toddler and a lonely child made for the test, looked at one after the other as the game does. The rest of the look round, with the rule about rooms without a child, is not part of this test. With a core mod that has the rule already, the check says so and works the game's rule out itself; only our part answers then, which is a SIMULATED proof. It also makes sure that the real method leaves her alone there. For a real proof the test must run without that mod.
- `repostuck-force`: the game's own repo man situation with an object of the family. The walk to the object is made to fail by setting the game's two distances to 60 metres for the time of the test. The car trip with which the game sends him to the lot is taken back before it begins, because he stands there already. All the rest is the game's, in its own time. While he is still busy with his first try, the test gives no verdict and is asked again for up to two minutes. The object is really taken with the switch on. The second way out is tried at the start, on another object: the game's own end of a try is called twice, directly, and the object must be on the list of failed ones with the switch on and not without it. That is part of the verdict. If the test stops early, the distances, the debt and the repo man are put back all the same.
- `litterbroken-force`: two dogs, the game's own pregnancy and litter, then the clean-up of a birth whose animation has not run. A real pregnancy must be left alone by the repair after a load.
- `alienbabyback-force`: one refused baby not in his arms, one whose put-down is cancelled, and one of his own household, which must stay. Some seconds later the test reads who is still there.
