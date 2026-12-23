# 12323: a cancelled waiting order no longer spoils the running one

Status: built from code, NOT RUN in game. Source `mods/ts3fixes/src/WaitCancel.cs`, checks in `WaitCancelChecks.cs`. Nine switches, all ON by default, read at every call. No tuning value changes and no number of our own.

**Cause (all switches).** The game runs `Cleanup` for every order that leaves the queue, also for one that never began. Many classes undo there what their `Run` sets, without asking whether this order set it. When the running order belongs to the same Sim, cancelling the waiting one undoes the state of the running one. docs/8303 (#1724) and #1892 handle the case where another Sim is at work.

**Mark for "never began".** `InteractionInstance.InteractionStartedAt` is 0 in a new order. `StartInteraction` sets it, called only from `RunInteractionWithoutCleanup`, which queue orders, transitions and sub-orders all go through. It is saved with the order. An order that ran once and waits again counts as started: EA's Cleanup runs as before.

## linekeep [116966-116968]
- What you see: the toilet or shower is taken and your Sim waits. You cancel a second order for the same object, and he makes the "can't get there" gesture and drops the first order too.
- Fix: one guard in `InteractionInstance.RemoveFromLine`. The place is kept only when the leaving order never began, the Sim stands in that line, and another order of his for the same line is running, in its transition, or being prepared. That order gives the place back in its own Cleanup, so no place can stay behind. In every other case the place goes back at once, as in EA's game.
- Places taken before an order begins: tests take none (`WaitForTurn` waits, a test cannot). A computer does, in `PreTransition`, for the order at the head of the queue. If that order then fails, no other order is at work, so its Cleanup still gives the place back. If a more urgent order for something else pushes it back in the queue, it keeps its place without having begun; cancelling it then gives the place back, because the running order is for another object. A sub-order has begun by the time it takes a place.
- Not covered: classes that take the Sim out of the line in their own Cleanup (coffee stand, juice keg and others) and objects whose line is not `SimLine`.
- simler90's core mod does not replace `RemoveFromLine`, `Cleanup` or the line itself (docs/data/mod-method-diff.csv), so the switch acts the same with and without it.
- Downside: when the Sim waits in a line for an order whose own target is another object, cancelling a waiting order still throws him out, as in EA's game. That is on purpose: a place that stays would block the object for everybody.
- Cost: an order that has begun leaves after one comparison. The line is searched only when another order for the same line is at work.

## Class list: when a running order would lose something, only the Cleanup of the class above runs for an order that never began

| Switch | Slots | Classes | What you see without it |
|---|---|---|---|
| `sleepkeep` | 116969-116971 | bed sleep and nap, seat nap, pet surface sleep and nap, toddler sleep, pet bed, fairy house nap, dream pod, altar | a sleeping Sim counts as awake: fast forward drops to normal speed, "woke up" is sent, the Clean Sheets moodlet goes, a running dream ends |
| `wfhkeep` | 116972-116974 | work from home | the car pool counts a Sim who works at the computer as one to pick up |
| `rockkeep` | 116975-116977 | rock, read while rocking | the Rocking Out moodlet goes while the Sim rocks on |
| `swingwatchkeep` | 116978-116980 | baby swing, watch (Store) | the child no longer gets the bonus for being watched |
| `dollkeep` | 116981-116983 | dollhouse, play | two Sims playing together stop gaining relationship; the slot of another player can be freed |
| `doorpetkeep` | 116984-116986 | go to the side of a door, go outside | a pet sent through a locked door loses its pass on the way. Locks are not touched |
| `flirtykeep` | 116987-116989 | kissing booth, Be Flirty | the booth no longer counts as flirty while the Sim flirts |
| `queuekeep` | 116990-116992 | oil puddle, destroy snow angel, watch scarecrow, cat jungle gym, jungle gym, three pool table orders, four tablet orders (Store) | see below |

- Can a sleeping Sim have a second sleep order? Yes. `BedSleep` refuses only the bed he already sleeps in; a nap in the same bed, another bed, or a second click before he lies down is allowed.
- `queuekeep`: cancelling a waiting "clean up" makes the oil puddle vanish, and cancelling "destroy" destroys the snow angel. With the switch both stay until somebody really cleans or destroys them. For the others the same Sim loses his place among the watchers or on the jungle gym, his cue, the hiding of the cat inside the tower, or the pause of the technophobe moodlet.
- The Store classes are looked up by name at load. Without them nothing is hooked.
- Left out: pool table "play" (its Cleanup unregisters a Sim who never ran, on purpose), boarding school (leaves the job on purpose), show stage, ice cream truck, toy box, high chair, fireplace (not certain).

## Counters
would / fixed / errors, three slots per switch. For `sleepkeep`, `wfhkeep`, `rockkeep`, `doorpetkeep` and `flirtykeep` EA's own Cleanup still runs when there is nothing to lose (the Sim is awake, not working from home, no moodlet, no other order at work, the booth not flirty); the other class lists skip and count every order that never began.
- Why this matters for the dream pod: a dream picked before the Sim fell asleep is ended only by the Cleanup of the sleep order. If the first sleep order is cancelled before it begins, that must still run, else the dream stays in the pod.

## Not proven
- Nothing has run in game. The forced repros below are built from code.
- What the car pool does with a Sim at the computer, and whether the engine asks at the door again for a planned route, were not checked.

## Forced repros
Agent commands `<switch>_force` (`ForceWaitCancelHandlers.cs`), repros `<switch>-force`: a Sim runs the order, a second order is added and cancelled in the same step with the call behind the queue on screen, and the state is read at once. Off = BROKEN, on = FIXED. Control in both arms: the running order is cancelled too and its Cleanup must clear the state.
- Guards that must read OK with the switch off and on: `linekeep-stale` (a computer's place for an order that never began goes back at once), `sleepkeep-dream` (a dream picked before the sleep order began ends).
- `linekeep-saveload`: save and load between adding and cancelling the second order.
- Set by hand, not by play: the Sim at the head of the toilet and shower line; the computer's place in the guard (EA's `PreTransition` called directly); at the kissing booth the second order gets past EA's test, which refuses it while the booth is flirty; at the baby swing the child's posture, the watching mark and the start of the running order. Grown-ups get a hidden trait (Childish, Workaholic) for the dollhouse and the computer.
- Numbers of our own in the tests: energy -60, a place in line held for 100000 Sim minutes, distances of 3 to 15 m, 5 Sim minutes of watching afterwards.
- No repro for: pet bed, dream pod while asleep, altar, sofa and other nap places, `ReadWhileRocking`, `GoOutside`, and in `queuekeep` everything except the oil puddle.
- Queues: `force-waitcancel-line-1223`, `force-waitcancel-rest-1223`, then `force-waitcancel-saveload-1223` last and alone.
