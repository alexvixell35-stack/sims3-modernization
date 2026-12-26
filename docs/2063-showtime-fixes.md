# 2063: showtime, one new EA bug (dropped gig keeps its timeout alarm) and one already fixed

2026-12-15. Static: decompiled game code (simler90's core; vanilla has the same calls). Run in game 2026-12-16 (below): PASS.

Switch (default on, `...hh` twin on, EA bug so household performers too): `giganorphan`. Code: `mods/ts3fixes/src/ShowFix1215.cs`, rule in
`ShowFix1215Core.cs`, self-check `tools/selftest/shwfix1215`, status op `ShowFix1215Check` (`status`, `result`). Nothing saved. Counters 24480 would (switch off),
24481 fixed NPC, 24482 fixed household, 24483 errors.

1. **Missed job of another Sim charged to every performer** [already fixed, nothing added]. `PerformanceCareer.SetAttributesForNewJob` adds
   `OnJobMissed` for `kOccupationJobMissed` with no Sim key and `OnJobMissed` never looks at the event, so any Sim's missed job (`Job.OnJobTimeout`,
   `Gig.OnJobTimeout`, `AcademicCourse`) adds to every performer's steady gig of today (2 misses cancel it). This is `steadygigmiss`
   (docs/571 section 9, `ShowtimeLogic.cs`, default on): its `OnJobMissed` hook counts only a job of the same career (`OccupationJobEvent.Job`'s
   specification occupation is the career; the event's actor is that career's owner, so the same test as an actor check) and registers the
   listener again at world load. `perfjobmissedlistener` (docs/654) hooks `RemoveCareerItems`, a different method: no chain. A second hook on `OnJobMissed` would only
   duplicate it, so none was written.
2. **giganorphan** [verified, fixed]. `PerformanceCareer.CreateGigFromSpec` builds `new Gig(...)` first. The constructor adds the always-persisted
   "PullAudience" alarm and `SetTimeoutAlarm` (the gig's end). Then `Proprietor.CanScheduleGig`, a gig already on that venue day, a declined replacement
   dialog or `Lot.ScheduleGig` can fail: `job = null; return false`, the gig is dropped and nothing calls its `Cleanup` (which is what removes the
   timeout alarm). Verified leftovers:
   - the "PullAudience" alarm: already handled by `gigpullaudience` (docs/571 section 11, `PrepareVenueForShow` does nothing for a gig no career holds);
   - the timeout alarm: at the gig's end `Gig.OnJobTimeout` sends `kOccupationJobMissed` for the dropped gig (its specification still names the career,
     so `steadygigmiss` counts it against the performer's steady gig of that day) and, for a passport Sim, `SendHostedSimHome_GenericFailure`.
   Fix: `Gig.OnJobTimeout` of a gig that is none of its career's jobs (`GpLive`, the test `gigpullaudience` uses) runs EA's `Cleanup` only. A live gig keeps EA's body.
   Not done: removing the alarms at the failure point (the dropped gig is a local of `CreateGigFromSpec`, out of reach of a hook without replacing the method).

**In game** (2026-12-16, local run bp-forced-fx-l50, Bridgeport, the full local build): `giganorphan` PASS. A booking failure is hard to make on demand, so the check builds the gig that `CreateGigFromSpec` drops: a `Gig` made without its constructor (no alarms), its specification naming a Singer's `SingerCareer` and a venue lot, held by no career. Then EA's `Gig.OnJobTimeout` (the gig's end alarm) runs on it, once with the switch off and once on, with a listener counting `kOccupationJobMissed`. Off: one missed-job event for the dropped gig. On: none; the hook ran EA's `Cleanup` only.

## Forced repro

Repro `giganorphan-force`, queue `tools/harness/queues/force-pr1152-1221.json`. The agent step `giganorphan_force` builds the dropped
gig for an NPC performer and calls EA's `Gig.OnJobTimeout`, switch off then on. Off must send the missed-job event and count `would`
24480; on must send none and count `fixed` 24481; errors 24483 stay 0. `ShowFix1215Check result` logs that line. Built from code,
not yet run in game.
