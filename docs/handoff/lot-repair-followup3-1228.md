# lot repair follow-up 3: lane 6a (2026-12-28)

Fixed: 119a1298e (restored notice after the copy), 9e00babe1 (log line and save-mid queues),
40366ebd3 (refused older load keeps the newest page's short entry).

Left (minor, not done):
- SgOutRefuse (CloudedSaveGuard.cs ~377) still judges a partly loaded lot (-20/-99): without the
  separate-save hook it refuses one save. Should copy and warn instead.
- NoOlderNotice (~588): once per lot, and not "no older copy" when part of one is loaded.
- Queues not repinned (do on the merged build). No gate, selftest-all, push or game run.

Answers:
- A second load of a partly loaded page skips records of objects standing on the lot
  (native/ts3native/clouded.cpp:4129, :4144) when the reserve hook is live; without it no second load
  (SgHold, CloudedSaveGuard.cs ~818). An object moved off the lot is not covered [inferred].
- Trips: CloudedTravelHold.cs:77 sends every later trip through the hold while an Older entry stays,
  but Older never refuses, so ok on the first try (CloudedTravelHoldCore.cs:30): one dry attempt, no retries.
