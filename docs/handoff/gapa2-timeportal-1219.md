# gapa2-timeportal-1219 handoff (2026-12-20)

Job `gapa2-timestatue` (queue clouding-gap-a2-rerun1-1219, EA 1.69) HOLLOW: `no time portal exists (gapa2-portal: before=0 spawned=0)`.
Full analysis, static review and pre-mortem: docs/405 §18. Fix-ledger row 2026-12-20 gapa2-timestatue.

## Done
- Cause (our test op, verified in EA 1.69 IL): `gapa2-portal` called `TimePortal.TrySpawnTimePortal` inline; it Sleeps, threw off a sim task after clearing EA's intro alarm; one out-of-world portal per poll.
- EA 1.69 members verified with ildasm: `private static int32 kPortalIntroStartTime`, `private static void SetupIntroAlarm()`, `private static void ClearIntroAlarm()`. Repro steps need no change.
- Repro `clouded-gapa2-statue-ol` game 1 (steps 5-7): reflect_set kPortalIntroStartTime=0, ClearIntroAlarm, SetupIntroAlarm (commit cb7686e87).
- Game 2 (step 19) still polls the op: `Ga2Portal` (mods/ts3fixes/src/CloudedGapsA2.cs) now does the same by reflection, never calls TrySpawnTimePortal, queues again at most once per sim hour or on a new game. Reply format unchanged.
- Build `ts3fixes.package.gapa2-timeportal-1219-ea169` sha256 c889c9b9f1d6a116593ffa00d0b5cadc81f5a160277c5e6100f4a4bc55fd9298 (EA 1.69 refs, default tunings), in builds.json and game-copy.
- Queue clouding-gap-a2-rerun2-1219 repinned (fixesPackage); dry run exit 0 (41 ok, 0 warn, 0 fail).
- No selftest covers CloudedGapsA2 (none added: test-only op, game run is the check).

## Next (orchestrator)
1. `node tools/selftest-all.ts --base 75a37317a` (not run by this lane).
2. `node tools/harness/cleanup.ts gate`.
3. Chain `clouding-gap-a2-rerun2-1219` with `--after savematrix-slot-1219`, autoshare.
