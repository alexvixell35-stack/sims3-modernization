# Handoff: npcstallend, household 12 h (2026-12-19)

Branch `bugfix/npcstallend-household-12h-1219` from `fold/rc1219c-1219`. Rule and log format: docs/1024 §3. Claim posted on PR #3.

Done: `NpcStallEnd.cs`, `NpcStallEndCore.cs`, selftest `npcstallend` (ok), docs/649, docs/1024, registry, PLAN.

Open, in this order:
1. Decompile `InteractionInstance` (`UpdateLoop`, `LowerPriority`, `TryPushAsContinuation`) and work from home: does a continuation of
   an ordered activity keep `Autonomous` false or the priority? If neither, carry "ordered" from the last head in `NseTrack`.
2. `node tools/selftest-all.ts`, 0 FAIL.
3. Build ts3fixes (`node tools/setup/build-fixes.ts --tag npcstall12h-1219`) for both editions, register both in builds.json.
4. EA correctness queue pinned to the rc1219b EA set plus the new package. Jobs: household autonomous painting past 3 sim-h, no
   cut; ordered activity past 3 sim-h (better past 12, so counter 4101 and the `kept (ordered)` line show), no cut; forced
   household stall ends after 12; NPC stall ends after 3. No existing npcstallend stall repro was found; the closest entry is
   the npcloopexit one in `repros.json`. Then audit, preflight, dry run.
5. Changelog entry for the next release, final commit, PR #3 result comment asking the next fold to take it after the EA pass.
