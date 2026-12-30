# Handoff: clouded-hbsail-live-1211 (3, stopped at the context cap)

State: step 1 (data loss) is built, tested and registered; nothing live was run. Builds: ts3native.asi / ts3fixes.package / ts3fixes.package ...-on
(`clouded-hbsail-live-1211`). hbsail self-test: 25 of 25 core mutants killed plus glue needles; native: 10 of 10 killed, unmutated control green.
- [verified, code] -27 / -28: free codes; managed treats them as "lot untouched" like -21 (only -20 / -99 mean damaged).
- [verified, code] page references to the kept hull: `RcPageSet` took the whole vector, so the hull would have been saved by value in the dock's
  page. Fixed: a sail port passes the dropped ids only, so the hull is a token that resolves to the live object. Not seen live yet.
- swap-stack-audit: the Gangway.Dispose row was missing, added; green. `kCloudedHbSailLive` was missing from build-fixes.ts (tuning False), added.
- Twin hull / gangway hooks now act only with HsLiveOn (they ran with kCloudedHbSail, default ON, also for household boats).
- [verified, code] docked lane: no Dispose can delete a deck lot: the unit page-out zeroes the hull's deck lot id before the destroys, a kept port lot
  never reaches the unit op (RcUnitRefusal, sRcKeepWant), and the plain page-in (gate 0) makes no twin.
- The H0 native line now prints hull-x/z, imposter-x/z and dist ([layout inferred], dist=-1 when one of the two is missing).

Done since (4): steps 3 and 4: repros clouded-hbsail-live-h0 / -save, queue clouded-hbsail-live-1211 (dry-run clean, pins checked),
probe-out/queue/backlog/29-hb-sailing-live.sh.hold (refuses unless the 27 verdict is PASS; old 29 in dropped/), household-boat needles in
tools/selftest/cloudedhouseboats/run.ts, docs/394 §15.7 with pre-mortem, PLAN.
Left: (a) wait for 27 PASS, drop .hold; (b) static review entry in docs/394, full selftest-all and gate-check on the head. Nothing live was run.
The old step list is in git history (eeab1166a).

- 2026-12-12 gate: merged houseboat-live (6f4b2090e) and merge/1208z-1211; rebuilt as `clouded-hbsail-live-1211m` (asi, ts3fixes, -on; registered in builds.json), queue repinned, dry-run green. Backlog script 29 must use SET=clouded-hbsail-live-1211m.
