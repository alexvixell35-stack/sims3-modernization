# 12602. Two slips: half pipe turns and romantic reputation (2026-12-29)

Status: proven in game 2026-12-29 (forced run solo-2260b). Source `mods/ts3fixes/src/SixSlips.cs`, checks in `SixSlipsChecks.cs`. No tuning file changes, nothing new in a save.
Code claims are [verified, decompiled] unless marked. Mutation run: skipped. The method names came from the list in `docs/data/ilpatch-convert.csv`; the causes were read in EA's code and the fixes are our own.

| Switch | Default | Counters (would / done / errors) |
|---|---|---|
| `halfpipeturn` | on | 120866-120868 |
| `romanceperk` | on | 120875-120877 |

## halfpipeturn

`UseHalfPipe.LoopCallback` (:165) takes `now - mStartTime` off the turn in every round, and `mStartTime` never moves. After rounds at 1, 2, 3, 4 minutes 10 minutes are gone. The turn is tuned to 10-20 minutes and counts only when others wait in line. Fix: only the time since the last round is taken off.

## romanceperk

`ReputationStatistics.SetReputation` (:69) adds the list of the new reputation, then removes the list of the old one. Player and Don Juan share a list, so do Manipulator and Casanova: `AddIncreasedEffectiveness` skips what is there, the removal takes it away. Fix: after EA's method the new reputation's list is added when it is missing. A Sim who lost it earlier gets it back at the next change of reputation.

## Result (solo-2260b, Bridgeport, simler90's core)

| | off | on |
|---|---|---|
| `halfpipeturn`: five minutes on the board, four rounds | 20 minutes taken off | 5 |
| `romanceperk`: better socials as Player / Don Juan / none | 1 / 0 / 0 | 1 / 1 / 0 |
| errors | 0 | 0 |

The checks call EA's own methods directly. Not tested: whole half pipe rides, and the game without simler90's core.

solo-2260a: a seventh switch, `desirealarm`, was dropped: `TraitManager.AddDesireAlarm` does take its alarm off at every second trait change, but no trait in EA's table has `ItemsWanted`, so the alarm never does anything. Three test set-ups were wrong and were put right before solo-2260b.

Four more slips were built and proven here first and taken out again on 2026-12-30, because older pull requests already fix them: the makeover odds (`stylistweights`, #1757), the best harvest (`harvestbest`, #2020), the gnome gatherings (`gnomepossedelay`, #1371) and the jukebox that goes off (`jukestay`, #1957).
