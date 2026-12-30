# Handoff: clouding gaps A2 (2026-12-19), lane test/clouding-gaps-a2-1219

From test/clouding-gaps-a-1219 @30dabd5be4 (that branch is owned by A1). Switches: kCloudedTimeStatue, kCloudedHolidayLights, kCloudedProtestPage.

## Done
- `mods/ts3fixes/src/CloudedGapsA2.cs`: test-only ops, reached only through `CloudedBornCheck("gapa2-...")` (one dispatcher line in CloudedBorn.cs after the `venuetele` line). Compiles (build-fixes.ts, refs-resolve-check 0). No new ts3agent command, so no gameplay-preconditions.csv row. No counter slot needed (reads 6163).
  - `gapa2-portal` (TimeStatue): calls EA's `TimePortal.TrySpawnTimePortal` by reflection now instead of waiting for the 12:00-14:00 intro [unverified: static or instance, parameters; keep the old TimePortalExists wait as fallback].
  - `gapa2-lights-set` / `gapa2-lights-out` (HolidayLights): light one loaded NPC home, then force its re-cloud through the normal path (`RcOutList`); `recloud-in` pages it in, `CloudedSpawnerCheck lights-read` reads it.
  - `gapa2-protest` / `gapa2-protest-poll` (ProtestPage): EA's `ImprovedProtestSituation.Create` on a born community lot (park or City Hall first), NPC organizer, start +1 sim hour; EA's alarm runs `StartImprovedProtest.Run`, the hook pages the lot in. Poll prints the counter 6163 delta and exits the protest.

## HolidayLights setup-step cause [inferred, no run log in this worktree]
Repro clouded-timed-lights never re-clouds the lit lot (its note says "natural re-cloud passes"; step 15 `recloud-in` has no preceding re-cloud and `recloud: in asked N` also matches N=0), so `holidaylights in` is never printed (HOLLOW). Also `lights-set` needs a loaded (not born) NPC home (`CbIndex<0`), which Bridgeport game 2 may not have (NPC homes far-Sim). Fix = the new ops: set, `gapa2-lights-out`, wait for the out line, `recloud-in`, `lights-read`.

## Static checks 2026-12-19 [verified, read in the decompiled game scripts, no run]
- `TimePortal.TrySpawnTimePortal` is `public static void`, no parameters: the op's reflection call matches. It spawns only when `CanRunIntroSpawn` holds (EP11, not travel world, no tutorial, and intro start +2 h passed or weather stone/mascot intro done); otherwise it re-arms an alarm and spawns nothing (op prints spawned=0; the repro step is soft and the natural TimePortalExists wait remains).
- `CommercialLotSubType` has kSmallPark, kBigPark, kCityHall, kEP5_DogPark: the "Park"/"City" substring test is right.
- `ImprovedProtestSituation.Create` -> `SetupAlarms` -> `StartProtestCallback` (alarm at start - 30 min) pushes `StartImprovedProtest` on the NPC organizer with `CancelAllInteractions` + `AddNext`; its `Run` is the hooked method (CatchupTimed.cs:38). Reaches the hook through EA's alarm.
- clouded-timed-lights confirmed HOLLOW (recloud-in came after lights-read, N=0 matched) and rewritten in place.

## Done in this lane
Repros: clouded-timed-lights (fixed), clouded-gapa2-protest-bp, clouded-gapa2-statue-ol. Queue tools/harness/queues/clouding-gap-a2-1219.json (3 jobs). Build row ts3fixes.package.clouding-gaps-a2-1219 (staged in game-copy). Not run in game; clouding gates run one at a time later.
Merge conflicts to expect: docs/data/builds.json (append-only tail), tools/harness/repros.json (tail insert + the rewritten clouded-timed-lights block, which A1/C may also touch), CloudedBorn.cs (one dispatcher line).

## Hollow review (2026-12-19, branch duet/clouding-gaps-hollow-a2-1219)
- Every gapa2 mustMatch expected `^cloudedborn: gapa2: ...`, but GapsA2Check returns `gapa2: ...` (only its DiagLine adds `cloudedborn: `): lights-set and protest failed at their first op, the statue portal steps soft-failed. Repro mustMatch / regexCases now read `^gapa2: ...`; queue logRequire lines (log form) unchanged.
- Notes said HOLLOW, steps had no `hollow` key: added on lights-set (no NPC home), lights-out (refused), recloud-in (asked 0), protest create, protest poll. recorded=0 is a FAIL step of its own right after lights-set.
- The fixed 60 s wait for the lights re-cloud is now a log_match wait on that lot's `recloud out` line (hollow). The out / in lines and the protest `paged=1` line are tied to the lot the op used (log_match back references).
- Statue: the portal waits had sameMaxS 900 < maxS 1500, and repro.ts's same-value stop drops the `hollow` text, so a missing portal read FAIL at 15 min: replaced by a sim-clock progress guard. The trip-2 arrival pass must serve (log_match served>=1, hollow) before the build step, which writes its own pass line. logRequire `replay lot=` also matched `replay ... threw`: now `type=N built=1 n=N`, plus a `cloudedtimestatue: .*threw` forbid.
- Protest poll: fixed sleeps then one read; now an until poll (progress = sim clock). 6163delta=0 with the lot still born cannot tell "EA never ran StartImprovedProtest" from "the hook missed Run" [guess]: a poll field for "Run reached" (C#) would split them.
