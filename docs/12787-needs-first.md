# 12787. Animals that choose by their needs (2027-01-02)

Status: first game run on 2 January 2027 (run multi-29d): `pettired` passed, `foalsupper` was half shown, `petgetup` gave no result. Both checks were repaired and PASSED the same day, both arms (run multi-29e). The correction of `pettired` for horses in want of a run (last section) is built, not yet run in game. Source `mods/ts3fixes/src/PetNeedsWise.cs`, checks in `PetNeedsWiseChecks.cs`. No tuning file changes, nothing new in a save. Mutation run: skipped.

| Switch | Default | Counters |
|---|---|---|
| `foalsupper` | on | 125990-125993: offers the fix would weigh (off) / weighed (on) / errors / people left out (on) |
| `petgetup` | on | 126000-126003: offers held back from a pet in need (off) / pets let up (on) / errors / offers held back because the pet was let up within the hour |
| `pettired` | on | 126010-126012: offers the fix would lower (off) / lowered (on) / errors |

## What happens

- **The foal's bottle** (`Sim.BottleFeedFoal`, the foal's own order): it offers hunger 7, a very small number, and its test asks only for a human who is a child or older. In 64 family days of long runs 367 of 443 such orders were over at once and 42 fed the foal. Read in the code to the end, there are two different failures:
  - Asleep or in a car: `BeginSocialInteraction` returns false in the same moment, with the result `SocialNotAvailableOnTarget` and no exit reason. Nothing is remembered and the foal asks again. The same happens when the person's half is refused by the common tests (labour, zombie, fire, a show), with `FailedToPushSocialB`.
  - On an order of the player: the person's half waits in the queue and the foal stands beside for up to 15 minutes (`kNumMinToWaitOnPreSync`). That is a wait, NOT one of the quick ends.
  - So the quick ends fit sleeping people best. That is still an inference for the long runs, as no log names the person. The game run of 2 January 2027 fits it (switch off): the real order to a sleeping woman was over after 0.03 minutes with `SocialNotAvailableOnTarget`, the one to a busy woman after 37 minutes without a meal, and the free woman fed the foal (hunger 93 after 44 minutes). The sleep is the game's mark on a standing Sim.
- **Lying down** (`PetSurfacePosture.GetAutonomyScoreMultiplierForInteraction`): a dog or cat that lay down on the floor by itself scores 0 for 60 minutes on everything it cannot do lying, also on its bowl and the way out. Only a lie-down by free will has that hour (`LayDownHere.Run`). One ordered by the player has none, neither has a place on furniture, in a pet bed or in a pet house.
- **Running about** (`Sim.RunAround`, `Sim.GallopAround`): these only burn energy. The game offers them at every hour; its test stops a dog or cat only at the tired moodlet.

## The fix

- `foalsupper`: a scoring function on the tuning row of the foal's order, set in memory. 0 for a person who is asleep, in a car, riding, on an order of the player, feeding another foal, or refused by one of the game's own two tests. 0 for a foal with hunger above 40. Otherwise the game's number times 2 at hunger 20, rising evenly to 8 at -40 and below, and at least 4 between 18 and 23 h below 20.
- `petgetup`: with hunger below -35, bladder below -30 or a need in distress the hour ends as the game itself ends it. At most once an hour for each pet, so an empty bowl does not make it rise and lie down all the time. What it does then is its own choice.
- `pettired`: x0.25 from 23 to 5 h (not for a cat with energy above 50), x0.25 with energy below -20, 0 below -50, x0.5 from 12 to 15 h for elders. The lowest counts. A horse whose need to run (`HorseExercise`) is below -60 is weighed differently: the night does not count, and energy from -20 to -50 gives x0.5 in place of x0.25. Below -50 it stays 0, and the elder's midday stays x0.5. The game's own 0.3 for animals of other families stays. Nothing becomes more attractive.

A function that is on a row already is kept and asked first. Each row is set once and looked at again at every load of a world. These rows are now scored on the game's own thread, as our worker takes only functions of the game.

Not weighed: `FollowGallop`. A galloping horse pushes it on others, nobody chooses it. Fewer gallops mean fewer followers.

Not added: people who offer the bottle by themselves. The game has that already: a family with a horse has the need `LookAfterHorse`, and the person's own bottle order offers 75 for it, weighed by the animal's hunger.

Works with and without `foallabour` (docs/12741), which takes some of the same people out in the test of the order, and `petlierest` (docs/12774), which makes pets lie down more often. Who can be reached at all is not asked here.

## Test

`foalsupper-force`, `petgetup-force`, `pettired-force` and `pettiredrun-force`, Sunset Valley. Each makes its own animals and people in the played family on the home lot and asks the game's own scoring.

First game run on 2 January 2027 (run multi-29d, together with the tests of other fixes, one start of the game, one home):

| Test | Switch off | Switch on |
|---|---|---|
| `pettired-force` | BROKEN, as wanted | FIXED, passed |
| `foalsupper-force` | BROKEN, as wanted; real orders as above | no result: "the free woman is not free" |
| `petgetup-force` | no result: the dog sent by the player did not lie down | not reached |

Both failures are of the set-up. They say nothing for or against the two fixes.

- `foalsupper-force`: the third woman had something in her queue or slept when the check looked. What it was is not known, the check did not print it. A talk begun by somebody of the family is only a guess. Now the check names what she has to do, takes it back, waits until she is free (30 seconds at most) and measures again when she, or the woman who is to be busy, was given something meanwhile, three times at most.
- `petgetup-force`: the log has no walk of that dog for its order, and every walk on an order of the player writes a line there. So it never set out. That the game refused the spots is likely but not proven. One possible reason: the check clicked at the height of the bare terrain, which can lie under the floor of the yard. Now it clicks at the height of the floor the dog stands on, tries 24 spots in place of 16, and prints why each spot was refused, both heights, and how each order ended. An order that does not end in 60 seconds is taken back, so that the next does not wait behind it, and the whole lying down stops after 240 seconds: the harness asks for 400 seconds only, and the reasons must reach it.
- `petgetup-force` also lets an animal lie down again that was pushed up by another one walking past, and gives no result when one stands up while it is measured. In the log that dog was pushed aside by the cat.

What counts as passed was not changed. `foalsupper-force` and `petgetup-force` have not been run again since.

## Second run (2027-01-02, multi-29e)

Sunset Valley, in one game together with other pull requests. Verdicts off BROKEN, on FIXED, no errors counted.

| Switch | Off | On |
|---|---|---|
| `foalsupper` | A hungry foal wants a sleeping woman, a busy one and a free one alike, and wants the bottle when it is full too | Only the free one, eight times as much when very hungry, and no bottle when it is full |
| `petgetup` | A dog and a cat that lie down do not want the full bowl for the rest of the hour, hungry or not | Both get up when hungry or when they have to go out. Without a need they stay, and a dog you sent to lie down is as before |

## Horses in want of a run (2027-01-02, built, not yet run in game)

The fault was in our own first rule. It lowered the gallop at night and for a tired horse without looking at how much the horse needs to run. For dogs and cats running about cures nothing, but for a horse the gallop is the main cure of `HorseExercise` by free will (any walk, trot or jump fills it a little too), and the Restless and Frustrated moodlets start no search for a cure. The rule weakened exactly that gallop: four times less attractive, not impossible.

Seen in a long run of 2 January 2027: one horse was below -60 for 13.2 hours. About 6 of them lie between 23 and 5 h. She was awake and out of the stall at 3:01, and her gallop began at about 5:45, soon after the night rule ends. That the rule held her back is likely, not proven: the log does not have her energy at night.

| Horse at 2 h | First rule | Now |
|---|---|---|
| energy 20, exercise -80 | x0.25 | x1 |
| energy 20, exercise -55 | x0.25 | x0.25 |
| energy -30, exercise -80 | x0.25 | x0.5 |
| energy -30, exercise -55 | x0.25 | x0.25 |
| energy -60, exercise -80 | 0 | 0 |

`pettiredrun-force` measures this table. Both arms have the switch on; the first one puts the first rule back for the check only (step `old`), as with the switch off the game's own number counts and the fault of our rule cannot show. A dog and a cat at 2 h stay at x0.25 in both.

`pettired-force` now holds the exercise at -55 in place of -60, to stay clear of the limit, so it has to run again too.

Not covered: the rest of the time below -60 seems to come mostly from long naps in the box stall, where orders outside score 0 until the Restless moodlet at -61. Shut legs in a gallop are harmless and were left alone. Ridden horses, orders of the player, the stress moodlets and the stall are decided by the game as before.
