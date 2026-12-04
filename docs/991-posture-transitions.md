# 991 Posture transitions and posture thrash

2026-12-04, branch `post/posture-1204`. Built from the code and existing logs. Not yet run in game.

Topic: Sims that stand up and sit down again, stand / walk 0 m / sit chains, posture exits replanned through a full route,
"can't transition" failures, beds and sofas where the posture graph picks a long transition, and carried objects put
down before sitting. Docs 992-993 and counters 6728-6759 are kept for follow-ups.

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
with the switch off measures that in the next run. Forced repro idea: queue two computer actions and cancel the first
during its SitTransitionAngledToStraight.

## 4. Siblings (`tools/static/posture-siblings.semgrep.yml`)

Rule `stand-push-without-next-check` (a standing transition pushed with AddNext without asking whether the next queued
action still needs the seat) gives 10 hits in the decompiled gameplay code and 0 in mods/:

- `RockingChair` (after rocking, Stand at High priority unless Nap or ReadWhileRocking is queued). This is the same shape:
  the next seated action at the chair re-sits. Lead: the rocking chair is rare in the logs (0 actdelay rows).
- `TV` horror channel and `MovieScreen` horror genre. A scared Sim leaves on purpose: EA design, not a bug.
- `PetBed` x3, `BorrowHorseSituation` x2, `CarpoolManager` (pets, horses, getting into a car). The Sim must stand: not
  this bug.

Rule `push-per-loop-match` (the same Sim's queue pushed once per matching loop element, no break) gives 15 hits. 14 push
to a different Sim per element, which is fine. The real hit is `TV` horror at TV.cs 611: a Sim with two of the channel's
prerequisite traits gets the scared buff and a Stand push twice. The second Stand fails its test while standing and is
dropped, so the effect is a wasted queue entry. Lead, not fixed.

## 5. Leads (not built)

1. TV horror loop: add `break` after the first matching trait (TV.cs, private nested `ChannelSpecificGameplayEffectsAndAnimations`).
2. RockingChair: skip the after-rock Stand when the next queued action is satisfied by the rocking posture.
3. NPCs pulled out of a shopping rabbit hole for `SitAndWait`: 7,675 rows, 12,702 s of ExitRabbitHole time
   ("queued behind ShoppingRabbitHole+AutonomouslyShopInRabbitHole (asked to exit)"). It is not posture thrash, but it
   is the largest transition bucket. Who queues the SitAndWait is not yet traced.
4. Seated responders standing for a social (§2). Possible fix: route the initiator into the target's vision cone. This
   changes EA's social placement and needs a design.
