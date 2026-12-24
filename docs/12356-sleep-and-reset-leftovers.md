# 12356. Forgotten sleeping places, and reactions that outlive a reset

2026-12-23. Built from code, NOT RUN in game. Read in the decompiled C# and checked in the IL. Code: `mods/ts3fixes/src/SleepReset.cs`. All three switches are ON by default and read per call. Counters are would / fixed / errors.

## trancesleepplaces (118171-118173)

- What the player sees: "Meditative Trance Sleep" and the Sleeping Elixir do nothing for a night in the tree house or in a resort room.
- Cause: beds, dream pod, sleeping bag, fairy house and trailer start Energy at a higher rate for both. `Treehouse.Sleep` and `ResortTower.TurnInForTheNight` name neither.
- Fix: before EA's `BeginCommodityUpdates` of these two orders, Energy is started at EA's rate times EA's factors (reward 1.25, elixir 3 as shipped, both together 3.75, as in a bed). EA's call then leaves Energy out because it already runs. At the resort the room's factor is kept. Other needs are untouched.
- Downside: the time shown for "well rested" uses the plain rate and is too long. EA's beds have the same.
- Left alone: the vampire's coffin (its Energy comes from a fixed amount too), the altar and the Store's sleep pod (no elixir), "No Monsters" and lavender, which these two places lack as well.

## hypnoreset (118174-118176)

- What the player sees: a Sim is reset during a trick at the Store's hypnotizer. Onlookers within 20 m keep watching or cheering at the idle machine; after the last part of a trick they also get Fun each time.
- Cause: `HypnotizeInteractionBase.Run` and `PerformTrick.Run` end the two reactions only on their normal way. The next trick overwrites the field, so EA can never end the old one.
- Shipped tuning of both reactions: no end by time (`TimeDuration` -1), again every 20 Sim minutes, 20 m, same room, and only for a Sim who has the machine before his eyes. So the player sees Sims who face the idle machine watch or cheer again and again, and each time after a "complete" reaction 10 Fun.
- Fix: when an order that has begun but not reached `StandardExit` is cleaned up, both reactions end. An order cancelled while it waited changes nothing.
- Sold or destroyed machine: the clean-up of the broken-off order ends them too. Without an order EA's lot drops a reaction whose object is gone.
- Not healed: a reaction that already sits in a save.

## tentwoohooreset (118177-118179)

- What the player sees: a Sim is reset during WooHoo in a tent or igloo. Sims who come near keep cheering or retching until the next WooHoo there.
- Cause: only `PostWooHooBehavior`, right after the animation, ends the reaction.
- Fix: EA marks the leading order while the reaction runs (`IsWooHooing`). If the mark still stands when the order is cleaned up, the reaction ends. The partner's order and a waiting one do not carry the mark.

`simbroadcastreset` (#1876) works on the same fault for reactions of a Sim and three objects. Its list has neither the hypnotizer nor tent and igloo, so no case is handled twice.

## Repro

Queue `sleepreset-1223`, each off then on, with controls inside.

| Repro | What it does | What it does not show |
|---|---|---|
| `trancesleepplaces-force` | Calls the start of EA's two orders for one Sim without anything, with the reward, with both; compares the rate and the Energy gained in 10 Sim minutes. | A whole night; the walk into tree house or tower. |
| `hypnoreset-force` | EA's hypnotizer class on a toy's body. Starts EA's reactions in a stage trick and a command, resets the Sim, puts another Sim beside it. Then destroys the machine during a trick. | The trick's animation (needs the Store item). |
| `tentwoohooreset-force` | EA's tent and igloo classes on a toy's body, EA's WooHoo order and start of the reaction, reset, another Sim beside it. | The WooHoo animation. |

SIMULATED in `trancesleepplaces-force`: the two orders are not run; the test calls EA's sum of the Energy need for the 10 Sim minutes with the order at the head of the queue.

The 10 Sim minutes for a newcomer and the room factor 1.5 in the repro are numbers of ours, for the test only.
