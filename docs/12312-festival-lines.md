# 12312: places in line at the festival objects, face paint over a trip

**Status:** built 2026-12-23 from code, NOT RUN in game. Source `mods/ts3fixes/src/FestLines.cs`, checks `FestLinesChecks.cs`,
repro steps `mods/ts3agent/src/plugin/Handlers/ForceFestLinesHandlers.cs`. No tuning value changes. Counters are would / fixed / errors.
The hooks are always installed and read the switch per call; each wraps the body that is installed and calls it.

| Switch | Default | Slots | What it does |
|---|---|---|---|
| `minifridgeline` | on | 116683 would / 116684 given back / 116685 errors | a snack at the mini fridge that ends early gives the Sim's place in line back |
| `deskline` | on | 116686 would / 116687 given back / 116688 errors | a customer of the kissing booth (or a guest of the resort front desk) who is called off gives the place back, also when the attendant has left or stands at another desk |
| `facepainttrip` | on | 116692 would / 116693 timer set again / 116694 errors | face paint keeps EA's timer, with the time that was left, over a trip |

116689-116691 and 116695-116712 are spare.

## minifridgeline

- Cause: a Sim who orders a snack takes a place in the fridge's line; EA gives it back only when the order runs to its end. An order that ends early (the player takes it back, or the Sim is sent elsewhere) leaves him first in line, and the next Sim waits for him.
- What the player sees: nobody else gets a snack from that fridge.
- Fix: after the order's end, a Sim still in the fridge's line gets his place taken out, unless another snack order of his at the same fridge is running (a second order that is taken out of the queue must not cost the first one its place).

## deskline

- Cause: the same at the kissing booth and the resort front desk, where EA looks for the line through the attendant; when he is gone or stands at another desk by now, the customer's place stays.
- Fix: after EA's end of the order, a Sim who has waited in line and still has a place at a booth (or a front desk) gets it taken out. A Sim runs one order at a time, so such a place is a leftover.
- The front desk is covered by code only: it has NO repro of its own (the repro uses the booth).

## facepainttrip

- Cause: EA's face paint wears off by a timer kept in a table that is not saved with the Sim; a trip builds the Sim anew and the timer is gone, so the paint never wears off.
- Fix: before the family leaves, the hours left on each timer are noted (memory only, emptied at each departure); after the arrival the same Sim gets EA's own timer again with what was left (EA's alarm, kept in the save, callback `SimDescription.RemoveFacePaint`, and EA's own table entry), exactly as the booth does it.
- Not covered: a move to another town (the same path is not checked), and paint that already lost its timer in an older save.

## Overlap with other branches (read, not run)

Hooks of different classes chain in any order. The export hook of this fix and the hooks of `departguard`, the trip-death fix and `tripimportguard` always call the original, so none skips another. A core that replaces `ImportTravellingHousehold` with EA's body plus its own calls takes our hook on its body and runs it after. If the import throws, the timer is not set again (as before the fix). A test merge with these branches was NOT done.

## Saves

The fix writes only EA's own alarm and EA's own list entry, exactly as the booth does; no class or value of ours gets into the save. Our own notes live in memory and are emptied at each departure and used up at the arrival.

## Limits

- Not tested in game. Read only in code, not seen: the opening hours of the kissing booth in the shipped tuning (the repro sets the clock to 12 and says so if the booth is closed); that the front desk behaves like the booth.
- Our own numbers (EA gives none): each step of a repro waits up to 90 Sim minutes (void after that); the face paint repro starts EA's timer with 0.5 hours left and counts paint that is still there after 45 Sim minutes as staying; the booth repro lets the customer walk at least 3 m (6 and 9 m in the setup).

## Test

Repros `minifridgeline-force`, `deskline-force`, `facepainttrip-force`: off `verdict: BROKEN`, on `verdict: FIXED`, errors 0. Queues `force-<switch>-1223`. SIMULATED at the fridge and the booth: a Sim is put first in line, his order is made but not run, and EA's `Cleanup` of it is called. The face paint repro makes no trip: EA's paint and timer, then the departure and arrival parts of the fix are called, the timer is removed in between as EA does when it builds the Sim anew, and the repro waits up to 45 Sim minutes. Undo puts back places, family funds, gender preference, liking, moodlet, paint, food and objects; a relationship that did not exist before the kiss stays (do not save after).

`minifridgeline-force` and `facepainttrip-force`, game run of 2026-12-24: both stopped in the setup because the active Sim did not stand. A new step (op `stand`)
now ends what he does, with a reset if need be, and the setup places him in the open at home; undo puts him back and gives him his needs and autonomy again.

Load r37 (2026-12-24): `minifridgeline-force` with the switch off: the first Sim's real order was taken back on the way and 116683 went up, so he was still in line; then EA's queue refused the second Sim's order and the
test gave no verdict. `deskline-force` found no booth, because the booth is not in the buy catalog. Both tests now call EA's `Cleanup` directly and the booth is made by its resource key. Not shown by them: the walk, the
second Sim's turn, and the resort front desk. Not yet run in game.
