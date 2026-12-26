# A Sim saved in the middle of a spot search keeps its action

## What happened

At a save the game writes every sleeping Sim's call stack. It gives up on the whole Sim when one frame holds an object of a class it cannot
write, which includes every class of ours; after the load the Sim has lost its action and starts over. Our own report (docs/1041) named
Sims on their way home or on a visit, asleep in the spot search:

`GoHomeHook::Run > SafeSpot > SafeSpotBody > SafeSpotLoop > SpotVerdictH > SpvRun > RoutableCacheHook > +8 frames`

(`why=method` in that line only says that a method of ours is on the stack. It does not name the frame that failed.)

## Cause (read in the code)

- The Sim really sleeps: `spotasync` (docs/616) sends the routability check as a job, and `RouteBackoffHook.AsyncWait` sleeps until it is ready.
- The frames named in the line are clean since v0.3.6: they keep a `SaveHold` number.
- Two frames in the cut part were not. `SemRoutable` (`spotedgememo`, on) kept the lot's hints, `SemLot` and `SemEntry`, across each plan.
  `SemLot` is set in every check that uses the memo, so each such Sim failed if the save came while it waited. `RoutableCheck` kept
  `SpotVerdicts` in the same way, but only with `routablecache` (off by default) and for the game's own callers.
- Both were on the known list (`known-offenders.txt`).

## Change

The hints and the verdicts wait in `SaveHold`; the sleeping frames keep the number, plain values and game types. Small helpers read or update
them between the plans and have returned before the next one. Plans, their order, the job, the counters and the answer are the same.

After a load the record is gone: nothing is learned from that check, the plans still give the answer, `SafeSpotLoop` ends without a spot
(`SsAlive`) and the caller runs the game's own trip, as already written there.

`SemRoutable_v037` and `RoutableCheck_v037` are the released bodies for Sims saved asleep in them (docs/1021). No new switch.

## Not covered, not shown

- Not run in the game: no save was made in the middle of a search with this build.
- Lines with `SafeSpotLoop > +1` (two Sims, one round) sleep in `SafeSpotYield`, not in the check. That build had a frame (`PordVisit`) that is
  not in this code. This change does not explain or repair them.
