# Handoff: clouded load, rerun1 fix and save-load source (2026-12-04, fifth agent)

Branch `bugfix/clouded-born-mark-1204`. Read docs/370 §10 (what was found and built) and §11 (ship list with estimates).

Built and committed: `ClSource` now accepts the world database DBPF subclass `0x01048DA0`. Rerun1 marked 0 lots because all 92
were refused with reason 5. A lot whose source is not a `.world` file is never skipped (refusal 11). That is a save load,
whose script objects bind by save index (docs/51 V-660-5). Native IC `ListRow` and `CloudedBornCheck("roundtrip")` were
added, plus selftest cases in `clouded-test.h` and two mutation proofs (dropping the `.world` guard or the `0x01048DA0`
accept each fails the selftest). Builds `native.clouded-p2d-1204` (asi 43604a93...) and `ts3fixes.clouded-p2d-1204` (f6cd9fd1...).

Queue `tools/harness/queues/clouded-p2-rerun2-1204.json`: correctness only, NOT RUN, dry-run and preflight ok. It goes
ahead of the Atlas queues.

## Next, in order

1. Read the rerun2 result.
   - If marks are still 0, read the `clouded: born open ... src vt 0x...` line.
   - If the vtable is `0x00FFD790` (PackedStream), the world loads through PackedStream. Then `ClOpen` needs that class
     (path at `+0x1C`), or the page-in has to reuse the lot's own stream context.
   - If a page-in returns rc -6, plain `0xFB2600` cannot open the userKey world database. Reuse the source package object
     from the lot context instead of reopening it.
2. Born on ordinary saves (docs/370 §10 seam 1, the deferred bind).
   - Start with run-free RE: the native code that queues the (id, index) pairs and calls `BindLoadedObject`, and whether
     the working-copy `.nhd` stays byte-stable until the next save.
   - Then build the `EndLoadObjects` pre-hook that holds the skipped lots' reader entries, and page every pending lot in
     before each save.
3. Continue with the rest of docs/370 §11.

Rules are unchanged: household untouched, no refusal stopgaps in paging code, no mod data in `.sims3`, `[Clouded] Born`
defaults to 0.
