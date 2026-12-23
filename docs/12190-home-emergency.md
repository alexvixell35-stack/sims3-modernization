# 12190. When things go wrong at home (2026-12-22)

Status: built from code, runs in game see Repros. Source `mods/ts3fixes/src/HomeEmergency.cs`, checks in `HomeEmergencyChecks.cs`. A swap is installed, with an
original stub, only when its switch is on at load. No tuning value changes. All code claims are [verified, decompiled] unless marked
otherwise.

**What the 40 percent mean.** EA's comment says "% chance that each object may break while party is on". It does not say how often. "Once per party for each object, at its first use" is our reading of it. The other reading, 40 percent at every use, would still break nearly everything.

**Numbers.** From the shipped tuning: 40 for the kegger, 3.0 for a wild party, 0.15 for a dormitory. Lucky and unlucky moodlets and the dormitory change the chance as before. The hunger value a pregnant Sim is put back to is EA's own. Two numbers are ours: 5 cm, for "the same spot" on a table, and 20 cm, for "not on the floor" (`stolenputback`).

**Two methods we already hook.** `RepairableComponent.UpdateBreakage` and `Motive.MotiveDistress` have a hook of ours from earlier releases. The new code is asked first there. Both hooks are installed whatever the switches say, so the new switches work with the default settings. The old bodies stay as `BreakHook_v036` and `DistressHook_v036`.

| Switch | Default | Counters (would / fixed / errors) | What it does |
|---|---|---|---|
| `partybreak` | on | 112200 / 112201 / 112202 | at a juice kegger each object gets EA's 40 percent once, at its first use |
| `malepregsafe` | on | 112203 / 112204 / 112205 | a man who carries an alien baby cannot be killed, like every other pregnant Sim |
| `stuffback` | on | 112206 / 112207 / 112208 | "Stuff Taken" goes when everything the burglar took is back |
| `stolenputback` | on | 112209 / 112210 / 112211 | returned goods stand where they stood, when the place is still free |
| `puddlestep` | on | 112212 / 112213 / 112214 | a leak on a blocked tile tries each tile beside it from the right place |

112215-112229 are spare.

## partybreak

- Cause: the value 40 is described as "% chance that each object may break while party is on", but EA multiplies the usual chance by it, on top of the wild party's factor of 3. A usual chance of 1 percent becomes 120.
- When: Any use of a breakable object past its unbreakable hours, on the lot of a juice kegger: it always breaks.
- Fix: the first use of an object at a kegger has 40 percent, or the usual chance x 3 when that is higher. Every later use at the same party has the usual chance x 3, as at any other wild party. The list of objects is not saved: after a load in the middle of a party each object has its 40 percent again. The released switch `kegbreakage` already keeps the keg's factor off parties without a keg.

## malepregsafe

- Cause: EA spares pregnant Sims, but looks only for the pregnancy record. A man after an abduction has only the moodlet. EA's cold and heat test, a few lines below the hunger test, does look for the moodlet.
- When: A man carries an alien baby and starves, dies of thirst, drowns or is electrocuted. The baby is lost with him.
- Fix: `Sim.CanBeKilled` answers no for him, which covers every death that asks it. When hunger or thirst reaches the end he is put back to EA's value for a pregnant Sim. Death of old age stays. In a pool he still gets EA's normal drowning moodlet and does not climb out by himself; he just does not die.

## stuffback

- Cause: the burglar gives the moodlet to the whole household for each item. When he is caught, the goods go to the family inventory and nobody takes the moodlet off. EA's two other ways to give back stolen things do.
- When: The burglar is caught by the police, by a pet or by a Sim, and the goods are returned.
- Fix: after the return the moodlet is taken off every Sim of the household, but only when it came from the burglar and only when every piece is back. A moodlet from another thief stays, and so does this one when a piece no longer exists. Stolen fruit does not count.

## stolenputback

- Cause: the goods only go to the family inventory, up to ten pieces, and the player has to put each one back by hand.
- When: The burglar is caught after he took something.
- Fix: a stolen object is only hidden and keeps its position. If the slot at that spot, or the floor, is free, it is shown there again; otherwise it goes to the family inventory as before. An object that stood on a table that is gone or has moved goes there too: without a free furniture place at its spot, nothing that hangs more than 20 cm above the floor is put back. The user of this fork decided on 2026-12-23 that the game should work this way, so it is ON by default. The player loses nothing: what finds no place is in the family inventory. The step for a missing table is newer than the run below and not tested in game; `stolenputback-force` has a case for it now: a second table is destroyed after the theft, and the thing that stood on it must be in the family inventory.

## puddlestep

- Cause: when the tile cannot hold water, EA steps to a tile beside it, and when that one is no use it tries the next direction from there and not from the first tile. The case of a full tile, just above, steps back.
- When: A leak under or behind furniture, when the first tile tried is wet or blocked: the water lands off to one side or no puddle comes.
- Fix: each direction starts from the blocked tile. Order, limits and all other cases are EA's.

## Overlap

- `fix/careernews1222` also hooks `AgingManager.AgeTransitionWithoutCake`. The hooks have different classes and stack, in any order.
- `malebirthrepush` (#1599) mends the birth of such a baby, not the death of the man.
- simler90's core mod changes none of the methods hooked here.

## Looked at and left alone

- `thawfamily` (family members thaw a frozen Sim by themselves) is not built: EA's tuning already advertises `ThawOut` strongly to everybody at home, so there is no fault to mend. Read in code only.
- The marks where stolen things stood call Sims for four hours, often while the family sleeps. That is a choice of EA's, not a clear fault.
- A pet that notices the burglar wakes the whole household, also members who sleep on another lot. Not followed further.

## Repros

`<switch>-force` (agent step `<switch>_force`, ops setup, trigger, read, undo), queues `force-<switch>-1222`. Expected: off
`verdict: BROKEN`, on `verdict: FIXED`, errors 0.

`stolenputback-force`: Run r22-new3e (2026-12-23) with the old default: off BROKEN, on FIXED.

First run in game (2026-12-23): `stuffback-force` stopped with the switch on, because the moodlet went although one thing was missing. That was the test: it destroyed the thing in the same call, and `Destroy` drops the object only after the call, so the thing still counted as there and went into the family inventory. It is now destroyed in the setup. `stuffback` has no result with the switch on yet. `puddlestep-force`: the 23 fixed leaks shown with the switch off are from before it was switched off; the counters run from the load. The verdict counts from the trigger (fixed 0 off, 40 on).
