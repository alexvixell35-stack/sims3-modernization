# 12741. Pets that choose again what has just failed (2027-01-01)

Status: built from code, NOT RUN in game. Sources `mods/ts3fixes/src/PetChoices.cs` and `PetChoicesChecks.cs`; one line each in `ReachCache.cs` and `RouteFailLog.cs`. No tuning file changes, nothing new in a save.
Mutation run: skipped.

| Switch | Default | Counters |
|---|---|---|
| `foallabour` | on | 124400-124402: questions about a person who will refuse, let through (off) / left out (on) / errors |
| `horsefloor` | on | 124410-124414: choices of a person on a floor the horse has failed to reach, let through (off) / left out (on) / errors / floors noted / floors forgotten |
| `petbedroom` | on | 124420-124423: lie-downs in the hour after a failure at the game's place (off) / where the pet is (on) / errors / failures noted |
| `jigsecond` | **off** | 124430-124437: talks given up for want of a way to the meeting spot, no locked door among them (off) / met at the second try (on) / errors / met after the second plan / met after the second place / neither gave a way / a way was found, but they did not meet / not tried, because of a locked door or because it was broken off (off and on) |

## What happens

- **A foal and a person in labour.** The foal's own wish for the bottle (`FoalActorDefinition.Test`) asks only whether the person is a child or older. During labour the person's half is refused (`Common_Birth`), `Run` ends at once without an exit reason, and so the person keeps her full score. The foal asks again. In two logs there were 62 and 102 tries in one labour of about two hours. The link between the bursts and this refusal is very likely, but no log names it.
- **A horse and a house on a foundation or an upper floor.** Horses may use no stairs (`Stairs.IsAllowedThrough`). Nothing asks for that before a horse chooses a person up there. In one log two horses had about 24 such failed actions in seven days, on all parts of the same floor.
- **A pet and its sleeping spot.** When a pet lies down on its own, `LayDownHere.CreateAndRouteToJig` picks one place, in 40 % of the cases the favourite spot. When the way there is shut it does nothing, and a few minutes later it picks the same place. 20 to 34 failed tries a week in one house.
- **A talk with a horse or a big dog.** `ReceiveSocialInteraction` puts the meeting spot down once. When one of the two has no way to it, the talk is dropped. Pairs of people get up to three places. About five times in seven days in a house with a horse.

## The fix

- `foallabour`: the foal's own choice leaves out a person in labour, and a person asleep or in a car by the same rule that `BeginSocialInteraction` applies right afterwards. An order is not touched.
- `horsefloor`: after a way to a person on another floor ended at a shut door or stairs, the horse leaves out everybody on that floor of that lot for three hours, while it is on another floor itself. The floor is forgotten as soon as any way of this horse to it works, when the horse is up there, and at every load. At most 64 floors, as numbers. Orders and choices made by people are not touched. `horsereach` (docs/12735) keeps its own note for one person and half an hour; the two don't need each other.
- `petbedroom`: for an hour after such a failure the pet lies down where it is. The favourite spot stays stored and is tried again afterwards.
- `jigsecond`: when a pet is in the pair, both are on one floor and nobody has called it off, the partner waits until the other one has ended its walk (10 minutes at most). Then the ways to the meeting spot are planned once more from where both stand. When there is still no path or no destination (not a locked door), the spot is put down once more with the game's own `PlaceJigNearActorAFacingActorB`, and the ways are planned. Only when both work, the game's own method runs again. Otherwise the talk ends as before. Two limits: a talk whose meeting spot the game did not put down at all is left alone (a horse that wants to kick and has no room behind it: the game says so and means it), and a spot that somebody brought along or that has its own rule for its place (the kick, mounting, the foal at its mother, fetch) gets only the second plan, never a second place. An ordered talk gets the second try too, a cancelled one never. With the switch off, the same two plans are made once more only to count the case; nothing moves. It stays off until its counters show how often a second try helps.

## Not covered

- The first failure stays, and the three tries inside one follow.
- A person who refuses for another silent reason, such as a fire.
- `jigsecond`: a talk for which the game finds no meeting spot at all.
- With `petbedroom`, a pet does not look for another bed; it lies down on the floor.

## Test

`foallabour-force`, `horsefloor-force`, `petbedroom-force` and `jigsecond-force`. The people and animals are added to the family for the test, without free will, and taken away again. `horsefloor` and `petbedroom` need a home with a room on another floor (a foundation counts). `petbedroom` uses a kitten, which may use no stairs, in place of a locked door. In `jigsecond` the first meeting spot is put where nobody can walk to: that part is SIMULATED. That a kick's spot is not moved is asked of the rule itself, not played. The rules for a sleeping person and for a person in a car are read from the code, not tested.
