# 2188. Drowning in the ocean: board the own boat when it is nearer than the shore (drownboardboat, 2026-12-22)

Status: built from code, NOT RUN in game. Switch `drownboardboat` (tuning `kDrownBoardBoat`), default ON (water / boat
improvement, user rule 2026-12-22: water, boat and swim improvements may ship on). Source
`mods/ts3fixes/src/DrownBoardBoat.cs`, check `Fixes.DrownBoardBoatCheck run|result` (`DrownBoardBoatChecks.cs`).

**Household Sims are included.** A household Sim that starts drowning next to its own boat now climbs aboard (EA's own
Board Boat interaction, a real swim to the boat) instead of swimming the whole way to the shore. No teleport, no fake, no
save change (CLAUDE.md, docs/1024).

## What EA does

- [verified, decompiled `BuffFatigued.OnAddition`, `BuffExhausted.OnAddition`] A Sim in the `SwimmingInPool` posture that
  gets Fatigued or Exhausted also gets `Drowning`.
- [verified, decompiled `BuffDrowning.OnAddition`] Not pregnant and the current interaction gives no Energy: EA queues
  `GetOutOfPool` on the posture's container (UserDirected priority, not autonomous, cancellable, `AddNextIfPossible`) and
  shows the scream balloon. Pregnant: the same push (not cancellable), the timeout is cleared and a 5-minute alarm repeats
  the push.
- [verified, decompiled `GetOutOfPool.Run`, `Ocean.RouteToEdge`] For the ocean the exit is a water-planned route to
  `Ocean.GetPositionOnShoreLine(sim.Position)`, the nearest shore point. Nothing looks at boats.
- [verified, decompiled `BuffDrowning.OnTimeout`] When the Drowning buff times out while the Sim still swims (and is not
  pregnant), the Sim dies (DeathType Drown). The Fatigued buff's own timeout is set to `kSwimFatiguedDeathTimeInHours` while
  swimming (`SwimmingInPool.StartSwimmingUpdates`) and also kills in the water.
- [verified, decompiled `Boat.GetOutIntoWater`, `BoatOwnable.OnSimGetOutIntoWater`, `OnCarEntered`] A Sim that gets out of
  its boat into the sea swims with `SwimmingInPool.LastBoat` set to that boat; the driver also keeps `Sim.ReservedBoat`
  and the boat's `DriverInTheWaterSimId`.
- [verified, decompiled `Boat.BoardBoat`, its interaction tuning, `Boat.CreateGetInRoute`, `SwimmingInPool.OnExitPosture`]
  Boarding from the water is EA's own path: Board Boat's posture preconditions allow `SwimmingInPool`, the get-in route is
  water-planned for a swimmer, and `OnExitPosture` skips "park the reserved boat at home" when the current interaction is
  Board Boat on that boat. `BoardBoat.Definition.Test` needs the boat's owner lot to be the Sim's home lot, room aboard, the
  boat not routing and not on a trailer: so this covers own boats only.

Effect: a Sim that jumped off its boat far out and gets tired swims the whole way to the beach with the boat floating beside
it; on a long swim the Drowning timeout can kill it. Afterwards EA parks the abandoned boat at home.

## Fix

Swap of `BuffDrowning.OnAddition` (method-body swap with an original stub). EA's body runs first, unchanged. Then, only when:

1. the Sim is human, swims in the ocean (`SwimmingInPool` on `Ocean`), and EA's body has just queued the one `GetOutOfPool`
   on the ocean (none was queued before);
2. no other player-directed interaction is queued (not autonomous and UserDirected or higher): a player order stays as it
   is, counted "kept: player";
3. no Board Boat is already queued;
4. the Sim has an own boat in the world (reserved boat first, else `LastBoat`) strictly nearer than EA's shore point (no
   shore point counts as infinitely far: EA's route would fail anyway), else counted "kept: far";
5. EA's `BoardBoat` instance (same priority as EA's GetOutOfPool, not autonomous, cancellable) passes its own `Test()`,
   else counted "kept: test";

the Board Boat goes into the queue right before EA's GetOutOfPool (`InteractionQueue.AddNext` with an order that stops at
that GetOutOfPool). Board Boat swims to the boat and gets in; the swim posture ends and with it the Drowning buff
(`StopSwimmingUpdates`). If Board Boat fails (route, boat moved, room) or is cancelled, the Sim still swims and EA's
GetOutOfPool runs next: the shore route, exactly as before. If it succeeds, GetOutOfPool's test fails (no `SwimmingInPool`
left in the posture chain; `SittingInBoat` has no previous posture) and the queue drops it.

Not changed: every EA tuning value, the Drowning and Fatigued timers, EA's GetOutOfPool push itself, the pregnancy alarm
(its later pushes find no swimmer once the Sim sits in the boat), pets (Drowning is human only here).

The hook goes in only when the switch is on at load. With the switch turned off at runtime the hook still sees the case and
counts "would" (28882), leaving EA's queue alone.

Unbounded worlds: per-event work on the Sim's queue and at most two boats; nothing tied to world size.

## Works with

- `boatgetout` / `boatgetoutguard` (`Boat.GetOut`, docs/257): they guard getting out of a boat; this fix only queues getting
  in. After boarding, a later Get Out keeps their guard.
- `boatstaleswimmer` (`BoatMultipleOccupancy.OnRouteStarted`, docs/582 B7 §1): when the re-boarded driver drives off, EA
  waits for passengers still in the water; that fix keeps the wait loop from throwing on a stale passenger key.
- `boatparkgone` (`BoatOwnable.Park`, docs/257): EA's `OnExitPosture` parks the reserved boat when the Sim leaves the ocean
  without boarding; with this fix that happens only on the fallback path, where boatparkgone still guards a destroyed boat.
- `boatlandstuck` (`Boat.GetOutOfBoat.Run`): a boarded NPC later goes ashore through Get Out Of Boat; that fix puts it ashore
  if both land plans fail.
- The agent's `death_rescue drown` queues its own GetOutOfPool outside `OnAddition`, so it is not touched.

## Siblings checked (not built)

- Pool and pond drowning: no boats there; nothing to board.
- `SwimmingInPool.SwimAroundCallback` (dogs in motive distress) and the pregnancy alarm push GetOutOfPool outside
  `OnAddition`; pets cannot board this way and the alarm only repeats a push this fix already handled at the start.
- `Ocean.RouteOutOfWater` (wading posture) has no drowning timer.

## Counters

| Slot | Meaning |
|------|---------|
| 28880 | Board Boat queued first, NPC |
| 28881 | Board Boat queued first, household or selected Sim |
| 28882 | would: switch off at runtime, own boat nearer and EA's test passed, EA's shore swim kept |
| 28883 | errors (EA's queue as EA left it) |
| 28884 | kept: another player-directed interaction is queued |
| 28885 | kept: EA's BoardBoat test failed |
| 28886 | kept: the shore point is nearer than every own boat |
| 28887 | kept: the queue refused the insert |

## Proof status

Forced repro `drownboardboat-force`, queue `tools/harness/queues/force-drownboardboat-1222.json` (save Baseline-IP). The
agent step `drownboardboat_force` gives an NPC its own speedboat ~30 m off the shore, boards it with EA's Board Boat, gets
out into the water with EA's Get Out Into Water, then adds Fatigued (EA adds Drowning, the hooked `OnAddition` runs). Off
must show `would` 28882 counting up (GetOutOfPool alone in the queue), on `fixed` 28880 (Board Boat before GetOutOfPool),
errors 28883 at 0; `DrownBoardBoatCheck result` logs that line. Built from code, not yet run in game.
