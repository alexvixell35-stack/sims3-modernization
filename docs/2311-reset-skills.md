# 2311. An NRaas Sim reset makes the Sim learn slower for good

Switch `resetskills`, on by default. Code: `mods/ts3fixes/src/ResetSkills.cs`. Seen with NRaas Overwatch 123 and the installed MasterController.

## What the player sees

A Sim is reset, by hand with MasterController or at night by Overwatch (Sims stuck in an elevator, for example). Afterwards:

- what the Logic skill gave to the learning speed of the Sim's other skills is gone.
- a moodlet such as Pumped or Zen stays on the Sim, but no longer helps. When it ends, the Sim learns slower than before it, and this is saved.

## Cause

Each Sim has a list of learning speeds per skill (`SkillManager.mSkillModifiers`). Traits, Logic levels and moodlets add their share when they come
and take it away when they go.

The mods' `ResetSimTask.Perform` puts the moodlets back and then calls `ResetSkillModifiers`. That makes the list new, from the traits and each
skill's `OnSkillAddition`. Logic adds its share only when it gains a level, so it does not come back. The moodlets' shares are gone too, and each
moodlet still takes its share away at its end. Overwatch repairs only values below -1 or above 2.

## Fix

The fix keeps the speeds from before the reset and puts them back after it. It leaves the result of the reset alone when

- a speed was below -1 or above 2 before. That is what Overwatch itself takes for broken.
- a moodlet that changes the speed did not come back.
- a speed was lower before the reset and no such moodlet was there. That is an old loss, and the reset repairs it.

The reset makes the moodlet of a skill potion without its skill, so the potion stops working. The fix gives the moodlet its skill again.

Losses already in a save are not repaired.

## Test

`resetskills-force`, Steam 1.67 with simler90's core loaded. A town Sim gets Photography, Martial Arts, then Logic 5, then Pumped and Zen. Then the
mod's own reset runs, and the moodlets are removed. Overwatch and MasterController gave the same numbers, each on another Sim.

| learning speed | before | with the moodlets | after the reset | moodlets over |
|---|---|---|---|---|
| Photography, without the fix | 0.165 | 0.165 | 0 | 0 |
| Athletic, without | 0 | 0.200 | 0 | -0.200 |
| Martial Arts, without | 0.165 | 0.415 | 0 | -0.250 |
| Photography, with `resetskills` | 0.165 | 0.165 | 0.165 | 0.165 |
| Athletic, with | 0 | 0.200 | 0.200 | 0 |
| Martial Arts, with | 0.165 | 0.415 | 0.415 | 0.165 |

Not tested: the skill potion, Plumbots with a learning chip (the reset drops the chip's share until the next load; not handled here), and the
same code in NRaas Register, Career and Traveler.
