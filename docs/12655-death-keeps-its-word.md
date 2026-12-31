# 12655. Death keeps its word (2026-12-31)

Status: proven in game 2026-12-31 (forced run solo-2368a and solo-2368b). Source `mods/ts3fixes/src/ReapFair.cs`, checks in `ReapFairChecks.cs`. No tuning file changes, no new kind of thing in a save.
Three bugs of the game. Mutation run: skipped.

| Switch | Default | Counters |
|---|---|---|
| `unluckydive` | on | 121320-121323: Unlucky divers who died (off) / sent back (on) / errors / brought up because the game's own way up had failed |
| `rantgrace` | on | 121326-121328: first deaths by ranting that were final (off) / warned (on) / errors |
| `deathreactionend` | on | 121332-121334: death reactions left on (off) / ended (on) / errors |

## What happens

- **Unlucky under water.** Death always sends an Unlucky Sim back, except for old age (`GrimReaperSituation.ReapSoul.Run`). The reaping of a diver (`ReapSoulDiving.Run`) is code of its own and asks only for a Death Flower. An Unlucky Sim who drowns while diving, or is taken by a shark, is dead for good.
- **Ranting.** The first death by ranting is a warning: the Sim comes back with a moodlet. That test stands only where Death and the Sim can play their scene together. When the scene fails (no room, no way), the game asks again for the Unlucky trait and the Death Flower, but not for this. The same is missing when the reaping is broken off (`ReapSoul.Cleanup`).
- **Mourning a living Sim.** A dying Sim who is reset before Death has made the grave lives on (`Urnstone.KillSim.Cleanup`). What makes others react to the death is left on. Those who react have no reason to stop, and whoever comes near starts too.

## The fix

The two places in question both know the Death Flower. So the Sim is lent one for the length of the reaping, and the game's own flower path does the rest: the scene, the way back to life, and for a diver the way to the surface with the swimming clothes. In the callback the game's own Unlucky or ranting text and moodlet take the place of the flower's. A Sim who has a flower keeps the game's behaviour.

The lent flower never becomes the Sim's own:

- A dying Sim counts as a townsperson (`KillSim.Run` sets `IsNeverSelectable`), and the game destroys nearly everything that is put into a townsperson's inventory. So the flower goes in with `Inventory.TryToAddTemporary`, the game's own add without that. If it is not in the inventory afterwards, that counts as an error and nothing is lent.
- It carries a mark: a quality level above the highest one of the game. The game reads that as Perfect. The mark is saved, so the flower is known again after a load, and a first ranter still gets the ranting text and moodlet.
- An unused flower is taken away when the reaping ends. If the reaper is destroyed in the middle, the cleanup of the reaping does it. As a last guard an alarm looks every five Sim minutes while a flower is lent, and once after a load. It takes the flower from any Sim who is not dying, and any flower that is out for four Sim hours.

The game's way up hangs on the diver's half of the scene. Where that half fails, the Sim is alive but stays faded out on the sea floor, also with a real Death Flower. With `unluckydive` the game's own way up is started then.

`deathreactionend` ends the reaction with the call the game uses in the other places where a Sim comes back.

Not covered: a Sim with the Unlucky trait and a real Death Flower still uses up the flower under water. On land he keeps it. A game that is saved in the middle of such a reaping and then played without these fixes leaves the Sim an ordinary Death Flower.

## Test

`unluckydive-force` and `rantgrace-force`: one extra Sim in the active household is killed with the game's own call. The game's reaper comes, is sent to her at once, and reaps her in full. Forced: the diving posture on land, because the reaping asks only for the posture (Sunset Valley has no diving lot), and for the ranting an exit reason on the reaper when the scene is due. BROKEN and FIXED need the counter of the switch itself. If the game sent her back by its own way, or the scene did not fail, the line says SETUP and names the steps of the reaping. `deathreactionend-force`: one step with the game's own cleanup of a dying Sim, nobody dies.

A death on a real diving lot is not tested.

## Result (2026-12-31, runs solo-2368a and solo-2368b)

Sunset Valley, simler90's core installed. No errors counted. In solo-2368a `deathreactionend` did not judge (the test asked the wrong thing); solo-2368b repeats it with a repaired test, the fix itself is unchanged.

| Switch | Case | Off | On |
|---|---|---|---|
| `unluckydive` | An Unlucky Sim dies while diving; Death reaps her in full | Dead for good | Alive, no flower left behind |
| `rantgrace` | First death by ranting, the scene with Death fails | Dead for good | Alive, with the warning moodlet, no flower left behind |
| `deathreactionend` | A dying Sim is reset and lives | Others can still be made to mourn | The mourning has ended |

Forced: the diver dies on land with the diving posture, the ranter's scene is made to fail, and the third Sim is reset by the test. Not tested: a real diving lot. Not seen in a natural run.

Real save and load (run tl-reap1): saved while one Sim held the lent flower and another an ordinary one. After the load the lent flower was still known as lent, and some minutes later it was gone. The ordinary flower stayed. No errors.
