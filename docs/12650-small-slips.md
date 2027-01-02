# 12650. Four small slips (2026-12-31)

Status: proven in game 2026-12-31 (forced run solo-2354c). Source `mods/ts3fixes/src/RopeAndHarp.cs`, checks in `RopeAndHarpChecks.cs`. No tuning file changes, nothing new in a save.
Four bugs of the game. Mutation run: skipped.

| Switch | Default | Counters |
|---|---|---|
| `ropeoccultname` | on | 121234-121236: blank names (off) / filled in (on) / errors |
| `harpwishdone` | on | 121237-121239: wishes that cannot come true (off) / thrown away (on) / errors |
| `cheermeasured` | on | 121243-121245: repeats offered (off) / greyed out (on) / errors |
| `gaterideend` | on | 121246-121248: choices skipped (off) / made at random (on) / errors |

## ropeoccultname

The velvet ropes list the kinds of Sims to let in. `OccultManager.GetPluralOccultName` has no word for werewolves and imaginary friends, and the texts it asks for genies and plumbots came back empty in the game run, so the menu shows "Allow" with nothing after it. The fix uses the singular name.

## harpwishdone

The wish and the challenge to learn a new laser harp composition compare the Sim's pieces with the number of *guitar* pieces. The harp has one less, so a Sim who knows them all still gets a wish that cannot come true. The fix throws it away.

## cheermeasured

"Measure Cheerfulness" is to be blocked for a Sim who has the moodlet Cheer Measured, but the game never gives that moodlet. The opportunity counts each Sim once, so a second measurement of the same one is for nothing. The fix asks the opportunity and greys the action out with the text of that moodlet.

## gaterideend

A ride through the Dimensional Gate goes on by three choices the player makes. For a Sim who cannot be selected the game skips them without going on. After a change of household the rider stays invisible and the gate taken. The fix lets such a rider choose at random; the game's own `DecisionMaking` says how it ends.

## Test

`ropeoccultname-force`, `harpwishdone-force`, `cheermeasured-force` and `gaterideend-force`; the last calls the choices without a whole ride.

## Result (2026-12-31, run solo-2354c)

Forced tests in game, Sunset Valley, simler90's core installed, each switch off and on in one game. All four pass, no errors.

| Switch | Off | On |
|---|---|---|
| `ropeoccultname` | 4 kinds without a name: imaginary friend, genie, werewolf, plumbot | None; the game's own names unchanged |
| `harpwishdone` | A Sim who knows 19 of 19 pieces gets the wish and the challenge | Neither; with one piece missing both are still offered |
| `cheermeasured` | The same Sim can be measured again, no text | Greyed out with a reason; another Sim can be measured |
| `gaterideend` | After three choices the ride stands at level 0 of 3 | Level 3 of 3 |

Not tested: a whole ride through the gate with a change of household; the last test makes only the three choices.
