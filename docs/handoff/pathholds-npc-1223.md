# Handoff: pathholds-npc-1223 (2026-12-23)

Branch `bugfix/pathholds-npc-sample-1223`, base 604428be5, worktree C:/ts3wt/pathholds-npc-1223.

## Done: step 1 (core + selftests; recloudtrigger run.ts passes, --mutate not run)
`RecloudTriggerCore.cs`: `SampleFacts`, `Sample`, `SampledHolds`, `Samples`, `RoutePath.Route`; cases in `TriggerTest.cs` SampleCases.
Not wired: no game code calls it. No mutants added for the new lines.
Missing case: "one route sampled once for several lots" (belongs with the cache in step 2).

## Step 2 (game side, CloudedRecloudTrigger.cs)
- RtReadPath: set `Route = r` on the added RoutePath. RtCrosses, after RouteHolds:
  `if (RtSampleOn() && RecloudTriggerCore.Samples(why, x.Hh, x.Anywhere)) why = RtSampled(x, r, box);`
- RtRead, RtCrosses, RtReadPath are cut into RouteLegsTest.cs (route-legs.ts): add stubs there for RtSampleOn / RtSampled.
- RtSampled: cache `Dictionary<object, Sampled>` keyed by r.Route, cleared in RtScan; time added to sRtWalkUs; count
  PatchCounters()[kCtrRtSample + how]. The fallback reason reaches the refusal line through `held=`.
- Owner component: x.S.SimRoutingComponent if its current route is r.Route, else x.V.RoutingComponent.
- Members seen in the EA 1.69 DLL metadata: `RoutingComponent.mRouteActions` is a private List (GetField NonPublic;
  unreadable = fail); `FollowRouteAction.RouteToBeFollowed` public (compare by reference); `Route.PlanResult.Succeeded()`,
  `Route.IsLoop()`, `GetNumPaths`, `GetPathStartPoint/EndPoint` (void, out: Invalid or zero = unreadable),
  `GetRouteLength`, `GetDistanceRemaining`, `bool GetDestPoint(out Vector3)`,
  `Vector3 GetPointAtDistanceOnRoute(float, ref Vector3, ref int)`.
  Spiral stair: no direct flag found; test `s.Posture.Container is StaircaseSpiral` and the current interaction's target
  (both unproven).
- Switch `cloudedrecloudroutesample`, default ON: Instantiator.cs ~937 `kCloudedRecloudRouteSample = true`, Fixes.cs ~2567,
  build-fixes.ts TUNING_XML ~461, fix-repro-check.ts ~133 entry, PatchHandlers.cs ~153 names list; needs RtCrossOn().
- Counters: one `node tools/registry.ts reserve fixes 3 --by pathholds-npc-1223 --what "route sample released/held/fell back"`;
  const kCtrRtSample in RecloudCore.cs ~40.

## Step 3
docs/416 (new section, pre-mortem, static review), fix-ledger row for this fix and the missing row for the route-dest lane,
PLAN.md line. EA compile: TS3_REF_DIR=<main checkout>/game-copy/assemblies-ea169, TS3_BUILD_DIR inside the worktree build/.
No build registration, no queue yet.
