# 12786. One failed idea does not silence the whole animal (2027-01-02)

Status: built from code, NOT RUN in game. Sources `mods/ts3fixes/src/PetMind.cs` and `PetMindChecks.cs`. No tuning file changes, nothing new in a save. Mutation run: skipped.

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
