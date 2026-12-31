# Handoff: clouded save safety (gaps/savesafe-1205, 2026-12-05)

State: docs/370 §53 matrix. Fixed and built: S2 (manifests never pruned), S3 (save flush on EA's static save calls), S8
(food-truck destination page-in). S4 writer RE done (§53.1): world-file layer bytes in the save are not exact; options in §53.2.
Builds `native.clouded-savesafe2-1205` + `ts3fixes.clouded-savesafe2-1205` registered; queue `clouded-savesafe2-1205` written and
dry-run clean, NOT ARMED.

Next, in order:
1. **Arm `clouded-savesafe2-1205`** when the clouded chain allows (SV + BP; needs `pageinsave ... arch=1 in=1`; a hollow
   `arch=0` means no born lot with architecture was left at the save step: pick earlier, before npcpick).
2. **Rodney: S4 decision** (§53.2): A (opt-in page-in-all before a save, then re-cloud) or C (documented uninstall procedure only).
   B (verbatim bytes) is rejected as not exact.
3. **Harness mod-off load** (needed for A): job 1 clouded save, job 2 release asi without `[Clouded]` loads it and counts objects
   on the manifest's lots, job 3 clouded again loads job 2's save.
4. Re-cloud lane: extend "never prune" to page files (`ClPrunePages`), §38 R5; S3's flush must also cover re-cloud's pending work.
5. Ledger: §53.1 W1-W4 (V) and W5-W6 (I) go to docs/51 at merge (no reservation made in this lane).

Open [inferred]: in S3's forced path (travel saves), whether `Destroy()` takes the object out of the lot vector before EA's writer
runs (W1: the writer walks the lot vector). The drain path (normal saves) waits for the normal check and is not affected.
