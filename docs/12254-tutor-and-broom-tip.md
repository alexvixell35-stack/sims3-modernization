# 12254: tutor and pupil, and the tip for a rider who is gone

**Status:** built 2026-12-23 from code, NOT RUN in game. Source `mods/ts3fixes/src/TutorBroom.cs`, checks `TutorBroomChecks.cs`,
repros `ForceTutorBroomHandlers.cs`. No tuning value changes, no numbers of our own. Counters are would / fixed / errors.
All statements about EA's code are [verified, decompiled].

| Switch | Default | Slots | What it does |
|---|---|---|---|
| `tutorwait` | on | 115310 / 115311 / 115312 | school tutoring: tutor and pupil notice when the other one drops out |
| `broomtipgone` | on | 115313 / 115314 / 115315 | nobody pays a broom rider who left while the spectator walked to the tip jar |

115316-115339 are spare.

## tutorwait

- Cause: `TutorObject.TutorSim.Run` puts the lesson (`GetTutored`) next in the pupil's queue, without a link between the two orders, and
  waits. The wait asks for "no pupil" and "the pupil has begun", and nothing ever sets "no pupil".
- When: the pupil is still busy when the tutor arrives. Right after the talk both are normally free, so this is seldom.
  - The lesson is taken out of the pupil's queue: the tutor stands there until he is cancelled or a need drives him off.
  - The tutor is cancelled: EA breaks off what the pupil does at that moment. The lesson stays in his queue, runs alone, and his school
    performance rises at the tutor's rate with no tutor there.
- Fix: EA's own way out for "no pupil" is used.
  - The lesson is gone: the lesson has no pupil any more. EA's wait ends with its normal "cancelled", and EA skips the step that would
    break off the pupil's order.
  - The tutor is gone: the waiting lesson is taken out of the pupil's queue. What the pupil does goes on. Only a tutor's order that had
    started does this. The book has the order in its own menu, so a second one can wait; cancelled there, it leaves the lesson alone.
    (EA's own cleanup still counts it as one of the two ends after which the book is removed. That is not changed here. The forced
    repro doesn't show this case.)
  - One of them is reset during the lesson: the other one gets EA's own "cancelled" and stops too.
- No Sim gets a new order. A tutor sent by the player ends as if the lesson had been cancelled.
- No waiting limit: EA has none here, so a tutor still waits as long as the lesson is in the queue.
- What stays: if the tutor is cancelled within the first sim-minute after he has reached his place, EA still breaks off the pupil's
  present order. The hook gets control only at EA's first look, one sim-minute into the wait. The leftover lesson is removed in that case too.
- Not tested: a save made while the tutor waits. From the first look on the wait runs inside the hook.

## broomtipgone

- Cause: `MagicBroomArena.WatchStuntRide.Loop` reads the rider after the walk to the tip jar. Only the event asks whether there is one; the
  spectator pays (when he is in the active household), and the next line reads the missing rider: script error.
- When: the ride ends while a spectator walks to the jar.
- Fix: the walk counts as failed when nobody rides at its end. No tip, and EA's own last line ends the watching.
- A rider who leaves during the tip animation is still paid: EA holds on to him from before the animation.

## Overlap

- `arenabroomowner`, `arenatipowner`, `arenaswitchwatch` (#1643) hook other methods of the broom arena. Merge in any order.
- `tutorjigleak` and `tutorjigspot` (#1647) are about `Sim.Tutoring`, skill tutoring between adults, a different class.
- docs/data/mod-method-diff.csv lists neither class, so simler90's core mod does not replace them as far as that list shows.

## Looked at and left alone

- The broom that is faded out before the way to the arena and may stay invisible when the way fails: whether the inventory keeps that is
  not certain from the code.
- `PoolTable` "Tip" pays without a player at the table too, but without an error; `GraffitiSurface` "Tip" reads the painter without a test.
  Neither is built here.

## Repros

`<switch>-force`, queues `force-<switch>-1223`. Expected: off `verdict: BROKEN`, on `verdict: FIXED`, errors 0.

- `tutorwait-force`: SIMULATED, in one command; nobody walks or teaches. EA's orders are put into the lists of an adult NPC and a pupil, the
  lesson behind the pupil's present order. Everything is put back in the same command. Three endings are judged one by one:
  - the lesson is cancelled, then EA's look of the waiting tutor is called: does he wait on for nobody?
  - the tutor is cancelled and EA's look is called: is the pupil's present order broken off? The step that does it stands in the middle of
    EA's `Run`, which can't be called here (EA refuses the walk outside the Sim's own task). The test copies that one line; whether it
    applies comes from EA's code or the fix.
  - the tutor is cancelled and EA ends his order with its clean-up: is the lesson still on the pupil's list, and does EA's test let him begin it?
  - The verdict is BROKEN or FIXED only when all three agree. A reset during the lesson has no forced repro.
- The older version played the orders for real and cancelled the tutor in the tick in which he arrived. That is before EA's first look, the
  case under "What stays": the pupil's order is broken off with the fix too, so that test could not come out FIXED.
- `broomtipgone-force`: the active Sim watches at an arena made for the test (a book model, nobody really rides) with a certain tip. The
  rider is taken away in the tick in which the walk to the jar begins. The off arm causes EA's script error on purpose; the money goes back.
