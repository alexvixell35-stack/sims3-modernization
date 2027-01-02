# 2328. Birthday notices with NRaas Overwatch, and Life Fruit plants from unicorn fertilizer

Code: `mods/ts3fixes/src/SmallKeeps.cs`. Two switches, on by default.

## `birthdaynotice`

Just after midnight the game sets an alarm for the morning: "the birthday is coming" in the last two days before one, and "graduation is coming" in the last
four days of a teen. NRaas Overwatch checks every four hours for age alarms of Sims who are too young to age, and cancels all of them with the game's own
call. One check always falls between midnight and the morning, so the birthday notice never comes.

The game's call leaves the graduation alarm alone. `agingalarmcancel` (docs/588) made it take that one too, so with Overwatch the graduation notice was lost
through this mod.

The fix keeps both alarms during Overwatch's check only. Everything else the check removes is still removed.

## `lifefruitseed`

Unicorn fertilizer can turn a growing plant into a Life Fruit plant. The game plants the new one from a seed and destroys that seed in the same step. A plant
keeps its seed for as long as it lives, and at the end of every load the game deletes plants whose seed is gone. So the Life Fruit plant is there until the
next load.

The fix gives the plant a seed right after the fertilizing. The check at the end of a load does the same for a Life Fruit plant made before the fix. Plants
already deleted do not come back.

## Test

`smallkeeps-force`, Steam 1.67, Bridgeport, simler90's core and NRaas mods loaded, one start of the game.

| | off | on |
|---|---|---|
| a teen a day and a half before the birthday, real night with the real check of Overwatch: birthday notice shown in the morning | no | yes |
| the same teen: graduation notice shown | no | yes |
| a Sim fertilizes a tomato, chance for Life Fruit set to 1: the new plant has a seed | no | yes |
| the plant is there after the check the game makes at the end of a load | no | yes |
| a plant made with the switch off, then the same check with it on | | there, with a new seed |

Not run: a real save and load of the plant (the test calls the check the load makes), a fertilizing at the game's own chance, EA 1.69.
