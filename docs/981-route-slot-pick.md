# 981: Which seat, bed side or slot a Sim walks to (`rslotfull`, `rslotclaim`, `rslotnear`, `rslotlist`, `rslothide`, `rslotdust` + `hh`; 2026-12-04, `post/rslot-1204`; forced in game 2026-12-25 and 2026-12-27, default on but `rslothide`)

Topic: Sims walk to the far side of a bed or sofa when a near part is free, pick a part another Sim is about to take,
walk to an object whose parts are all taken, and objects that try their slots one plan at a time.
Code `mods/ts3fixes/src/RouteSlot.cs`, rules `RouteSlotCore.cs`, selftest `tools/selftest/rslot` (26 checks), check
`RouteSlotCheck run|result` (repro `rslot-check`), sibling rules `tools/static/rslot-siblings.semgrep.yml`.
Counters 6580-6617 and 6700-6713 (slots 6580-6619 and 6700-6719 assigned to this branch). §8 holds the second batch (the
leads of §5 built: `rslotlist`, `rslothide`, `rslotdust`).

## 1. What was there already

- `slotretry` (docs/686 §24, ON): a failed walk to a slot list or seats is retried quietly. It covers "re-pick after a
  failed slot"; its "no free slot" lines are this doc's main log evidence (§3).
- `seatclash` (docs/686 §42, ON): dining chairs and bar stools are held in nextplan's claim table. Sofas, benches,
  sectionals and beds (`RouteToUnusedPart`) are not covered there.
- `dooradj*` (PR #907, docs/914): other slots next to a door. `blockeduse` (docs/686 §10): a slot closed by furniture.
  FindGoodLocation (PR #911, docs/931) and reach (PR #889, docs/904) are other topics. Nothing here overlaps them.

## 2. How a part is picked [verified, decompiled unless marked]

- `SimRoutingComponent.RouteToUnusedPart` (beds, sofas, loveseats, benches, sectionals, picnic tables, sauna,
  trampoline; 11 call sites plus 4 `Sim` wrappers) calls `PlanToUnusedPart`: one slot destination per part, weighted **0** in use, **250**
  another Sim walks to it, **1000** the preferred part, **500** any other free part, in that test order (a claimed
  preferred part weighs 250). While the Sim is farther than about 3 m it also adds a ring around the first part's
  container (weight 0.001). It registers a one-time segment-complete callback that runs `PlanToUnusedPart` again with
  `lastSegment` on the same route; every later replan of the walk (after a door: `PortalRouteThroughAction`, an
  obstacle, a NeedReplan event) uses those new weights.
- Native goal choice: the job takes the goal with the highest weight, then the smallest squared distance by air to the
  start (docs/99 §4.1); the in-room A* aims at that goal and stops at the first goal of that weight it pops (docs/98
  §8.4). So weight beats distance; distance only breaks ties [verified there].
- The "walks to it" test: for each part not in use, every Sim in `part.Container.RoutingReferenceList` whose current
  route action is a `FollowSubPathRouteAction` and whose plan's slot name is one of the part's slots. `DoRoute` files the
  walker under `Route.DestObj`, which is the last destination's object: in `PlanToUnusedPart` the last part's container
  (the ring takes `r.DestObj` as its target).
- Beds: `EnterSleeping` / `EnterRelaxing` / `CheckForMonsters` pass `GetPartClosestToHit()`: with no click point the part
  whose containment slot is nearest **by air** to the Sim. Seats pass the containment slot nearest the hit (same rule).

## 3. Bugs and evidence

**B1, walk to a full object (`rslotfull`).** `PlanToUnusedPart` computes `flag |= weight > 0` and never reads it
[verified]. With every part taken the plan still runs: the ring (0.001) or a taken part wins, the Sim walks there, the
segment re-plan or `RouteToUnusedPart`'s own test fails, and the action ends (route-fail balloon on the ring path).
Logs (slotretry "kept, no free slot" lines, ~/dev/ts3-runs, 1,203 household / 164 NPC / 164 selected): **1,531** cases in
**174** logs, **1,145** after a walk (mean **11.6 m**, 779 of them 5 m or more), 386 with a failed plan; beds 1,329
(BedDoubleDorm 450, BedDoubleBrass 426, BedSingleDorm 204), seats and benches 192. The same Sim and bed repeat up to **34** times in
one run. The lines count free parts after the walk, so the share that was already full at plan time is [inferred];
`rslotfull`'s counters (6580) measure it.

**B2, the walker claims its own part (`rslotclaim`).** In the segment-complete re-plan the walker is in its target's
`RoutingReferenceList` (filed there by its own `DoRoute`) with its own plan, so its target weighs 250 and any other free
part 500 wins (the claim test also beats the 1000 preference) [verified code path; the in-game rate is not logged]. A
Sim that comes through a door therefore switches to another seat or the far bed side at the door.

**B3, walkers filed under the wrong piece (`rslotclaim`).** On a seating group (sectional pieces, benches within 2.45 m)
the walker is filed under the last piece of its list, not the piece it walks to. Its piece shows no claim (two Sims pick
the same seat; the later one loops in EA's 5-try loop or shrugs), and a same-named slot of the last piece shows a claim
that does not exist [verified code path]. slotretry lines for `ChairSectionalPub` / `ChairSectionalLounge`: 82 "retries
failed" plus 700+ "kept" lines with free parts left (not split by cause).

**B4, bed side nearest by air (`rslotnear`).** The preferred side (1000) is the by-air nearest; from the next room it is
often the wall side, so the Sim walks around the bed though the door side is free [inferred from §2; not measured].

## 4. What is built (default on since 2026-12-27; off = compare mode, counted only)

1. `rslotfull` / `rslotfullhh`: in `RouteToUnusedPart` (step in slotretry's swap, `RslPartsPre`), when every part holds
   another Sim and the action is the Sim's own pick, the answer is false at once: no walk, no balloon (EA's end result
   without the walk). A player's order (the queue head not autonomous) keeps EA's walk and shrug. Humans only.
2. `rslotclaim` / `rslotclaimhh`: new swap of `SimRoutingComponent.PlanToUnusedPart` (static, stub `PlanOrig`, no path
   to a yield). When its claim answer differs from EA's for some part, each container's `RoutingReferenceList` holds,
   for the length of EA's own call, exactly the other Sims whose plan ends on one of its parts' slots (same name, within
   0.5 m of that slot), never the walker; the lists are put back exactly as they were right after (also on an error).
   EA's code then weighs the parts. Counted by cause: own walk (6591), other piece's walker (6592), missed walker (6593),
   weight moved (6597).
3. `rslotnear` / `rslotnearhh`: beds only. For the Sim's own pick, a preferred side that equals the by-air nearest part
   is dropped (all free sides 500), so the planner's tie rule takes the side it reaches first. A click (directed), a
   preference that is not the by-air nearest (a pet shooed off the bed) or one free side keeps EA's answer. Seats are
   left alone: a seat pick may be on purpose (next to a partner).

No teleport, no clip, no door-lock or stair change; a player's order is never moved. `rslotlog` writes one line per case
(cap 20 a minute, 400 a session). Counters: full 6580 cases / 6581 no walk / 6582 would / 6583 directed kept / 6584
exempt; claim 6590 differing plans / 6591-6593 causes / 6594 fixed / 6595 would / 6596 exempt / 6597 weight moved; near
6600 bed preferences / 6601 dropped / 6602 would / 6603 directed kept / 6604 kept / 6605 exempt; 6610 errors, 6611 lines.

Proof status: built from code + logs (§3), selftest 33/33 (with §8), ts3fixes builds (Roslyn), all six forced in game (§6). No long play run yet. Game check:
a storm A/B with `rslotlog` on (counters show how many cases each switch meets), then a forced layout repro (§6).

## 5. Siblings and leads (`tools/static/rslot-siblings.semgrep.yml`, run over 10,641 decompiled files and mods/)

- `rslot-inuse-zero-weight` (a taken candidate kept as a weight-0 destination): 1 hit, `PlanToUnusedPart` (fixed, B1).
- `rslot-claim-by-slot-name` (another Sim's claim matched by slot name through `RoutingReferenceList`): 1 hit (B2/B3).
- `rslot-plan-per-slot-loop` (the slot list planned again after dropping one slot): `Pool.RouteToEdge` (get out of a pool,
  ghost, pregnancy, deliver, repo man) and `FishHere.CreateRouteToPool`: up to two full plans per outside slot when the
  point behind a slot is blocked. Lead: no log line shows it, and a one-plan rewrite (all exit points at once) would skip
  EA's slot check; left as is.
- Loop scan (`PlanToSlot` / `RouteToSlot` inside loops, 19 sites): pet `HideUnderObject` plans and walks per part
  nearest-first with the route-fail balloon on each miss (lead, rare); `Mailbox` per door (needed); `Dartboard` /
  horseshoe / hopscotch retry the same slot after a 3 sim-min wait (EA design).
- `RouteToObjectForDusting` (Private Eye) passes `RoutingSlot_0` as the preferred seat: always the first seat (lead, rare).
- Autonomy distance (`InteractionScorer.TimeToRoute`): straight-line distance / 100 m an hour plus a level penalty. EA
  design and tuning, not a bug; not changed.
- `RoutingComponent.RouteToSlot(Slot[])` lists have no "walks to it" test at all: built as `rslotlist` (§8).
- Pet `HideUnderObject` and the dusting first seat: built as `rslothide` and `rslotdust` (§8).

## 6. Forced repros

`rslotfull-force`, `rslotnear-force` (2026-12-25), `rslotclaim-force`, `rslotlist-force`, `rslotdust-force` and `rslothide-force`
(2026-12-27): each has NPC off BROKEN, NPC on FIXED, a household Sim with the hh switch off LEFT ALONE and with it on FIXED.
The claim test needed a repair of the fix: EA plans the last piece of the walk again from an engine routing event, where no
Sim's task runs, so the fix never acted there. The hide test is told by the counters only (one plan instead of a plan per
part): EA's hide ended early in both arms, so no pet was seen staying under the seat with the switch on, and `rslothide`
stays off.
The agent step `rslot_force` runs EA's own walk on the Sim's thread from an autonomous action, on the household lot's bed or
sofa: NPC off and on, household with the hh switch off and on. `RouteSlotCheck result` logs one line per switch:
`<sw> result (switch on|off): would <slot>=n, fixed <slot>=n, errors 6610=n, ...`. The counter dump names every slot
(`<sw>_would`, `_fixed`, `_cases`, `_exempt`, `rslot_errors`). The hide verdict comes from the counters only; claim and near
need a start where the case exists (another room; a wall between) and say NOBUG when none is found.

Forced layout (ts3-layout-repro): a double bed in a room whose door is beside one side, a Sim placed in the next room
behind the other side (B4 and B2 at the door); a sectional of three pieces and three NPCs ordered to sit at once (B3);
both sides of a bed taken and a third Sim's autonomous Sleep (B1). Off arm: walk lengths and switches from `rslotlog`;
on arm: shorter walks, no switch at the door, no walk to the full bed. Runs s1900-s1919 are assigned to this branch.

## 7. Unbounded worlds

Per-call work only (parts of one object and the Sims filed under them); no tables, no world-size constants.

## 8. Second batch (2026-12-04, same branch; default on since 2026-12-27 but `rslothide`)

Built from the §5 leads on the coordinator's request; autonomy distance scoring stays EA's (tuning).

1. `rslotlist` / `rslotlisthh`: `RoutingComponent.RouteToSlot(obj, Slot[], preferred, out index, ...)` (every slot-list
   route: `RouteToSlotList`, `RouteToSlotListAndCheckInUse`, `Sim.RouteToSlot(Slot[])`; counters, stoves, trash cans,
   workout benches, doors) plans to all slots with weight 1 and has no "another Sim walks to it" test [verified]. A Sim
   walking there is filed under the object (`DoRoute`). Fix, a step in slotretry's slot-list hook: without a preferred
   slot, the slots whose name and place (0.5 m) another Sim's current plan ends on are left out of the first plan while
   a slot is left; the chosen index is mapped back to the caller's list. When that plan fails where the Sim stands (no
   other exit reason), the whole list is planned again quietly (EA's answer), so a claimed slot stays the fallback. A
   preferred slot (the caller's pick) keeps EA's weights. The first plan runs without the route-fail reaction. Counters
   6612 lists with a claimed slot / 6613 filtered / 6614 would / 6615 exempt / 6616 full list after a failed filtered plan
   / 6617 every slot claimed (kept). Evidence: code path [verified]; no log line names a slot taken during a walk
   (single-user objects end on `InUse` after it; slotretry "in use by another Sim" is counted, not split by slot).
2. `rslothide` / `rslothidehh` (pets; `hh` = household pets): `Sim.HideUnderObject.Run` takes the nearest part, plans and
   walks to its slot and, on a failed walk, drops the part and plans the next: one full plan and a route-fail reaction
   per part [verified]. Fix (swap of `Run`, stub `RunOrig`): with two or more free parts, one plan to one slot of each
   (the slot EA would take: the part's nearest one, or its north-facing seat slot); a part taken on arrival is dropped
   and the rest planned again; then EA's own `Run` takes the part the pet stands at (a zero-length walk). No part
   reachable: false after that one plan (EA's end result). Counters 6700 cases / 6701 one plan / 6702 would / 6703
   exempt / 6704 no part reachable / 6705 reached part taken.
3. `rslotdust` / `rslotdusthh`: `MultiSeatObject` and `PicnicTable.RouteToObjectForDusting` (Private Eye) pass
   `RoutingSlot_0` as the preferred seat, so the first seat always weighs 1000 [verified]. Fix (swaps, stubs `DustOrig`):
   no preferred seat, every free seat 500, the planner takes the free seat it reaches first. `ChairDining` (one seat) is
   left alone. Counters 6710 cases / 6711 nearest free seat / 6712 would / 6713 exempt.

Swaps added: `Sim.HideUnderObject.Run`, `MultiSeatObject.RouteToObjectForDusting`, `PicnicTable.RouteToObjectForDusting`
(all can yield, all with stubs; swap-stack-audit rows added). Selftest 33/33.
