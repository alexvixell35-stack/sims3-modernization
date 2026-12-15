# docs/1003: rabbit-hole PARTIAL re-cloud (2026-12-11, first game run 2026-12-13: our rule refused every lot with workers inside, see §6)

Branch `feature/clouded-rabbithole-1211`. Rodney 2026-12-11: re-cloud a rabbit-hole lot PARTIALLY: keep the rabbit hole and its door jigs live,
page out the rest; NPCs inside stay inside; a household, selected or unknown-scope Sim inside keeps the lot whole. Switch
`[Clouded] RabbitHoleCloud` (ts3native.ini, default 0; needs `KeepObjects=1` and the ts3fixes switches `kCloudedKeepObjects` + `kCloudedRecloud`).
Handoff with the full agent history: `docs/handoff/clouded-rabbithole-1211.md`.

## 1. Design
- Native `clouded.cpp`: Mark op 14 `ClRhKeepArm` (kept id into the section 56.5 identity set, only for the lot of the open page-out), op 15 switch read-back.
  The page row gets CL_KEEPS; its page-in runs keep gate 2 (kept record = twin, EA's tail destroys it, the rest loads around it). OutBegin clears the arm,
  OutWrite consumes it, a kept id on the mark's cloud list is twinned on page-in, a full identity table refuses before the twin-all rule. CL_IC_VERSION 13.
- Managed `CloudedRabbitHoleLive.cs`: `RkBegin` (keep set by type over the native vector via `CloudedCore.KeepPlan`; inside Sims from the rabbit hole and proxy
  `ActorsUsingMe`), `RkTrim`, `RkStays`, `RkSims`, `RkArm`, `RkExit`, hidden-NPC scan (`RkScanBegin`). `CloudedRhCloudCore.Decide` = off / keep / cloud.
- Inside = listed on the proxy AND within 0.5 m (XZ) of `PositionToHideSimInRabbitHole` [verified, RabbitHole.cs enter/exit animation]: EA lists a Sim before
  the walk-in and until after the walk-out, so "listed" alone can be visible on the door.
- NPCs inside stay inside: no cancel, no far step. A cancel would only end `DoLoop` and still pay the hours [verified, WorkInRabbitHole decompile]; no cancel
  = EA pays the shift once at its end.
- A walk-out on a SEEN lot pages in (RkExit, before `AfterExitingRabbitHole` sends the NPC home); on an unseen lot the next 1 s scan pages in as today.
  A keeps row skips UdLive, so no worker is de-simmed at shift end (choice [inferred]).
- Normal play entries [verified, source]: ScStep (after a game save) and Cb2FeedStep; both name the lot, RcOut decides. Harness picks use `RcPickOk`.
- World load clears rows and the native identity; managed state is cleared at load and quit (`RkWorldReset`), so no partial row outlives a load.
- Household commute: no new trigger. `CldSimRefs` pins the lot of every queued interaction target; a queued work trip pages the lot in before departure;
  route-through `HpMust` is the second net [verified in source, not run].

## 2. Counters (registry `fixes-9236`, `fixes-9246`)
[9236] keep sets armed, [9237] kept whole (household / selected / unknown-scope inside), [9238] kept whole (unknown scope / map tag / no keep set),
[9239] NPCs left inside, [9240] objects kept live, [9241] native keep arm failed, [9242] page-ins before a walk-out, [9243] errors,
[9246] partial lots paged in again (any cause), [9247] of those, for a Sim on the lot or on its way. Churn = [9247] against [9236] per sim day.

## 3. Static review (diff against this design)
- Household / selected / unknown-scope: `RkBegin` refuses (lot stays whole, [9237]/[9238]); the scan leaves out only NPCs proven hidden; unknown scope counts as household.
- Only the identity set of the lot being paged out is armed; arming starts the lot's identity over (stale ids no longer twin paged objects).
- A kept jig that dies while the lot is out: ClKeptOn counts live ids only; the page-in runs, EA's tail destroys the dead jig's record; census says `differs` (expected, [kRcInDiffer]).
- Jigs are remade with new ids at world load (hbdock lane owns CbKeptNote); a partial row never outlives a load, so id-based arming is not affected.
- OFF = byte-identical to before: `Decide` returns the old refusal when the switch is 0.

## 4. Pre-mortem [inferred]
- Sims inside may sit in the native lot vector: RcObjectsRefusal "a Sim" then refuses (lot stays, safe).
- FpoEnd (frozen page-out) compares census and dropped sets: kept objects may FAIL it (stepped mode only).
- Churn: a worker's walk-out pages the lot in, so a lot may flap per shift: measure [9247] / [9236].
- Merge: CloudedBorn.cs (CbScan wrap; hbdock owns CbKeptNote), `kCounterSlots` 10000 (same value as liveness-g), tools/registry.ts MAINT_FIXES comes with world-liveness-g.

## 5. Tests
- `node tools/selftest/rhcloud/run.ts`: shape rows, rules, 11 mutants (CloudedRhCloudCore.cs) killed. `native-mutate.ts`: 11 native mutants of the keep arm killed. clouded-test.h asserts.
- Queue `tools/harness/queues/clouded-rabbithole-1211.json` (SV, `sv-rh-on` / `sv-rh-off`, gateBranch set, NOT armed; hold file `probe-out/queue/backlog/34-rabbithole.sh.hold`).
  ON arm sets `Clouded.KeepObjects=1` and `Clouded.RabbitHoleCloud=1`; read-back regexes for the born line (`KeepObjects=1 RabbitHoleCloud=1`) and for `kCloudedRecloud` and `kCloudedKeepObjects` (settings on), each with regexCases.
- Repro `recloud-rabbithole-sv`; ops `recloud-rhsnap/rhdiff/rhwork/rhplayer/rhnpc/rhstay/rhstatus`.

## 6. First game run 2026-12-13: workers inside refused their own lot
- Job `sv-rh-on` of `clouded-rabbithole-1211-rerun1-1212` (0.36.348-int1212c): in 900 s `recloud-rhnpc` answered 60 times: 56 refused, 4 "none inside". The last refused lot was rule 8 (a Sim is on the lot) 53 times and rule 9 (near a household Sim) 3 times, over 5 lots. Workers were there: the sampling counted 24 inside on Tuesday 10:00.
- Cause [verified in the source, not yet in the game]: `RkBegin` arms the keep set and `RkSims` takes the NPCs inside out of the Sim list. `RkSimsOn` then looked for the hidden NPCs in that shorter list, found none, and its fallback ("EA's count stands") said a Sim is on the lot. `RcOut` reads the same facts, so normal play was refused too.
- Fix: `CloudedRhCloudCore.SimsOn(listed, kept, other)` counts the kept NPCs. Household, selected, unknown-scope and visible Sims are never in the keep set and still refuse.
- Still correct refusals: a Sim at the door, a Sim elsewhere on the lot, a household Sim near or inside, a map tag.
- The OFF arm could never pass that step: with the switch off no Sim counts as hidden. It now has its own repro, `recloud-rabbithole-sv-off`, without the worker step.
- Passed in that job: household Sims inside keep the lot (2 inside, refused), job diff 0 differs (twice), 18 rabbit holes unchanged. Not reached: page-out, stay inside, page-in, churn.

## 7. Two faults that kept `RabbitHoleCloud=1` from being right (2026-12-13, `bugfix/clouded-deeds-1213`; fixed, compiled for both editions, not run in the game)
- **Household deeds never matched a rabbit hole.** EA's `PropertyData.RabbitHole.LotId` is the constant 0 (IL read in Steam 1.67 and EA 1.69), so `p.LotId == lot.LotId` was false for a rabbit hole the household is a partner in. With the switch on such a lot could page out; before, the rule "rabbit-hole lots stay in" hid the fault. `HouseholdDeeds.cs` now places each property: EA's lot id, else the lot of the live object, else the record of a clouded rabbit hole. A property that cannot be placed counts for every lot (nothing re-clouds) and logs `household deed: object 0x.. not found, every lot counts as the household's` once. Another world's property counts for no lot here. Callers: the census facts, the born home gate, the second mark, the keep re-cloud, the carry, the save-load check and `FarObj.cs`.
- **The in-play trigger refused every lot with workers inside.** Four reads in `CloudedRecloudTrigger.cs` counted a hidden NPC worker as a Sim on the lot: the ready rule (`GetSimsCount`), the Sim references (in the pre-check and in the sliced walk), the facts and `RtNpcHold`. All use the scan of section 1 now. Once the job holds its keep set, only the NPCs of that set are passed over (`CloudedRhCloudCore.StaysInside`).
- Still held by the trigger: a lot with a household, selected or unknown-scope Sim inside, a Sim at the door, an NPC that went in after the keep set was taken, a Sim elsewhere on the lot or heading there.
- Why a partnered lot must stay in: `RabbitHole.Dispose` calls `RealEstateManager.OnRabbitHoleDispose`, which sells that property (IL). The page-out keeps the rabbit hole live, so this does not happen today; the exemption does not depend on it.
- Proof offline: `cloudeddeeds` (rules, shape, 7 of 7 mutants), `rhcloud` (30 of 30), `recloudtrigger` (138 of 138). Proof in the game: queues `clouded-rabbithole-1211-rerun2-1213` (Steam) and `-ea`, job `sv-rh-auto` (no forced re-cloud). Both wait for the build that contains this branch. `RabbitHoleCloud=1` ships only after they pass.
