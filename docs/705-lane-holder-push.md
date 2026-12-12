# 705: lane holders that never move, seen rabbit hole entry, leftover leads of 12-11

Branch `fix/leadsB-1211` (off `test/combo-1211`), 2026-12-11. Everything here is default off, built from code, **not yet run in game**.
Sources: decompiled EA code (ilspycmd copy, read with ast-grep and grep), the soak logs `phase-20261211-*` (55 runs), the review notes r6 / r9.

## 1. The 49 WaitForExitReason loops with no LoopIdle (lead 1)

`tools/static/exit-reason-wait-loop.astgrep.yml` finds 49 `while` loops that wait on `WaitForExitReason` with no `LoopIdle`.
A Sim in one of them on a door's lane end never reaches laneidlenudge's step (docs/686 §7f), so only a "no idle point" line is written.
Most of the 49 are not standing-in-a-doorway cases: rabbit hole insides (work, school, pregnancy, hospital, restaurant), cooking at a stove,
being carried, ageing, Sim builder tasks. The ones where a Sim stands somewhere a walker may need are:
`Interaction.DoLoop` / `DoTimedLoop` (behind most object loops: TV and stereo watching, standing reading, ...), `Phone.CallChat.DoChat`
(all phone variants), `Computer` (two loops), `Sim.GroupChatB`, `Sim.WaitToBeTalkedTo`, `VisitSituation.WaitOutside`, `BuffExhausted.Jig`.

Ranked by the soak logs (holder's interaction):

| source | top holders |
|---|---|
| laneidlenudge "no idle point" | MopPuddle 24, SocialInteractionB 13, SocialInteractionA 2, BrushTeeth 2; Fridge_EatLeftovers, Eat, UseToilet, StreamVideo, AgeUpEx 1 each |
| standwaitlane holders | MopPuddle 18, SocialInteractionB 11, Bed_ReadToSleep 8, walking 7, ReactionInteraction 2, other 1 each |
| standwaitlane holders whose game push was refused | Bed_ReadToSleep 5, walking 2, ReactionInteraction 1, SocialInteractionB 1 |

No TV, stereo or phone holder appears in these runs (the phone case is the player log of 12-11, docs/704). Chatting is the real one.
MopPuddle targets Terrain (open floor, `Terrain.Mopping.MopTile`: DoTimedLoop of 5 sim-min per tile in place), BrushTeeth the sink (an object's slot).

**Why EA never moves them** [verified, decompiled]: `RoutingComponent.PushSimsStatic` drops non-pushable Sims and, unless asked, Sims in a
conversation; a Sim with an interaction gets `BePushed` only if the interaction is `IBePushedCanCancel` (three objects) or the caller forces
it. Forced, `BePushed` is queued with `AddNextIfPossible`, and the head is cancelled (`HigherPriorityNext`) only when the push's priority is
strictly higher (`InteractionPriority.CompareTo`: level, then value). So an autonomous walker's push never moves an autonomous holder.
laneidlenudge's inventory push (docs/704 §3) goes at the walker's priority: it helps a player's order only.

### Fix: `laneholderpush` / `laneholderpushhh` (LaneHolderPush.cs, LaneHolderPushCore.cs)

One shared push for both waits that end with a holder nobody moves:
- laneidlenudge's "no idle point" report (the holder was marked by a failed portal-locked plan, is marked again 2 sim-min later and never idled);
- standwaitlane's holder whose game push was refused twice in the wait (lead 2).

The push is EA's (`PushSimsStatic`, forced out of the interaction, out of a conversation as the door's own call allows) at the walker's
priority when that is higher, else one value step above the holder's own priority when the holder is autonomous (level Zero or Autonomous).
The holder walks EA's `BePushed` route (`PlanRouteForPush`): a walk, never a teleport, never through a lock, never into furniture.

Never pushed: a walking Sim; the Sim of a privacy situation; a player's order (running or head); a pet; a Sim not standing; a Sim whose
interaction, sync or conversation is with the walker (pushing it ends what the walker walks to); a Sim within 1.5 m of its interaction's
object (mid use: a sink, a stove; a Terrain target such as MopPuddle is open floor and is pushed); a holder at NPC-behaviour priority or above, or with a higher action queued next; household
and selected holders without `laneholderpushhh`; one push per Sim per 5 sim-min. Switch read at load (no hook of its own: it runs in
laneidlenudge's plan-failed hook, which needs laneidlenudge on at load, and in standwaitfix's cycle hook); set off later = compare mode.

Counters 9480-9494 (docs/registry.md). Check `LaneHolderPushCheck run|result|reset`. Selftest `tools/selftest/laneholderpush` (20 hand
mutants). No forced repro. The repro `laneholderpush-force` is retired, and `laneholderpush` / `laneholderpushhh` are
EXEMPT in fix-repro-check.

That repro used laneplanclip's mop stage, with MopPuddle as the mopper's own autonomous pick (`mopauto`). It VOIDed five
times (a-e):
- a-b: the mop was refused.
- c: the stage took the front door, whose far end is outdoors.
- d: the mopper stood on the lane end and the waiter walked through.
- e: with the holder on each lane spot, the waiter's plan answered Succeeded everywhere, plain and with BlockedByPeople.

So a standing or mopping holder never closes the door to a fresh plan (docs/704 §8, docs/686 §7a). This push acts only
on the no-idle-point report after an 18, and that report needs another lane state. Proof comes from soak counters
9480-9494.

Combo-1211 i/k soaks so far (counters 9480-9494, read at soak end by every combo job; totals in docs/704 §8): 38 asked
(22 from the no-idle-point report, 16 from a stand-and-wait), 8 pushed, 0 not taken; kept: 9 with the waiter, 8 outranked
by an NPC behaviour or a queued action, 3 other (not standing), 2 a player's order, 1 household; 0 errors.

## 2. standwaitfix's lane-holder push is not forced (lead 2)

Why: standwaitfix makes exactly the call EA's `ObstacleEncounteredRouteInterruptAction` makes (`RoutingComponent.PushSims(list, false)`,
no force, conversations dropped). That was a deliberate "EA's own push" design; the lane clip (standwaitlaneclip) was added for the
holders it cannot move. Is a forced variant safe? Yes with the gates of §1: player's orders are never pushed (and never outranked: an
autonomous walker cannot pass UserDirected), privacy Sims are never pushed, and the pushed Sim walks EA's push route, which cannot end in a
crib or on a Sim the way a placement could. The forced variant is §1's `laneholderpush`, called after the second refused game push of a
lane holder (`StandWait.cs`, after `SwnPushed`); standwaitlaneclip still clips the walker at cycle 3 if the holder stays.

## 3. Rabbit hole entry for seen NPCs: `rhentryrelaxseen` / `rhentryrelaxseenhh` (lead 3)

`RabbitHole.RouteNearEntranceAndEnterRabbitHole` returns false on a failed entry route and the interaction ends: the Sim stands outside.
rhentryrelax (docs/627 §4) answers only unseen NPCs (route-less arrival) and off-screen NPCs near viewers (another door, walked).
New third tier, in the same single hook (`RheEnterHook.Relaxed`), after the unseen tiers: a Sim within 2 m of an enter slot (the building's
door is the portal; farther away it is a failed walk and is kept, no walk teleports) waits its grace where it stands (an NPC 1 sim-min,
about 1 s; household and selected Sims the shared grace, `rhentryrelaxseenhh` only), any exit reason ends the wait (a new player order
wins), then it is set on that slot, faded when seen (HhSnap), and enters by EA's route-less entry (`AnimateEnterRabbitHole` doRoute
false, as Subway and HoverTrainStation arrive). Not taken: followers, riding, carried, `beforeEntering` already ran.
The soak logs show no rabbit hole entry failure of a seen NPC (routefail lines are household-only); the evidence is the code path.
Counters 9495-9501. Selftest `tools/selftest/rhentryseen` (9 hand mutants). No forced repro (fix-repro-check EXEMPT: community-lot enter
slots cannot be blocked with the Buy tool).

## 4. seatclash and bathroomwait (lead 4, review r9 items 3-5)

- r9 item 3 (fixed): `ScPushWait` played one `LoopIdle` before the first clear test, so a chair whose area was already clear still idled
  once. Now the idle comes only when the first test says wait (EA's one idle before its push wait loop).
- r9 item 4 (no change): when every Sim in the footprint is filtered out (not pushable, in a conversation), EA's `PushSimsStatic` returns
  `num == count` with `count` taken before the filter, i.e. **false** at once (the push failed, the shrug), not "clear". The in-scope
  arm's grace wait then the pull-out past the Sim replaces a failure, not an instant success: no delay against EA.
- r9 item 5 (no change): BathroomWait creates the toilet use with `isAutonomous` true at UserDirected priority. The shared order test
  (`HhDirected`, `HhSharedCore.Directed`) reads `!Autonomous`, so it is not taken for a player's order there. Tests that read the level
  only (ReachCache's `order`, DoorShare's input) then keep EA's path: the safe side. Changing the priority would change how the push cuts
  the filler (the design), so it stays.
