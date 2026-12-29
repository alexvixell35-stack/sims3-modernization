# 12613. Locks that stay closed (2026-12-29)

Status: built from code, NOT RUN in game. Source `mods/ts3fixes/src/WillBack.cs`, checks in `WillBackChecks.cs`. No tuning file changes, nothing new in a save.
Code claims are [verified, decompiled] unless marked. Mutation run: skipped.

| Switch | Default | Counters (would / done / errors) |
|---|---|---|
| `willback` | on | 120956-120958 |
| `caslockfree` | on | 120960-120962 |

## Own decisions switched off for good

`Autonomy.IncrementAutonomyDisabled` stops a Sim from choosing anything alone, both nearby (`CanRunLocalAutonomy`) and in town (`CanRunAnyMetaAutonomy`). It is a count. The Sim decides again when `DecrementAutonomyDisabled` was called as often. The count is saved with the Sim.

All 48 places that count up were read. Paths that do not pay it back for a Sim who stays in town:

- `BoxOfDanger`: a magician who fails the trick is counted once, and `Urnstone`'s death action counts again. A rescue (death flower, unlucky trait) counts down once.
- `NPCShowManager.CreateNPCShow`: repaired by `npcshowautonomy` (docs/973), but only for shows booked in the same session.
- `BuffEnsorcelled.OnRemoval` returns early, before it counts down, when no other member of the household can be selected.

`willback` does not hook these places. Once an hour it looks for residents whose decisions are off without a reason that can still be seen: standing, empty queue, no situation, no role, no show today, not dying, not hosted from another player's game, not frozen, dazed or ensorcelled. The third hour in a row the count goes to 0. This also repairs Sims in older saves, and Sims whose count was left behind by an error or a mod.

Not a cause: `CaughtSituation.WaitByCar` counts up and never down, but nothing in the game starts that state. Weddings, vehicles, bars, booths and led horses are balanced.

A count above 5 is left alone. NRaas MasterController writes a very large number when the player switches a Sim's autonomy off on purpose.

Limit: a mod that switches a Sim off with a count of 1 to 5 and leaves the Sim standing with nothing to do for three hours is undone.

## The lock for Create a Sim

Planning outfits at a dresser or mirror, tattoos, makeovers, plastic surgery and other actions that open Create a Sim share one flag, `GameStates.sInteractionStateChangeActive`. The next one sleeps until the flag is free. Each action opens it in `Cleanup` when its field `mTookSemaphore` is set.

`TattooChair`, `DaySpa.GetTattooInRabbitHole` and `StylingStation` pass a local variable to `DisplayCAS` and copy it to the field after Create a Sim has closed. When the action is reset, or `DisplayCAS` throws, the copy never happens. At the tattoo chair Create a Sim is opened by an alarm. If the action ends first, `Cleanup` has already run when the copy happens. The flag then stays set, also after another save is loaded, until the game is closed.

`caslockfree` notes the Sim and the action that took the lock. When someone waits and the Sim has not been doing that action for 5 minutes in live mode, the lock is opened. A taker that is not known counts as busy. Leaving the world opens the lock too.

Test stage: `TstgHold` of the test agent counts 9 times, so that `willback` leaves its Sims alone.
