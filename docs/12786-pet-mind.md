# 12786. One failed idea does not silence the whole animal (2027-01-02)

Status: proven in game on 2 January 2027 (run multi-29e), both tests, off and on. First game run on 2 January 2027 (run multi-29d): both tests stopped while setting up, see "First game run". The setup was repaired before the second run. Sources `mods/ts3fixes/src/PetMind.cs` and `PetMindChecks.cs`. No tuning file changes, nothing new in a save. Mutation run: skipped.

| Switch | Default | Counters |
|---|---|---|
| `petownfail` | on | 125960-125966: marks set on an animal (off) / not set, a note kept instead (on) / errors / offers refused for its own note / for somebody's note about it / marks let through after three failures / notes ended early |
| `petpicklog` | off, for test runs | 125950-125954: picks not written (off) / lines written (on) / errors / lines over the cap / searches that paused. 125970-125987: per group (family animals, other animals, people) searches, microseconds, offers scored, found nothing, over within a minute, idle minutes before a pick |

## What happens

When an order fails, `InteractionQueue` marks its target with the time (`GameObject.UpdateBlockTime`). For 4 sim-minutes free will refuses everything this object offers, and until minute 15 every score of it is multiplied by minutes / 15. For a chair that cannot be reached this is right.

The target of a solo order (running around, scratching, looking around) is the animal itself. One walk that fails takes all its solo offers away at once, and those of everybody who wants to play with it or pet it. A Sim who cannot reach the animal does the same to it.

## The fix

`petownfail`: when the target is an animal and the order ended because a walk failed, the mark is not set. A note is kept instead:

- Its own order: this order, in this room, for 20 sim-minutes, the second time within 6 hours for 60, the third for 180. Outdoors the note holds within 10 m.
- Somebody else's order: this Sim leaves this animal alone for 15 sim-minutes. Everybody else may still come.
- Some offers only hand over to the real order, which the animal then does to itself (a dog or cat that wants to pee). When that one fails, the offer that led to it is noted, however long the walk took.
- A note ends when the order works, when the animal is somewhere else, when a door of the lot is locked or unlocked, after build or buy mode, and when the world is left.
- Three failed walks of its own within 10 sim-minutes: the game's mark is set as before. So an animal that is shut in does not try one order after another.

Only free will asks the notes. Orders of the player, clicked moodlets and situations do not. When the order was called off or something was in use, the game's way stays. Marks on things and on people stay.

`autonomyfailcooldown` (two failures, two hours, every room) works on beside this. The longer refusal wins.

`petpicklog` writes one line for each choice of a family animal (hour, room, number of offers, the best three with scores, the pick, hunger, energy, bladder) and one for the end of each order (minutes, done or not, reason, result of a social, the next order). At most 60 lines a minute. The minutes count from the pick, from the end of the order before or from the game's own start time, whichever is latest. So an order that another Sim gives to an idle animal can look too long.

Not covered: offers that hand over to an order on the ground (grazing, digging, scratching the back, ponds, puddles, playing on a carpet). When that one fails, the game marks the ground as before, and no note is kept. Also orders that fail without a failed walk, for example running around when no way was found at all: the game sets no mark there either. How long an animal near the camera stands awake is not counted here.

## Test

`petownfail-force`: an own dog, an own woman and an own chair on the home lot. The dog's best solo order goes through its queue with a walk that no planner can plan. Read: the mark, the scores of its other offers and of this one. Then the same order works but hands over to one whose walk fails two sim-minutes later: the order that handed over must be refused. Then the woman fails to reach the dog, the dog fails to reach the chair, and the dog fails three times in a row. `petpicklog-force`: two searches of the dog, a wait until the order it chose second really runs, and then an order of the player. A chosen order that ends or is refused before it runs is searched for again; when none is seen running the answer is SETUP.

Each Sim is put into the world first and then moved to a free place outdoors. When no place is found, the answer counts why: points of another lot, nothing found by the game, or places indoors, off the lot, too near or too far.

## First game run

Run multi-29d, 2 January 2027, Sunset Valley.

- Passed: nothing of the two switches was tested. Only loading, `make` up to the search for a place, and the clean-up ran (2 test Sims taken away, failed 0).
- Did not pass: `petownfail-force` and `petpicklog-force` both stopped in `make` with "no free place outdoors on the home lot", for the dog and for the woman.
- Very likely cause: the test asked the game for a place for the lot itself, not for the Sim. The game's own code always passes the thing to be placed. A full yard is very unlikely: in the same run, on the same home lot and from the same start point, `pettired-force` placed a dog and a horse by asking with the animal itself, and its clean-up had ended 8 seconds before this `make` failed. One gap is left: that test does not check that its places are outdoors and on the lot. As a confirmation the next `make` also asks the old way, at the place each Sim just took and without counting that Sim, and prints the answer ("the lot itself as the thing to place finds a place"). False twice confirms the cause.
- Repaired: the search now uses the dog, the woman and the chair themselves. Read again and repaired in the later steps, before they ever ran: the same mistake in the search for another room; `make` now waits until the game counts the two Sims as being on the lot; after a need is set the test waits for the next tick of the game clock before it scores, because `desireslope` keeps a need's worth for one tick; the woman must be free before she gets her order.
- The fix itself was not changed. Not yet run again.

## Second run (2027-01-02, multi-29e)

Sunset Valley, in one game together with other pull requests. Verdicts off BROKEN, on FIXED, no errors counted.

| Switch | Off | On |
|---|---|---|
| `petownfail` | After one failed walk the dog is marked and all its ideas count next to nothing, also when a woman did not reach it | No mark. Only the idea that failed waits, and only in that place. The woman waits, others may come. A third failure in a row brings the old pause back |
| `petpicklog` | No line | One line for each choice and one for how it ended |
