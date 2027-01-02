# 12787. Animals that choose by their needs (2027-01-02)

Status: built from code, NOT RUN in game. Source `mods/ts3fixes/src/PetNeedsWise.cs`, checks in `PetNeedsWiseChecks.cs`. No tuning file changes, nothing new in a save. Mutation run: skipped.

| Switch | Default | Counters |
|---|---|---|
| `foalsupper` | on | 125990-125993: offers the fix would weigh (off) / weighed (on) / errors / people left out (on) |
| `petgetup` | on | 126000-126003: offers held back from a pet in need (off) / pets let up (on) / errors / offers held back because the pet was let up within the hour |
| `pettired` | on | 126010-126012: offers the fix would lower (off) / lowered (on) / errors |

## What happens

- **The foal's bottle** (`Sim.BottleFeedFoal`, the foal's own order): it offers hunger 7, a very small number, and its test asks only for a human who is a child or older. In 64 family days of long runs 367 of 443 such orders were over at once and 42 fed the foal. Read in the code to the end, there are two different failures:
  - Asleep or in a car: `BeginSocialInteraction` returns false in the same moment, with the result `SocialNotAvailableOnTarget` and no exit reason. Nothing is remembered and the foal asks again. The same happens when the person's half is refused by the common tests (labour, zombie, fire, a show), with `FailedToPushSocialB`.
  - On an order of the player: the person's half waits in the queue and the foal stands beside for up to 15 minutes (`kNumMinToWaitOnPreSync`). That is a wait, NOT one of the quick ends.
  - So the quick ends fit sleeping people best. That is still an inference for the long runs, as no log names the person. The step `orders` of the test prints how the real order ends towards a sleeping, a busy and a free woman.
- **Lying down** (`PetSurfacePosture.GetAutonomyScoreMultiplierForInteraction`): a dog or cat that lay down on the floor by itself scores 0 for 60 minutes on everything it cannot do lying, also on its bowl and the way out. Only a lie-down by free will has that hour (`LayDownHere.Run`). One ordered by the player has none, neither has a place on furniture, in a pet bed or in a pet house.
- **Running about** (`Sim.RunAround`, `Sim.GallopAround`): these only burn energy. The game offers them at every hour; its test stops a dog or cat only at the tired moodlet.

## The fix

- `foalsupper`: a scoring function on the tuning row of the foal's order, set in memory. 0 for a person who is asleep, in a car, riding, on an order of the player, feeding another foal, or refused by one of the game's own two tests. 0 for a foal with hunger above 40. Otherwise the game's number times 2 at hunger 20, rising evenly to 8 at -40 and below, and at least 4 between 18 and 23 h below 20.
- `petgetup`: with hunger below -35, bladder below -30 or a need in distress the hour ends as the game itself ends it. At most once an hour for each pet, so an empty bowl does not make it rise and lie down all the time. What it does then is its own choice.
- `pettired`: x0.25 from 23 to 5 h (not for a cat with energy above 50), x0.25 with energy below -20, 0 below -50, x0.5 from 12 to 15 h for elders. The lowest counts. The game's own 0.3 for animals of other families stays. Nothing becomes more attractive.

A function that is on a row already is kept and asked first. Each row is set once and looked at again at every load of a world. These rows are now scored on the game's own thread, as our worker takes only functions of the game.

Not weighed: `FollowGallop`. A galloping horse pushes it on others, nobody chooses it. Fewer gallops mean fewer followers.

Not added: people who offer the bottle by themselves. The game has that already: a family with a horse has the need `LookAfterHorse`, and the person's own bottle order offers 75 for it, weighed by the animal's hunger.

Works with and without `foallabour` (docs/12741), which takes some of the same people out in the test of the order, and `petlierest` (docs/12774), which makes pets lie down more often. Who can be reached at all is not asked here.

## Test

`foalsupper-force`, `petgetup-force` and `pettired-force`, Sunset Valley. Each makes its own animals and people in the played family on the home lot and asks the game's own scoring.
