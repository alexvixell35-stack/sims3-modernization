# 12577. One list of the lots that want no visitor (2026-12-28)

Status: built from code, NOT RUN in game. Source `mods/ts3fixes/src/LotBoard.cs`, check in `LotBoardChecks.cs`. No tuning file changes, nothing new in a save.
Code claims are [verified, decompiled] unless marked. Mutation run: skipped.

| Switch | Default | Counters |
|---|---|---|
| `lotboard` | on | 120639 would / 120640 fixed / 120641 errors / 120642 compared / 120643 differed / 120644 list was old / 120645 lots looked at / 120646 entries made / 120647 venues / 120648 homes |

## Cause

`Autonomy.ScoreInteractionsForMetaAutonomy` goes through every lot in town each time a Sim looks for somewhere to go. Each lot has two offers (`VisitLot`, `VisitCommunityLot`); each is tested and then scored by `Lot.HowMuchItWantsSimToCome`. A venue with as many Sims as it wants at this hour, and a home visited in the last 3 hours (the player's: 24), score 0 for every Sim. `BestScores.Add` drops a 0. The next Sim does the same work again.

## Fix

The part of the score that does not depend on the Sim is kept per lot for one Sim minute. A lot that wants nobody is passed by before its offers are tested. What depends on the Sim (vampires by day, celebrity limit, traits, someone at the player's home who dislikes them) can only refuse a lot that is not full, so the choice is the same except for a list up to one Sim minute old.

EA's way as before: lots with a gig today, venues with an opportunity of the player that still want one, local autonomy, and rabbit holes, work and other things that are not lots.

Every 64th lot passed by is scored EA's way. A score above 0 while a fresh list still says full ends the shortcut for the session (120643 must stay 0); one with an old list is counted in 120644.

The hook is `AutB14Hook` (docs/124); its released body is `B14Hook_v037`. The search for unseen Sims (go-live, docs/222) already has answers for most lots from its worker; the board is asked there only for the lots it hands back to the game.

## Test

`lotboard-force`: 8 Sims against every lot in town at eight hours of the day, the list against EA's score and against the test and score of each offer, and the time of both. Nothing is chosen or queued.
