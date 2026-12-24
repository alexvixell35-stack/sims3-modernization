# 12286. Rummaging, homework help and instruments

2026-12-23, branch `fix/rummage1223`. Read from EA's decompiled code, built, **not run in game**. Code:
`mods/ts3fixes/src/RummageAgain.cs`, checks in `RummageAgainChecks.cs`. Counters are would / fixed / errors.
No shipped tuning value changes.

| Switch | Default | Counters | In one line |
|---|---|---|---|
| `recyclerummagereset` | ON | 116193-116195 | an outdoor recycling bin can be rummaged again the next day, like the trash can |
| `futurerummagecancel` | **off** | 116196-116198 | a rummage in a future trash pile that is broken off finds nothing |
| `homeworkhelp`, second part | ON (switch of docs/565 §7) | 116199-116201 | a waiting homework order that is taken away leaves the running one alone |
| `playlistkeep` | ON | 116202-116204 | a failed walk to an instrument takes only this Sim off its list of users |
| `nanitejarleak` | ON | 116205-116207 | the emptied nanite terrarium is destroyed after use |

116208-116222 are spare.

## 1. `recyclerummagereset`

**EA's code.** A rummage ordered by the player marks the can or bin at its start, and the order is offered only without the
mark. The outdoor trash can takes its mark off every day at 0:00 with an alarm of its own. The outdoor recycling bin shares
the order and the mark but has only the weekly alarm that empties it, and that one does not touch the mark. So Rummage is
offered once for each bin and never again, also after saving and loading.

**That EA forgot this is our inference.** No text, tooltip or tuning comment of EA says how often a recycling bin may be
rummaged. We conclude it from the shared order, the reset of the can and the missing one of the bin.

**Fix.** One alarm for all bins at 0:00, on the same days as the can's. It takes the mark off every bin that is no trash can.

- **While a Sim is rummaging:** the mark is only read when the order is offered or started. The running rummage goes on and
  keeps its finds; afterwards the bin can be rummaged again on the new day. EA's trash can behaves the same.
- **After a load:** the alarm is never written into the save and is set at each world load. A bin marked in an old save
  is free from the next midnight on.
- **One alarm, not one per bin:** buying, moving or removing a bin adds none. A second world-load call with the same alarm
  manager adds none either, and at world quit the alarm is taken off by the manager that made it.
- **Other lots:** the pass asks for all bins in the world, not for those of the active lot. A bin that is not in the world
  at midnight (in a family inventory, or on a lot that an optional unload switch of ours has taken out) keeps its mark until
  the next midnight at which it is there.

## 2. `futurerummagecancel` (off)

**EA's code.** The rummage in a future trash pile (Into the Future) ends with a roll for a find. EA knows whether the
rummage was finished and passes that on for the need gains, but the roll does not ask. A player who cancels at once has the
same chance as one who waits the full time.

**Why it is off.** EA's junk pile (Ambitions) rolls its bonus object after a cancel too. Two objects with the same
behaviour make it open whether EA wanted it, and the switch would take a shortcut from the player. The junk pile is not
touched.

**With the switch on.** For the roll right after a broken-off rummage the chance is 0, for each other rummage it is the
tuned number. Nothing yields between the two lines, and only this roll reads the number. Everything that breaks the
rummage off counts, also a need or a fire.

## 3. `homeworkhelp`, second part

**EA's code.** Every homework order runs the same clean-up, also one that has never started: homework off the Sim's use list
and back into the pocket, solo and two-person meeting place destroyed. If the player cancels a second homework order that is
still waiting, that clean-up hits the running one: the meeting place goes while the helper is on the way.

**Fix.** The clean-up is skipped while another order of the same Sim is running with this homework. That is an order whose
target it is, or Copy Homework, which also has the Sim's own homework in hand. A running order has left the queue before its
own clean-up, so that one always runs, and a reset empties the running orders first.

**Player orders.** No order is refused, added, cancelled or moved. Cancelling the running order works as before. Cancelling
the waiting one takes away just that one.

**With the first part** (docs/565 §7, in main): that one ends a helper's order that starts without a meeting place. It sits on
the helper's order, this one on the clean-up, so they share no method. This part removes one of the reasons for the missing
meeting place; the first still catches the others (homework finished before the helper came).

**Not covered:** an order of *another* Sim that is running with the same homework.

## 4. `playlistkeep`

Shown by code only: no forced repro. Two Sims have to be at one piano, one playing and one on the walk, and no test run got them there; the agent command
`playlistkeep_force` stays for a run by hand.

**EA's code.** When the walk to a piano, a drum kit or another fixed instrument fails, EA clears the whole list of users. Two
Sims can be on it when both set out at nearly the same time: each order asks whether the instrument is free, then may take a
few seconds (standing up) before the Sim gets on the list. If the walk of one fails or is cancelled, the other loses his
place too, and the instrument counts as free while he plays. This is rare.

**Fix.** Only the Sim whose walk failed comes off. Another user stays only while he has a running order to play or an order
at this instrument. Everyone else (gone, idle, busy elsewhere) is taken off as in EA's code, so nobody stays on for ever
because of this fix. The usual end of each player's own order takes him off later. With nobody else to keep, EA's code runs.

## 5. `nanitejarleak`

**EA's code.** Clean with Nanites takes the terrarium out of the Sim's pocket and forgets it. It stays in the game and in the
save, in no place at all, one for each use.

**Fix.** After a completed cleaning the terrarium is destroyed if it is in no inventory and not in the world. Terrariums lost
in older saves are not searched for. If the game resets the Sim in the middle of the order, that one is still lost.

**With #1143** (`nanitetrashrare`, docs/2071): both hook the same order. This fix reads the terrarium before the order and
destroys it afterwards; #1143 looks at it only during the order. They chain in either order: the later hook
calls the earlier one. The two branches were merged for a test on 2026-12-23: only lists conflict (keep both sides), and the
merged tree builds. The two together have not been run.

## Numbers of our own

EA's code gives none of these; they are used only in the repros: waits of 1 to 40 seconds, the piano 15 m away and at least
6 m between it and the second Sim, chance 100 for a find. That the product names contain "recycl", "trashpile" and "piano" is a guess
the setup step reports when it is wrong.

## Repros

Each has a queue `force-<name>-1223`, runs off and then on, and ends with its own switch's check.

| Repro | What it does |
|---|---|
| `recyclerummagereset-force` | A bin is placed and marked, the clock goes to 0:00, our alarm runs by itself. |
| `futurerummagecancel-force` | Simulated: the two calls at the end of EA's rummage (need gains off, then the roll) are made directly for the active Sim, once finished as the control, once broken off. Build with the switch on; needs Into the Future. |
| `homeworkhelpwait-force` | A pupil gets the help order twice; the waiting one is cancelled. Counters of the second part of `homeworkhelp`. |
| `nanitejarleak-force` | An NPC cleans a pile with nanites; is the empty terrarium still there? Needs Into the Future. |
