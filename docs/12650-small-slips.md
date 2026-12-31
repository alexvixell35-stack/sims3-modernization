# 12650. Four small slips (2026-12-31)

Status: built from code, NOT RUN in game. Source `mods/ts3fixes/src/SmallSlips.cs`, checks in `SmallSlipsChecks.cs`. No tuning file changes, nothing new in a save.
Four bugs of the game. Mutation run: skipped.

| Switch | Default | Counters |
|---|---|---|
| `ropeoccultname` | on | 121234-121236: blank names (off) / filled in (on) / errors |
| `harpwishdone` | on | 121237-121239: wishes that cannot come true (off) / thrown away (on) / errors |
| `cheermeasured` | on | 121243-121245: repeats offered (off) / greyed out (on) / errors |
| `gaterideend` | on | 121246-121248: choices skipped (off) / made at random (on) / errors |

## ropeoccultname

The velvet ropes list the kinds of Sims to let in. `OccultManager.GetPluralOccultName` has no word for werewolves and imaginary friends, so the menu shows "Allow" with nothing after it. The fix uses the singular name.

## harpwishdone

The wish and the challenge to learn a new laser harp composition compare the Sim's pieces with the number of *guitar* pieces. The harp has one less, so a Sim who knows them all still gets a wish that cannot come true. The fix throws it away.

## cheermeasured

"Measure Cheerfulness" is to be blocked for a Sim who has the moodlet Cheer Measured, but the game never gives that moodlet. The opportunity counts each Sim once, so a second measurement of the same one is for nothing. The fix asks the opportunity and greys the action out with the text of that moodlet.

## gaterideend

A ride through the Dimensional Gate goes on by three choices the player makes. For a Sim who cannot be selected the game skips them without going on. After a change of household the rider stays invisible and the gate taken. The fix lets such a rider choose at random; the game's own `DecisionMaking` says how it ends.

## Test

`ropeoccultname-force`, `harpwishdone-force`, `cheermeasured-force` and `gaterideend-force`; the last calls the choices without a whole ride.
