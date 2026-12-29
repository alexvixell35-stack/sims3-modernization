# 12602. Seven slips (2026-12-29)

Status: built from code, NOT RUN in game. Source `mods/ts3fixes/src/SevenSlips.cs`, checks in `SevenSlipsChecks.cs`. No tuning file changes, nothing new in a save.
Code claims are [verified, decompiled] unless marked. Mutation run: skipped. The method names came from the list in `docs/data/ilpatch-convert.csv`; the causes were read in EA's code and the fixes are our own.

| Switch | Default | Counters (would / done / errors) |
|---|---|---|
| `makeoverodds` | on | 120857-120859 |
| `desirealarm` | on | 120860-120862 |
| `harvestbest` | on | 120863-120865 |
| `halfpipeturn` | on | 120866-120868 |
| `gnomeposse` | on | 120869-120871 |
| `jukeboxstay` | on | 120872-120874 |
| `romanceperk` | on | 120875-120877 |

## makeoverodds

`Styling.GetCustomerReactionType` takes one of six tuned tables (`kCustomerReactionWeights...`) and adds the customer's bonuses with `ModifyReactionWeights(ref ...)`: straight into the static table. `Dramatic` and "never a bad answer" even set entries to 0. So the odds of every later makeover, for stylists and townspeople, hold the traits of all customers since the game was started.

Fix: the six tables are kept beside EA's method and put back after it. The method does not wait.

## desirealarm

`TraitManager.AddDesireAlarm` (:380) sets the repeating alarm "Think about Desired Objects" when there is none, and **removes** it when there is one. It runs after every added and removed trait. With an even number of changes a selectable Sim no longer looks for things their traits want (every 3 hours at home).

Fix: an alarm that is there is removed first, so EA's code always reaches the part that sets one when a trait wants something.

## harvestbest

`Collecting.CollectedFromHarvest` (:1778) raises the stored quality only when the new one is better, then writes the new one over it without a condition (:1803). The journal line "best quality" shows the last plant picked. Fix: the better one is put back. What was lost earlier is not repaired.

## halfpipeturn

`UseHalfPipe.LoopCallback` (:165) takes `now - mStartTime` off the turn in every round, and `mStartTime` never moves. After rounds at 1, 2, 3, 4 minutes 10 minutes are gone. The turn is tuned to 10-20 minutes and counts only when others wait in line. Fix: only the time since the last round is taken off.

## gnomeposse

`MagicGnome.PosseUp` (:488) sets its next alarm to `kChancePosseUp` (0.1) days plus or minus half a day; the first alarm (:326) uses `kPosseUpCooldown` (1 day), whose comment says "Number of days until we should try to posse up again". Fix: the alarm is set again with the cooldown. Gnomes gather less often than before.

## jukeboxstay

`Jukebox.OnLotChanged` (:1747) turns every jukebox of a community lot off when a Sim leaves the lot, and on when one arrives at an open venue. Fix: while another human Sim is on the lot, the leaving is not told to EA's code. Staff count as somebody.

## romanceperk

`ReputationStatistics.SetReputation` (:69) adds the list of the new reputation, then removes the list of the old one. Player and Don Juan share a list, so do Manipulator and Casanova: `AddIncreasedEffectiveness` skips what is there, the removal takes it away. Fix: after EA's method the new reputation's list is added when it is missing. A Sim who lost it earlier gets it back at the next change of reputation.
