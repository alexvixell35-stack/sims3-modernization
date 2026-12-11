# 602. Group walks (GoHereWithSituation): leader and follower waits; `groupwaitbound`

2026-12-11, branch `fix/groupwait-1211` off `test/combo-1211`. Decompiled gameplay code (ilspycmd) + the phase logs.
**Built from code, default off, NOT RUN in game.** Counters 9320-9331 (`kCounterSlots` 9340), ledger §956.

## 1. Logs

`npcstallend` lines over the phase logs (19 logs with a group stall):

| Interaction | Stalls | Sim-hours |
|---|---|---|
| `FollowerMeetUpAtPoint` (follower, `GoHereWithHoldingInteraction.Run`) | 32 | 402 (24,120 sim-min) |
| `LeaderGoHereWith` | 3 | 54.6 |

So the waiting Sims are the followers, 12.5 sim-hours each on average, far past EA's own 60 sim-minute limit. The
`standwait` lines of group walks are a different case (the group's meeting point behind a locked portal; EA ends them
at its timeout after about 22 sim-min) and are not this fix.

## 2. EA's code

- `LeaderGoHereWith.Run` loops `while (mSituation.IsRunning && !Exiting)`; `GoHereWithHoldingInteraction.Run` (the
  followers) loops `while (parent.IsRunning && !Exiting)`. Both end by themselves only when the situation stops.
- The child states (`GoHereWithChildSituation`) count the interactions they push in `mInteractionsLeft` and go on
  when the ending callbacks bring it to 0; the leader's pre-car / boat / hover train callbacks poll
  `while (mInteractionsLeft > 0 && Parent.IsRunning)` and
  `while ((mSimsRouting.Count > 1 || FollowersStarted < Followers.Count) && Parent.IsRunning)`.
- The only bound is `TimeoutTimerCallback`, a repeating 5-minute alarm: `kMinutesToTimeout` (60, times 3 for mummy,
  horse and swim groups) since the last `ResetTimeoutTimer`, then `Exit`.

Holes found by reading (each one keeps Sims past the limit):

1. `GoHereWithChildSituation.OnParticipantDeleted` takes a deleted Sim's pushed interactions out of its queue and does
   not lower `mInteractionsLeft`. An interaction removed before it ran has no ending callback, so the count stays
   positive and the state never goes on. [verified, decompiled]
2. `TimeoutTimerCallback` with an `OnFailBehavior` walks `Followers` and calls `HandleGoHereFailure(follower)`, which
   reads `s.SimDescription` of a follower that may be destroyed; an exception there skips `Exit`, every 5 minutes.
   [inferred from code; no script error line was matched to it]
3. Every participant event calls `ResetTimeoutTimer`, so a group whose members keep failing and being re-pushed never
   reaches the limit. [inferred]
4. A follower reads `IsRunning` only at the top of its loop. Inside its route (`Actor.DoRoute`, the outfit wait of
   docs/583, or `while (leader.IsRouting && leader.RabbitHoleCurrent != null)`, which has no exit test and reads a
   leader that may be gone) it does not see that the situation ended. [verified, decompiled; docs/583 measured one]
5. A destroyed leader whose situation was not told (`NotifyParticipantDeleted` never called) leaves the followers
   until the timeout. [inferred]

Which of 2, 3 and 5 produced the 35 logged stalls is not known from the logs: the stall lines name the interaction,
not the place inside it. Hole 4 with the outfit wait is docs/583's measured case (`outfitwaitend`).

## 3. Fix `groupwaitbound` / `groupwaitboundhh`

`mods/ts3fixes/src/GroupWait.cs` (rules `GroupWaitCore.cs`), `kGroupWaitBound` / `kGroupWaitBoundHh`, both off. The
FlagWait watcher pattern: `LeaderGoHereWith.Run` and `GoHereWithHoldingInteraction.Run` are swapped only when
`groupwaitbound` is on at load; while a Run is on the stack a 30-tick watcher reads its situation (once per situation
and pass) and uses EA's own exits:

| Case | Rule (`GroupWaitCore`) | Action | Counter |
|---|---|---|---|
| leader destroyed / no queue for the grace | `HeldFor` | `NotifyParticipantDeleted(leader)` (EA's leader-deleted exit), else `Exit` | 9330 |
| follower destroyed / no queue for the grace | `DropFollower` | `NotifyParticipantDeleted(follower)` (EA's drop) | 9322 |
| `mInteractionsLeft` > 0 and none of the pushed interactions in any queue, for the grace | `ClearCount` | count set to 0, as the missing callbacks would have | 9325 |
| EA's stamp older than EA's limit + slack (15 sim-min: EA's alarm had 3 turns) | `Step` = overdue | `Situation.Exit` (what the alarm calls) | 9323 |
| leader or follower watched for the hard cap (240 sim-min, times EA's multiplier for slow groups) | `Step` = cap | `Situation.Exit` | 9324 |
| situation ended, a follower still in its Run after the grace | `HeldFor` | `ExitReason.CanceledByScript` once (EA's cancel) | 9329 |

Other counters: 9320 leader runs watched, 9331 follower runs watched, 9321 watcher passes, 9326 player group skipped
(hh off), 9327 errors, 9328 overdue or capped but an `OnFailBehavior` is set (left to EA).

Limits kept:
- No teleport and no fade: a situation with `OnFailBehavior` Teleport / RemoveFromWorld is never ended by us (EA's
  alarm does its own failure handling there); dead followers are still dropped, which removes hole 2's exception.
- A group with a household or selected Sim in it (leader, owner or any follower) is touched only with
  `groupwaitboundhh` (which needs the base switch). Nothing is redirected: the situation ends the way EA's timeout ends
  it, the Sims go on with their queues.
- Tunables: `kGroupWaitBoundGraceMinutes` 2, `kGroupWaitBoundSlackMinutes` 15, `kGroupWaitBoundCapMinutes` 240. EA's
  values are read, not changed.

## 4. Pre-mortem

- **A slow but healthy group is ended.** The overdue rule only fires 15 sim-min after EA's own alarm should have ended
  it, so a healthy situation cannot be in that state; the cap (4 sim-hours, 12 for slow groups) can end a group that
  really walks that long and keeps resetting EA's timer. Watch 9324: it should stay 0 in soaks; if not, read the log
  lines before turning the switch on by default.
- **The count is cleared while a callback is still due.** An interaction that already left the queue and is running
  (`CurrentInteraction`) is in `InteractionList`, so it counts as queued. If EA's list did not hold the running
  interaction, a running get-in-car would be cleared early and the leader would drive off without that Sim. Check on
  the first run: 9325 must stay 0 for car groups that arrive together.
- **`NotifyParticipantDeleted` throws on a destroyed Sim** (`RemoveFollower` reads `SimDescription`): caught, counted
  in 9327, and the follower is removed from `Followers` by hand afterwards.
- **The cancel does nothing** (hole 4 inside the outfit wait or the rabbit-hole poll, neither reads exit reasons):
  then 9329 rises and the stall stays; `outfitwaitend` (docs/583) covers the outfit wait, the rabbit-hole poll is an
  open lead.
- **Hook cost:** one list add and remove per group interaction, one pass every 30 ticks while any is running.
- **Not covered:** `SlaveLeaderGoHereWith.Run` (its own override), a leader blocked inside `RunInteraction` after the
  situation ended, save/load.

## 5. Checks

- `node tools/selftest/groupwait/run.ts`: rules, 28 hand mutants killed.
- In game (not run): `GroupWaitCheck` reports `hooks live True, rule ok` only in a package built
  `--on kGroupWaitBound`. Judged by a soak pair on a world with many group visits: `npcstallend` lines of
  `FollowerMeetUpAtPoint` / `LeaderGoHereWith` down, 9322 / 9323 / 9325 / 9330 above 0 where they were up, 9327 = 0.

## combo1211g npc IP: one cap (2026-12-11)

- **What fired.** `waited past the cap, 1 followers, situation ended` at Tue about 3:35 PM, sim time. The follower was
  Ruben Arias: his cancel line comes right after it.
- **What the log shows.** The cap fired, not "overdue", so EA's stamp was under 75 sim-min old. But EA resets it on
  every replan of the leader's route (`GoToPointState.OnRouteReplan`), not only on progress, so this does not prove the
  group was moving.
- **Ruben before the cap.** From Mon 2:39 PM until the cancel (about 25 sim-h), the log has no routefail, standwait or
  ufplan line for him.
- **Verdict.** The log cannot show any progress. A single GoHereWith walk 4 sim-h long is far past any real walk, so the
  cap is kept as it is.
- **Change.** The cap and overdue lines now name the group as it stood when it ended:
  - how long it was watched, and how old EA's stamp was
  - the child state
  - the leader, and each follower with its interaction, position and distance from the leader

  The next soak can then tell a stuck group from a moving one. Logging only.
