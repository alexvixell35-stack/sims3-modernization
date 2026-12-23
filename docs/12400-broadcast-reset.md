# 12400. Reaction triggers that a reset leaves on a Sim (2026-12-22)

Status: `simbroadcastold` proven in game 2026-12-23 (off BROKEN, on FIXED, errors 0; save test passed). The results of the other switches are in the PR. Source `mods/ts3fixes/src/BroadcastReset.cs`, checks in `BroadcastResetChecks.cs`. A swap is installed, with an
original stub, only when its switch is on at load. No tuning value changes. All code claims are [verified, decompiled] unless marked
otherwise.

| Switch | Default | Counters (would / fixed / errors) | What it does |
|---|---|---|---|
| `simbroadcastreset` | on | 111000 / 111001 / 111002 | a Sim reset while vomiting, howling or streaking no longer makes everybody near him react for good |
| `simbroadcastold` | on | 111003 / 111004 / 111005 | the same for a trigger that sits in the save already |

111006-111009 are spare.

## simbroadcastreset

- Cause: fourteen actions put a reaction trigger on the Sim (or on the doll house, trailer or business planner) and end it only on the normal way out; a reset does not touch it, and the lot keeps it, also in the save.
- When: A Sim is reset while throwing up, howling, streaking, eating a bug, in a romantic social and so on. From then on everybody near him plays the reaction again and again, on every lot he visits, also after a load.
- Fix: when EA has emptied the queue of a Sim at a reset, the triggers his broken-off actions put on him, or on the doll house, trailer or business planner they used, are ended with EA's own `EndBroadcast`. A closed list of the callbacks of these actions decides. Triggers of moodlets, clothes, fires and rubbish stay; two callbacks are shared with moodlets (sick, smelly, garlic breath), and one that a moodlet holds is left alone. One hook on the reset instead of fourteen on the actions.

## simbroadcastold

- Cause: a save made before the fix keeps the trigger of every such reset for good.
- When: An old save in which the Sims near one Sim keep playing repelled, terrified or shocked although nothing happens.
- Fix: one sim-minute after a load one look over all lots ends the same triggers when the action that made them no longer runs. A Sim who was saved in the middle of the action keeps his. It changes saved data, so it was off until the save test `simbroadcastold-save` had passed (2026-12-23): one save with two leftovers and one Sim who really throws up, loaded with the switch off (leftovers stay) and on (leftovers gone); the running action kept its trigger both times. On by default since then. Nothing gets smaller for the player.

## Overlap

- `InteractionQueue.OnReset` has a hook in main (`resetinusefree`, docs/576) and one in #1754 (`showorders`). All three call the body that was there before, so they stack in any order. The orders that `showorders` keeps never began, so they own no trigger.
- `ReactToSocialCallback` and `DisgustSims` are swapped by other open branches and `ReactToSocialCallback` by simler90's core mod. The callbacks are compared by method, not by body, so this works with each of them. No method here is one that simler90 replaces.
- `bcastdispose`, `dishbcastend`, `bubblebarstop` and `rummagebcast` are about triggers of objects; none covers a Sim.

## Looked at and left alone

- `AnatomySkeleton.BoneUp` has the same fault on its object and is on another list.
- What the actions do and how far they reach is EA's tuning.

## Repros

`<switch>-force` (agent step `<switch>_force`, ops setup, trigger, read, undo), queues `force-<switch>-1222`. Expected: off
`verdict: BROKEN`, on `verdict: FIXED`, errors 0.
