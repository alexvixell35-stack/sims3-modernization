# 12776. Thunder, mounting, a late answer and a refused romp (2027-01-02)

Status: built from code, NOT RUN in game. Sources `mods/ts3fixes/src/PetManners.cs` and `PetMannersChecks.cs`. No tuning file changes, nothing new in a save.
Four bugs of the game with animals. Mutation run: skipped.

| Switch | Default | Counters |
|---|---|---|
| `petstorm` | on | 125570-125573: startles by a whole lot the game's way (off) / here (on) / errors / runs to a roof |
| `mountspot` | on | 125580-125583: places that failed (off) / replaced (on) / errors / no better one found |
| `followanswer` | on | 125590-125592: requests answered too late (off) / left out (on) / errors |
| `horseplayno` | on | 125600-125602: refusals with a romp (off) / without (on) / errors |

## What happens

- **Thunder, a strike, a meteor** (`Sim.PetStartle.Run`): the thing that startles is the lot itself, and its place is the middle of the lot. A curious cat or dog plans a walk to the lot, which the planner always refuses, and shows that it cannot get there. In three long runs all 40 of these walks failed. A frightened animal runs to a ring of 5 to 15 m around the middle of the lot, so one at the edge of the yard runs inwards. An aggressive one turns to the middle.
- **Mounting** (`SocialJigTwoPersonLeftRight.PlaceJig`, `SocialInteraction.ReceiveSocialInteraction`): the game looks for one place where the pair fits and never asks whether both can walk to it. Next to a hedge or fence that place can be on the other side. Then every try fails at the same place until the horse moves. `Sim.BeingDismounted` ends in the same way.
- **A pet that asks** (`Sim.ReactToPetFollow.Run`): a pet follows a Sim and puts a request at the end of the Sim's queue. It gives up after 45 to 60 minutes, or when it gets another order. The request stays, and the Sim answers it hours later and takes the pet away from its meal.
- **Horseplay** (`Sim.HorseplayB.Run`): two horses with a liking from -20 to -1 always refuse. The asked horse is not told. It starts the romp during the refusal and gets the Amused moodlet.

## The fix

- `petstorm`: only when the thing is a whole lot. Curious: both looks without the walk. Frightened: the same ring around the animal's own place on its own floor. A cat or dog at home first looks for a dry place within 15 m, at most three ways are asked for. Aggressive: it barks or hisses where it stands. An animal tied to a post is untied first, as before. Fires, people and objects stay with the game, so this works beside `horsefireyard` in either order.
- `mountspot`: when one of the two ways fails, places 2 to 8 m around the horse are tried: first those on the lot where the horse stands and on its side of the wall, then other places outdoors: the street and pavement, community lots and the home yard of horse or rider, but not a stranger's yard and never a house the horse is not in. At most 12 ways are asked for, those of horse and rider together. Each place is asked for once, and only the place that is kept is planned once more the game's own way. The first one that both can walk to is kept. When there is none, the order fails as before. A good first place costs nothing extra. For dismounting only the horse has to walk, because the game sets the rider down at the place itself. The way is asked for only when that place is not where the horse stands, then at most 12 more. The game searches twice per dismount. When the first place cannot be reached and the horse has not moved, the second search takes the answer of the first and asks for no more ways. Saddling, unsaddling and editing the horse's outfit use the same kind of place as mounting and get the same help.
- `followanswer`: when the pet's follow order is no longer in its queue, the request ends without an answer.
- `horseplayno`: the asked horse waits until the rule has been looked up. After a refusal it waits for the other one to finish, without romp and moodlet. An order that is called off before the answer gives no moodlet either.

Not covered: a horse that is shut in on all sides still cannot be mounted. Whether the town horse that led to this stood in such a place is not known. The refused horse's own moodlets and the relationship are not changed.

## Test

`petstorm-force`, `mountspot-force`, `followanswer-force` and `horseplayno-force`, all in Sunset Valley with a played family that has a home with a yard. The test animals and the woman belong to the played family for the time of the test and are taken away. `petstorm-force` starts the startle order itself, with the home lot and then with a person as the cause. `mountspot-force` lays the mount place where the horse cannot walk to and makes the game's own two calls for the ways. Dismounting, saddling and the choice between street, own yard and stranger's yard have no test of their own.
