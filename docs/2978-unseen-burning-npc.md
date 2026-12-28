# 2978: An NPC that burns where nobody sees it

2026-12-28. Code: `mods/ts3fixes/src/BurnUnseen.cs`. Switch `burnunseen`, on by default. Test: `burnunseen_force`, repro
`burnunseen-force`.

An NPC that catches fire on a lot without a Sim of the player burns on until the game is closed. In two runs of 50 minutes on Icopolis the
same NPC ran around burning on one community lot the whole time.

## 1. Cause

**[decompiled]** `BuffOnFire.OnTimeout` kills the Sim when its time is up, if `Sim.CanBeKilled` agrees. For an NPC that is only so on a
lot where a selectable Sim is: EA lets nobody die out of the player's sight. `OnTimeout` still notes that the time was up. `OnRemoval`
then sees a Sim that cannot be killed and whose time is up, and sets it on fire again for one minute. After that minute the same happens
again.

For a Sim of the player that makes sense: a pregnant Sim, for example, burns until somebody puts the fire out. For an NPC out of sight
nobody comes. It stays in `OnFirePanic`, and every minute it lights the ground with a chance of 10 %. When a Sim of the player comes to
the lot later, the NPC dies in front of it.

## 2. Fix

The hook asks before EA's `OnTimeout` whether the Sim is an NPC that cannot be killed at that moment. Afterwards it takes the note "time
is up" back. EA's own code then takes the fire away as it does for a Sim that was put out: no more panic, no new fire. A Sim that can die
there and then, and every Sim of the player, is left to EA.

simler90's core mod does not change this class.

## 3. Test

In game (2026-12-28, Bridgeport, simler90's core loaded): a new NPC on a community lot without a Sim of the player burns for one minute.

| Time of the fire is up | Switch off | Switch on |
|---|---|---|
| set on fire again | yes (BROKEN) | no (FIXED) |

`Sim.CanBeKilled` is false in both arms, so the NPC is in the case that EA repeats. The test calls `Autonomy.Update` for the NPC, as the
autonomy manager does when the turn of a Sim far away comes. In an earlier run without that call the first turn came after 29 minutes, with
the same result in both arms.

## 4. Saves

Nothing is written. An NPC that already burns in a save stops at the end of its current minute.
