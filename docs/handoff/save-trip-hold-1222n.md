# Handoff 14: save-trip-hold-1222 (2026-12-24, stopped for the third fold game queues)

## Done
- Counter slots 9630-9638 moved to 9688-9696 (code, saveaudit selftest, docs/registry.md). Reservation entries are on the third fold.
- `saveaudit/run.ts` exit 0 (127 PASS). `build-fixes.ts --on kCloudedUrnTestOps --tag save-trip-hold-1222d` exit 0.
- docs/370 §241 (urn rule), ledger, docs/51, PLAN.md. Queue points at native 1222b and ts3fixes 1222d.

## Left (needs no game running)
- `native/ts3native/build.cmd <out>` (runs the op 18 read-back assert), copy to `game-copy/ts3native.asi.save-trip-hold-1222b`.
- Copy `build/ts3fixes-on-kCloudedUrnTestOps.package` to `game-copy/ts3fixes.package.save-trip-hold-1222d`.
- Register both (tools/builds.ts, lineage save-audit-1222).
- Dry-run `tools/harness/queues/save-trip-hold-1222.json`; `node tools/selftest-all.ts` (changed scope).
- Check in game or in code: `kCloudedKeepUrns` (default ON) replaces the park path, so the trip check may see 0 parked urns.
