# managed-save-review-1229 handoff

Done: both reviews' points, rethrow checks for the re-cloud save wait and finish (behaviour), save guard retry (behaviour) and the DesimSave sites (source). Retry loop: Sleep failing for over kTripStuckMs (1.1 s) ends it (was up to 10 s, 30 s for travel or move). A cut travel hold now also gives the short-lot warning (SgTripLoss). Third review (PASS with minors): ThCut starts a fresh trip quiet window when the short wait is on; ShortRepair undoes a cut keep in a finally.

Proof (each fix reverted alone in a scratch copy, its check then fails):
- Behaviour: Repair finally, Rethrowing, Clear, Recreate, ShortRepair keep, ThTask and Traveler catches, ThCut body and its TripStart, retry 1.1 s stop, retry page-in and last-try rethrows, re-cloud load, wait and finish, household make, repair and reset.
- Source match only, no behaviour proof: DsKeep in a finally, DsBuild / DsMake / DsShortSave rethrows, ThAttempt rethrow, the four DesimSave.cs rethrow sites, and the other rethrows the source lists in clearnpc/run.ts name (not reverted one by one).
- Added for tests that were hollow or missing: hold task reset, page-in and last-try reset, household repair reset, DsMake and DsShortSave shape lines.

Known limit: CloudedSaveGuard.cs retry, outside a task the 1.1 s stop (kTripStuckMs) can be shorter than a late 1 s flush needs.

Not changed: a reset of the trip-home task still cancels the trip home (state clean, ThHomeOff). NOT RUN in game.
Do not commit the untracked empty .merge_file_* files in the worktree root.
