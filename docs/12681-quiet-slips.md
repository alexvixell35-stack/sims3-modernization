# 12681. Six small slips: sounds, a moodlet, pay, cheers, letters and tips (2027-01-01)

Status: proven in game 2027-01-01 (forced run solo-2394a, solo-2394b, solo-2394c, solo-2394d). Source `mods/ts3fixes/src/QuietSlips.cs` (checks: `QuietSlipsChecks.cs`). No tuning file changes, nothing new in a save.
Six bugs of the game. Mutation run: skipped.

| Switch | Default | Counters |
|---|---|---|
| `onceding` | on | 122190-122192: old sounds heard at a load (off) / silenced (on) / errors |
| `admiredone` | on | 122200-122202: looks in the mirror broken off (off) / no moodlet for them (on) / errors |
| `overmaxpay` | on | 122210-122212: sums with a step missing (off) / put right (on) / errors |
| `dartcheer` | on | 122220-122222: throws where one Sim could silence others (off) / each Sim asked (on) / errors |
| `letterpartner` | on | 122230-122232: letters refused for this reason (off) / accepted (on) / errors |
| `comedytip` | on | 122240-122242: tips without getting there (off) / not paid (on) / errors |

## What happens

- **Sounds at a load.** `StoveExpensiveV2.FoodDone` (also `StoveModern`) and `MinorPetBirdLarge.SpeechEventHandler` play a sound once and keep it in a saved field. `Sound.PersistPostLoad` starts every saved sound that still has a number, and only `Stop` takes the number away. Nobody calls it when these two are over. So the "food is done" ding and the last phrase of a talking bird come again at every load.
- **Admire Self** (`Mirror.AdmireSelf`, `VanityDresser.AdmireSelf`). `Run` adds `IAmBeautiful` without asking whether the loop came to its end. Gussy Up in the same class asks.
- **Job pay beyond the top level** (`Occupation.TryGetXpAndCash`). The loop is `i = 1; i < OvermaxLevel`, so the first level beyond the top pays nothing more and every later one pays one step (5 percent) too little. The loop for the goal of the same level (`XpBasedCareer.GetCurrentLevelGoalXp`) is `i <= mOvermaxLevel`. That the first level should pay more is our reading of it.
- **Dartboard** (`Dartboard.DoReactionsToThrow`). After the laugh of an evil or mean Sim stands `break`. It ends the loop over all Sims, so those after him show nothing, also party animals, who always cheer. The test for the thrower in the same loop uses `continue`.
- **Love letters** (`LoveLetter.DecideAcceptReject`). When writer and receiver are not both in this world, the liking needed is a sum. "The receiver has a partner" adds 25, without asking whether that partner is the writer. A couple needs 30, a flirt without ties 5.
- **Tip for a comedian** (`Sim.WatchComedyShow.SetWatchStates`). The answer of the walk to the tip spot is not looked at: the move is played and the money paid where the Sim stands. The same action at a DJ table (`DJTurntable`) asks.

## The fix

- `onceding`: when the world has loaded, the sound of these two fields is stopped. The load has just given it a new number, so the right one is stopped. Other sounds are not touched.
- `admiredone`: the moodlet comes only if the game's own loop says that it was finished: its 10 minutes are over, or the game ended it by itself. That also happens to a Sim far from the camera, earlier than that.
- `overmaxpay`: the game's own sum runs with the level counted one higher. Money already paid stays as it is.
- `dartcheer`: when a Sim who may laugh stands before another one, each Sim gets the game's choice by himself, with the game's own draws and lists. In every other case the game's own code runs.
- `letterpartner`: if the answer is no and the writer is the partner of the receiver, the sum is made again without that amount.
- `comedytip`: the Sim walks first. If he gets there, the game's own code does the rest and he walks back. If the way is blocked, nothing is paid, he watches on and can be told again. If you cancel it on the way, nothing is paid and the watching ends, as it did before.

## Not covered

- A bird that was talking in the very moment of the save does not repeat that phrase after loading.
- Single tasks of an active career (`TryGetXpAndCash` for a task) never paid more beyond the top level. That stays.

## Test

`onceding-force`, `admiredone-force`, `overmaxpay-force`, `dartcheer-force`, `letterpartner-force` and `comedytip-force`. No real save and load: the sounds are put in the state a load leaves, and the game's own step starts them. The career is a copy nobody has. The letter's three Sims have no body in this world, which is the same branch of the code as another world. The dartboard is asked directly, nobody throws. The tip is asked of the game's own watching action, but there is no show. Only the mirror is tested, the vanity dresser has the same code.

## Result (2027-01-01, runs solo-2394a, solo-2394b, solo-2394c, solo-2394d)

Sunset Valley, simler90's core installed. No errors counted.

| Switch | Case | Off | On |
|---|---|---|---|
| `onceding` | A stove bell and a bird's squawk in the state a load leaves | Both sound again | Both are quiet after the step of the load |
| `admiredone` | A snob is stopped at the mirror, then may finish | The moodlet comes after the stopped look too | Only after the whole look |
| `overmaxpay` | Interior designer, one promotion beyond the top level | 1240, as before it | 1301; two beyond: 1367 |
| `dartcheer` | 60 dart throws watched by a party animal | Reacts to 42 and 50 | Reacts to all 60, both times |
| `letterpartner` | A love letter to the own partner at liking 15 | No | Yes; still no at -20 and to somebody else's partner |
| `comedytip` | A tip for a comedian with no way to the spot | Paid and counted | Neither; a tip at a spot that can be reached is paid in both |

Forced. Not seen in a natural run.
