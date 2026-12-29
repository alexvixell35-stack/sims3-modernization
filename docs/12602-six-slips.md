# 12602. Six slips (2026-12-29)

Status: proven in game 2026-12-29 (forced run solo-2260b). Source `mods/ts3fixes/src/SixSlips.cs`, checks in `SixSlipsChecks.cs`. No tuning file changes, nothing new in a save.
Code claims are [verified, decompiled] unless marked. Mutation run: skipped. The method names came from the list in `docs/data/ilpatch-convert.csv`; the causes were read in EA's code and the fixes are our own.

| Switch | Default | Counters (would / done / errors) |
|---|---|---|
| `makeoverodds` | on | 120857-120859 |
| `harvestbest` | on | 120863-120865 |
| `halfpipeturn` | on | 120866-120868 |
| `gnomeposse` | on | 120869-120871 |
| `jukeboxstay` | on | 120872-120874 |
| `romanceperk` | on | 120875-120877 |

## makeoverodds

`Styling.GetCustomerReactionType` takes one of six tuned tables (`kCustomerReactionWeights...`) and adds the customer's bonuses with `ModifyReactionWeights(ref ...)`: straight into the static table. `Dramatic` and "never a bad answer" even set entries to 0. So the odds of every later makeover, for stylists and townspeople, hold the traits of all customers since the game was started.

Fix: the six tables are kept beside EA's method and put back after it. The method does not wait.

## harvestbest

`Collecting.CollectedFromHarvest` (:1778) raises the stored quality only when the new one is better, then writes the new one over it without a condition (:1803). The journal line "best quality" shows the last plant picked. Fix: the better one is put back. What was lost earlier is not repaired.

## halfpipeturn

`UseHalfPipe.LoopCallback` (:165) takes `now - mStartTime` off the turn in every round, and `mStartTime` never moves. After rounds at 1, 2, 3, 4 minutes 10 minutes are gone. The turn is tuned to 10-20 minutes and counts only when others wait in line. Fix: only the time since the last round is taken off.

## gnomeposse

`MagicGnome.PosseUp` (:488) sets its next alarm to `kChancePosseUp` days plus or minus half a day; the first alarm (:326) uses `kPosseUpCooldown`, whose comment says "Number of days until we should try to posse up again". The shipped tuning has a chance of 1.0 and a cooldown of 3, so the gnomes of a home gather every day instead of every third day. Fix: the alarm is set again with the cooldown. **Gnomes gather less often than before.**

## jukeboxstay

`Jukebox.OnLotChanged` (:1747) turns every jukebox of a community lot off when a Sim leaves the lot, and on when one arrives at an open venue. Fix: while another human Sim is on the lot, the leaving is not told to EA's code. Staff count as somebody.

## romanceperk

`ReputationStatistics.SetReputation` (:69) adds the list of the new reputation, then removes the list of the old one. Player and Don Juan share a list, so do Manipulator and Casanova: `AddIncreasedEffectiveness` skips what is there, the removal takes it away. Fix: after EA's method the new reputation's list is added when it is missing. A Sim who lost it earlier gets it back at the next change of reputation.

## Result (solo-2260b, Bridgeport, simler90's core)

| | off | on |
|---|---|---|
| `makeoverodds`: odds after five artistic customers | 100 more for the best answer | as tuned |
| `harvestbest`: picked nice, perfect, bad; best in the journal | bad | perfect |
| `halfpipeturn`: five minutes on the board, four rounds | 20 minutes taken off | 5 |
| `gnomeposse`: time to the next gathering (40 tries) | the chance in days (1.0) | the cooldown in days (3) |
| `jukeboxstay`: one of two leaves | silence | music plays on |
| `romanceperk`: better socials as Player / Don Juan / none | 1 / 0 / 0 | 1 / 1 / 0 |
| errors | 0 | 0 |

The checks call EA's own methods directly; the jukebox was placed by the test, because the town had none outside of homes. Not tested: that the music still ends when the last Sim leaves (others were on that lot), whole makeovers, half pipe rides and gnome gatherings played out, and the game without simler90's core.

solo-2260a: a seventh switch, `desirealarm`, was dropped: `TraitManager.AddDesireAlarm` does take its alarm off at every second trait change, but no trait in EA's table has `ItemsWanted`, so the alarm never does anything. Three test set-ups were wrong and were put right before solo-2260b.
