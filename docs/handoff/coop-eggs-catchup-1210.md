# Handoff: coop eggs catch-up (2026-12-10)

Branch `feature/coop-eggs-catchup-1210` (dev), worktree `.claude/worktrees/coop-eggs-1210`, base dev `merge/clouded-cost-1208v` @de0c4f511.
Stopped at the context cap (coordinator).

## Done

- docs/403 §1b, ledger §786, registry fixes-6198 (6198-6200), index + PLAN lines.
- Code: `CloudedCore.kProducerItems` / `ProducerCount` / `IsProducer`, `CatchUpAlarm.Producer` (generic producer, first instance coop eggs);
  `CloudedCatchUp.cs` wiring (switch case, producer flag, per-coop cap `prodCalls`, exempt count at the household / unknown exits, log tail);
  `CloudedCatchUpCoop.cs` (counters, `catchupcoop` harness op, coop state). Switch `kCloudedCatchUpCoopEggs` ON (source + tuning).
- Coop source [verified]: Store chicken coop `Sims3.Store.Objects.ChickenCoopClassic`, Store repack "Store Updates 041-051 v1.4"
  (`StoreObjectsChickenCoopClassic.dll`), OBJD 0x319E4F1D:0:0xF5B5A / 0xF5B5E.
- Tests: `tools/selftest/cloudedcensus` 165/165 mutants killed (9 new), wiring ok; refs-resolve-check 0 unresolved.
- Build `ts3fixes.coop-eggs-1210` sha256 014307ce9fb7 (game-copy/ts3fixes.package.coop-eggs-1210, builds.json).
- Repro `clouded-catchup-coopeggs-sv`, queue `clouded-catchup-coopeggs-1210`: dry-run OK (41 ok, 0 warn, 0 fail), NOT RUN, NOT CHAINED.

## Left

- selftest-all result: see the commit message (WIP if any FAIL; FAIL names listed there and below).
- Native selftest not run (no native change).
- Run the queue when catch-up queues are allowed (exact-pagein-first). Pre-mortem risks in docs/403 §1b (re-cloud refusal with a coop on the lot).
- Move the producer into the generic catch-up family when docs/generic-catchup-1210 lands.

## selftest-all FAILs

(filled at commit)

Full selftest-all (1 run, loaded machine): 502 PASS, 1 FAIL, 6 TIMEOUT. FAIL: tools/selftest/householdexempt (2 CloudedCatchUp.cs scope lines gained `CeExempt(lot);`, 2 new CloudedCatchUpCoop.cs sites unlisted): fixed in tools/selftest/householdexempt/sites.json, rerun ok (64/64 mutations killed). TIMEOUTs (load, not code): cloudedidentity, kitbench, propagate, rhhousehold, repro-gif, cloudedcensus; cloudedcensus rerun alone, result below.

## Re-cloud with a coop on the lot [verified, static]
RcObjectsRefusal (CloudedRecloud.cs) does not refuse a coop: ChickenCoopClassic lives in Sims3StoreObjects, which is in kRcGameplay (known assembly, so no generic-class refusal); no pin (only RabbitHole/urnstone); only the transient `g.InUse` check can refuse, as for any object. Eggs are the coop's mHasEggs/mNumEggHarvestsSkipped fields, not new objects, so the page-in census compare is unaffected. No code change needed. Unverified live (needs the queue run).
cloudedcensus rerun alone: ok.
