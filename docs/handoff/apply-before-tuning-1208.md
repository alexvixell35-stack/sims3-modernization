# Handoff: tunings read before the tuning loader (2026-12-08)

Branch `bugfix/apply-before-tuning-1208` on `bugfix/rhhh-r1f-1208` (3fb40c3ba). Offline only, nothing run. Details: docs/124 §17.9 (2026-12-08 table).

## Switches found (all fixed on this branch)
`Fixes.Apply` runs in Instantiator's static constructor, before the tuning loader, so every `[Tunable]` holds its C# default there.

| Tuning (default) | Read in | Effect before the fix | Since |
|---|---|---|---|
| `kCloudedRabbitHoleHousehold` (off) | `ApplyCloudedRabbitHoleHousehold` | reader guards never installed | fixed in 3fb40c3ba |
| `kCloudedStableIds` (off) | `ApplyCloudedIdentity` via `ApplyCloudedBorn` | urn / `SimDescription.Find` / genealogy purge hooks never installed | ba5db2812, 2026-12-05 |
| `kCloudedMapTags` (off) | `ApplyCloudedRabbitHoleLive` | save hook + 25 map tag hooks never installed | d1dbd533c, 2026-12-05 |
| `kCloudedRhAway` (off) | `ApplyCloudedRabbitHoleLive` | 4 away sites and `FindClosestCareerLocation` hook never installed | 143aa7ad6, 2026-12-05 |
| `kCloudedVenueRouteHook` (off) | `ApplyCloudedVenues` | `PlanToLot(Ex)` / `GetFarthestLot` hooks never installed | fc441ad19, 2026-12-07 |
| `kCloudedRhqLength` (off) | `ApplyCloudedRhQuery` | 3 Length-only sites never registered | fc441ad19, 2026-12-07 |
| `kHitchCauseHooks` (off, test builds) | `ApplyOverwatchNotice(false)` | Overwatch `ResetTask.OnPerform` always got `OwResetHook`, never the timing hook | 8b3f8e5da, 2026-11-06 |
| `kSwapInvokeDiag` (off, diag kit) | `ApplySwapInvokeDiag` | the tuning alone never patched (the diag kit's ask did) | 1f02b9bd8, 2026-11-21 |

Each one now installs in `Fixes.ApplyTuned` and logs `tuned: <tuning> on: ... patched|MISSING` (queue.ts `tunedFails` fails a job on MISSING). Hook order kept: each was the last swap of its methods in Apply, so it stays outermost; `ApplyActDelay` stays last. Allowed, not moved: CleanDefer / SeatClash / MopClaim / FamilyBath read their switches only for a "switched on at start" log line (that line shows the C# default).

## Affected past results (the features above were absent in these runs)
Queues on the base branch with the switches on: kCloudedStableIds 130, kCloudedMapTags 124, kCloudedRhAway 104, kCloudedVenueRouteHook / kCloudedRhqLength 6 (`clouded-l1-1207*`, never run). Results in docs/data/results:
2026-12-05 clouded-ids-1205, clouded-maptag-1205 (both FAIL: likely this bug [inferred]); 2026-12-06 clouded-bp-treedrop-ab-1207 (+rerun1), clouded-fxjig-rerun-1207, clouded-fxjig-rerun1-1207, clouded-ol-rerun1-1207; 2026-12-07 clouded-bp-treededupe-1207, clouded-bp-treedrop-ab-rerun2-1207, clouded-bp-treewatch-1207 (+rerun1), clouded-pagein-cost-1207, clouded-spawngate-repro-1207 (+rerun2, rerun3). Their PASSes say nothing about ids / map tags / away. No result for kHitchCauseHooks or kSwapInvokeDiag.

## Checker state
`tools/apply-tuning-gate.ts` (selftest-all picks up `--self-check`): walks static methods reached by direct calls from `Instantiator..cctor` (delegate / lambda bodies left out), fails on any tunable read or tuning-default switch read (`ShortcutOn` / `SwDefault`). Repo: 690 methods, 1165 tunables, 0 findings, 4 allowed. Fixture tests plus a check that the old CloudedBorn.cs fails. queue.ts self-test has the new tuned line shapes; selftest shape checks (maptag, rhquery, cloudedcensus) updated to the ApplyTuned form. ts3fixes compiles.

## Next steps
1. Done: selftest-all 475 PASS, 0 FAIL (rerun finished after the commit; native selftest not run, no native change).
2. Register the build (`node tools/builds.ts add build/ts3fixes.package --name fixes.apply-tuning-1208 --commit <c>`), then `propagate add --scope clouded` and the non-clouded scopes (HitchCause, SwapInvokeDiag).
3. Merger: repin and rerun the `clouded-*-1207r1f` set on this build; the 12-05..12-07 clouded results above are hollow for ids / map tags / away.
4. Optional: queue.ts check that a tuning listed in `settings on:` with a `TunedLog` in source logs at least one `tuned:` line.
