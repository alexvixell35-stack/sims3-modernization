# The Sim a quest needs does not die of old age before it ends (built 2026-12-23, not run in game)

Switch `questsimsafe`, ON. **Beyond EA:** the game lets these Sims die. Asked for by a player.

**EA:** accepting a quest puts a protection flag on its source and target Sim (`OpportunityManager.AcceptOpportunity`). Only `StoryAction.IsFullProtected` reads it, so story progression does not pick them for its deaths, moves and emigrations. Old age does not read it: `AgingManager` asks each elder past his life span once a day whether he dies (`SimIsOldEnoughToTransition`, a chance per day), sets an alarm 12 to 24 hours ahead, and the alarm kills him. The quest then ends with "cannot be completed".

**Now**, for an elder who is source or target of a running quest of the played household:

- The daily question is answered with no. EA asks again the next day.
- A death alarm that was already set when the quest began is dropped, with the call EA itself uses after a death that `Sim.Kill` refused.
- When the quest is over (done, failed, dropped), the next daily check counts as always. There is no age reset and no number of ours.

**Which quests count:** the running ones, and those EA keeps on hold for another world (its panel shows them too). EA's flag alone is not used: `RemoveProtection` misses a Sim who is not in the world when the quest ends, and the flag would then keep him alive for ever. A quest that waits for a death (`kSimDied`, `kMiniSimDied`) never holds one back.

**Everybody else:** without a running quest nothing changes, the chance of dying is EA's.

## Downside

A quest without a deadline keeps its Sim alive until the player finishes or drops it.

## Not covered

- **Accidents** (fire, drowning, electrocution, hunger, meteor and so on) stay as EA has them. The one common place is `Sim.Kill` / `Sim.CanBeKilled`. Mods that kill on the player's order call the same method, and it cannot tell the two apart. Refusing there is not clean either: `BuffOnFire` sets a Sim who cannot be killed on fire again, and `BuffDrowning` just ends while he is still in the pool. EA lets an NPC die this way only on a lot where a played Sim is.
- **Moving out and story progression:** no gap found. `IsFullProtected` reads the flag for every major action, and the flags stay with the Sim's small record, which is kept through a trip. Nothing was built.
- Played Sims, ghosts, Sims already dead, deaths by cheat or mod (they do not go through the daily check or the alarm).
- NRaas StoryProgression kills and moves Sims on its own paths. Those are not touched.
- A Sim of another world whose death alarm is already running when the quest begins.

## Together with others

simler90's core replaces the daily check for Sims of other worlds. We call the installed body and only turn its yes into a no. #1512 (`spprotectflags`) changes how the flag is read; this fix does not read the flag. #1237 (`ageuprecheck`) hooks the same alarm method, for younger Sims; each calls the other's body. No combination was built.

Nothing of ours goes into the save. A death that was held back is only EA's own missing alarm.

## Repro

`questsimsafe-force` (queue `questsimsafe-1223`): two test elders far past their life span on a lot without played Sims, one the target of a running quest. EA's daily question is asked 5000 times (our number, only in the test), then EA's alarm method runs. Control 1: the elder without a quest dies in both arms. Control 2: after the quest is cancelled the other one dies as well. Not shown: a real night, a trip, a Sim of another world.

Counters 119481-119485: would, deaths dropped, errors, daily checks answered no, the same for Sims of other worlds.

First load, 2026-12-23: `questsimsafe-force` gave no result, the agent stopped answering for good during the first run (switch off). It shares adding and cancelling a quest with `questchainkeep-force` (docs/12395), which stopped the same way; the cause is **not found**. The test now runs in a task of its own (`QuestTestJob.cs`): a log line names each step before it starts, and after 30 real seconds (our number) it is a FAIL with the step's name. The Sim's running quests are held out of their slots and put back by the undo. Not run in game yet.
