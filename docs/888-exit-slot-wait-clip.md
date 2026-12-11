# 888. Waits one Sim causes for another: hit table, and the exit-slot clip (`exitwaitclip`, `exitpushclip`)

2026-12-11, branch `fix/waitclip-1211` (off `test/combo-1211`). Decompiled code read with ast-grep (rules saved), ranked
with the `linewait:` / `lanewait:` / `standwait:` / `npcstallend:` lines of 1,303 distinct `ts3native-full.log`.
**Built from code, default off, not yet run in game.** Held jobs in §8.

## 1. Question

Which interactions make *another* Sim wait, where the wait could end with a short clip, and which of those are not fixed
yet. Four shapes, one rule each (`tools/static/wait-on-other.astgrep.yml`, 490 hits):

| Rule | Shape | Hits (files) |
|---|---|---|
| `wait-use-loop` | a loop that sleeps while an object, slot or part is in use or reserved | 28 (21) |
| `wait-block-push` | a Sim in the way is pushed, asked to move or routed around (`PushSimsStatic`, `PushSimsFromFootprint`, `RequestWalkStyle`) | 323 (162); 71 without the walk-style calls |
| `wait-partner-loop` | a loop that sleeps until a partner, follower or group member has arrived | 22 (16) |
| `wait-line` | a line (`SimQueue.WaitForTurn`, `WaitInLine`, `WaitForEnterSlot`) | 117 (80) |

Who is blamed in the logs: `python3 -I tools/static/wait-blocker-rank.py '<glob of ts3native-full.log>' 30` sums the
wait minutes by the interaction of the Sim that held the line, the lane or the spot.

## 2. Hit table

Costs are sim-minutes over all 1,303 logs unless a period is given. "Not logged" = no log line can see the case (no route
is planned; the Sim stands in its interaction).

| # | Site (EA) | Shape | Reachable | Already fixed | Cost in the logs |
|---|---|---|---|---|---|
| 1 | `SimQueue.WaitForTurn` (117 callers: toilet, fridge, sink, shower, bath, bookshelf, computer chair, workout, bar, serving platter) | line | yes | yes: `facilityplan`, `bathroomwait`, `lineswitch`, `linestale`, `fridgeshare`, `sinkfree`, `servingshare`, `rhshare`, `showertogether`, `bathtwin` | 60,072 (last two days 6,684: fridge 2,414, toilet 1,325, dishes at a sink 710, `SitAndWait` NPC 672). One user at a time by design: nothing a clip can end |
| 2 | Route interrupts: `ObstacleEncountered` / `DestinationObstructed` stand-and-wait | blocking | yes | yes: `clipwait`, `simpass`, the standwait family (lane, laneclip, lanesocial, dead, nodest), `socialjigclip`, `laneidlenudge`, `readlane` | standwait 13,790; lanewait 42,734 |
| 3 | `ChairDining` / `ChairBarStool.RouteToForSitting` push behind the chair | blocking | yes | yes: `seatclash` | - |
| 4 | **`Shower.WaitToLeaveShower`** (also `ShowerOutdoor`, `ShowerPublic_Dance`), **`SpaceSimulator.WaitToLeaveSpaceSimulator`**: one push, then `while (IsRoutingSlotObstructed(actor, RoutingSlot_0)) Sleep(5)` | use (the user waits for the Sim on its exit slot) | yes, where the privacy shoo does not clear the room first: a partner (not shooed), a pet, an outdoor / public shower, the space simulator. There a Sim in a conversation is never pushed, a busy Sim gets `BePushed` only queued behind its action, and a Sim that steps onto the slot after the push is never pushed | no for ordinary Sims (docs/889 listed it under `showershare`, which gates only showertogether pairs; `flagwait` covers the woohoo flag wait before it); the space simulator was an open lead there | not logged. Bound from the line logs: 2,346 sim-min of others waiting behind a shower or bath user | 
| 5 | **`GetOutOfBed.Run`**: `PartData.PushSimsFromFootprint`, then `!(pushed & !obstructed)` -> other side (single beds only) -> "routeFail", back to relaxing | blocking | yes: one unpushable Sim on the bed side's footprint | no | not logged (no route; the interaction that wanted the Sim up is lost) |
| 6 | **`RockingChair` stand-up**: slot test, push, slot test -> route failure | blocking | yes | no | not logged |
| 7 | `ChairLounge` stand-up (several exit slots tried in turn) | blocking | yes | no: lead (the rule must keep EA's slot order) | not logged |
| 8 | `SocialInteraction` partner waits (`ReceiveSocialInteraction`, `WaitForSynchronizationLevelWithSim`, 30 sim-min) | partner | yes | the walker's side: `socialreach`, `standwaitsocial`, `socialjigclip`, `socialdoor`; the long stalls are conversation linger (`npcloopexit`) | npcstallend 514 stalls, 354,606 |
| 9 | `GoHereWithSituation` leader loops (3), `GoHereWithHoldingInteraction` | follower | yes | partly: `followerlasttry`, `nopathmemo`; leader loop is docs/889's open lead (strand family) | `FollowerMeetUpAtPoint` 32 stalls, 24,120; 6,950 NoPath |
| 10 | `JungleGym.HangOutOn` holding the slide's line | line | yes | no: lead, not a clip (the holder's loop has no end of its own) | 2,405 behind it in 22 waits (15 runs) |
| 11 | `DivingBoard` / `WaterSlide` `while (objects intersect)` | use | yes | no: lead (pool family) | `Dive` 170, `Slide` 49 |
| 12 | `BedDouble.RouteToFreePart` pet shoo: `while (part.ContainedSim != null && < 20 min) Sleep(30)` | use | with a pet on the bed | no: lead | not seen |
| 13 | `HackySack`, `DJTurntable`, `Fireplace`, `PicnicBasket`, `DancerService` `while (UseCount / ActorsUsingMe > 0)` | use | only when the other user never leaves | no: docs/889 leads | not seen |
| 14 | `PushSimsStatic`'s own wait loop steps `i` twice a pass (`for (..; i++) { if (..) RemoveAt(i); else i++; }`) | blocking | yes | not needed: the loop polls again every 10 ticks, the skipped entry is read on the next pass | one extra 10-tick pass |

Built here: 4, 5, 6.

## 3. The bug

[verified, decompiled: `Shower.cs` 1796, `ShowerOutdoor.cs` 644, `ShowerPublic_Dance.cs` 634, `SpaceSimulator.cs` 634,
`GetOutOfBed.cs` 62-90, `RockingChair.cs` 393-405, `GameObject.cs` 3180-3260 and 5289-5336, `RoutingComponent.cs` 1491-1625]

- `EnableFootprintAndPushSims(hash, actor)` -> `PushSimsFromFootprint(.., waitForPushes: true)` ->
  `RoutingComponent.PushSimsStatic(actor, sims, .., allowPushOutOfConversation: false, .., priority Zero, bForceAllowPushOutOfInteraction: true)`.
  A Sim in a conversation is dropped from the list; a Sim in an interaction gets `BePushed` only when
  `AddNextIfPossible` at priority Zero sets `HigherPriorityNext`, which it never does against a running interaction: the
  `BePushed` is queued behind what that Sim does (one more on every call, no duplicate test) and the answer is
  `pushed == all`, false. With `waitForPushes` the caller then waits while any listed Sim still has a `BePushed`
  queued, up to `kTotalSimMinutesToWaitForSimsToBePushed` (15 sim-min).
- The shower then polls the slot with no clock, no exit reason and no second push. The leaver's commodity updates have
  ended, the shower stays in use, and every Sim in its line waits on.
- `GetOutOfBed` gives up at once: with one unpushable Sim on the footprint `pushed` is false, so the test fails even
  when the slot itself tests free. A single bed tries its other side; a double bed has none. The Sim plays "routeFail"
  and relaxes again; the interaction that asked it to get up runs into the same refusal.

## 4. The fix

`ExitClip.cs` (rules `ExitClipCore.cs`), a third hook on the two methods `showershare` and `seatclash` already swap:
`GameObject.IsRoutingSlotObstructed` (8 arguments) and `GameObject.PushSimsFromFootprint` (6 arguments). Installed only
when a base switch is on at load (`ApplyTuned`).

- `exitwaitclip` / `exitwaitcliphh`, wait sites (showers, space simulator). The exit push of a leaver in scope is
  started without EA's 15 sim-min wait for the pushed Sims (`ExitClipCore.PushMode` 1; EA's poll follows at once and is
  the wait). In the slot test, for EA's plain exit test (`ExitClipCore.ExitTest`: the Sim uses the object, slot
  `RoutingSlot_0`, Sims counted, nothing ignored) that EA answered `BlockedBySim`: EA's push is made again every 500 ms
  (no wait, Sims that already have a `BePushed` queued left out); after the leaver's grace the test answers free.
- `exitpushclip` / `exitpushcliphh`, push sites (beds, rocking chair), as `seatclash` does behind a chair. Before the
  push the slot is read: nothing in the way, an object, a child, or a single bed whose other side is free = EA's one
  push with its wait (EA swaps sides itself); else EA's push is started without its wait and the grace runs with the
  push made again every 500 ms;
  a slot that clears in the grace answers true; after the grace a 3 s grant makes EA's next slot test for this Sim,
  object and slot answer free, and the push answers true.
- Both: only when Sims alone are in the way (an object or a wall keeps EA's answer), none of them a baby or toddler; a
  showertogether pair keeps `showershare`'s own exit gate. The grace is `HhGraceMs(leaver)`: `npcclipgrace` gives an
  NPC about 1 s, a household Sim the shared 2.5 s. A pause or a gap over 2 s between polls starts the grace again.
- A leaver with nothing else queued gets EA's own `BePushed` next (as `PushSimsStatic` queues it), so it steps off the
  Sim it ended beside. A leaver with a queue walks on at once; its queue is not touched.
- Scope: base switch = Sims the player does not control; hh = household and selected Sims, only with the base switch.

Counters 9230-9249 (`kCounterSlots` 9250): wait sites [9230] held by a Sim, [9231] cleared in the grace, [9232] pushes
made again, [9233] clips, [9234] kept object, [9235] kept child, [9236] kept pair, [9237] exit pushes out of scope with
a Sim on the slot, [9238] step-offs, [9239] errors; push sites [9240] cases, [9241] cleared, [9242] clips, [9243] kept
other side, [9244] kept object, [9245] kept child, [9246] out of scope with a Sim on the slot, [9247] grants read,
[9248] grace restarts, [9249] lines. Both hooks are installed when either base switch is on at load. Check `ExitClipCheck`.
Log `exitclip: ...` (100 lines a session, no names).

## 5. Where the result differs from EA

- EA: the leaver stays in the shower until the Sim on the slot leaves by itself. Here: it comes out after 1-2.5 s past
  that Sim. The two overlap for the end of the exit animation; with nothing queued the leaver then steps 1-2 m away.
- EA: a Sim that cannot be pushed keeps the sleeper in bed (or in the rocking chair) with a shrug. Here: it gets up
  past that Sim.
- EA pushes once; here the same push is repeated while the slot is held, so a Sim that became free is moved by EA's
  own interaction and no clip happens.
- EA waits up to 15 sim-min for a pushed busy Sim before it even tests the slot; for a leaver in scope that wait is the
  grace (1-2.5 s). A pushed Sim that needs longer to walk off is walked past.
- Unchanged: objects and walls on the slot (the shower wait on an object is still unbounded: lead), children on the
  slot, pairs, privacy, doors, locks, routes, the player's queue.

## 6. Pre-mortem

| What could go wrong | Guard |
|---|---|
| The leaver ends standing in another Sim ("never end on a Sim") | the step-off; babies and toddlers are never stood on; the job counts [9238] against [9233] + [9242] and the report must show the overlap is brief. If the overlap reads badly on screen: keep the push repeat, drop the clip for seen Sims (camsafe) |
| The slot test hook answers for a test that is not the exit test | `ExitTest` needs the Sim in the object's use list, the plain argument set and `RoutingSlot_0`; a grant is one Sim, one object, one slot, 3 s |
| Sleeping inside the slot test (it is also called from interaction tests) | the slot-test hook never sleeps: wait sites are polled by EA; the grace of a push site runs in the push hook, which EA calls only with `waitForPushes` from a running interaction |
| A pause makes the real-time grace pass at once | gaps over 2 s restart it ([9248]) |
| Two fixes on one shower exit | pair members are left to `showershare` ([9236]) |
| A single bed loses EA's side swap | the other side is tested first ([9243]) |
| Repeated pushes stack `BePushed` on a busy Sim (EA queues one per call) | a blocker with a `BePushed` already queued is passed as an exception of the repeated push; one push per 500 ms, only while held |
| The shorter push wait changes exits nobody blocks | `PushMode` 0 (EA's call untouched) unless the leaver is inside a site and in scope; with nobody on the slot the no-wait push and EA's waited push answer the same |
| Hook cost on a hot test | one null / flag test per call when no wait or grant is open; type tests only for `RoutingSlot_0` |
| Save while a grant or wait is open | no state is saved; tables are cleared on world load; no new yield inside EA's frames at a wait site (the push site's sleep sits in `PushSimsFromFootprint`, which already yields: swap-stack-audit rows) |

## 7. Static review

- Order: EA's answer first in both hooks; exceptions other than `ResetException` fall back to EA's answer and count [9239].
- Null order: `s == null` leaves before any use; `SimDescription == null` counts as a child (kept).
- Loops: the grace loop is bounded twice (2,000 passes, the grace in ms) and leaves on destroy, exit reason or a
  destroyed object. Tables are capped at 64 and cleared when full.
- Siblings (rule `wait-block-push`, 71 non-walk-style hits read): dining chair and bar stool = `seatclash`; lounge chair,
  hot tub seats (`checkForSims: false`, so Sims never block), bake sale table, time machine, haunted house: listed in §2
  or not Sim-blocked. No older fix of ours has the "push once, poll forever" shape (`grep 'IsRoutingSlotObstructed' mods/`).
- Self-check: `node tools/selftest/exitclip/run.ts` (model of EA's poll with and without the rule, the npcclipgrace
  times, 37 hand mutants, all killed).

## 8. Jobs (held, not run)

`~/dev/ts3-runs/spool-hold/`: `waitclip1211-off-ip` / `waitclip1211-on-ip` (Isla Paradiso soak in the combo1211b
format; the on arm adds the four switches to the combo-all list). Judge: on arm `ExitClipCheck` "hooks live True, rule
ok", [9230] / [9240] > 0 with errors 0; clips with step-offs; off arm "off at load, not patched".

Forced repro `exitclip-shower` (repros.json; held job `waitclip1211-shower`, Sunset Valley, the Bunch house): Jack
showers on an order; his wife Judy (a partner is not shooed by the shower's privacy situation) is ordered to the same
shower and waits in its line; `ExitClipCheck "stage:Judy Bunch"` (test
only) stands her on the exit slot as she is; Jack's Hygiene is set to 100 so his shower ends. Case trace: Judy runs
`TakeShower` (the line wait), so `PushSimsStatic` queues `BePushed` at priority Zero behind it and answers false; off
arm (hooks installed, switches off): EA waits for that `BePushed`, which runs only when Judy's line wait times out
(`kTimeToWaitToEvict` 15 sim-min from her arrival at the door) -> [9237] counts the exit push with a Sim on the slot and
no clip; on arm: [9233] >= 1 and an `exitclip: exit wait ended` line 2.5 s after the shower ends. The off arm's hold is
at most Judy's remaining line time (about 8-10 s at speed 1), so the proof is the counters, not a timing. EA's
fallbacks checked: the shower has one exit slot (no other side); Judy cannot take her turn while Jack is in the use list.
Not provable this way: beds and the rocking chair (the stage helper is the shower's): soak counters [9240]-[9242].
