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

## 4. Resort guests over cloud-out and page-in (branch bugfix/resort-guests-1230)
Full record: `docs/handoff/resort-guests-1230.md`. Switch `cloudedresortguests` (default ON; off = EA behaviour, the control arm).

What changes, for the VIP rooms and locks of a resort that clouds in play (built and selftested [verified]; effect in game [inferred]):
- Our drop no longer removes a door from its VIP room, and EA's VIP refresh is skipped while the lot is out.
- VIP door ids and a guest's assigned tower follow an object that returns under a new id.
- After a whole page-in the VIP lock is set from the current holder, and doors that did not return are pruned (not for a room of a household, selected or unknown Sim).
- One catch-up `DoUpdate` counts the missed days of inactive owners.
- Not built: the load path still keeps a resort with a check-in loaded (handoff section 7, item E).

### Pre-mortem
- A door whose id changes at page-in can show `same=no` in the test on a correct build: check the `moved` count in the `resortguests:` line first.
- The test needs a free door; its setup throws if there is none.
- After a short page-in EA's refresh stays skipped until a whole page-in; a door that never returns holds it until then or world quit.
- A door whose `SetLockTypeAndOwner` throws keeps its old lock; the other rooms go on, and the log names door and lot.
- Missed days are counted per session: a quit while the lot is out loses them, as before.
- A world saved while the lot is out keeps the door ids [inferred; not tested].

### Static review
Reading of the code [inferred unless marked]; never run in game.
- A door Dispose reaches the hook only for a VIP-locked door on a lot with a manager; a late Dispose is covered. A sale after page-in deletes as in EA [verified, selftest].
- An exception in the refresh check falls through to EA's body and is logged.
- The id move runs before the page-in repair and before the staff records, and drops nothing.
- The page-in repair runs while the ids are still noted as our drop, so a lock change cannot remove a door from its room.
- Both catch and log their own exceptions; the staff step after them still runs.

## Resort staff records on bugfix/resortstaff-retry-1230 (1d7ba868f3..d8a549723d, written 2026-12-31)

Feature: switch `cloudedresortstaff`, design notes in `docs/handoff/resort-staff-1228.md`. This range changes the test harness, the harness ops in `CloudedBorn.cs` / `CloudedResortStaff.cs`, and one log cap in the hook path.

Pre-mortem (what could go wrong with this range):
- The split counter changes what the hook keeps. Guard: `keep` is computed before the counter and returned unchanged.
- `resort-own-free` destroys rabbit holes, a save change. Guard: a harness op; keep it to test worlds and never save over a player's save.
- The status line `kept N` no longer counts harness-hired records; a check reading it for those would report hollow. The resortstaff repros read `held=`.

Static review (2026-12-31, diff of the two `.cs` files and `householdexempt/sites.json` read):
- `RsfDrop`: only the log cap differs (`sRsfHeld` for harness-hired ids, `sRsfKept` for the rest). The loop over `sRsfHires` is empty without harness hires.
- `resort-pass` `held=` now counts harness-hired ids only, so other resorts do not add to it.
- `RsfOwn(free)`: null and zero-post cases are refused before the destroy loop. Rabbit holes stay destroyed even if `RzOwn` then refuses (harness only).
- `sRsfHires` is not cleared by `RsfWorld` (harness only, not changed in this range).
- `sites.json`: pins follow code already in the base; no exemption changed in this range.
- Not reviewed line by line: `repros.json`, the queue files, `builds.json`. No game run claimed here.
