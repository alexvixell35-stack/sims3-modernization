# 12602. Six slips (2026-12-29)

Status: built from code, NOT RUN in game. Source `mods/ts3fixes/src/SixSlips.cs`, checks in `SixSlipsChecks.cs`. No tuning file changes, nothing new in a save.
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
