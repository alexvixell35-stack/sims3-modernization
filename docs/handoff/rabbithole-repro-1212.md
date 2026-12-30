# Handoff: rabbit-hole repro fix (2026-12-12)

Branch `bugfix/rabbithole-repro-1212` (from merge/integration-1212 @bd5323e43), fix e04c0a331. Job clouded-rabbithole-1211 `sv-rh-on`.

- Cause [verified, job log]: new game = Sunday 08:04; `go_to_work`: "Nick Alto: not a work hour for Business". `sv-rh-off` got the same answer.
- Repro design faults [verified in source]: rhplayer answers "begun", never REFUSED; rhdiff compared HoursUntilWork (39 of 39 "differ", no lot
  was paged out); rhnpc picked a lot refused for a map tag; the off arm could not pass the page-out step.
- Build `ts3fixes.package.rabbithole-repro-1212` (harness ops only); native, ini and agent stay integration-1212b.
- Rerun queue `clouded-rabbithole-1211-rerun1-1212.json`: dry-run rc 0, not armed.

Open:
- Not run in game. Monday 10:00 as a work hour for Nick Alto is inferred.
- Not run: full `selftest-all`, gate-check, `builds.ts register --lineage integration` (it repins queues), propagate.ts.
- Map tag on lot 0x6C11001B182E9ED0: tag type not logged. An NPC tag on a worker inside would keep such lots whole [inferred]; costs
  memory gain only. The rerun's rhnpc answer names the refusal.
- rhwork samples after recloud-in, so it does not measure workers while a lot is out.
