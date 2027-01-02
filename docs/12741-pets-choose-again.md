# 12741. Pets that choose again what has just failed (2027-01-01)

Status: proven in game 2027-01-01 (forced run multi-16a). Sources `mods/ts3fixes/src/PetChoices.cs` and `PetChoicesChecks.cs`; one line each in `ReachCache.cs` and `RouteFailLog.cs`. No tuning file changes, nothing new in a save.
Mutation run: skipped.

| Switch | Default | Counters |
|---|---|---|
| `foallabour` | on | 124400-124402: questions about a person who will refuse, let through (off) / left out (on) / errors |
| `horsefloor` | on | 124410-124414: choices of a person on a floor the horse has failed to reach, let through (off) / left out (on) / errors / floors noted / floors forgotten |
| `petbedroom` | on | 124420-124423: lie-downs in the hour after a failure at the game's place (off) / where the pet is (on) / errors / failures noted |

## What happens

- **A foal and a person in labour.** The foal's own wish for the bottle (`FoalActorDefinition.Test`) asks only whether the person is a child or older. During labour the person's half is refused (`Common_Birth`), `Run` ends at once without an exit reason, and so the person keeps her full score. The foal asks again. In two logs there were 62 and 102 tries in one labour of about two hours. The link between the bursts and this refusal is very likely, but no log names it. A zombie refuses her half in the same way (`Special_IsZombieForbidden`). In one full-moon night with zombies on the lot there were 175 such tries, and the foal was fed only the next morning; that the zombie was the one asked is likely, not seen.
- **A horse and a house on a foundation or an upper floor.** Horses may use no stairs (`Stairs.IsAllowedThrough`). Nothing asks for that before a horse chooses a person up there. In one log two horses had about 24 such failed actions in seven days, on all parts of the same floor.
- **A pet and its sleeping spot.** When a pet lies down on its own, `LayDownHere.CreateAndRouteToJig` picks one place, in 40 % of the cases the favourite spot. When the way there is shut it does nothing, and a few minutes later it picks the same place. 20 to 34 failed tries a week in one house.

## The fix

- `foallabour`: the foal's own choice leaves out a person in labour, a zombie (with Supernatural installed), and a person asleep or in a car by the same rule that `BeginSocialInteraction` applies right afterwards. An order is not touched.
- `horsefloor`: after a way to a person on another floor ended at a shut door or stairs, the horse leaves out everybody on that floor of that lot for three hours, while it is on another floor itself. The floor is forgotten as soon as any way of this horse to it works, when the horse is up there, and at every load. At most 64 floors, as numbers. Orders and choices made by people are not touched. `horsereach` (docs/12735) keeps its own note for one person and half an hour; the two don't need each other.
- `petbedroom`: for an hour after such a failure the pet lies down where it is. The favourite spot stays stored and is tried again afterwards.

## Not covered

- The first failure stays, and the three tries inside one follow.
- A person who refuses for another silent reason, such as a fire.
- With `petbedroom`, a pet does not look for another bed; it lies down on the floor.

## Left out: a second meeting place for a talk with a pet

`ReceiveSocialInteraction` puts the meeting place of a talk down once, and the talk is dropped when one of the two has no way to it. A second place was tried in game on 1 January 2027 (runs multi-15a to multi-15d). The game's first place had no way; a second place with a way for both was found. But then the animal's own walk there ended as `RouteFailed`, and the talk was given up all the same. So the switch was taken out.

## Test

`foallabour-force`, `horsefloor-force` and `petbedroom-force`. The people and animals are added to the family for the test, without free will, and taken away again. `horsefloor` and `petbedroom` need a home with a room on another floor (a foundation counts). `petbedroom` uses a kitten, which may use no stairs, in place of a locked door. The rules for a sleeping person and for a person in a car are read from the code, not tested.

## Result (2027-01-01, run multi-16a)

Sunset Valley, simler90's core installed, in one game together with other pull requests. No errors counted.

| Switch | Off | On |
|---|---|---|
| `foallabour` | A hungry foal still asks a person in labour for the bottle by itself, and she has to refuse | It leaves her alone. You can still order it, and after the birth it asks her again |
| `horsefloor` | A horse has found no way to one woman upstairs and may still choose the next one there | It leaves that floor alone. Your orders, people, a woman down in the yard and a horse that is up there itself are not affected |
| `petbedroom` | A kitten has failed to reach its favourite place, and tries again within the hour | It lies down where it is. The favourite place stays stored and is used again after the hour |

The zombie part of `foallabour` was proven on 2027-01-02 (run multi-23a): off, the foal still asks a zombie, who refuses; on, it leaves her alone, and an order still works. She was only marked as a zombie for the step.

Forced: the labour moodlet was given by the test; the horse's first walk was an order where the room is shut to horses; the kitten's favourite place was on a floor it cannot reach, not behind a locked door.
