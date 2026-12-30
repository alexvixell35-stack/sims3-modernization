# Hollow results: variant package collapsed by repin (1208m/n/o) 2026-12-09

Cause: `tools/harness/repin.ts` mapped a ts3fixes variant package to the plain set package (fixed in
bugfix/arrive-hhdest-1209 eeb9abdc1: closest-tuning variant). The rhquery OFF arms never had an OFF package after
the clouded-cost-1208 copy (778a92d28): the original pin `clouded-rhquery-off-1205` became the plain set package.
queue.ts now refuses a job whose logForbid'den switch is on in the pinned tuning (preflight).

Times UTC (PHT in brackets). These verdicts carry no data about the arm they name: the switch the job forbids was ON.

| Job | Queue | Ran | Pinned package | Switch on that the job forbids | Verdict then | Now pinned |
|---|---|---|---|---|---|---|
| bp-clouded-arrive | clouded-arrive-1208-cost1208 | 2026-12-09 00:57 (08:57), build 736211c29 | ts3fixes.package.clouded-cost-1208n | kCloudedVenues, kCloudedVenueRouteHook | FAIL (`hhdest lever=True`) | clouded-cost-1208o-arrive (clouded-arrive-rerun2-1209) |
| sv-clouded-rhquery-off | clouded-r1f-batch2-rerun1-1208 | 2026-12-08 20:08 (04:08), build 35ec6dabc | ts3fixes.package.clouded-cost-1208l | kCloudedRabbitHoleDeferredQuery | FAIL | clouded-cost-1208o-rhqoff |
| bp-clouded-rhquery-off | clouded-r1f-batch2-rerun1-1208 | 2026-12-08 20:24 (04:24), build 35ec6dabc | ts3fixes.package.clouded-cost-1208l | kCloudedRabbitHoleDeferredQuery | FAIL | clouded-cost-1208o-rhqoff |

Not hollow: bp-clouded-arrive 2026-12-08 13:26 (21:26) ran on clouded-cost-1208i-arrive (lever off), a real FAIL.
The rhquery OFF arms in the 2026-12-09 01:23 batch2 run did not start (queue ended after bp-clouded-rhhh-steps).

Audit of every queue pinned to clouded-cost-1208o (logRequire'd switch off or logForbid'den switch on in the pinned
tuning, plus every job whose queue history had a non-set package): only the four rhquery OFF jobs (batch2 and
clouded-rhquery-1205-cost1208) were wrong; the branch packages the 1208o repin mapped to the set main
(careers-park-all, bornurn, treedrop-missing, hhplan, 1208i-aid, l3-ids, lever1c-rest, spawner-s9) have no switch on
that 1208o main lacks.

New variant: ts3fixes.package.clouded-cost-1208o-rhqoff (sha256 36cfb4327dd3...), 2d0a3ed8d sources, tuning key by key
equal to clouded-cost-1208o except kCloudedRabbitHoleDeferredQuery=False.

Reruns: chain clouded-rerun-1209c runs clouded-arrive-rerun2-1209 and
clouded-rhquery-1205-cost1208?--only=sv-clouded-rhquery-off,bp-clouded-rhquery-off.
