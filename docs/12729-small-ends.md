# 12729. Four small ends the game forgets (2027-01-01)

Status: proven in game 2027-01-01 (forced run multi-06a and multi-04a). Sources `mods/ts3fixes/src/SmallEnds.cs` and `SmallEndsChecks.cs`. No tuning file changes, nothing new in a save.
Four bugs of the game. Mutation run: skipped.

| Switch | Default | Counters |
|---|---|---|
| `firepitends` | on | 124040-124042: finished gatherings left (off) / let go (on) / errors |
| `rockhungry` | on | 124050-124052: loop steps past the time (off) / rockings ended (on) / errors |
| `coursefun` | on | 124060-124062: laps without gains (off) / rides with gains (on) / errors |
| `threeromances` | on | 124070-124072: checks with enough romances (off) / wishes fulfilled (on) / errors |

## What happens

- **Fire pit** (`PicnicSituation`, `PicnicObjectImpl`). A fire at a pit is a picnic for the game. Who comes near gets the role and the motive `BeAtPicnic`, and so do his household and his friends on the lot. When the fire goes out, or after about two hours, `EndPicnic` only stops the broadcaster. That lets go each Sim who walked in once. Who was added as family or friend keeps the motive, also in the save, and 14 rows of the game's tuning pull a Sim with it to picnic things and group chats. The pit also keeps the finished gathering, and a new one starts only when there is none: every later fire gathers nobody.
- **Rocking chair** (`RockingChair.Rock.RockLoop`). The loop asks whether the time is up only when the child is not sleepy. A sleepy child gets a sleep order, but that order refuses a child who is Very Hungry or Starving. So the parent rocks on until somebody cancels, and the child is not fed.
- **Jumping course** (`HorseJump.RunJumpingCourse.Run`). The game's table gives the rider 40 Fun an hour for the course and 25 for a single jump. Only the single jump begins its gains. So on the course the rider gets only what every ride gives: half a point of Fun and of Social at each update of the needs. Each jump of the course also takes the missing Fun for "full". So a rider who started by himself stops early, and one who was ordered is stopped at the stricter limits for a "full" Sim, for example as soon as Social is at 0 or below.
- **Three romances** (wish 2483924864). Its row in the table has no event and no check, so the default check answers "not yet" for ever. The wish comes from the Magic Fate Ball when it says no to true love.

## The fix

- `firepitends`: after the game's `EndPicnic` the gathering is left with the game's own `Situation.Exit`, which gives back every role and motive, and the pit is free. The same runs once after loading for finished ones in an old save. The picnic basket ends its picnic another way and is not touched, so `picnicexit` (docs/645) works beside it.
- `rockhungry`: a child who is sleepy, too hungry to sleep and has no sleep order is rocked as long as one who is not sleepy (45 or 60 minutes, by chair). One who slept in the arms longer than that and then gets too hungry: the rocking ends at once and the parent gets up.
- `coursefun`: the gains begin when rider and horse are in step and end with the ride, also when a reset breaks it off. The game's own clean-up of an order ends gains too, but for a course it throws before that when one of the jumps was sold during the ride.
- `threeromances`: the check counts the Sim's romantic relationships in this town, without the dead. A promised wish comes true at the game's own retest, at most two hours later.

Not covered: the wish is not offered to a Sim who already has three romances, as with the game's other wishes that are already true. Partners from other worlds do not count. Single jumps are unchanged.

## Test

`firepitends-force`, `rockhungry-force`, `coursefun-force` and `threeromances-force`. All people in them are made for the test.

- The fire pit is lit and put out by the game's own code. No real save and load is made: one gathering is ended without the fix, then the step after a load is called.
- The chair's loop is called with the time set by hand. Nobody sits in the chair, and the child is not carried.
- The ride is real: mount, course, 15 minutes, cancel. The game lets the needs of a Sim run only near the player (the played family, its lot, the screen), so the test holds its rider in that state; before that her needs stood still with and without the fix. Every ride gives Fun and Social alike and the course's row has only Fun, so the test sets both to 30 and counts how much more Fun rises than Social: about 10 in 15 minutes with the fix, about 0 without. It goes over one jump, a copy of the bought one on a community lot without other jumps. The test reads that the ride ended its gains itself, before the game's clean-up. A reset, a jump sold during the ride and a rider who stops early by himself are not tested.
- For the wish the game's own retest runs on a copy of the wish manager. How the slot empties and the points come is not tested.

## Result (2027-01-01, run multi-06a, the other three multi-04a)

Sunset Valley, simler90's core installed, in one game together with other pull requests. No errors counted.

| Switch | Off | On |
|---|---|---|
| `firepitends` | The first fire is out: a Sim is still at it and the pit counts as taken. A second fire gathers nobody | Both are free, and the second fire gathers them again |
| `rockhungry` | A baby who is tired but too hungry to sleep: the rocking goes on even after its time | It ends when its time is over. A fed baby falls asleep in both |
| `coursefun` | In 16 minutes of the course Fun and Social both rise by 5, what any ride gives | Fun rises by 9.9 more, of the 10.8 in the game's table. Breaking off ends the gain |
| `threeromances` | The Sim has 3 romances and the wish for 3 stays open | It comes true with the third, not with the second |

Forced: a real horse with a rider rode the course. The test kept the rider's needs running, as the game does for a family you play.
