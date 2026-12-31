# Handoff: clouded-lot visitor counter (2026-12-27, agent 1 stopped at the context limit)

Branch `docs/clouded-lot-visitors-1227`, base 529e7bb0c7 (checked: head matched, tree clean). Design: docs/12387.
No code written yet. No build, queue, selftest or gate run. No run of mine is alive.

## Task (from the launching brief)
Counter only, no behaviour: how many lots are kept loaded ONLY by visitors (stray, wild animals, service, role Sims);
count per category, average and peak. A lot with several reasons counts only if every holder is in those categories;
household / selected / unknown-scope holders and Sims with a household relationship are reported separately. New switch
default OFF, slots + version via registry tooling, selftest with mutants, docs/12387 + docs/index.md line, queue with
2 game jobs of 30 min (HOLLOW without clouded lots or samples; switch read back), dry-run (read the text: exit 0 even on
FAIL), build + builds.json row, ts3-rule-reviewer, gate. Do not start a game chain. Do not edit RecloudCore.cs or
CloudedPreload.cs. Main checkout's uncommitted registry.md / registry-reservations.json / fix-ledger.jsonl are live.
Commit: `<gitmoji> <summary>`, body, last line `Assisted with AI`, no other trailer.

## Static check (done for the counter; no REA needed)
The counter uses no native address, only managed getters and our own methods, so no ts3-static-re agent is needed.
Read in the local decompile (Sims3GameplaySystems):
- `SimDescription.IsDeer`, `IsRaccoon`, `IsHorse`, `IsUnicorn` (occult), `IsStray` (cat/dog, pet household),
  `IsServicePerson` (Service != null or service NPC household), `AssignedRole`; `WildHorses.IsWildHorse(SimDescription)`.
  Classify in this order: deer, raccoon, unicorn, wild horse, stray, role, service, other (deer/raccoon are roles).
- `Relationship.Get(SimDescription, SimDescription, false)` creates nothing (household tie test, read only).
- docs/12387 section 6 items concern designs A/B (behaviour), not the counter; they stay open.

## Design corrections found in code (write them into docs/12387)
1. Do not count from `RtNpcHold` as section 0.6 says: it calls `RtNcFree` (marks a sent NPC cancel timed out) and can
   collect cancels. The counter needs its own read-only pass.
2. The trigger pre-checks one lot per step and ends the round at the first ready lot, so its round does not visit every
   lot. The pass must be its own.
3. `CldScriptRefs` marks a lot with a Situation / service request as must-load, so a service Sim's lot usually has that
   second reason. Report those separately (`scripted=`), not in the total.
4. The harness sets the re-cloud trigger off unless the job has `"recloudAuto": true`; the queue needs it.

## Planned shape (not written)
- `CloudedVisitorCount.cs` + pure core (class order, lot verdict, sum/peak). Call next to `RtStep()`
  (CloudedBorn.cs:2819). Gate with `RtGate(now,false)`, one pass per real minute, sliced (`RecloudTriggerCore.kSliceUs`);
  clear state in the world reset (`RtReset`). Read-only.
- Candidate lot: loaded (`CbIndex < 0 && !RcIsOut`), not world, not `FarLotExempt`, `RecloudTriggerCore.Far` from
  `RtAnchors()`/camera with `RtOutM()/RtCamM()`, not `RtSeen`, not `PlHeld`.
- Holders per Sim (from `RtScan`, `m.Cancel` false): `s.LotCurrent == lot`, `RcSimUses`, `RtRouteTo`, `RtCrosses`
  (count passing-only lots too, print them as `passing=`); skip `CloudedRhCloudCore.StaysInside(...)` as RtNpcHold does
  (CloudedRecloudTrigger.cs:437-447). `IsPlayerSim` = household; group `x.Hh` or relationship = tied.
- Other reasons: same facts as `RtLotRefusal` (CloudedRecloudTrigger.cs:331-399) with holders taken out of the refs
  (`CldSimRefs(sims, out known, holders)` keeps homes), SimsOn/OpenInteractions/PendingRoutes = no; household walks
  (`RcReacher`, :277-295) for SimRefers; home lots also `Cb2HomeGate` / `CloudedCore.Decide`.
- One DiagLine per sample: `visitor-count: sample=N clouded=C held=H stray= horse= unicorn= deer= raccoon= service=
  role= onlot= passing= hh= tied= other= scripted= avg= peak= us=`. Also the number of clouded lots (HOLLOW test).
- Switch `cloudedvisitorcount`, `[Tunable] kCloudedVisitorCensus = false` (Instantiator.cs next to :1229), case in
  Fixes.cs (next to :2637), XML line in tools/setup/build-fixes.ts (~:488), check the switch list at
  mods/ts3agent/src/plugin/Handlers/PatchHandlers.cs:153. Turn on in the job with `profile.fixesOn` (read back by
  profile-world) or a repro step; queue model: tools/harness/queues/recloud-homes-1224.json (agentPackage, asi, iniBase,
  `releaseDefaults`, `Clouded.Born=1`, `recloudAuto`). Repro waits use `waitS` / `minutes` in tools/harness/repro.ts.
  Saves for Appaloosa Plains / Bridgeport still to be picked.
- Counters: `node tools/registry.ts reserve fixes <n> --by clouded-lot-visitors-1227 --what ...` (kCounterSlots 10000,
  Fixes.cs:2099).

## Machine state at the stop
Game chain `chain-lot-retry-refs-rerun10c-1227.ts` running (main session's). Other lanes were running
`selftest-all.ts --full` and gate-checks for feature/no-refusals-a-1227 and feature/far-events-core-live-1227: check
before running heavy work.

## Agent 2 (2026-12-27): code written, on feature/clouded-lot-visitors-1227
Build (node tools/setup/build-fixes.ts --tag clv1227) exit 1 at this commit; errors, if any, in the next agent's rebuild.
Done: CloudedVisitorCount.cs + CloudedVisitorCountCore.cs (ns Ts3Fixes), switch wiring (Instantiator, Fixes, build-fixes XML,
PatchHandlers), RvStep next to RtStep, RvReset in RtReset, RtRound Census/NoScript + RtWalks extracted so the trigger's own
RtLotRefusal is reused (no second copy of the gates). game-copy junction made in this worktree (remove with cleanup.ts only).
No counter slots: tools/registry.ts refused (maintainer blocks 0-1999, 6000-6999, 9200-9999 full), so log lines only; no version.
Log line: `visitor-count: sample=N clouded=C cand=K <col>=now/avg/peak ... unreadable=E max-us=` (HOLLOW: no line, or clouded=0).
Left: fix compile errors; run tools/selftest/recloudtrigger/run.ts (source-shape regexes touch the edited lines);
tools/selftest/visitorcount/run.ts with mutants (copy recloudtrigger/run.ts shape; add to tools/selftest-all.ts ~:350);
docs/12387 (design corrections above) + docs/index.md; queue (2x30 min, recloudAuto, profile.fixesOn cloudedvisitorcount,
read-back, dry-run, pick saves); builds.json row; ts3-rule-reviewer; gate.

Only compile error left at 096d30c0d8: CloudedVisitorCount.cs(130) CS0103 "WildHorses" not found: add the using for its namespace (grep the local decompile for "class WildHorses"), then rebuild.

## Agent 3 (2026-12-27): compiles, side effects closed, selftests
Done: compile clean (`node tools/setup/build-fixes.ts --tag clv1227`). Switch off = unchanged trigger. The reused RtLotRefusal / RtCrosses had side effects
(warp-link cache sSpLinkSeen / sSpLinkAsked, counter slots, one log line); guarded by `sRvQuiet`. Lot loop is `CloudedVisitorCountCore.Slice`.
Selftests OK: visitorcount (33/33 mutants, new), recloudtrigger (230/230), namedwarphold (30/30), householdexempt (136/136, 4 sites listed),
recloud, lineswitch, switchcache, check-docs-code. selftest-all not run.
Log line: `visitor-count: sample=N clouded=C cand=K deer= raccoon= unicorn= horse= stray= role= service= held= onlot= passing= hh= tied= other= scripted= reason= (each now/avg/peak) unreadable=E max-us=U`.
No sample = no line (HOLLOW: no line, or clouded=0). Other lines: `visitor-count: round threw <type>`, `visitor-count: a household walk hit its cap, no sample`.
Left: docs/12387 design corrections (above); docs/index.md line; queue (2x30 min, recloudAuto, profile.fixesOn cloudedvisitorcount, read-back,
dry-run, pick saves); build + builds.json row; selftest-all; ts3-rule-reviewer; gate; PLAN.md.

## Agent 4 (2026-12-27): queue and repros written, WIP (context cap)
Done: repros `visitor-count-ap` / `-bp` (repros.json), queue tools/harness/queues/archive/clouded-lot-visitors-1227.json (new games, no save
used), queue.ts prints the last `visitor-count:` line as REPORT (harness change). Not dry-run, not selftested.
Left, in order: docs/12387 corrections (above; no slots, log lines only, quiet mode sRvQuiet) + docs/index.md + PLAN.md line;
`node tools/setup/build-fixes.ts --tag clouded-lot-visitors-1227`, copy to game-copy/ts3fixes.package.clouded-lot-visitors-1227
(the queue names that path), builds.json row `fixes.clouded-lot-visitors-1227` (switch OFF); `queue.ts --dry-run` and read the text;
selftest-all; ts3-rule-reviewer (CloudedRecloudTrigger.cs: switch off = unchanged, no path leaves sRvQuiet set); gate.
Asi/ini/agent are the follow-up-fold-1224 set (patches passes the unlisted switch through, no agent build needed).
Start: `cd C:/ts3wt/clouded-lot-visitors-1227 && TS3_PROPAGATE=0 node tools/harness/chain.ts start clv1227 C:/ts3wt/clouded-lot-visitors-1227/tools/harness/queues/archive/clouded-lot-visitors-1227.json`

## Agent 5 (2026-12-27): package, dry run, selftests, review
Done: package `ts3fixes.package.clouded-lot-visitors-1227` (builds.json, kCloudedVisitorCensus OFF, built from 35c3e3fe12); queue dry run clean; selftest-all incremental 184 PASS 0 FAIL at the b638bfe8e2 tree; visitorcount mutants 33/33. Rule review PASS on 405179f4bb with 5 minors: task-walk counters, resort mark counters/log and max-us fixed; ownhas cache/log and slice bound documented (docs/12387).
Left: ts3-rule-reviewer on the final head (the fixes are unreviewed), then gate (after the far-events core gate and the v0.3.7 gate).

## Agent 6 (2026-12-28): review FAIL fixed
Blocker: the counter's refusal check kept `SimsOn = yes` from the lot's holders, so community lots counted as `reason=`.
Fixed in RtLotRefusal for the census path only. Added source shapes (override, quiet guards in CloudedResort/CloudedRecloud)
and `lastVisitorCount` cases in the queue.ts selftest (harness change). The untracked
docs/data/results/2026-12-27-queue-clouded-lot-visitors-1227.md is from the aborted run of the old build: its `held=`
numbers are invalid. Do not commit it as a result.

Results at 50193db6da: build `ts3fixes.package.clouded-lot-visitors-1227b` (from 8662f66b5e), queue dry run clean,
selftest-all 184 PASS 0 FAIL, visitorcount mutants 40/40, rule review PASS. Open minors from that review (not fixed, each
needs a rebuild): `RtCamM`/`RtOutM` may still write `sCldLodSeen`/`sRtDist` and log a distance line in quiet mode
(CloudedCensus.cs:61, CloudedRecloudTrigger.cs:88); `HsKeepPlan` writes `k.Kept` on sail docks (CloudedHbSailLive.cs:44);
a round dropped by `RtGate` retries only after 60 s (CloudedVisitorCount.cs:80), so samples may fall below 15 (HOLLOW) and
lean to quiet periods. Left: gate, then the chain run.

## Agent 7 (2026-12-28): the three review minors fixed, WIP (context cap)
Done: a sample dropped by `RtGate` retries after 5 s and the sample line ends with `dropped=` (half-done rounds) and
`deferred=` (rounds not started). Quiet mode now writes and logs no distance state (RtDistM, sCldLodSeen, sCldNoLod), no
sail keep set (HsKeepPlan). Also found on the quiet path and closed: resort "threw" log line, household-deed log latch,
lazy load of the household record from CldHeld via Cb2HomeGate (now answers household when not loaded). Kept: memo caches
(sHmAsked, type and view caches). Mark-only writes (CbSpecialHold, CtsLift, GnJudge, BuMarkHold, CldHookPin) are not
reachable: sCldLiftWb / sCwtMarkFuture are set only inside the mark pass. Sample count: one a minute over 32 min idle
(about 30, need 15) [inferred, not run]. visitorcount mutants 49/49; package compiles.
Left, in order: package is at game-copy/ts3fixes.package.clouded-lot-visitors-1227b.wip (rebuild from the committed head
with `node tools/setup/build-fixes.ts --tag clouded-lot-visitors-1227c`); builds.json row; point the queue's
fixesPackage (both jobs) at it; queue.ts --dry-run and read the text; mutants of other changed files; fresh
ts3-rule-reviewer; selftest-all on the final head in the background (record: fail, timeout, unlisted, pureViolations 0).
No run of mine is alive.

## Agent 8 (2026-12-28): mechanical finish
Product code (mods/ts3fixes/src) unchanged since cc649b8a2e. Test-only review minors done (5cc36d3158): the quiet reset shape
is anchored on `finally` with a moved-reset mutant (visitorcount 50/50); queue regex cases cover the `dropped=` / `deferred=`
tail. Build `ts3fixes.package.clouded-lot-visitors-1227c` (0742f756..., from 5cc36d3158, switch OFF), queue repinned, dry
run exit 0 (preflight ok, reach 0 errors; pending-ledger lines are old rows of other branches). `--mutate`/`--mutants` of the
20 suites that read changed files: all exit 0. The `.wip` package is from uncommitted source: never register it.
selftest-all runs last on the head; its record is in probe-out/selftest (not copied here). Left: gate, then the chain run.

Reading the `visitor-count:` line:
- `deferred=` counts 5 s retry attempts since world load while the gate was shut, not lost samples.
- The retry when `anchors == null` is counted nowhere.
- With frequent re-cloud jobs a sample may never finish (every half-done round is dropped): check `dropped=` before reading a
  missing or thin line as "no visitors".

## EA 1.69 preparation (2026-12-28, NOT RUN, no gate)
Queue `clouded-lot-visitors-ea-1228-ea169` (clv-ap-ea-1228, clv-bp-ea-1228; checks unchanged), dry run exit 0. Branch
`feature/clouded-lot-visitors-ea-1228`. Build `ts3fixes.package.clouded-lot-visitors-1227c-ea169` from 860a9669f0 against
assemblies-ea169 (refs-resolve-check: 0 unresolved). asi/ini/agent: `follow-up-fold-1224-ea169`; all 102 InternalCall
names of the lane source found in that asi. The lane's one agent line only adds `cloudedvisitorcount` to the listed names;
the pinned agent passes it through as `unlisted`, which the repro reads back, so no lane agent build. The earlier run
clv1227 is invalid.
