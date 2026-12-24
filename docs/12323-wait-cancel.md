# 12323: a cancelled waiting order no longer spoils the running one

Status: built from code, NOT RUN in game. Source `mods/ts3fixes/src/WaitCancel.cs`, checks in `WaitCancelChecks.cs`. Eight switches, all ON by default (EA bug fixes), read at every call. No tuning value changes and no number of our own in the fix.

**Cause (all switches).** The game runs `Cleanup` for every order that leaves the queue, also for one that never began. Many classes undo there what their `Run` sets, without asking whether this order set it. When the running order belongs to the same Sim, cancelling the waiting one undoes the state of the running one. docs/8303 (#1724) and #1892 handle the case where another Sim is at work.

**Mark for "never began".** `InteractionInstance.InteractionStartedAt` is 0 in a new order. `StartInteraction` sets it, called only from `RunInteractionWithoutCleanup`, which queue orders, transitions and sub-orders all go through. An order that ran once and waits again counts as begun: EA's Cleanup runs as before. The mark is a public field of a class the game saves, so it should be in the save with the order. That is read from code; `linekeep-saveload` tests it and has not run. If the mark were lost, an order that had begun would look new after a load and its clean-up could be left out.

**Counters.** would / fixed / errors, three slots per switch. would counts with the switch off, fixed with it on.

**Doors.** A cancelled "go to the side of a door" or "go outside" order takes the pass for locked doors in the same way; that is repaired by `callpetpass` in #2008 (docs/12320) and not here, so slots 116984-116986 are spare.

## linekeep [116966-116968]
- What you see: the toilet or shower is taken and your Sim waits. You cancel a second order for the same object, and he makes the "can't get there" gesture and drops the first order too.
- Cause: every order that leaves the queue takes the Sim out of the line of its object, also when he stands there for another order.
- Fix: one guard in `InteractionInstance.RemoveFromLine`. The place is kept only when the leaving order never began, the Sim stands in that line, and another order of his for the same line is running, in its transition, or being prepared. That order gives the place back in its own Cleanup, so no place can stay behind. In every other case the place goes back at once, as in EA's game.
- Places taken before an order begins: tests take none (`WaitForTurn` waits, a test cannot). A computer does, in `PreTransition`, for the order at the head of the queue. If that order then fails, no other order is at work, so its Cleanup still gives the place back. If a more urgent order for something else pushes it back in the queue, it keeps its place without having begun; cancelling it then gives the place back, because the running order is for another object. A sub-order has begun by the time it takes a place.
- Not covered: classes that take the Sim out of the line in their own Cleanup (coffee stand, juice keg and others) and objects whose line is not `SimLine`.
- simler90's core mod does not replace `RemoveFromLine`, `Cleanup` or the line itself (docs/data/mod-method-diff.csv), so the switch acts the same with and without it.
- Downside: when the Sim waits in a line for an order whose own target is another object, cancelling a waiting order still throws him out, as in EA's game. That is on purpose: a place that stays would block the object for everybody.
- Cost: an order that has begun leaves after one comparison. The line is searched only when another order for the same line is at work.

## The other seven
Fix (all seven): when a running order would lose something, only the Cleanup of the class above runs for an order that never began. Default ON.

| Switch | Slots | Classes | What you see without it | What the waiting order's Cleanup undoes | Downside |
|---|---|---|---|---|---|
| `sleepkeep` | 116969-116971 | bed sleep and nap, seat nap, pet surface sleep and nap, toddler sleep, pet bed, fairy house nap, dream pod, altar | fast forward drops to normal speed, the Clean Sheets moodlet goes, a running dream ends | marks the Sim as awake and sends "woke up" | none known |
| `wfhkeep` | 116972-116974 | work from home | the car pool counts a Sim who works at the computer as one to pick up | the "working from home" mark of the job | none known; what the car pool then does was not checked |
| `rockmoodkeep` | 116975-116977 | rock, read while rocking | the Rocking Out moodlet goes while the Sim rocks on | the moodlet | none known |
| `swingwatchkeep` | 116978-116980 | baby swing, watch (Store) | the child no longer gets the bonus for being watched | the "being watched" mark of the child | none known |
| `dollkeep` | 116981-116983 | dollhouse, play | two Sims playing together stop gaining relationship | the "played together" mark; the slot of another player can be freed | none known |
| `flirtykeep` | 116987-116989 | kissing booth, Be Flirty | the booth no longer counts as flirty while the Sim flirts | the flirty mark of the booth | none known |
| `queuekeep` | 116990-116992 | oil puddle, watch scarecrow, cat jungle gym, jungle gym, three pool table orders, four tablet orders (Store) | the puddle vanishes though nobody did it; for the rest see below | the puddle itself, or what a running order holds | the puddle stays until somebody really cleans it |

- Can a sleeping Sim have a second sleep order? Yes. `BedSleep` refuses only the bed he already sleeps in; a nap in the same bed, another bed, or a second click before he lies down is allowed.
- `queuekeep`, the other classes: the same Sim loses his place among the watchers or on the jungle gym, his cue, the hiding of the cat inside the tower, or the pause of the technophobe moodlet.
- When EA's own Cleanup still runs for an order that never began: `sleepkeep` when the Sim is awake, `wfhkeep` when he is not working from home, `rockmoodkeep` when he has no moodlet, `flirtykeep` when the booth is not flirty. `swingwatchkeep`, `dollkeep` and `queuekeep` skip and count every order that never began.
- Why this matters for the dream pod: a dream picked before the Sim fell asleep is ended only by the Cleanup of the sleep order. If the first sleep order is cancelled before it begins, that must still run, else the dream stays in the pod.
- The Store classes are looked up by name at load. Without them nothing is hooked.
- Left out: pool table "play" (its Cleanup unregisters a Sim who never ran, on purpose), boarding school (leaves the job on purpose), show stage, ice cream truck, toy box, high chair, fireplace (not certain).

## Overlap
- The same fault of "destroy snow angel" is fixed by `snowangelorder` (#1760), which also covers a failed walk; this branch does not hook `DestroySnowAngel.Cleanup`.
- #1732 (`dreamcleanupran`) hooks the same Cleanup of the dream pod's sleep order. Either order of merging is right: when one does not act, the other is asked, then EA. For a test the off arm of each at the dream pod needs the other switch OFF too, else the other one repairs it.
- #2008 (`callpetpass`): see Doors above. No method is hooked by both.

## Limits
- Nothing has run in game. The forced repros below are built from code.
- What the car pool does with a Sim at the computer was not checked.
- `wfhkeep`, `dollkeep` and `sleepkeep-dream` are SIMULATED (since 2026-12-24): the state a running order makes is set, then EA's Cleanup is called for an order that never began, as the queue does it. No Sim walks, works, plays or dreams.
- `sleepkeep`: no test reads the "woke up" event, only whether the Sim still counts as asleep.
- `swingwatchkeep` is the least certain test: it takes EA's class from the Store assembly, and no Store swing was found in the packages of the test machine, so the class is put on a rocking chair model. That may fail. The child's posture, the watching mark and the start mark of the running order are set by hand; nobody really watches.
- `flirtykeep`: EA's test refuses the second order while the booth is flirty. The repro gets it past that test; in play it would have been clicked before.
- `linekeep-saveload` runs with the switch on only and reads the marks and the place in one line. It also says OK when the Sim is no longer in the line or the first order no longer runs after the load; then only the marks are tested ("in line before False" or "first one at work False" in its line). If the load drops the orders it stops with an error and the mark is not tested. The other switches have no save test.

## Forced repros
Agent commands `<switch>_force` (`ForceWaitCancelHandlers.cs`), repros `<switch>-force`: a Sim runs the order, a second order is added and cancelled in the same step with the call behind the queue on screen, and the state is read at once. Off = BROKEN, on = FIXED. Control in both arms: the running order is cancelled too and its Cleanup must clear the state. `linekeep-shower-force` is the same for a shower.
- Guard that must read OK with the switch off and on: `sleepkeep-dream` (a dream picked before the sleep order began ends).
- `linekeep-saveload`: save and load between adding and cancelling the second order.
- Set by hand, not by play: the Sim at the head of the toilet and shower line; the second order at the kissing booth; the scene at the baby swing (both under Limits). Grown-ups get a hidden trait (Childish, Workaholic) for the dollhouse and the computer.
- Numbers of our own, in the tests only: energy -60, a place in line held for 100000 Sim minutes, distances of 3 to 15 m, 5 Sim minutes of watching afterwards.
- No repro for: pet bed, dream pod while asleep, altar, sofa and other nap places, `ReadWhileRocking`, and in `queuekeep` everything except the oil puddle (the lookout tower slot too).
- Needs: save Baseline-BP-Spring. A rocking chair of an expansion or stuff pack (`rockmoodkeep`), Seasons and a grown-up played Sim (`flirtykeep`), Into the Future (`queuekeep`, `sleepkeep-dream`), a resident with a job and a free computer (`wfhkeep`).
- Queues: `force-waitcancel-line-1223`, `force-waitcancel-rest-1223`, then `force-waitcancel-saveload-1223` last and alone.

The case of a stale place is read in EA's code, not forced in game: a computer gives a place in line to an order before it begins (`Computer.PreTransition`), and when that order is cancelled while an order for another object runs, `RemoveFromLine` must give the place back. `linekeep` keeps a place only if the order at work is for the same line. The repro `linekeep-stale` was removed on 2026-12-24: with the objects there, EA's step ended in a null value when called on hand-made orders (job r38-big01), cause open.
