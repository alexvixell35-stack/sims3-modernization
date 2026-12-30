# Handoff: merge/clouded-cost-1208 (2026-12-08, stopped at the usage cap)

Worktree `.claude/worktrees/merge-clouded-cost-1208`, branch `merge/clouded-cost-1208`. Not merged into master (chains running).
Chain script `probe-out/queue/chain-clouded-cost-1208.sh` (main checkout, not committed: probe-out is ignored), written, NOT started.

## Joined (in merge order)
census-objdiff-identity (base 75d84c4e0), spawngate-differs, S3 r1, S4 + saveload-born-cloud, r2 preload ring (r2j), N2 lot journal
(+ N0 destroy record), S2 scans (+ N1), S1a, S3 r2, tpgate-r1f (S1b), test/clouding-gates-1208 (dfa605681), static-diff-coverage,
rivervue-play, bugfix/bp-recloud-start-1208, bugfix/proxy-r1f-1208, bugfix/master-selftest-1208, bugfix/venue-wbd-extra-1208,
bugfix/repro-picked-1208 (6b0503c86 = same tree as 8ac8af6ed), feature/clouded-arrive-1208, test/clouding-census-cache-2-1208
(includes census-cache-1208), bugfix/rhhh-r1f-1208, perf/s2-scans-1208 @57f0f1cff (lot memo exact), perf/s1a-venues-spawngate-1208
@baff819b1, feature/clouding-test-audit-1208, bugfix/flush-settle-perlot-1208 @4729dc0e3 (its S1a cherry-pick merged clean, same change).

## Not joined
- bugfix/apply-before-tuning-1208: still at its base (3fb40c3ba), no fix commit yet. Join it when it lands (rebases on rhhh-r1f).
- bugfix/recloud-cancel-stall-1208: will not exist (coordinator: already fixed by 493d0ac00, c3ac0a9d6 and N0, all joined).
- feature/ea-laptop-kit-1208: not part of this join; it keeps docs/392.

## Join decisions and conflicts resolved
- Native: CL_IC_VERSION 9 with every IC (save-load Defer*/Bound/Census, PageInSlice, ImposterGate, DestroyRec, LotJournal, N1);
  save-load deferral ported into the split ClLayerPre/Post (deferred rows never sliced); stubs for the save-load ICs; deferred rows bump g_clGen.
  Version 0.36.318-cc1208 (317 was the first native build of the set; 318 adds s2d memo exact + ClFindLotIn extraction).
- clouded-test.h: our save-load test + S2's exact-memo random test (coordinator: S2's versions win); native-mutate.ts = S2's.
- CloudedBorn.cs: AfterFlush (RecloudCore.AfterFlush, census-cache-2), CslDrop/CxReset/CaReset all kept, sCbWorldStarted (§146), CbCheck has Held + Parked.
- CloudedVenues.cs: VnDest / VnDestOf share a new `VnDestPass(lot, actor, why, pre, inst)` (MP-2 household rule + SpiOwnsDest before the hhdest line);
  H1/H2 pass the actor through VnDestOf.
- CloudedArrive.cs: `CaState` = TgState's terms (SpiLoading, re-cloud clear job); kActivate goes through CbFirst (SpiActivate "sync").
  cloudedarrive selftest adapted (VnDestPass) + mutant "Loading lot not guarded": 13/13 mutants caught.
- CloudedSpawnGate.cs: S1a tip's version (sSgCostUs). CloudedRecloud.cs: census-cache-2's RcLiveMaker (RecloudCore.FxLineParts / TwinkleMade / JigMaker).
- CloudedCensus.cs: S2's CldServiceRefers (same result as S3-r1).
- Docs: ledger static-diff section renumbered 723 -> **724** (723 = flush settle, 722 = memo, 721 = mod placement); refs in docs/index.md and docs/370 §150/§151 fixed.
  docs/392-clouding-test-audit.md renamed to **docs/393** (392 = EA laptop kit, PR #3 links it); heading, index line, PLAN, tools/mutate-clouding*.ts and
  selftest-all.ts comments fixed. The EA kit's index line lives on its own branch.
- selftest-all timeouts: propagate 240, recloud 900, cloudedcensus 300, deadrefs 360.
- Ledger reservations for 721-724 are not in docs/data/registry-reservations.json.

## Build state (all registered in the worktree's docs/data/builds.json, `builds.ts check` OK at 4671e8e4d)
- ts3native.asi.clouded-cost-1208 = 0.36.318-cc1208 (sha 778ee5898831); native selftest: `selftest ok`, memo random 216000 checks 0 mismatches,
  saveload PASS (run while a game job was running; passed anyway).
- ts3native.ini.clouded-cost-1208 (repo ini + [Clouded] DestroyRecord=1, LotJournal=1); ts3agent.package.clouded-cost-1208 (agent unchanged since).
- ts3fixes.package.clouded-cost-1208 + -desimfar / -s2 / -sliced / -pc / -tpq / -arrive (tunings = r1f / r1f-desimfar / 1208s2 / r2k-sliced / r2k-pc /
  tpgate-repro-q / clouded-arrive-1208, key by key; built by the scratch helper that calls build-fixes.ts --on ... --tag).

## Selftests / dry-runs: NOT complete on the final tree
- selftest-all: never ran to the end on the final tree (stopped each time a new branch came in). Owed: 0 FAIL, clouding-gates 53 mutants,
  the new compile gate (proves the clouded-test.h brace; native build already compiles selftest.cpp fine).
- Dry-runs on the final tree: principle smoke OK, bornurn OK, **clouded-arrive-1208-cost1208: 3 FAIL** on the `clouded-arrive: hhdest why=...` requires:
  the line is now built as `"why=" + (why ?? pre + inst.GetType().Name)` in VnDestPass, which the static format check cannot join. Fix: build the
  why string in VnDestPass with a plain concatenation per branch (or split the CaLog call), rebuild ts3fixes variants, re-dry-run.
  Earlier dry-runs (before the last merges) were all rc 0 after the escaped-version fix.

## Queues (all `-cost1208` copies in the worktree, version read-back `^ts3native 0.36.318-cc1208 ` + regexCases)
principle smoke `clouded-cost-principle-1208`; arrive smoke; r1f suite left (rhhh-steps, bornurn, lever1c, maptag-b, rhquery, holdersr2, hhplan,
createdetect, l1, l3, modplaced, desimfar, world-census-store, integ rerun1, spawngate rerun6 with `recloud live-made` require); saveload;
sliced-pagein, p2gc, preload-ring; tpgate rerun2; n2 smoke; static-sample; rivervue rerun2; bp treededupe rerun1 (+ `prestart-held` require);
proxy rerun1; rhhh rerun1; rhhh-1205 (copy only, same jobs as rhhh rerun1, not chained).

## Next steps
1. Fix the arrive hhdest log format (above), rebuild the ts3fixes variants (replace their builds.json rows), dry-run every `-cost1208` queue.
2. Run `node tools/selftest-all.ts` to the end (0 FAIL; 53 clouding-gates mutants; compile gate).
3. Join bugfix/apply-before-tuning-1208 when it has a commit; then rebuild variants again.
4. `node tools/agent-merge.cjs finish <branch>` was not run for any branch (chain worktrees in use); bp-recloud-start's worktree has a game-copy junction: unlink first.
5. Push to dev (done with this handoff) and `node tools/harness/propagate.ts add merge/clouded-cost-1208 --kind game --scope clouded` (not done).
6. Chain: start only on Rodney's go; it waits for r1f, saveload-1208, r2j, static-sample-1208, r2k. ~90 jobs, ~15 h of game time plus reruns.
   Recommendation for Rodney: r2j and r2k are superseded by this set (it contains r2j + N0); drop them if he agrees.

## Update (2026-12-08, later): set complete, chain ready, NOT started
- Joined since: bugfix/apply-before-tuning-1208 (01ca43291), test/household-exempt-1208 (656008eb1), bugfix/r1f-batch2-1208 (778a92d28).
- Fixed on the join: S4 `CslArm` read kCloudedSaveLoad before the tuning loader (now `ApplyCloudedSaveLoadTuned` in ApplyTuned,
  `tuned:` line); arrive lines are single `string.Format` strings; arrive smoke rule anchors split so preflight checks them;
  stale shape pins of 12 selftests + householdexempt sites.json; householdexempt registered in selftest-all; version read-backs
  of desimfar / modplaced / tpgate copies repinned.
- Checks on the final tree: selftest-all 494 PASS 0 FAIL (compile gate ok; cloudinggates 53/53, householdexempt 42/42, recloud 103/103);
  native selftest ok (no native change since 0.36.318); every -cost1208 queue, the principle smoke and clouded-r1f-batch2-rerun1-1208
  dry-run preflight ok; `builds.ts check` ok for all 10 pins.
- ts3fixes variants rebuilt at a28109cfd (tunings key by key unchanged); rows replaced in builds.json.
- New queues: hollow reruns `clouded-{ids-1205,bp-treedrop-ab-rerun2-1207,fxjig-rerun1-1207,ol-rerun1-1207,bp-treewatch-rerun1-1207}-cost1208`
  (clouded arms only). The batch2 rerun queue (21 jobs, already on the set) replaces the r1f suite queues in the chain.
- `agent-merge finish` done for the 1208 lane branches (census-objdiff-identity kept: chain r1f).
