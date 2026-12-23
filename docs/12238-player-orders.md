# 12238. Repairs of released switches: a player's order is never cut short, refused or dropped (2026-12-23)

Status: built from code, NOT RUN in game, no forced repros yet. Source `mods/ts3fixes/src/PlayerOrders.cs`, called from the hooks named below. No new player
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

## visitfamily
`VisitCommunityLot.GetFollowers` is EA's (80 % in the shipped tuning, who is free, who may go to this kind of place). It is asked once, only for a trip the shortcut would take.
Nobody: the townie is placed alone, as before. Everybody unseen: all are placed and form a group. Somebody in view, or a toddler among them: EA's walk, together.
A family member without a safe spot stays at home.
Cost: nothing is added for a trip alone except the pick. With family: one spot search each, and more Sims on the lots, as in the game. Not measured; no switch, because no walk comes back except when somebody is in view or a toddler comes along.
Mod versions of the visit that run EA's code get the same. A staged arrival (`stagedarrival`, off by default) still goes alone.

## trashorder
The household rule stays: a Sim who empties the can on his own uses the indoor way out while the lot is remembered. The switch text says so now.

## toiletorder and facilityhhwait
A nauseous Sim (`Toilet.Vomit`) waits in the same line and isn't sent to a shower either. He can still be told to do something else first; not changed.
The 10 sim-minutes are our number, the one the code comments always named. #1790 and #1879 don't change the planner.

## Old saves
Four hook bodies changed; the released ones are kept as `RunHook_v036`, `SlotsHook_v036`, `PartsHook_v036`, `PutHook_v036`.

## Looked at and right
`wildlotskip` (only wild animals) and `privacyshoo` (ends a wait early in the player's favour).
