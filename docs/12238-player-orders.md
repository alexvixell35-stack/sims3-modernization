# 12238. Repairs of released switches: a player's order is never cut short, refused or dropped (2026-12-23)

Status: built from code; a first run of the forced repros on 2026-12-23 is noted in section "Forced repros". Source `mods/ts3fixes/src/PlayerOrders.cs`, called from the hooks named below. No new player
setting and no new swap; no tuning value changes. Claims about EA's code are [verified, decompiled].

| Repair (name only for a forced repro) | Repaired switch | Counters would / done / errors | Before (v0.3.6) | Now |
|---|---|---|---|---|
| `shuffleorder` | `shuffleboardnpccap` | 114860 / 114861 / 114862 | the cap ended ordered games, and each new order within the hour | no round start is judged while a Sim plays by order |
| `slotretryend` | `slotretry` | 114863 / 114864 / 114865 | the order vanished without balloon and shrug | EA's ending |
| `visitfamily` | `visit`, `visitonlot` | 114866 / 114867 / 114868 | unseen townies always went alone | EA's own pick of family is asked |
| `trashorder` | `trashoutsidefallback` | 114869 / 114870 / 114871 | an ordered Sim used the indoor can for 4 sim-hours after one failed path | an order goes to the outdoor can |
| `toiletorder` | `facilityplan` with `showerpeeplan` | 114872 / 114873 / 114874 | an ordered toilet use could become a shower | a shower only for a Sim who chose the toilet himself |
| `facilityhhwait` | `facilityplanhh` | 114875 / 114876 / 114877 | an order moved as soon as a wait of 10 sim-minutes was predicted | only after 10 sim-minutes really waited |

114878-114889 are spare. The six names answer "on" always; the runtime table can turn one off, so that a repro can show the old way.

## shuffleorder
An order is read from the priority level or the user flag of what is in the Sim's queue for this board; EA hands the level on from throw to throw.
Asked are the players and the whole active household, because a guest invited with "Play With" can reach the board before the Sim who invited him.
Games that Sims start themselves keep the limits (2 games, 3 sim-hours, the night; numbers of our own), household Sims included.
When the ordered Sim leaves, the others are judged again from the next round start.

## slotretryend
Two faults. (1) EA's try runs quietly; when no retry was allowed, nothing played the failure afterwards. (2) `ExitReason.Default` holds `RouteFailed`,
so the test before the second retry was always true: that retry, the only loud one, never ran. So every failed case was silent.
All seats taken before the walk: EA's own call runs untouched. Any other quiet failure: EA's `PlayRouteFailureIfAppropriate`, with EA's tests (on screen, not cancelled).
Difference from EA there: the balloon has no picture of a blocker, and the Sim doesn't step up to it first. After a cancel by the player nothing plays.
The second retry now really runs: one more route plan in a failed case.
A seat that is removed before a retry counts as a failed walk. All seats taken while the Sim is on his way: EA ends that quietly too, unchanged.

## visitfamily
`VisitCommunityLot.GetFollowers` is EA's (80 % in the shipped tuning, who is free, who may go to this kind of place). It is asked once, only for a trip the shortcut would take.
Nobody: the townie is placed alone, as before. Everybody unseen: all are placed and form a group. Somebody in view, or a toddler among them: EA's walk, together.
A family member without a safe spot stays at home.
Cost: nothing is added for a trip alone except the pick. With family: one spot search each, and more Sims on the lots, as in the game. Not measured; no switch, because no walk comes back except when somebody is in view or a toddler comes along.
Mod versions of the visit that run EA's code get the same. A staged arrival (`stagedarrival`, off by default) still goes alone.

## trashorder
The household rule stays: a Sim who empties the can on his own uses the indoor way out while the lot is remembered. The switch text says so now.

## toiletorder and facilityhhwait
An order is an action that isn't autonomous, or one with the player's priority level or user flag (an order can push the next action as "autonomous").
A nauseous Sim (`Toilet.Vomit`) waits in the same line and isn't sent to a shower either. He can still be told to do something else first; not changed.
What `toiletorder` gives is small: no shower the player didn't ask for. It doesn't keep the Sim waiting. EA's toilet line gives up about one sim-minute after the Sim got to his place in it
(`kTimeToWaitInLine` 0 in the shipped tuning, looked at once a sim-minute); if the toilet is still busy then, the order ends with EA's failed-walk balloon, as without our mod.
For the same reason a use of a toilet never reaches the 10 minutes of `facilityhhwait`: there an ordered Sim isn't moved by the planner any more, only by EA's own single search for another toilet.
That repair matters at showers, baths and sinks (EA waits 15 sim-minutes there).
The 10 sim-minutes are our number, the one the code comments always named. #1790 and #1879 don't change the planner.

## Forced repros
`shuffleorder-force`, `facilityhhwait-force`, `slotretryend-force`, `trashorder-force`, `visitfamily-force`; queue `force-playerorders-1223.json`,
agent steps in `ForcePlayerOrdersHandlers.cs`. The off arm turns the runtime name off and leaves the released switch on: that is v0.3.6's rule, inside the new hook bodies.
Forced by hand, so not proof for these parts:
- shuffleorder: no game is played. The next throw is put into the queue, the streak is filled up, the rule is asked. Control: the Sim's own game is still ended.
First run, 2026-12-23: shuffleorder, facilityhhwait and visitfamily BROKEN off, FIXED on.
Second run, 2026-12-23: toiletorder, slotretryend and trashorder without a verdict, the test was at fault in all three. Third run, 2026-12-23, with new set-ups:
- trashorder: BROKEN off (he used the indoor can), FIXED on (he used the outdoor can). The pile was gone both times. The BROKEN of the second run doesn't count: that test read a number EA never raises for the outdoor can.
- Room for big objects and test Sims: agent file `FreeSpot.cs` (up to 40 places per lot, our number); moved Sims go back with op undo.
- toiletorder: **not forced.** The log has the first Sim done with the toilet and on to a shower, and the ordered one on his way to the toilet: it was free again before the planner was ever asked. The line waits one
  sim-minute at most, so the case needs a use that lasts and a planner check inside that minute; the test could not hold that state. The step is removed. What stands for the repair is the code: v0.3.6 takes the predicted rest of the
  use for the wait, so it can send an ordered Sim to a shower at the first check. No run has shown that.
- slotretryend: never proven in game. The chair closed in by copies needed five set-ups. In the run of 2026-12-24 it stood right and the ordered walk failed as wanted, but `seatreach` (docs/686 §39) then
  walked the Sim 3.7 m through the chairs to the seat (`blockeduse: ... clip 3.7 m to slot`). The order succeeded, `slotretry` had nothing to do, NOBUG. So with `seatreach` on, a closed-in seat is no case for this repair; what stays are walks `seatreach` leaves alone or can't finish.
  The step now walks nobody (SIMULATED): the Sim gets the exit reason of a failed walk and the test before the last retry is asked, as `SlotRetry.cs` asks it. Off: the retry is left out. On: it runs. Control: after a cancel by the player it is left out in both arms.
  It doesn't show the balloon itself. Not run since.
- trashorder: a lot with an outdoor can and without a waste chute, home first; the Sim is put there. The indoor can is a copy beside him, nearer than the outdoor one.
- facilityhhwait: a free shower is set up outside; the first Sim's need is held low; the learned length of a use is set back.
- facilityhhwait: read once a sim-minute; under 7 is the old way, 9 or more the new one (EA ends the wait at 15). Between them: no verdict.
- trashorder: the failed walk before is written into the memory, not walked.
- visitfamily: EA's 80 % roll is set to 100 for the test. The share over many trips is not measured.

## Old saves
Four hook bodies changed; the released ones are kept as `RunHook_v036`, `SlotsHook_v036`, `PartsHook_v036`, `PutHook_v036`.

## Looked at and right
`wildlotskip` (only wild animals) and `privacyshoo` (ends a wait early in the player's favour).
