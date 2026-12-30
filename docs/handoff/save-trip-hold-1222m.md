# Handoff 13: save-trip-hold-1222 (context cap)

## Done (leg 4)
- 2a0c9f84b6: urn holding its record (`BuUrnHolds`) neither blocks nor is destroyed. ts3fixes compiles, refs check clean.
- 8304541361: `saveaudit/run.ts` follows the present order, exit 0, all mutants killed. `clouded-test.h` op 18 read-back added,
  native NOT yet built or run.

## Left
- `native/ts3native/build.cmd <out>` (also runs the new read-back assert). `ts3native.cpp` changed since 14c5d2498b: check its
  version string reads 0.36.373-saveaudit1222b, then register native + `build/ts3fixes.package` (tools/builds.ts),
  lineage save-audit-1222; note the repin.
- Fix ledger and docs rows, design doc urn-rule text, PLAN.md line (first trip-hold entry, top of PLAN.md).
- `node tools/selftest-all.ts` changed scope, no TIMING.

## Open for a decision or a look
- `BuSaveRefuse` still counts a linked-but-parked urn as not attached: a game save is refused once, with notice. Not changed
  (scope of this leg was the trip check and the destroy).
- `f.DeadSimsDescription = null` in `BuDestroyDoomed` is now unreachable with a record (kept; its mutant removed).
- Unchanged by request: record on no urn, urn not loaded, other record.
