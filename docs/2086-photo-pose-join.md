# 2086. Pose for Photo: own route when joining, hold each pose (`photopose`)

2026-12-18. Built from code, not yet run in game. Switch `photopose` (tuning `kPhotoPose`), default off.
Counters 9965-9969 (registry `fixes-9965`). Code: `mods/ts3fixes/src/PhotoPose.cs`, rules `PhotoPoseCore.cs`.

Claim marks: **[verified]** = read in the decompiled game code; **[inferred]** = our reading, not checked in game.

## 1. The bugs

- **Join route on the wrong Sim** [verified]: `Photography+Pose.Run` looks for every Sim within `kMaxWaitDistance` who is
  already posing for the same photographer. For each one, it builds `Route route = sim.CreateRoute()` (the other
  poser's route), adds two radial destinations beside that Sim (`kPoseTogether*` tuning), calls `route.Plan()` and then
  `Actor.DoRoute(route)`. The plan starts where the other poser stands and uses that Sim's routing context, but the
  joining Sim walks it. The age-offset `position` it computes is never used.
  - [inferred] The joining Sim snaps to the other poser's spot, overlaps them, or fails the route. The no-walk-teleport
    rule forbids exactly this.
  - A route-owner scan over all decompiled code (CreateRoute on one object, DoRoute on another) finds no other clear
    case. `Sim+GoForWalkWithDog` and Homework help use another Sim's route on purpose (planning as the dog, placing
    the jig).
- **Pose state changes every tick** [verified]:
  - `GoToState` sets `mCountdown`: idle `kMinIdleTime`-`kMaxIdleTime` sim-minutes, a pose its `PoseData.MinTime`-`MaxTime`.
  - `LoopDel` counts the countdown down, then calls `GoToState((mCurrentState + 1) % 3)` on every tick with no countdown
    test.
  - `GoToState(SetPose)` sets the pose time and then calls `GoToState(Posing)`, which sets `mCountdown = 0` first, so the
    pose time is lost as well.
  - Each tick also builds a new pose list (`sPoseData`, `Test`, weighted pick) and requests an animation state.

## 2. The fix

- **Run**: with another poser present, `RunHook` builds the same two radial destinations and route options on
  `Actor.CreateRoute()`, plans and walks it, faces the photographer (EA's `CheckFacing`), and then runs the rest of EA's
  Run unchanged: the state machine, entry, commodities, `DoLoop` with EA's `LoopDel`, the idle state and exit. With
  nobody else posing, or with the switch off, EA's Run runs as is.
- **LoopDel**:
  - While the countdown has time left, the tick only counts down and keeps EA's end test (wait time and distance) and
    its facing check.
  - When it runs out, EA's `LoopDel` advances as before.
  - Going from idle into a pose, the hook picks the `PoseData` exactly as EA does (trait test, then
    `RandomUtil.GetWeightedRandomObjectFromList`). It lends that pick to EA's code through `Definition.ChosenPose` for
    that one call (a player-chosen pose is used as is), and sets the hold time to EA's Gaussian draw over its
    `MinTime`-`MaxTime`. No EA value changes.
- Every Sim, household included: an EA bug fix with no teleport, fake or save change.
- Counters: [9965] own route (on), [9966] would (off, another poser there), [9967] ticks held (on), [9968] errors,
  [9969] ticks where EA advanced with time left (off).

## 3. Checks

- Self-test `node tools/selftest/photopose/run.ts`: the join and tick decisions, with mutants.
- Repro `photopose-check`: hooks 2/2, the reflected members found, and the switch read back (`Fixes.PhotoPoseCheck`).
- The live case: a photographer with a camera, Sim A posing for them, then Sim B told to pose for the same
  photographer.
  - Off: B's walk starts from A's spot.
  - On: B walks from where it stands, and [9965] +1.
  - [9967] climbs while they hold their poses.
