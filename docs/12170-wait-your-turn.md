# 12170. Wait your turn: player orders at a busy shower, bath, computer or stove (2026-12-22)

Status: built from code, NOT RUN in game. Source `mods/ts3fixes/src/WaitTurn.cs`, checks in `WaitTurnChecks.cs`. A swap is installed, with an
original stub, only when its switch is on at load. No tuning value changes. All code claims are [verified, decompiled] unless marked
otherwise.

**Limits, from the shipped XML.** Shower, sonic shower, bathtub and computer 15 sim-minutes, all-in-one bathroom 25; each object's own value is used. EA has no line for stoves, so the cook uses the limit of the kitchen object that has one, the microwave: 20 (the code default is 15). Using it for the stove is our choice. The value is read from the game when it is needed.

**Locked rooms.** When a route is planned, the game asks `Sim.OnPortalPathPlan` for every portal; a door that does not let the Sim through is answered with "locked". The rule for a free object does not rest on that alone: before one is chosen, `Sim.IsAllowedInRoom` (EA's room table, built by going through every door, gate and stair that lets this Sim pass, so a locked bedroom in front of an open bathroom counts) and the lock of the room's own doors are asked, and the route plan must succeed too.

**Privacy.** A room with a privacy situation the Sim is not part of is left out.

| Switch | Default | Counters (would / fixed / errors) | What it does |
|---|---|---|---|
| `evictwait` | on | 112000 / 112001 / 112002 | a second Sim ordered to a busy shower, bath or computer waits for EA's limit, then takes a free one |
| `cookwait` | on | 112003 / 112004 / 112005 | an ordered cook waits for a stove or grill before the half-made dish is put down |
| `cookotherstove` | on | 112006 / 112007 / 112008 | an ordered cook takes another free stove or grill when the clicked one is busy |

112009-112029 are spare.

## evictwait

- Cause: these objects join the line with a flag that ends the wait in its first round when the Sim in front has an order of the same rank. The waiting time EA wrote for them is only used against Sims with a lower rank.
- When: Two Sims of the family are ordered to the same shower: the second one walks there, shakes his head and drops the order.
- Fix: for the player's order the give-up flag is left out of the line's request. Everything else is EA's: where he stands, the check once a minute, the limit, and that only the next Sim waits. A third one does not queue up at the door. When the limit is over, or for the third Sim at once, the nearest free object of the same kind on the lot is taken. Its own test must pass, it must not be broken or already meant for somebody else, its room must be open to him, and he must be able to walk there. One such change per order. If there is none, he shakes his head as today. Broken, locked and private ones are left out first, and one walk over the Sims finds all objects already meant for somebody (1 Jan 2027, proven in game, run solo-1879t). Orders of a higher rank, such as putting out a burning Sim, keep EA's way.

## cookwait

- Cause: the step tries the stove once. When it is in use, or already holds a dish, the pan goes to a counter and the order ends. There is no line for stoves and grills.
- When: Two Sims of the family are ordered to cook, and there is one stove: the second dish is prepared and then left on the counter.
- Fix: before EA's step the cook looks for a stove himself. If all are busy he waits where he stands, with the dish in his hands, looks again once a minute, and goes on when one is free. If another cook was faster at the last moment he steps back to the distance EA's lines keep. When the limit is over, EA's step runs unchanged. Frying pan, pot, baking dish and grill.

## cookotherstove

- Cause: with a clicked stove EA tries only that one. A cook who started at the fridge looks at every stove.
- When: The player clicks a stove for a dish, and somebody else has put a pan on it by the time the dish is ready for it.
- Fix: when the clicked stove or grill is busy, on the way or on arrival, the nearest other free one on the lot that he can reach is used, with the same rules for locked and private rooms. If there is none, `cookwait` decides.

## Overlap

- simler90's core mod replaces none of the methods swapped here.
- `lineswitch` and the facility planner act on Sims who chose for themselves and leave player orders alone; here it is the other way round.
- `sharelanes` and others already hook `SimQueue.WaitForTurn`, and `foodtraygrill` hooks `FoodTray_Prepare.BringTrayToGrill`. The hooks here are put around those and call them.

## Looked at and left alone

- **A dish in the oven takes longer than the limit.** The cook takes another free stove if there is one. If there is none, the dish still goes to a counter after 20 minutes, as today, and can be continued by hand.
- Only player orders wait, and the later steps of a dish the player ordered (EA hands the mark on from step to step). A Sim who cooks on his own, a butler and other staff keep EA's way.
- The same give-up flag is used by gym machines, telescope, mirror, arcade games, the juice keg and others. They are not changed here.
- The food processor has the same single try. A house rarely has two, so it is left alone.

## Repros

`<switch>-force` (agent step `<switch>_force`, ops setup, trigger, read, undo), queues `force-<switch>-1222`. Expected: off
`verdict: BROKEN`, on `verdict: FIXED`, errors 0.

- `cookotherstove-force` is SIMULATED: two test stoves stand in the open on the home lot, the busy one is only marked as in use by an NPC, and the
  cook stands beside them with a pan that is ready for the stove. In the first version the cook was taken off to work and the stove was let go.

`cookotherstove-force`, game run of 2026-12-24: the setup stopped because the home lot had no stove, although the test brings its own two. The home stove was
only the pattern for them; without one a stove elsewhere in town is the pattern now.

`cookotherstove-force` is out of the test queue (2026-12-24); the command `cookotherstove_force` is still there. The switch-off half was BROKEN in run r30-big01 (the order ended without a pan on a stove
while another stove was free). The switch-on half was never shown: once the busy stove became free by itself, and in r37 the order had not ended after 150 s, with the cook away at work. It cannot be called in one command, because the fix
walks the cook to the other stove. So the fix itself is read in EA's code and checked only by the table of decisions in `CookotherstoveCheck run`.
