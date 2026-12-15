# 415. Cloud venues and resorts (2026-12-11, branch feature/cloud-venues-resort-1211; built, queues NOT RUN)

Ledger: docs/51 §810. Build set: asi/ini/agent `clouded-cost-1208y` + `ts3fixes.package.cloud-venues-1211` (builds.json, `builds.ts check` OK). Queue: `tools/harness/queues/clouded-venues-resort-1211.json` (3 jobs, `independentJobs`, dry-run reach 0 errors), generator `docs/handoff/cloud-venues-resort-1211-gen.cjs`.

## 1. SV "untagged venue" 28 lots: already lifted in game
- The matrix row "OPEN / 28" is an offline limit: world record v32 has no venue sub type, so `clouded-world-scan.ts` could not decide them. In game B3 (`CloudedVenueType.cs`, kCloudedVenues) stores the counted type and lever 1 lifts rule 14 [verified, live logs 12-09: 26 of 28 marked, the 10 `kCommercialUndefined` lots `venue-type mark ... equal=yes`, page-in `stored=11 counted=11 equal=yes`, mismatches 0].
- Left: 0x0908001C9C3DC200 (urnstone + rabbit hole pins), 0x7D6F001A00D62480 Central Park (EP venue, new game only).
- Offline tools: with venues on, a community lot with no sub type reads lifted ("live-only"), and the matrix row text says so (`tools/clouded-world-scan.ts`, `tools/clouded-holders-matrix.ts`). Regression job `sv-venuetype` (repro `clouded-venuetype-sv`): `venuetype` check mark no 0, page-in no 0.
- 21 "unknown venue flag" lots are EP sub types not in PURCHASABLE / NOT_PURCHASABLE (HiddenTomb, BaseCamp, Dojo, ...): already born with all levers.

## 2. IP resorts (3 lots, kEP10_Resort), switch `kCloudedResorts` (default ON, needs kCloudedVenues)
Decompiled ResortManager [verified]: the hourly check reads objects only for a resort the active household owns or with a controllable Sim on the lot; thought bubble and degradation return on `!IsControllable`; NPC feeding skips lots without buffets. Only `DailyUpdate -> DoUpdate` harms a born resort (max occupancy 0 closes it for owners, rating updated on 0 objects).
1. Mark (`CloudedResort.cs RzResortFact`, rule 14 Resort fact): no (born) only for a quiet resort: known active household that does not own it, 0 check-ins. Any check-in, owned by the active household, no active household known, unreadable state: kept loaded.
2. `ResortManager.DoUpdate` hook (`RzHook`, `RzSkip`): skipped only while the lot is out and the household neither owns it nor is unknown; counted per lot.
3. Page-in (`RzCatchUp` from the venue replay): DoUpdate runs once (EA body) for the skipped days; log `catch-up ... missed=N closed= rating-before= rating= same=`.
Household exemption: owner household, no active household, check-ins and unknown scope all run EA's body unchanged. No Sim is changed.

## 3. Tests
- Selftest (`tools/selftest/cloudedcensus/run.ts`): skip predicate, mark fact, catch-up order (Remove before Invoke), 11 mutants killed.
- Queue jobs: `ip-resort-daily` (resort-ip: mark yes, DailyUpdate while out skipped, unhold, fill, catch-up once, closed=False), `ip-resort-owned` (`resort-own` op: test world buys the first resort; fact keep, skip False, DailyUpdate skipped 0), `sv-venuetype`. BP 10 min not needed (world runs). Chain: `probe-out/queue/backlog/26-cloud-venues.sh`.
- Gap: "advance a day" is EA's own `DailyUpdate` called by the harness (`resort-daily`), not a sleep over midnight; the owned case is the predicate in a test world (a save with a household-owned resort does not exist).
