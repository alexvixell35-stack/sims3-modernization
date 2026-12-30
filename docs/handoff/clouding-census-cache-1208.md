# Handoff: clouding test audit part C (census, identity diff, cost-lane caches), 2026-12-08

Branch `test/clouding-census-cache-1208`, worktree `.claude/worktrees/census-cache-1208`. Base: `feature/native-destroy-record-1208`
(4378ec696) + merges of `perf/s2-scans-1208` (n1 inside), `perf/s3-pagein-dedupe-r2-1208`, `perf/s1a-venues-spawngate-1208`,
then cherry-picks of efa8e4891 (spawngate-differs live-made rule) and cbf3b3a01 (S3 r1). The r1 line (75d84c4e0) shares most
commits with r2j as cherry-picks; a plain merge of it conflicts in 10 files, so only its two unique lane commits were picked.

## Done (offline, not run)
- `native/ts3native/clouded-test.h` `TestClCacheRandom`: lot memo vs walk (300 strict rounds) and pair index vs linear (300).
  Production extraction: `ClFindLotIn(wm, id)` in clouded.cpp (ClFindLot calls it with `ClWorld()`).
- `tools/selftest/cloudedcache/native-mutate.ts`: 12 native mutants, each run with and without the random test (manual, MSVC).
- `tools/selftest/cloudedcache/run.ts` + `CacheTest.cs`: S2 services, S1a verdict, S3 r2 RcRefFieldByName, S3 r1 CiWalkTypeOf;
  `--mutate` 15/15.
- `tools/selftest/cloudedindex`: random rounds in IndexTest.cs, 4 more mutants (6/6); run.ts strips CRLF from clouded.cpp.
- `tools/selftest/cloudedidentity/run.ts`: the S3 service-chain check follows S2's verdict form (both lanes rewrote it).

## Part C2 (branch `test/clouding-census-cache-2-1208`, 2026-12-08)
Items 1-4 below are done there: `tools/selftest/recloud/RecloudRandomTest.cs` (§152 live-made, r2k ring model, §114 r1f deferred
page-in, cherry-picked 81ec3d883), 39 new recloud mutants, `clouded-objdiff.ts --mutate`, a random census test. Found docs/51
I-723-1 (settle window follows only the last flushed lot). Item 5 (S1a compile) stays open.

## Open (next agent, part C)
1. Live-made rule (§152): `RcLiveMaker` in CloudedRecloud.cs is game-bound. Extract the decision as pure logic (jig: a live
   participant or a field of a live Sim's running interaction; twinkle: owner is a JunkPile, not empty, effect live, slotted to
   the owner, same instance, one copy) into RecloudCore and give it a random test + mutants (each condition dropped).
2. Re-cloud absorb against the destroy record (ours / game / unexplained, overflow fallback): recloud's 64 mutants include 4 r2k
   ones, all shape or fixed cases. Add a random ring model (random enqueue / window open-close / overrun) against a full
   "every destroy known" reference.
3. `tools/harness/clouded-objdiff.ts --self-check` has no mutants: add a `--mutate` (missing / extra / moved / nativeonly).
4. Census comparison (classcount, roundtrip listed / equal / differs, native list vs script query): cloudedcensus reports
   100/100 + 7/7 + 5/5 + 6/6 mutants killed; no random test yet.
5. Lane S1a does not compile against the game's mscorlib (see PLAN.md 12-08 entry): fix on its branch, then re-run here.
