# 2081: socialjigmemo, repeated failed jig-slot plans in one two-person placement

Status: built from code, not yet run in game. Switch `socialjigmemo` (ts3fixes, default off). Counters 9920-9925
(9926-9927 spare). Offline self-check: `node tools/selftest/socialjigmemo/run.ts`.

## 1. Case

Player log 2026-12-12: one script slice of a household Sim's `SocialInteractionB` made 225 failed sync plans
(177 `FailedBecauseNoDestinationSpecified`, 48 `FailedBecauseNoPathToDestination`). The starter of the social stood about
500 m away on another lot. The goals were 14 jig spots, each planned 6 times. Hitch about 0.4-0.6 s.

## 2. Trace (decompiled, ilspycmd)

`SocialInteractionB.Run` -> `SocialInteraction.ReceiveSocialInteraction` -> `SetupTwoPersonSocial(starter, partner)`.
The partner stands too close to a wall or object, or in a doorway. A step aside (`Wander`) fails, or is not tried. The
game then creates a two-person jig and runs a three-step placement loop:

| step | jig search start | kept when |
|---|---|---|
| 0 | the partner's feet, `SamePosition \| SameRoom`, StayInRoom | FGL found a spot within 6 m (`kSocialJigPlacementLimit`) of the partner |
| 1 | the starter's feet, same strategies | same 6 m limit (the starter is 500 m away here, so this step drops out) |
| 2 | indoors: the partner's feet again, `AdjacentRooms \| SameLot`, StayInRoom dropped; outdoors: the mailbox (fglsocialmid: the midpoint first) | any spot |

Each kept spot is tried with `SocialJigTwoPerson.RouteToJigA/B(partner, starter.ObjectId)`. That is `PlanToSlot`, and
when it fails, `Replan` with the starter ignored, so **2 sync plans per step**. A failed plan moves on to the next step
at once, without a `Sleep`. A failed search, or a spot past the limit, sleeps one tick.

**Why 6 times.** Steps 0 and 2 search from the same start. The partner stood badly because its room has little free
floor, so both steps usually land on the same free spot. Step 1 lands there too when the starter is near. One spot is
then planned 3 steps x 2 plans = 6 times in one placement, each time with the same start, the same goal (jig position,
forward, slot) and the same ignore set. Nothing new is learned after the first pair of plans. With the starter 500 m
away, one placement gives 4 plans per spot (steps 0 and 2). Reaching 6, and 14 spots in one slice, also needs placements
repeated by re-pushed socials. That part is [inferred]: the log was not re-read for it.

Not the cause: `PlaceSocial` / `RouteSimsToSocial` (one ring plan each, after the loop) and `SocialInteractionB.Run`
(no retry of `ReceiveSocialInteraction`).

## 3. Fix

Inside one placement (one `SetupTwoPersonSocial` call, opened and closed in `SocialReach.cs` `SrSetupHook`, the
existing swap), a jig-slot plan of the partner is skipped when an earlier plan in the same placement failed with no
destination or no path and had the same key. The key is: jig object, slot role, jig position and forward, the partner's
start, and the starter's position (1 cm cells). The plan is matched by the walking Sim (the placement's partner), the
ignore id (the placement's starter) and no route-from point. `ReceiveSocialInteraction`'s own `RouteToJigB(actor, target)`
uses the starter's jig, a different object, so it never matches. The skipped call answers the stored failed
`RoutePlanResult`, and sets `SimA`/`SimB` as EA's body does. The ask and store sit in `WooHooSnap.cs` `PrsJigHook`
(existing swaps on `PlanRouteToJigA` and `RouteToJigB`). The memo is checked before pairsnap's step and stored after it.

What it does not change:
- A success is never stored, so the spot EA picks when one succeeds is the same. The self-check models the loop and
  asserts the same pick with and without the memo.
- No distance gate, nothing cancelled, no exit reason added. The loop goes on to its next step exactly as after the
  original failure.
- Other result types (Sim blocker, locked door, aborted or cut plans, plain `Failed`) are always planned again.
- The memo dies with the placement. A placement left open by a reset is replaced by the partner's next one, and is
  ignored after 60 sim-minutes. At most 64 open placements and 16 keys per placement.

All Sims, household included: a memo of the game's own answer, with no teleport, fake or save change (docs/1024 §1).
So there is no `hh` variant. Off is compare mode: would-be answers are counted, and every plan runs.

Residual risk: between steps there is at most one `Sleep(0)`. A third object that moves in that tick and frees the slot
would be missed until the next placement. The two Sims' positions are part of the key.

## 4. Counters

[9920] placements tracked, [9921] failed jig plans stored, [9922] plans answered from the memo (on; each saves a
`PlanToSlot` and its `Replan`), [9923] would answer (off), [9924] stores refused at the cap, [9925] errors. The summary
line `socialjigmemo on|off: ...` is appended to socialreach's result line.

## 5. Proof status

Built from code, not yet run in game. Offline: the core self-check passes (keys, stored types, bound, loop model), and
ts3fixes builds. Unverified: the 6x count in the player's slice (inferred above), the frequency of hits in natural play,
and the hitch saved. Proof plan: a storm off/on (or natural play) reading [9922]/[9923] against the sync-plan failures of
`SocialInteractionB`.

## 6. Siblings (same repeat-plan shape)

Shape: a loop that plans the same slot of the same jig from the same start after the same failure. Rule:
`tools/static/jig-route-in-loop.astgrep.yml` (ast-grep, jig route or `PlaceJig` call inside a loop). Run over the
decompiled gameplay code, it gives 7 hits in 3 files:
- `SocialInteraction.SetupTwoPersonSocial` (4 hits): this fix.
- `Film.cs` (a jig at a random lot position per loop pass): a new goal each pass, not this shape.
- `ChildUtils.cs` put-down (`RouteToJigA` per corner phase): the jig spot is fixed, but the carrying Sim walks between
  phases, so the start differs. Lead only: worth a look if put-down plans show up in a hitch log.
- `SocialCallback` PlayFetch `PlaceJig` twice in a row (not a loop): the footprint changes between the tries
  (`UpdateFootPrint(isLong)`), so it is not a repeat.
- `SocialJigTwoPerson.PlanRouteToJigA/RouteToJigB`: Plan, then Replan ignoring the partner. The ignore set differs, so it
  is not a repeat.

No other site is fixed here. Our older fixes with the same memo shape already exist (poolfailmemo, carpetfailmemo,
objfailmemo, reachmemo). None covers jig placement.
