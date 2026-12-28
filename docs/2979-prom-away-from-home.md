# 2979: The prom of a teen who is not at home

2026-12-28. Code: `mods/ts3fixes/src/PromAway.cs`. Switch `promaway`, on by default, beyond EA. Test: `promaway_force`, repro
`promaway-force`.

A teen of the played household goes to the prom only when it stands on the home lot at 17:00. If it is still in the park or with a friend
after school, it misses the prom, and nothing tells the player why.

## 1. Cause

**[decompiled, seen in a run of four days on 2026-12-28]** An hour before the prom `PromSituation.PushAllNpcTeensToLocation` sends every
teen of the town to the school, wherever they are. It leaves out the Sims of the played household. For them a limousine comes at the same
hour, and its list of riders (`GetSimsRequiringCarpool`) is made of the teens who are on the home lot. A teen of the household who is
somewhere else is on neither list.

In the run a teen took a nap in the park after school. The limousine did not take it, four other teens danced, and it stayed in the park
until the night.

## 2. Fix

After EA has sent the teens of the town, the teens of the household who are not at home get the same "Go to Prom". It has the priority
that EA gives to a played Sim when the limousine arrives (`ForcePushPriority`): below an order of the player, which comes first, and above
what the Sim does on its own. A teen at work, in boarding school or already on the way is left alone. A teen at home still waits for the
limousine.

## 3. Test

In game (2026-12-28, Bridgeport, simler90's core loaded):

| Switch | A teen in the park, an hour before the prom | Control: a teen at home |
|---|---|---|
| off (EA) | is not sent (BROKEN) | waits for the limousine |
| on | gets "Go to Prom", once, also when EA asks twice (FIXED) | waits for the limousine |

## 4. Saves

Nothing is written.
