# 7102. Becoming and being a PlantSim (six switches, 2026-12-22)

Status: built from code, NOT RUN in game. Source `mods/ts3fixes/src/PlantSimTurn.cs`, checks in `PlantSimTurnChecks.cs`. Each fix has its
own switch. A swap goes in, with an original stub, only when its switch is on at load. No tuning value changes and no player order is
touched. They apply to all Sims (docs/1024).

| Switch | Tuning | Default | Counters (would / fixed / errors) |
|---|---|---|---|
| `plantwoohoonull` | `kPlantWooHooNull` | on (EA bug fix) | 60040 / 60041 / 60042 |
| `poisonkissturn` | `kPoisonKissTurn` | on (EA bug fix) | 60043 / 60044 / 60045 |
| `occultcanbecome` | `kOccultCanBecome` | on (EA bug fix) | 60046 / 60047 / 60048 |
| `planthaircolor` | `kPlantHairColor` | on (EA bug fix) | 60049 / 60050 / 60051 |
| `plantoutfitwait` | `kPlantOutfitWait` | on (EA bug fix) | 60052 / 60053 / 60054 |
| `plantsprinkler` | `kPlantSprinkler` | on (improvement) | 60055 / 60056 / 60057 |

60058-60059 are spare. All code claims below are [verified, decompiled and shipped tuning].

## plantwoohoonull

Try for Baby with a PlantSim gives a forbidden fruit. `Pregnancy.StartInternal` then returns true, although no `Pregnancy` exists. Six places
go on to give the baby a trait through `SimDescription.Pregnancy`, which is null:

| Place | How often |
|---|---|
| Tree house | every time, when the active Sim is one of the two |
| Shower | 30% |
| All-in-one bathroom | 25% |
| Hot tub, leaf pile, sauna | when the trait roll says so |
| Sauna, "try for boy" or "girl" | every time |

The script error comes in the middle of the WooHoo and resets the Sims. EA tests for null in one place only, the bed (`WooHoo.cs`).

Fix in the one method that all of them share: `Pregnancy.Start` gives the fruit and then says "no pregnancy". All 26 calls were read. For
the rest it changes this:

- the conception sound plays once. It played twice, because EA's fruit branch has its own;
- a daycare family with a PlantSim parent gets a child, as EA's code does when no pregnancy starts. It had none;
- the story action that adds a baby does not start a romance between a PlantSim and a Sim that is not its partner. There is no baby either way.

## poisonkissturn

When the Poisoned moodlet ends, EA tests only that the Sim is no PlantSim yet, rolls 15%, and starts the change. A vampire, witch, alien or
SimBot plays the whole scene and stays what it was, because EA's `CanAdd` refuses it. A pregnant Sim does turn, which EA forbids for the
fruit and for the infection. Fix: the tests of the infection moodlet (`BuffBotinitusMinorous`) and EA's own `CanAdd` come first. A Sim that
cannot turn gets EA's other branch, the nausea. The chance does not change.

## occultcanbecome

`CanBecomeWerewolf`, `CanBecomeWitch` and `CanBecomeFairy` list the older occults, but not PlantSim, Mermaid, Time Traveler or alien.
`CanBecomeVampire` leaves out PlantSim. The story actions that add an occult to a townie pick such a Sim, `AddOccultType` refuses it, and the
action is wasted. "Ask to turn" can show for a PlantSim too. Fix: the four tests also say no when `OccultBaseClass.CanAdd` would refuse the Sim
for good, because it has an occult or is an alien. A restore after a trip (`ignore...Check`) is left as it is.

## planthaircolor

Each trip restores the occult, and `OnAddition` then rolls a new green for the hair colour of the Sim. Outfits keep the old green, new outfits
and children get the new one. Fix: on a restore the colours go back to what they were. A dye the player chose stays too.

## plantoutfitwait

Turning and the cure wait for the new outfit in a loop of up to 50,000 sleeps of 10 ticks, about nine Sim days by EA's clock (2,250 ticks an hour). The loop ends when the engine calls back.
`CASUtils.RegisterCallback` keeps only the first callback of a Sim. So when another outfit change of the Sim is still open, this one is never
called. During the turn the game cannot be saved either. Fix: a check each minute sees that the callback is missing, drops the open change with
EA's `AbortOutfitDelayedSwap` (EA's own clothes helper does the same when it starts), and ends the wait. EA then puts the outfit on itself.

`transformlateswap` (docs/6101) is the same family for transformations. It changes no method used here.

## plantsprinkler

EA waters PlantSims in the bath, shower, pool, hot tub, slip slide, sea, rain, puddles and water balloon fights. The data for playing in the
sprinkler has 120 hydration an hour for mermaids and nothing for a PlantSim. Fix: a PlantSim gets the same number, read from EA's data.

## Read and left alone

| Part | Result |
|---|---|
| Temperature (`SimTemperature`, all of it) | Clean. PlantSims are not in EA's list of occults with full temperature, so theirs stays between -25 and 25. They cannot tan (50), burn (75), get frostbite (-95) or freeze. EA's design. |
| Tan moodlets on PlantSims | No case, for the same reason. The tanning booth refuses them. |
| Leaves around the feet after a plain load | Clean. The callback is saved with the Sim (`RoutingComponent.mOnRoutingTravellingEvent`, `OnRouteActionsFinished`). An effect that was running when the game was saved is dropped at the end of the next walk. |
| Dive well | It gives water already (Hygiene 40 in its data). |
| The 1.5 bonus of the shower in the all-in-one bathroom and the outdoor showers | No number of EA's for these, and the outdoor showers already fill twice as fast as the indoor one (800 against 400). |
| Being splashed from the tree house | EA gives mermaids nothing either. |
| Sonic shower and deodorant fill the water need | It is Hygiene underneath, and nothing shows what EA wanted. |
| Photosynthesize and Talk to Plant count for wishes when cancelled | Many EA actions do. The event is sent inside the action, so only a swap of the event sender that runs all the time could change it. |
| The rain test in `SimUpdate` asks for rain before it asks for a PlantSim | One cheap test every two minutes inside a very large method. |
| An infected Sim that travels | Fixed already by `travelbuffsideeffects` (docs/2041). |
| One colour object for all hair slots | False. EA's setters copy it. |

## What "fixed" counts

`fixed` goes up only after the hook has read the changed state back. When it is not there, `errors` goes up instead. Read back: the throw-up action was accepted
by the queue (its own test can refuse it, as it can for EA), the hair colour, the ready flag with no outfit change open, the water motive.
`plantwoohoonull` and `occultcanbecome` change an answer only.

## Works with

- `asktoturnself` (docs/6602) fixes which Sim "Ask to turn" tests. It calls EA's tests, which are right for PlantSims with this fix.
- The needs of PlantSims after Frozen Solid and others are docs/7100, the cures are docs/7101. The hooks on `OccultPlantSim` chain.

## Proof status

Forced repros `<switch>-force`, each with queue `force-<switch>-1222` and agent step `<switch>_force`:

| Repro | What it does | Off | On |
|---|---|---|---|
| `plantwoohoonull-force` | `Pregnancy.Start` for an NPC PlantSim and another NPC | yes, and nobody is pregnant | no, one fruit |
| `poisonkissturn-force` | ends the Poisoned moodlet of a vampire, chance 1 | starts to turn | does not |
| `occultcanbecome-force` | EA's four tests on a PlantSim | four times yes | four times no |
| `planthaircolor-force` | restores the occult | another green | the same |
| `plantoutfitwait-force` | turns an NPC while another outfit change is open | still waits after two hours | done |
| `plantsprinkler-force` | EA's start of playing in the sprinkler | no water | 120 an hour |

Not forced: the script error itself in the six places, the story actions, the cure's wait.

Repro built, not yet run in game.
