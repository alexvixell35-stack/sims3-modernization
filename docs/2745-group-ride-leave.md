# 2745. grouprideleave: a seated group leader stops waiting for an NPC follower that is not coming

2026-12-22. Code-read logic improvement, built, offline checks pass, NOT RUN in game. Switch `grouprideleave`, default ON
(user decision 2026-12-22 for car and taxi logic). Wait `kGroupRideLeaveMinutes` (15 sim-minutes, ours).
Counters 29950-29955. Forced repro `grouprideleave-force`, queue `tools/harness/queues/force-grouprideleave-1222.json`.

## 1. EA today [verified, decompiled]

`GoHereWithSituation+GoToPointState.PreCarRouteCallback` runs on the leader's route when the leader is ready to drive
off. It waits in

    while ((mSimsRouting.Count > 1 || Parent.FollowersStarted < Parent.Followers.Count) && Parent.IsRunning) Sleep(0)

`PreBoatRouteCallback` and `PreHoverTrainRouteCallback` hold the same loop.

- `FollowersStarted` goes up only in `StartingCallback`, when a follower's `FollowerMeetUpAtPoint` begins to run.
- `RouteFollowersToMeetingPoint` puts every follower into `mSimsRouting`, whether its interaction runs or not. A
  follower leaves the list in `RouteCompleteCallback` (its walk ended) or `OnParticipantDeleted`.
- A follower whose interaction is cancelled, fails its test or sees a follower exit reason is reported by EA's own
  failure path and leaves the group. That case is fine.
- A follower whose interaction stays queued and never gets to run keeps both tests true. Nothing in the loop looks at
  the follower.
- The only exit is `Parent.IsRunning` going false. The 5-minute `GoHereWith_TimeoutAlarm` does that after
  `kMinutesToTimeout` = 60 sim-minutes without a group event (180 with a mummy, horse or swim group), and it ends the
  whole trip, the leader's too.

How it plays: the leader sits in the taxi or car at the curb for up to a sim-hour because one invited NPC is held by an
interaction that does not end. Then nobody goes anywhere.

[inferred] How often a follower's interaction is held that long in play is not measured. Counter 29953 (leader waits
armed) against 29950/29951 will show it.

## 2. The rule

`GroupRideLeave.cs`. The three callbacks are hooked. Before EA's body, one alarm is set for `kGroupRideLeaveMinutes`
sim-minutes on the leader. When it fires:

1. If EA's wait is over (trip ended, state replaced, callback finished, or EA's own loop test is false): nothing.
2. If the trip's failure behaviour is `RemoveFromWorld` (the moving-out trip): nothing.
3. For each follower whose `FollowerMeetUpAtPoint` still holds its route request (`mRoutingCallback` not taken) and is
   not the follower's running interaction:
   - household, selectable or unknown-scope Sim (`IsPlayerSim`): left to EA, counted;
   - NPC: `AddToFailedSimList` + `NotifyParticipantDeleted`, the two calls EA's `RouteCompleteCallback` makes for a
     follower that fails.

EA's loop then ends by its own test and the leader leaves with the rest.

Never touched: the leader and its order, household followers, a follower that walks or boards, EA's
`kMinutesToTimeout`. What happens to the dropped NPC is EA's failure path for that trip: nothing for
`OnFailBehavior.None` (the player's group trip), EA's faded teleport to the destination for `Teleport`.

`IsPlayerSim` is used, not `HouseholdExempt`: taking a Sim out of a group is a cut, which the experimental
`HouseholdToo` flag must not lift.

Default ON by the user's 2026-12-22 decision: car, taxi and boat logic improvements ship on, each behind its own switch.

## 3. Counters

| Slot | Meaning |
|---|---|
| 29950 | NPC followers taken out of the group (fixed) |
| 29951 | would be taken out, switch off (would) |
| 29952 | errors |
| 29953 | leader waits armed (one per callback) |
| 29954 | household followers in the same state, left to EA |
| 29955 | checks that found the wait already over |

29956-29959 spare. The slots were written by hand under the registry lock: the contributor counter range is full.

## 4. Proof

Forced repro `grouprideleave-force` (agent step `groupride_force`): simulated, one command per arm, no trip.

- Builds EA's `GoHereWithSituation` in its `GoToPointState`: the active Sim as leader, one town Sim as follower. The
  follower's `FollowerMeetUpAtPoint` never went into a queue and still holds its route request.
- Calls our check (`GrlTick`) the way our alarm does. Reads EA's own loop test before and after.
- Switch off: `would` 29951 up, the test still holds the leader, verdict BROKEN.
- Switch on: `fixed` 29950 up, follower out of the group, the test lets go, verdict FIXED. Errors 29952 = 0.
- EA's `Exit` ends the situation in the same command. Nobody walks or gets an order.

Not covered: the hook on EA's callback and the alarm's time. An earlier form ran a real trip and showed both with the
switch off (r22-abasegame10: would 1). With the switch on that trip never started. The one-command form is NOT RUN yet.

The repro forces the state; it does not show which interactions hold a follower in normal play.
Harness check: `Ts3Fixes.Fixes.GroupRideLeaveCheck("run" | "result")`.

## 5. Works with

- `followveh` (docs/886) removes deleted followers before the trip is made (`DoRouteWithFollowers`). No shared hook.
- `gohereboatlist` (docs/590) hooks `GoToPointState.OnParticipantDeleted` and cleans the boat and hover-train lists
  when we take a follower out.

## 6. Siblings

- Boat and hover train callbacks: same loop, fixed here with the same switch.
- The second loop in each callback (`while (mInteractionsLeft > 0 ...)`, followers boarding): every boarding
  interaction reports success or failure to `End`, so it has an exit per follower. Not changed.
- `GoHereWithHoldingInteraction.Run` before the trip starts: has its own `MintuesToStart` exit. Not changed.
- Carpool and school bus boarding (`CarpoolManager`): the car leaves on its own alarm. Not the same shape.

## 7. Larger worlds

One alarm per leader wait, work proportional to the group's followers. No world-size assumption.
