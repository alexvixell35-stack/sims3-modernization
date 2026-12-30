# lot-page-copy-followup-1228 handoff (base 73a0caaef, docs/1061 section 9)

State: points 1-6 done, three source-shape selftests fixed, `selftest.exe --clouded` (1.67) passes. The five review findings are fixed
(1 b8be1fef8, 2 2cd8a8865, 3 16b51308d, 4 61133ec28, 5 ab0dbe699). NOT RUN in game.

## Point 2
- `ClLocked` (sharing / lock violation only). `ClReadAll` keeps the `ReadFile` error. `ClPageFile` answers `CL_COPY_BUSY`
  when the page or header is locked and no copy is used; `CoRunCheck` does not cache such a verdict. Test in `TestClPageFile`.

## Point 3
- `ClPageOrCopy` samples `g_clCopyPending` before reading: while set, a bad page is busy and no `copy = -1` is stored;
  a good page clears `d->copy`. Test in `TestClPageFile`. Point 1 test: each of its 4 parts reverted makes it fail.

## Points 4-6
- 4: `ClPageFile` trusts only a good cached verdict. 5: `ClKeepDamaged` replaces `.damaged9`. 6: `ClOutBeginImpl` -8 while
  `g_clCopyPending`; ini comment. Tests in `TestClPageFile`, each fails with its line removed.
- Not written: a test for copy + Offload verdict cache beyond the stale-verdict case.

## Build
selftest only: cl /O2 /MT /W4 /WX /wd4505 selftest.cpp kernel32.lib /link /BASE:0x20000000, then `selftest.exe --clouded` (about 7 min; `TS3_CL_NO_RANDOM=1` skips the random part, about 1 min).

## Merge points with step 6a (feature/lot-repair-page-1228), not merged
`ClPageFile`, `ClCopyProof`, `ClCopyMake` (clouded-pagecopy.inl), `ClPruneRun` (manifest loop moved to `ClNamedRows`), `ClNextGenIn`.

## review of points 1 to 3 (all fixed, see status below)
Review of 73a0caaef..d3fb4f696: PASS, no blockers. Lines at d3fb4f696, native/ts3native/clouded.cpp unless named.
1. :2271, :2383, :2491: a locked page with a cached "good" verdict is not busy: ClOpen fails, ClOpenFail returns -6, ClBadSet
   marks the lot bad and it never clouds again. Fix: ClOpen failing on a paged row probes the open, -8 on sharing / lock violation.
2. :2265-2270: stamp check fails open: a failed second header read passes another write's page. Fix: `seal` set and header
   unreadable = CL_COPY_BUSY; uncached path compares with the `h` bytes already read, before free(h).
3. :2550-2554, :819: one unreadable manifest turns off the generation reuse guard for every lot. Fix: ClNextGenIn skips only
   the bad manifest; prune keeps fail-all.
4. :2551: every OutBegin parses all born.* manifests on the sim thread (cost not measured). Fix: cache highest named
   generation per lot per world load, update at save.
5. clouded-pagecopy.inl:116 and ClCopyRun log: another write's page logs "the page fails its check"; own message.

## Review findings, status
- 1 fixed b8be1fef8, 2 fixed 2cd8a8865, 3 fixed 16b51308d. Each new test fails with its fix removed.
- 4 fixed 61133ec28. Parse cost per OutBegin, offline, warm cache: about 5 ms (20 manifests of 20 rows), 30 ms (100 of 40),
  250 ms (500 of 100). With an unchanged born.* listing: 0.5 to 3.4 ms.
- 5 fixed ab0dbe699: `ClCopyMake` returns -4 for another write's page, logged "the page is from another save or write".
- Rule review of 95e818a5c..4bd023788, fixed ab0dbe699: any failed page open answers -8 once per page before -6 (a lock gone
  before the probe, or a holder only EA's open rejects; 16 pages remembered, more failing in turns are never marked), and
  manifests the generation guard skips are logged once per listing (no test for the log line).
