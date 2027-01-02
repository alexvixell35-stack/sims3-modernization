# 12805. Cats and dogs that go again and again to a sofa they cannot get onto (2027-01-02)

Status: run once in game on 2 January 2027 (off arm only, no verdict, see "The check"); check repaired, not yet run again. Source `mods/ts3fixes/src/PetSofa.cs`, check `PetSofaChecks.cs`. No tuning file changes. A bug of the game (Pets). Mutation run: skipped.

| Switch | Default | Counters |
|---|---|---|
| `petsofa` | on | 126280 would leave alone (off), 126281 left alone (on), 126282 errors, 126283 notes made, 126284 notes ended, 126285 tries, 126286 tries that ended in a note |

126287-126289 are spare.

## What happens

Proven in the logs of two long runs: one dog failed 15 times at the same sofa, always with the coffee table as the blocker; three more animals of the other family failed at the same place, also on the way to `MotiveFail` and `PetWatchTV`.

Proven from the game's code:

- `PetSurfaceComponent.CanUsePetSurface` asks for the species and for free seats, never whether a seat can be reached.
- `SimRoutingComponent.PlanToUnusedPart` adds a ring around the furniture when the animal is further away than 3 m (or half the piece's diagonal and 1 m). With every seat blocked the first plan leads to that ring, the animal walks there, and the second plan fails.
- The game's own memory is short: after a failed walk the piece is closed to free will for one minute and then scores lower for half an hour (`GameObject.UpdateBlockTime`). Our `objfailmemo` needs two failures in two hours and can forget them when a plan to the same object works.

Likely, not measured: that the table blocks every seat of that sofa, and that the animals in the logs had walked to the ring just before.

**Back and forth within one order: no.** After the walk to the ring the animal is inside the radius the game calls close, so every later plan of that order leaves the ring out. The next plan fails and ends the loop (at most five rounds). `RouteToForEntry` then tries the routing slots of the same piece once. So there is one walk to the ring for each order, and the repetition comes from new orders. This is read from the code; the check allows one such walk in a try and prints the number.

After a failed plan the game may also walk the animal to within 1 to 3 m of the thing in the way, as its show for "I cannot get there" (`DoRouteFailureBehavior`). That happens at most once for each failed plan that is carried out, so at most twice in an order (the seats, then the routing slots of the piece). It is bounded too. The fix neither counts nor changes these walks.

## The fix

When `RouteToForEntry` ends with false, the animal gets a note about this piece, if all of this holds:

- no plan to a seat worked, and at least one failed and named a thing in the way. The walk to the ring, the show walk after a failure and the last plan to the piece's own routing slots do not count;
- no plan to a seat was blocked by a Sim, and a seat is still free;
- the order was not cancelled or pushed aside by another one. An animal called away on its way has learned nothing.

While the note lives:

- free will does not offer that animal jumping, sleeping, napping or stretching on that piece;
- when the animal looks for a place to sit or lie for something it does by itself (a need at its lowest, watching TV), the piece is left out, but only if it can do that standing or another seat or bed of the lot is left.

The note keeps every thing that was named in the way (up to four, one for each place tried). It ends when any of them or the piece is moved or gone, when build or buy mode is entered or left, when a door is placed, moved, locked or unlocked, after a later try that works, after 12 game hours (2 when a plan failed without naming a thing; both are our own numbers), and with the world. It is not saved.

An order of the player is always tried. Lying down on the floor is never refused. Footprints, walks and doors are as before.

## The check

`petsofa-force`: an own cat, an own garden chair, a ring of 12 garden chairs around it. First she is sent and the order is cancelled on the way: no note may exist. Three rounds ask the game's own scoring method for the seat and send her when it is offered. Off: three tries, three failures (BROKEN). On: one try (FIXED). Both arms: the player's order is tried; with the ring taken away the seat is offered again, a walk to the now reachable seat that is cancelled leaves no note, and she jumps on, else SETUP.

First run (Sunset Valley, off arm): SETUP, "round 3: the order did not run to its end". The log shows four failed plans of the cat, each with a chair of the ring named, so the seat was closed off at those moments. The whole check had run 51 game minutes, so no one hour wait had run out: an order had ended early, or had been refused or dropped. The old check did not say which. The cause is not proven. Likely: her order, with the lowest priority, was pushed aside by another one. She cannot have ended on the chair after a failed plan to the seat: the game then only walks to the chair's routing slots and still ends the order as failed. If that last walk ever works, the ring has a gap from some places; the check now looks for it.

Since then:

- Her own orders in the check carry the priority High, so a social or a need is less likely to push them aside. Her queue is emptied and she is taken off any seat before each round.
- Only this cat's tries at this chair are judged. The counters are for the whole town (another pet may fail at its own sofa meanwhile) and are not used for a try or a note.
- A round counts only when she asked for the way to this seat, found none, a note was made and she ended outside the ring. Anything else is done again, at most three times in all, else SETUP.
- The player's order is done again in the same way, up to three times, then SETUP. WRONG stays for an order that the fix itself refused.
- Each walk that is cancelled on the way, and the last jump, get up to three attempts. A note after a walk that was really cancelled is WRONG at once.
- The note of a round that is thrown away is dropped by the check, or the next round would not be offered in the on arm.
- The answer names the reason for each thrown away round: whether and why the order was cancelled, read when it leaves her queue, the lot, places, posture, queue, who uses the seat, whether she may use it and may enter the room, and the last try with its distance to the seat. The full text is in the log. No new order is begun after 14 game hours.

"Offered" in the check means that this fix did not refuse. `objfailmemo` may refuse in the off arm as well.

## Not covered

- Each animal finds out for itself: with three dogs there are three failures.
- The first failure still happens.
- The game names one thing for each failed plan. When two things close the same seat off, moving the other one in live mode does not end the note.
- When no failed plan names a thing in the way, nothing is remembered and the animal tries again as before.
- Tables, counters and desks (several places, one plan each) and dogs on beds are read from the code, not in the forced check.
- The search for something else (need, TV) is not in the forced check, only read from the code.
- The check uses a chair closed in by chairs, not the sofa with the coffee table of the logs.
