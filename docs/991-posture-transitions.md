# 991 Posture transitions and posture thrash

2026-12-04, branch `post/posture-1204`. Built from the code and existing logs. Not yet run in game.

Topic: Sims that stand up and sit down again, stand / walk 0 m / sit chains, posture exits replanned through a full route,
"can't transition" failures, beds and sofas where the posture graph picks a long transition, and carried objects put
down before sitting. Counters 6720-6734 are used, 6735-6759 and docs 992-993 are kept for follow-ups.

## 1. What already covers this area (checked before building)

| shape | switch | doc |
|---|---|---|
| posture chains that loop (pop cycle) | `posturepopcycle` | issue #89, docs/51 |
| autonomous posture failure not blocked ("can't transition", the same object picked again) | `autonomyfailblock` | docs/565 §3 |
| chairs refused near doors, seats out of reach | `doorseat`, `seatreach`, `seatsnap` | docs/686 §39 |
| two Sims picking the same seat | `seatclash` | docs/686 §42 |
| Sims in the way of a seat or bed slot | `clipwait`, `blockeduse` | docs/686 §9, §10 |
| book put-downs | `bookhand` | docs/251 |
| the gap between two actions | `nextplan`, `idlegaplog` (posture bucket) | docs/686 §38, docs/935 |

## 2. Evidence: posture transitions in 1,224 run logs

Source: the `actdelay` lines in `~/dev/ts3-runs` (73,098 lines with at least one posture transition before the action ran;
`transitions N (ms, plans, last <type>)`). No `idlegaplog` posture-bucket data exists yet (s1610 is queued, not run).

Per last transition type (rows, total transition time, p50 / p90 ms, route plans):

| transition | rows | total s | p50 | p90 | plans |
|---|---:|---:|---:|---:|---:|
| ExitRabbitHole | 20,100 | 32,494 | 709 | 4,432 | 20,325 |
| Stand (from a seat) | 17,651 | 20,698 | 566 | 3,067 | 0 |
| Sit | 5,740 | 11,788 | 1,197 | 4,430 | 6,895 |
| SitHereForEating | 3,501 | 7,295 | 1,299 | 4,787 | 7,265 |
| Boat+GetOutOfBoat | 1,791 | 6,165 | 1,770 | 8,413 | 3,026 |
| ChairLounge+GetOutOfChair | 3,104 | 6,126 | 584 | 4,865 | 0 |
| ChairLounge+EnterRelaxing | 827 | 3,444 | 2,673 | 8,396 | 876 |
| SitTransitionAngledToStraight | 1,139 | 3,386 | 2,550 | 4,397 | 1,630 |
| PutDownChild | 1,550 | 2,121 | 809 | 4,533 | 1,583 |
| EnterRelaxing (bed) | 724 | 2,078 | 2,388 | 4,399 | 1,605 |

Findings:

- **Stand then sit again on the same object: not found in the natural data.** The 462 "Stand, then InteractionsShared.Sit"
  rows are all from the forced `doorseat` repro (Dora Doorseat, 456) and one household (6). Two-transition chains that
  end in Sit (248 rows) are a Sim moving to another seat that the next action needs (TV game seat 69, ReadBook 80, chess
  28): EA's design. `Sit.Run` on the Sim's own seat stands and re-sits only for a different slot, and the posture-check
  score gives an in-use seat 0 (`InteractionDefinitionUtilities.CalculatePostureCheckScore`), so the posture graph never
  picks the seat the Sim is on [verified, decompiled].
- **Computer and homework:** Sit then SitTransitionAngledToStraight (934 rows with 2 transitions, 205 with 3). Two
  animations by design (sit angled, scoot in). Left alone: cutting them changes how the Sim animates.
- **Responders standing for a social:** 1,311 rows (704 s) of "Stand, then SocialInteractionB". The seated target stands
  when the initiator is outside its vision cone (`SittingPosture.Satisfaction(CanGroupChat)`). EA's social design. Lead
  only.
- **Transitions done for nothing:** 6,344 actions ended without acting after a transition. Nearly all are GoHome /
  VisitCommunityLot ending by a trip shortcut, so they are not wasted. The real waste is small: Stand, then
  ServingContainer_CleanUp (32) and Stand, then SocialInteractionB (20).
- **Bed entry outliers:** EnterRelaxing for Bed_BeReadToSleep took up to 46 route plans and 12 s, and EnterSleeping up to
  32 plans and 8.5 s, in one household (Collins). These are replans while other Sims stand on the bed's routing slot
  (stand-and-wait cycles). `clipwait` and `blockeduse` cover them. 78 of 776 bed entries took 5 or more plans.
- **Posture exits with a full route:** ExitRabbitHole (1.0 plans per exit), GetOutOfBoat (1.7), GetOutOfPool (2.7) and
  SitHereForEating (2.1: put the plate down, then walk to the chair) each plan their own short walk by design. There is no
  second plan of the same leg.
- **CPU:** posture searches (`Posture.FindTransitionInteraction`) are 18 of 1,033 autonomy scoring samples
  (docs/data/autonomy-entry-list.csv) and 14 stall-watch stacks. This is not a hitch source.
- **Script errors:** none in posture code across the 44 ScriptError files in the run folders.

## 3. Fix: `cancelkeepseat` / `cancelkeepseathh` (CancelKeepSeat.cs, CancelKeepSeatCore.cs, counters 6720-6727)

[verified, decompiled `InteractionQueue.ProcessOneInteraction`] When a head's posture transition ends with
`ExitReason.CancelExternal` (the player cancelled the head, or a push cancelled it), EA adds the posture's standing
transition, hidden, as next in the queue, then fails the head. It does this whatever comes next. If the next queued action
is satisfied by the seat the Sim is still on, the Sim stands and that action's own transition sits it down again at once:
stand, walk 0 m, sit. With an empty queue, the player's cancel still makes the Sim stand.

`Stand.Run` is atomic: the exit state and `PopPosture` happen in one call. So this branch finds a seated Sim only after
another transition from the seat was cancelled, such as an angle change at a desk or table, or a seat change. The seat and
its state machine are intact.

The fix runs in `InteractionQueue.AddNext`, only for that push. All of these must hold:

- the entry is hidden and is a `Stand`;
- the head is locked and not running, and no transition is running;
- the Sim has CancelExternal;
- the Sim is in a plain `SittingPosture` on a live seat, attached to it.

When the action after the cancelled head is none, or is satisfied by the current posture (EA's `Posture.Satisfies` with
EA's required check), the stand is not added and the Sim stays seated. EA fails the head as before. Any other next action
keeps EA's stand. No order is redirected, and nothing else in the queue changes.

Scope: NPCs with `cancelkeepseat`, household and selected Sims with `cancelkeepseathh` (each alone). Both are default
off.

Counters, counted with either switch state:

| counter | meaning |
|---|---|
| 6720 | cancel-branch stand pushes seen from a seat |
| 6721 | kept seated |
| 6722 | would keep (switch off) |
| 6723 | the next action needs another posture |
| 6724 | of 6721 + 6722, with an empty queue |
| 6725 | not a settled seat |
| 6726 | errors |
| 6727 | AddNext calls past the cheap gate |

Cost: one `Hidden` read per `AddNext`.

Proof status: built from code, not yet run in game. Offline: `tools/selftest/postureseat` (13 checks of
`CancelKeepSeatCore.Decide`) and a clean Roslyn build of ts3fixes. No log shows how often this branch fires; counter 6720
with the switch off measures that in the next run. Forced repro `cancelkeepseat-force` (queue `tools/harness/queues/force-pr924-1221.json`, agent step
`cancelkeepseat_force`): a Sim seated by EA's Sit gets EA's hidden cancel-branch Stand through `AddNext`, in four arms
(NPC and household, each off and on). Counters `cancelkeepseat_would` / `_fixed` / `_errors` (6722 / 6721 / 6726); the
log line comes from `CancelKeepSeatCheck("result")`. Built from code, not yet run in game.

## 4. Siblings (`tools/static/posture-siblings.semgrep.yml`)

Rule `stand-push-without-next-check` (a standing transition pushed with AddNext without asking whether the next queued
action still needs the seat) gives 10 hits in the decompiled gameplay code and 0 in mods/:

- `RockingChair` (after rocking, Stand at High priority unless Nap or ReadWhileRocking is queued). This is the same shape:
  the next seated action at the chair re-sits. Fixed by `rockkeep` (§6). The rocking chair has 0 actdelay rows.
- `TV` horror channel and `MovieScreen` horror genre. A scared Sim leaves on purpose: EA design, not a bug.
- `PetBed` x3, `BorrowHorseSituation` x2, `CarpoolManager` (pets, horses, getting into a car). The Sim must stand: not
  this bug.

Rule `push-per-loop-match` (the same Sim's queue pushed once per matching loop element, no break) gives 15 hits. 14 push
to a different Sim per element, which is fine. The real hit is `TV` horror at TV.cs 611: a Sim with two of the channel's
prerequisite traits gets the scared buff and a Stand push twice. The second Stand fails its test while standing and is
dropped, so the effect is a wasted queue entry. Fixed by `standdedupe` (§5).

## 5. Fix: `standdedupe` / `standdedupehh` (same swap, counters 6728-6730)

[verified, decompiled `TV.WatchTV.ChannelSpecificGameplayEffectsAndAnimations`] This is the horror-channel sibling from
§4. For every channel prerequisite trait the Sim has, EA adds the scared buff, sets CanceledByScript and pushes the seat's
Stand with AddNext. There is no `break`, and the method runs on every channel event. A Sim with two matching traits gets
two Stands, and a second event adds more. After the first Stand the Sim is standing; each later one only fails its test.

The fix does not copy or replace EA's method. In the shared `AddNext` hook, a `Stand` is dropped when the same Sim
already has a live `Stand` of the same seat, either running as its transition or in the first 4 queue entries
(`CancelKeepSeatCore.IsDupStand`). The first Stand, the buff and the cancel stay EA's. Every other duplicate Stand push
in the game is covered the same way.

Counters:

| counter | meaning |
|---|---|
| 6728 | duplicates seen (also with the switch off) |
| 6729 | dropped |
| 6730 | would drop |

Proof status: built from code, not yet run in game. Selftest cases cover the duplicate rule (7 checks). Repro: a Sim
with Coward and Neurotic watches the horror channel. Forced repro `standdedupe-force` (queue `tools/harness/queues/force-pr924-1221.json`): EA's Stand pushed
twice for a seated Sim, as the horror loop does. Counters `standdedupe_would` / `_fixed` / `_errors` (6730 / 6729 / 6726).
Built from code, not yet run in game.

## 6. Fix: `rockkeep` / `rockkeephh` (same swap, counters 6731-6734)

[verified, decompiled `RockingChair.Rock.Run`, `RockingPosture.GetStandingTransition`] When Rock ends, EA pushes
`GetOutOfChair` at High priority with AddNext. It skips this only when Nap or ReadWhileRocking is queued. If the next
action rocks on (Rock again, RockWith), the Sim gets out and climbs back in through StartRocking.

The get-up is dropped only when all of these hold:

- the head is the running `Rock`;
- the Sim is in that chair's `RockingPosture`;
- the next queued action is satisfied by the posture (EA's `Posture.Satisfies`).

An empty queue keeps EA's get-up (rocking done means get up).

Counters:

| counter | meaning |
|---|---|
| 6731 | after-rock get-ups seen |
| 6732 | dropped |
| 6733 | would drop |
| 6734 | kept (empty queue, or the next action needs another posture) |

Proof status: built from code, not yet run in game. Selftest has 5 `RockDecide` cases. The rocking chair has no rows in
the actdelay logs, so the effect is rare. Forced repro `rockkeep-force` (queue `tools/harness/queues/force-pr924-1221.json`): a rocking Sim with a second Rock
queued gets Rock's own get-up push. It needs a rocking chair from the catalog. Counters `rockkeep_would` / `_fixed` /
`_errors` (6733 / 6732 / 6726). Built from code, not yet run in game.

## 7. Rabbit holes: the SitAndWait exits and the 20,100 exits (coordinator follow-up)

**Who queues the SitAndWait.** [verified, decompiled `MetaRabbitHoleInteraction.Run`, `Lot.MakeSimDoSomethingAfterArrivingAtVenue`,
`SitAndWait`, `Sim.WaitAndGroupTalk`] An NPC's meta visit to a store (AutonomouslyShopInRabbitHole and the other
MetaRabbitHoleInteractions) waits inside until its venue timer sets `ExitReason.Finished`. Then, still inside, EA calls
`MakeSimDoSomethingAfterArrivingAtVenue`. That runs `FindBestActionForCommodityOnLot` for the venue's tuned OneShotMotives
on the store's lot and AddNext's the pick. If nothing is found, it AddNext's `WaitOutsideRabbitHole`. The pick is often
`SitAndWait` on a lot bench or chair. The NPC then exits, sits, and group-talks for MinSitWaitTime to MaxSitWaitTime
(Gaussian). The loop ends at once when anything else is queued.

The "asked to exit (hpn), cancelled" in the actdelay line is the visit's own state after its timer ended; the shopping was
not cut short. So this is EA's design to keep a venue lively after its NPCs shop: the wait has an end, is broken by any
other action, and gives group chats. It is not futile, and nothing is built for it. A Sim no camera sees still walks out
and sits; the unseen-Sim work (docs/202, docs/613) covers that kind of cost.

**The exits' time.** ExitRabbitHole time is bimodal:

- 12,394 rows under 1 s (mean 653 ms): fade-in, door and walk-out animation.
- 6,199 rows of 1.5 s or more hold 22,550 s, 69% of the 32,494 s total. These include 3,205 rows of 3-6 s and 284 rows
  over 6 s.

[verified, decompiled `RabbitHole.AnimateExitRabbitHole`] Unless `CanSimSkipExitWait` (selectable Sims; school pupils),
an NPC sleeps until `kNpcExitFreq` (15 sim-min) has passed since the hole's last exit: one NPC out per 15 sim-min per rabbit
hole. That is waiting, not animation, and it is the likely cause of the long rows [inferred: the actdelay lines carry
real ms, not sim-minutes].

Three existing switches already cut it, all ON by default:

- `rhexitunseen` (docs/613 §2): an unseen NPC skips the wait.
- `crowdport` (docs/686 §19): a crowd at one door leaves together.
- `rhexitshare` (docs/686 §50): held exit slots are shared.

The actdelay logs come from older test builds with no dated switch state, and there are no actdelay logs from runs on
or after 2026-12-03. What remains with those on is the paced walk-out of an on-screen NPC when fewer than
`kCrowdPortMin` are waiting. That is EA's staged exit for the camera, and is kept. Nothing new built.

## 8. Leads (not built)

1. Seated responders standing for a social (§2). Possible fix: route the initiator into the target's vision cone. This
   changes EA's social placement and needs a design.
2. A fresh actdelay run with today's defaults, to split the rabbit-hole exit time into the pacing wait and the animation
   by switch state (none of the logs is dated after 2026-12-03).
