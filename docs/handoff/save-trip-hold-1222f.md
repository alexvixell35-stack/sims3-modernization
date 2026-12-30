# Handoff 6: save-trip-hold-1222 (travel-fare tests done, registry text; context cap)

Read with save-trip-hold-1222e.md. Offline only, no game run.

## Done
- saveaudit `travel-fare`: CloudedTravelFare, ThCost, ThPay, ThWatch, BoardHook refund paths, 11 mutants, all killed
  (saveaudit green).
- docs/registry.md text for 9630-9638.

## The four changed source-shape checks (commit 5070dba68c)
The source changes came from the parent branch bugfix/save-audit-fixes-1222 (tip dad363edfb), not from trip-hold code.

| Check | Protected before | Accepts now | Why still safe |
|---|---|---|---|
| clearnpc "copy step after the guards, never SgKeepWrite" | the ClearNpc copy write refuses on CslSaveRefuse or SgRefuse, else CnCopy(ea); never SgKeepWrite | the same plus BuSaveRefuse as a third guard | only adds a way to refuse (11 = old file kept); non-short-circuit `\|`, then CnCopy as before. [inferred, for review] BuSaveRefuse (like SgRefuse) may list urns in sSgKeepUrn that only SgKeepWrite would copy for; this path never runs it, so it relies on CnCopy's own copy |
| cloudedalarmcarry "AcCapture before the drop" | AcCapture runs before `new RcSlice()` | AcCapture before `RcStage("destroy")` | the drop record moved up so a later throw can book the lot; RcSlice creation destroys nothing. Order against RcDetach unchanged, still before every Destroy. AcCapture is now inside the try whose catch runs RcDropThrew |
| cloudedsliced "parked check is skipped" | CbRunChecks skips `k.Parked` | skips `k.Parked \|\| k.Replaying` | parked still skipped; Replaying is set only by the save flush around its replay and cleared in `finally` |
| pageincollections `cbchecks-saveflush` | documented that the save flush walks sCbChecks live, so an add during it throws (expect throws) | the flush walks `new List<CbCheck>(sCbChecks)`, expect ok; mutant flipped to "walked live" | stricter: the anchor now requires the copy; the flush also skips entries removed meanwhile (`Contains`) |

## Left
1. PLAN.md line, fix ledger rows (main checkout has uncommitted rows of others: add only in this worktree).
2. Design doc: urn rule, visa days once, fare refund, "static review" and "pre-mortem" (docs/handoff/travel-save-hold-1213.md
   has the hold design; index line in docs/index.md).
3. Build registration `ts3fixes.package.save-trip-hold-1222` (+ asi if gate asks; native change here is test-only,
   clouded-test.h). `builds.ts register <set> --lineage <lineage>`; parent set is lineage save-audit-1222.
4. Full incremental selftest-all, then gate-check. Neither run on this head.
5. In game: `Destroy()` on a paged-in ownerless urn [inferred]; inferred list in save-trip-hold-1222.md.

Review base: dad363edfb for trip-hold work; c12459cb1b to include the unmerged save-audit fixes.
