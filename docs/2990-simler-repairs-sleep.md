# 2990: simler90's nightly repairs of Sims did not finish under our spread-out lot clean-up

2026-12-29. Bug of ours, since v0.2.0. Players with simler90's core mod and `easpreadlots` (default on). File
`mods/ts3fixes/src/EaSpread.cs`. No new switch.

## What happens

simler90's core adds four repairs to the game's 3 AM lot clean-up. `easpreadlots` (docs/147) replaces that clean-up with a spread-out
one and calls the four itself. It used `MethodInfo.Invoke` for all of them. The game's script engine cannot put a task to sleep
that has such a call on its stack: `Simulator.Sleep` throws `NotSupportedException`. Two of the four sleep:

- `AgingFixHomelessPetsAndYoungsters` places homeless pets and children who are due for an age-up, so that they age. Placing one waits
  in `AgingState.PreInstantiateSim` for the new outfits. It threw at the first such Sim, so none of them ever aged.
- `FixMissingSims` gives residents without a Sim object one, and sleeps after each. It stopped after the first Sim: one per night.

The error was caught and written to our own short log only. The engine's log line `yieldrefuse: EA yield refused` names both
chains in 31 test runs since 2026-12-21.

## What the fix does

The two are called through a delegate, which the engine can put to sleep. The other two do not sleep and are called as before.

## Effect on saves

None by itself. In a town where the repair never worked, the Sims who are due age up in the first night.

## Test

`simlerextras-force` (needs simler90's core) makes up to three townie children or pets due for an age-up. It runs the repair as it was
called before, counts who aged, then runs it as it is called now.
Sunset Valley, one game, at noon so that the real night run does not age the test Sims, with simler90's core loaded (a private build of it
with more fixes, same repairs):

| Call | What the repair did | Toddlers who aged |
| --- | --- | --- |
| as before (`Invoke`) | threw `NotSupportedException` | 0 of 2, `verdict: BROKEN` |
| now (delegate) | returned | 2 of 2, `verdict: FIXED` |

The old call was also seen failing by itself in a normal run of the same town: four times in seven game days. Not run: `FixMissingSims` by
itself (same call, same cause).
