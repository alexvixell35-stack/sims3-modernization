# 12785. The horse that comes home first (2027-01-02)

Status: first game run on 2 January 2027 (run multi-29c, Sunset Valley, together with four other pull requests). `petarrivepoint-force` and `horsehomespot-force` passed, off and on. `lotentrypet-force` did not at first: its check found no house where the case could show (SETUP), so nothing was shown about the fix. The check was repaired and PASSED the same day, both arms (run multi-29e). Sources `mods/ts3fixes/src/HorseHome.cs`, `HorseHomeChecks.cs`, and the older `EaBugs500.cs` (docs/500) and `PetArrivePoint.cs` (docs/656 §4.1). No tuning file changes, nothing new in a save.
One bug of the game, one useless plan of the game and one fault of our own. Mutation run: skipped.

| Switch | Default | Counters |
|---|---|---|
| `lotentrypet` | now on | its own are 4026-4029 (docs/500); 125930-125932 are what its check saw: left decided (off) / left open (on) / errors |
| `petarrivepoint` | now on | its own are 4170-4173 (docs/656); 125940-125942 are what its check saw: useless plans made (off) / skipped (on) / errors |
| `horsehomespot` | on | 125920-125924: refused (off) / places found from another start (on) / errors / searches / lots left alone |

## What happens

- **Everyone stops at the mailbox** (`Lot.PlanRouteIntoLot`): the first who plans a way home decides for the whole lot where its best way in is. When that plan fails, the lot keeps "no way in" until somebody leaves Build/Buy there, also in the save. A horse always fails, since a front door refuses it. A kitten or puppy fails at a house with steps. From then on "Go Home" ends at the mailbox outside for people too.
- **A plan that must fail** (same method): once a person has found the way in, each horse still plans to the place behind the front door first, fails, and then plans to the mailbox. In one long run 73 of these plans of horses failed.
- **Our own shortcut refuses horses at some lots** (`petlonghome`, `petlongvisit`): an unseen animal far from its goal is set down there. The search for a place began in front of the front door. On a house with steps that is likely the porch. No horse can leave it, so the place is refused and the horse walks for hours. A kitten or puppy cannot leave it either, but there the place is not refused: the game tests it with a route for a grown animal (`CreateRouteAsAdult`), and grown cats and dogs may use stairs. In five long runs horses were refused 170 times, mostly at the same lots (The Painted Lady, Park Vista, Turnkey Trot, Playa Vista in Appaloosa Plains). That the porch is the cause is not shown yet: the check prints the height of the place and the answer for each start.

## Why two of them were off

`lotentrypet` and `petarrivepoint` were built in November 2026 and switched off for the release because only natural play had been seen, no off and on check. Nothing else spoke against them. They have such a check now.

## The fix

- `lotentrypet` (unchanged): an animal that found no way in leaves the question open for the next Sim. Lots already spoiled in a save are opened again at each load.
- `petarrivepoint`: an animal that the front door refuses goes straight to the game's second plan, the mailbox. New: this is done only when the animal cannot get into the room behind the front door another way, for example by a back door. While the lot has no valid note of its way in (after Build/Buy), an old place in the note is not used, as in the game. The search follows all doors and stairs the animal may use from outside. A pool ladder or a stable of its own on the lot does not lead into the house, so homes with them save the useless plan too. Steps up to a porch are not seen by this search: with a barn door at the top of steps the game's own plan stays. This holds for the played family's animals too. They end where the game ends after its failed plan. A reset during a plan is now passed on.
- `horsehomespot`: for horses (wild ones too), foals, puppies and kittens the search begins at the mailbox, then at an entry point of the lot, then at the edge of the yard farthest from the door, and at the front door last. Each start and the place found must be out of sight, as before. A lot where all of them fail is left alone for an hour. The played family's animals are never set down.

`horselotentry` (docs/500 §6) stays off. It skips the same plan only for houses with a raised floor and rests on a guess about stairs; `petarrivepoint` stands before it and answers those horses already.

Not covered: a person who is the first to come home and fails, for example at a locked door, still decides for the lot.

## Test

`lotentrypet-force`, `petarrivepoint-force` and `horsehomespot-force`, with a woman, a kitten and a horse of their own. Routes are planned, not walked. In `petarrivepoint-force` a mark in the yard takes the place of the door, because a failed plan cannot be seen from outside. The mark never lies in a fenced yard, which the game counts as a room. Houses where the horse may enter a pool or a closed room such as a stable are tried first. The check names each other room the horse may enter, its kind (pool, closed room, fenced yard) and what it enters through. Only "pool" or "closed room" there shows the pool and stable case; with a fenced yard or "none" only the plain case was shown. The houses passed over because of another way in are named too. In `horsehomespot-force` the horse visits a community lot where the usual start fails; if there is none, the search alone is asked at a home. The lots named above come first when the town has them. Sunset Valley has not, so whether the porch is the cause there needs one run of this check in Appaloosa Plains.

Results of the run of 2 January 2027 (multi-29c):

- `petarrivepoint-force`: passed. House Tilelicious, with a pool as the other room the horse may enter. Off: the horse's first plan goes to the noted place. On: straight to the mailbox. No errors. The stable case was not shown.
- `horsehomespot-force`: passed. At the 28 Hour Wellness Gym the usual start gave a place 0.8 m up, which was refused; the edge of the yard gave a good one on the ground. Off: the horse is not set down there. On: it is. No errors. Whether the porch is the cause at the lots of Appaloosa Plains is still open.
- `lotentrypet-force`: SETUP in the off arm, no on arm. Ten houses were tried; at the last one the woman's way in ended at the mailbox. The answers of the nine others were not printed. Cause, from the game's code: before every plan `SimRoutingComponent.AboutToPlanRouteCallback` shuts all doors of a home (open electronic gates and a few special doors excepted) to a Sim outdoors who does not live there and was not greeted. The test woman has no home, so she was a stranger at every house. No locked door is needed for that, and it has nothing to do with the fix.

Repaired in `lotentrypet-force`: the routes of the woman and the kitten are now planned as those of people who live there (the game's own mark on a route, `IgnoreGreetedStatusOnLot`). Nobody is greeted or moved in, and a lock on a door still counts. The kitten is then stopped by the steps alone: the game's stair portals are open to people and to adult and elder cats and dogs only, not to kittens, puppies or horses (read in the game's program, not seen in a run: `0x637EF0` gives them the flags 0x7FF, 0xDB0780, 0x180780 and 0xC30780, and `0x64F2C0` treats a portal without the animal's flag as locked). `Stairs.IsAllowedThrough` says the same, but the planner does not ask it. The reason printed for the kitten may be `FailedBecauseDestinationPortalLocked` or `FailedBecauseNoPathToDestination`; the verdict does not depend on it. Up to 25 houses are tried instead of 10. The answer now names why a plan through the front door alone fails, for the woman as a stranger, the woman as family and the kitten as family, and why houses were passed over. So the next run shows whether the closed doors were the only reason.

`lotentrypet` matters only when an animal is the first to plan a way into the lot and the front door itself would let it in, as with a kitten at a house with steps. With `petarrivepoint` on, an animal the door refuses, such as a horse, makes no such plan and leaves the question open anyway, unless another way in exists for it.

The older `lotentrypet-check` and `pet-arrive-point` now put the switch back to on at their end.

## Second run (2027-01-02, multi-29e)

Sunset Valley, in one game together with other pull requests. Verdicts off BROKEN, on FIXED, no errors counted.

| Switch | Off | On |
|---|---|---|
| `lotentrypet` | A kitten plans its way home first. The woman after it ends outside, 1 m from the mailbox | The woman after the kitten gets inside, as she does when she comes first |
