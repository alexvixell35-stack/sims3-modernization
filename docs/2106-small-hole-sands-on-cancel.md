# 2106. Tomb hole inspect spends Sands of Understanding on cancel (sandsoncancel)

2026-12-19, default on. Passed in game on 2026-12-27 (`sandsoncancel-force`). Native code untouched.

## 1. The bug [verified, decompiled]

`SmallHole+Inspect.Run` (World Adventures holes in walls and floors) removes the hole's `SandsOfUnderstandingComponent` right after the route, before `StandardEntry` and before the inspect loop. On the hole, the Sands do only one thing: after a full inspect they skip the bugs-on-hand roll. If the inspect is cancelled (player cancel, or an exit reason during `DoTimedLoop`), Run plays "Exit - Nothing", and the Sands and their glow are gone with nothing gained.

Every sibling spends them only on success: `DiveWell.Dive` after the dive loop succeeded, `RubblePile` when the pile is cleared, `TombTrap.Disarm` on `Outcome.Success`, and `TreasureChest` on open.

## 2. The fix

`sandsoncancel` (`kSandsOnCancel`, on; `SandsOnCancel.cs`, hook `SocHook` around `Inspect.Run`). Before EA's Run, it notes whether the hole has Sands, the time left on their glow alarm, and the actor's `TombStats` holes-inspected count, which EA raises only after a full inspect. After Run, if the Sands are gone and the count did not move, the component is added back the way `SandsOfUnderstanding.Use` adds it, and its glow alarm is set to the time it had left. A full inspect is left to EA.

No Sim and no save data changes beyond the hole's glow, so there is no `hh` twin. A reset during the inspect puts nothing back.

Counters 10107-10110: put back / spent on a full inspect / left to EA (off) / errors. Check: `Ts3Fixes.Fixes.SandsOnCancelCheck` (decision with controls, live members).

## 3. In game

`sandsoncancel-force` (Bridgeport baseline save, 2026-12-27, a build with the open fixes of 100 other PRs): a new hole in the floor beside the active Sim, Sands on it, EA's own Inspect.

| | cancelled at the hole | not cancelled |
|---|---|---|
| switch off | glow gone (**broken**) | glow gone |
| switch on | glows again (**fixed**) | glow gone, as it should |

Not checked in a tomb, nor the time that is left on the glow.
