# Re-cloud of NPC houseboats and docks (B5), 2026-12-24

Branch `feature/recloud-boats-1224` from `merge/follow-up-fold-1224` @4213112333. NOT RUN in game.

## Built
- In-play trigger: a port lot with a docked hull is pre-checked as a unit (houseboat lot, then port lot) and
  queued as `recloud-unit:<port>`. Switch: the existing `cloudedrecloudunits` (`kCloudedRecloudUnits`, ON).
- Refusals: unit gate (household / selected / unknown scope, moving, departure due, in use), houseboat lot near
  or in view, the lot rules on both members (a Sim on or heading to either; never de-sims). Save running: the job waits.
- An NPC houseboat home does not need `kCloudedRecloudHomes` (household gate and resident exemption stay).
- Half a unit: the trigger pages the houseboat lot back in at once (no retry held across steps); a throw or a
  failed unit word pages back too.

## Static review and pre-mortem
- Save made while out is NOT verified: hull destroyed, houseboat lot unparented natively,
  `Lot.mSavedData.mHouseboatParent` kept (docs/370 sec. 78.2). Sail path keeps the hull live.
- Second review fix (2026-12-24): once the houseboat lot is paged back, the port answer loses " in flight", so no retry.
- Queue now has a third job, `recloud-boats-auto` (default ini, in-play trigger; HOLLOW if it takes no unit).
- The unit op drops both lots unsliced (one step each): possible hitch.
- Hull and dock of a port: a vacant-port page-out stays the plain op (docs/370 sec. 217.7).
- A lot could be taken by the plain path before its hull is found: the job's `RcUnitRefusal` still refuses it.

## Checks
- `ts3fixes.package` compiles, sha256 a6bf6704dd53da18bf224d53ca7898f19b062417e2cede8041bfef5e3a5e3c2c.
- cloudedhouseboats selftest ok, mutants 54/54. recloudtrigger rules ok.
- recloudtrigger `--mutate`: anchor `route wait: a crossing Sim passes at 2 s` is missing already at the base
  (not from this branch).

## Left
- Register the build in docs/data/builds.json; queue (page out, save, reload, page in; same object counts,
  position, mooring; fail if no unit went out), not armed, dry-run. Base on the save/reload steps of repro
  `clouded-hbsail-live-save` and `recloud-unit` in tools/harness/repros.json.
- docs/index.md line, PLAN.md row, selftest-all, gate-check.

## Second agent (2026-12-24), stopped at the context limit
- recloudtrigger `--mutate` (199 killed, 1 survived): no mutant survived. The "1" is the missing anchor
  `route wait: a crossing Sim passes at 2 s`, which the runner counts as a survivor. Same at the base.
- Save risk, traced in code (NOT RUN). `kCloudedSaveComplete` (default on): a save pages every out lot in first
  (`ScPageInAll`, CloudedSaveAll.cs:59; unit port first, `HbPageUnit`), `RcHullRebind` re-parents, and a lot still
  out refuses the save. With it off, a save kept the unit out while `sRcHbUnparented` / `sRcHullPort` are memory only:
  after a reload nothing re-parents. Fixed in ddf1ec1346: `RcUnitsOn()` needs `ScOn()`.
- One part back, the other not: port in and houseboat lot out, the hull re-parents the lot shell; houseboat lot in
  and port out, the parent note waits for the port; the save is refused in both (travel saves are not refused for
  any clouded lot [inferred], not checked here).
- After a game save only one unit member lands in the re-cloud queue and `recloud:<id>` refuses a unit member, so
  the unit stays in until the in-play trigger takes it again (safe).
- Package built from ddf1ec1346 sources: build/ts3fixes.package sha256
  2a3e393b942ca0359778256a2575aa72e4e18f095859e9a2465db6a80cd37fbe (set TS3_REF_DIR to the main checkout's
  game-copy/assemblies; this worktree has no game-copy). cloudedhouseboats mutants 54/54.

## Left (next agent)
- Queue: start from `tools/harness/queues/archive/recloud-hb-unit-1205.json` (jobs, regexCases, logRequire), repros
  `recloud-hb-unit` / `recloud-hb-unit-npc` (they already do out, in, out, save, reload, status with count and pose;
  HOLLOW through `until.hollow`). Add a mooring check (`Ts3Fixes.Fixes.HbSailCheck` `pairs`,
  `^hbsail: pairs hulls=10 ok=10 bad=0$`) before, after page-in, after save and after reload. New builds / agent
  package, `"gateBranch": "feature/recloud-boats-1224"`, not armed. Longest hitch: find how the jobs record it
  ([HitchAttr] in the ini, verdict.ts) and require the line. These ops do not exercise the in-play trigger itself.
- Register the build, docs/index.md, PLAN.md, ledger, gate-check, selftest-all (not run).

## Third agent (2026-12-24)
- Queue written and dry-run green, not armed: `tools/harness/queues/recloud-boats-1224.json` (repros
  `recloud-boats-vacant` / `recloud-boats-npc`). Sets Clouded.RecloudKeep=0 so the hull goes out; the default
  live-hull path for NPC boats (docs/394 §15) is not covered by it. In-play trigger not exercised. Longest hitch:
  no automatic field; read the largest `hitch:` line and the recloud `ms=` in the job log.
- Mutant anchor corrected; recloudtrigger `--mutate` 200 killed, 0 survived.
- Travel and town-move saves, traced in code (NOT RUN): both go through SbRun -> SbPass
  (CloudedSaveBarrier.cs:359-374) -> ScPageInAll, so the unit pages in first, port first (CloudedBorn.cs:1700).
  Carry: travel saves never carry (CloudedCarryCore.cs:26); it only takes save-load deferred lots, not re-clouded
  ones (CloudedSaveLoad.cs:537-542).
- Open risk [inferred, docs/51 I-370-78-boats1224]: unlike a normal save, a travel or town-move save is written even if a
  lot fails to page in. The travel hold (CloudedTravelHold.cs:89-116, kCloudedTravelHold ON) pages in before the trip and
  stops it on failure. If a page-in fails at the real travel save, or the hold is off, the contents of that lot are
  missing from that save (for a port: NPC boat and port lot contents). This applies to every re-clouded lot, not only
  units. Mooring itself is kept by the saved parent link [inferred, code comment]. Not fixed.
- selftest-all: see gate-check.
- Gate: NOT DONE. gate-check was stopped with no output (other gate-check and selftest-all runs were active, agent at
  its context cap). Left: selftest-all, gate-check `--base merge/follow-up-fold-1224`, fix-ledger row if it asks.

## Fourth agent (2026-12-24)
- Build `ts3fixes.package.recloud-boats-1224b` (307467f55f, sha256 f5741fbc3bf4...), queue repinned, dry-run 3 jobs 0 FAIL.
- cloudedhouseboats mutants 55/55. selftest-all and gate-check: results in probe-out/selftest (run last).
- selftest-all on ac8af8b312: 534 PASS, 3 FAIL (farlease, farview, interaction-sweep-report --self-check), 94 TIMING deferred.
  All three fail from base 4213112333; fix in progress on bugfix/followup-fold-selftests-1224.
  interaction-sweep-report also needs this branch's 3 recloud-boats-* entries in tools/harness/repros.json moved above the sweep-* block.
- gate-check: stopped before finishing (coordinator), no result.

## Next steps
1. Merge the base fix (bugfix/followup-fold-selftests-1224).
2. Move the 3 recloud-boats-* entries in repros.json above the sweep-* block.
3. Rerun failed selftests: node tools/selftest-all.ts --failed
4. gate-check --branch feature/recloud-boats-1224 --base merge/follow-up-fold-1224

Fold 12-24: merged bugfix/followup-fold-selftests-1224 (fc738f4284), repros.json union checked; farlease, farview, unloaddesim, sweep self-check, pr-preflight self-check pass; dry run of recloud-boats-1224 exit 0. No selftest-all, gate, game, build or push.

## Fifth agent (2026-12-24), rule review fixes. NOT RUN in game
- b3d92abacf: unit op half-back only for an unfinished unit (was: also on success, paging the unit straight back in), port
  id taken before the page-out; undone unit answers without "(retry)" (600 s cooldown); boats-auto requires an NPC
  household unit still out 120 s later (read-only `CloudedHouseboatCheck units-out`). New caller test
  `tools/selftest/cloudedhouseboats/UnitRunTest.cs` (real RcUnitRun text against stubs, mutants 8/8).
- Build `ts3fixes.package.recloud-boats-1224c` (b3d92abacf, sha256 8691376fd996...), queue repinned by hand (auto-repin
  did not touch it), dry run exit 0 (2 WARN per job: forbid regexes not checked, search budget).
- PASS: cloudedhouseboats (mutants), rhcloud, recloud, recloudtrigger --mutate (200/0), cloudedcensus, cloudedhousehold,
  keepkinds, csldeferredcatchup, bornensure, cloudedalarmcarry, tokenprune, namedwarphold.
- FAIL householdexempt, not from this branch: `CloudedIdentityUrn.cs` `bool player = alive && ...` changed in 71301c3568
  without its sites.json row. This branch's three new sites are listed. Needs a review and a row before the gate.
- No selftest-all, gate, game or push.
- For the fold: a review found I-370-78-boats1224 (docs/51) covered by `save-pagein-first-1224` while the travel hold is
  on. Check it there before closing the ledger row (not verified on this branch).
