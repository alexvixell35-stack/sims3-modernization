# Handoff: savematrix-slot-1219 (triage of save-matrix-recloud-slot-rerun1-1219)

Base: dev bugfix/gap2-faraway-1219 @c61fd8150. Run data: C:\ts3wt\clouding-gap2-rerun-1219\probe-out\queue\save-matrix-recloud-slot-rerun1-1219-2026-12-19-*
(build 89e78070b, ver 0.36.370-rc1219n). Agent stopped at the context cap; no code changed yet.

## Save damage: none seen
- sv-travel-in-recloud-slot: `save_lot same=yes objects=82 of 82 more=0` (Repro-SaveLotTest vs ref); travel save-report
  `kind=travel save carried=0 pagedin=0 sims=64>64 r=0`. No save errors in the three jobs read.

## 1. bp-savematrix-recloud-slot: harness bug, fixed already on the base
- `15:41:17 FAIL: hollow repro: recloud-first: re-cloud not begun: recloud: REFUSED busy with recloud:0xF5900033BA9E8C60`
- Holder = the game's own release re-cloud of Marina Field (WeatherStone lot), ts3native.log 1703
  `recloud begun recloud:0xF5900033BA9E8C60`, retried after `recloud frozen user-cancel ... sim=Aria Trill scope=npc` (1740-1746).
- save-matrix.ts `recloudFirst` (line 80) calls `recloudFree` (recloud-free.ts); cd370dddf ("recloud_free waits out a busy
  re-cloud slot") is NOT in 89e78070b but IS in the base. So the rerun on the base harness waits for the slot (maxS 120).
- Open: whether 120 s suffices while the Marina Field re-cloud keeps retrying; consider maxS 180 like destroy-gate.

## 2. sv-travel-in-recloud-slot: hollow repro (the quithold did not hold the drop)
- Want `recloud: sliced lot=0x6C11001CBF267060 .* flushed-by=travel`, 0 lines.
- ts3native.log 3423-3433: `recloud: slicing lot=0x6C11001CBF267060 objects=89` then `recloud: sliced ... ticks=3 total-ms=132.6 ...
  budget-ms=5` (no flushed-by): the drop ended on its own before the travel. Frozen path: `recloud: frozen own-note ... slices=1`
  (3428), `frozen done ... step=drop` (3437).
- Yet the repro's poll read `recloud: quitstate lot=0x6C11001CBF267060 at=40 hold=1` at 16:04:43. Hold gate is
  CloudedRecloud.cs:2786 `if (sRcQuitHold && s.Next >= 1) return;` in RcSliceStep. Suspect: a frozen (FPO) drop or another
  path ends the slice without RcSliceStep (check FpoDropGate / FpoFDrive / RcSliceFlush callers for one that ignores
  sRcQuitHold), or the quitstate value was read off a stale sRcSlice. Not proven: next agent reads CloudedRecloud.cs near
  1882-1960 and 2760-2800 and the FPO drop code.
- Classification pending the above: hollow repro if the harness can force it; our bug if a non-quit path bypasses the hold.

## 3. sv-save-epvenue-pending-slot: hollow repro (not analysed past the step error)
- `16:09:22 step page_files {"op":"mark","world":"SunsetValley","lot":"0x7D6F001A00D62480"}: ERROR page_files: 0 game folders
  under SunsetValley hold a new page of 7d6f001a00d62480 (want 1)`: the ep-venue re-cloud of Central Park never wrote a page,
  so the `cloudedborn: ep-venue recloud lot=0x7D6F001A00D62480 ...` events never fired. Next: grep its ts3native.log
  (...-sv-save-epvenue-pending-slot-1606-ts3native.log) for `0x7D6F001A00D62480` and `REFUSED busy` (same slot contention?).

## Still to do (brief from the orchestrator)
Fix on this branch, rerun queue tools/harness/queues/save-matrix-recloud-slot-rerun2-1219.json (3 failed jobs) on package
gap2-rerun2-1219-ea169 unless mod code changes (then a new EA 1.69 build, builds.json row naming this lane), fix-ledger rows,
docs/405 pre-mortem + static review, regexCases, dry run exit 0; no selftest-all here (handoff: selftest-all --base 75a37317a,
gate, chain --after gap2-faraway-1219, autoshare, PR #3 verdict); push to dev bugfix/savematrix-slot-1219.

## Agent 2 findings (2026-12-20, static only, no code changed; stopped at the context cap)
### sv-travel-in-recloud-slot: harness bug (wrong regex), NOT our bug; the hold works
- Agent 1 read the wrong drop: native log 3423-3433 (`sliced ... ticks=3 total-ms=132.6`, no flushed-by) is the born-second-pass
  re-cloud of the same lot BEFORE the ref save (save #1 starts at log line 5935). The repro's own drop is after line 6306.
- Repro's drop (log ~6357-6417): `recloud: slicing lot=0x6C11001CBF267060 objects=89`, held (quitstate at=40 hold=1, 16:04:43),
  then `travel-hold: hold travel left=1`, `desimsave: ... kind=travel hold`, then
  `recloud: sliced lot=0x6C11001CBF267060 ticks=3 total-ms=5363.6 ... flushed-by=save`, `frozen cancel ... step=drop why=save`.
- Cause of the label: the travel hold runs the save barrier with travel=false, kind "travel hold" (CloudedSaveBarrier.cs SbRunOnce /
  SbPass line 264 `RcSliceFlushAny(travel ? "travel" : "save")`). The drop is flushed BEFORE EA's travel write (`save-barrier:
  passes=1 ... kind=travel save` comes later). Behaviour right; save_lot same=yes objects=82 of 82.
- Fix (harness only, no build): queue logRequire `recloud: sliced lot=0x6C11001CBF267060 .* flushed-by=(travel|save)$` plus require
  `desimsave: held .* kind=travel hold` 1; regexCases: real match = the flushed-by=save line above, non-match = the ticks=3
  total-ms=132.6 line without flushed-by. Optional later (needs a build): label "travel" when kind == kHold.
- Unproven: 8x `recloud save page-in lot=0x6C11001CBF267060 objects=0 ms=.. rc-fail` during the travel save (not forbidden; file was whole).

### sv-save-epvenue-pending-slot: hollow repro by design (repro bug)
- page_files mark (tools/harness/page-files.ts ~85-95) needs a page of the NAMED lot newer than the run start. The repro marks with the
  venue lot 0x7D6F001A00D62480 whose re-cloud by construction has not written its page yet (`recloud: running ... (waits: paused)`,
  native 2503 `recloud refused ... route cancel in flight 1 (retry)`). No refusal of the job itself, no slot contention.
- Fix: let `mark` take no lot (or any lot) = the single game folder under the world holding any page.*.pkg newer than `since`
  (other lots are re-clouded in the first minutes); repro step drops `lot`. Self-check case for no-lot mark. If no folder: hollow.

### bp-savematrix-recloud-slot: not checked yet (save-matrix.ts --recloud-first maxS; raise 120 -> 180).
### Not done: rerun2 queue, fix-ledger, docs/405, PLAN line, push.

## Agent 3 (2026-12-20): rc-fail answered, fixes done, NOT RUN
- rc-fail = safe, no save damage (docs/405 §17, verified in source + log): RcSaveFinish (CloudedRecloud.cs 2653) prints `rc-fail` when no born
  check exists because CbPageIn deferred the page-in (`pagein-after-flush ... deferred cause=both handles=40`); each pass the lot stays out and is
  saved as its page (`recloud save paged ... page=82 beside=0 saved=82`); then real page-in `objects 82 (vanilla 82)`, `census=equal 82/82`,
  all inside the travel-hold barrier (log 6423-6474), before EA's travel write (6518+). Lot not household (`hh=0`, inferred).
- Done: queue regex `flushed-by=(travel|save)\b` + `desimsave: held [1-9]\d* .* kind=travel hold ` with regexCases; page-files.ts lotless mark
  (+ self-test), repro clouded-epvenue-save-pending-sv drops `lot`; save-matrix.ts --recloud-first maxS 180; queue
  tools/harness/queues/save-matrix-recloud-slot-rerun2-1219.json (3 jobs, smallest first, ts3fixes gap2-rerun2-1219-ea169, gateBranch this
  branch, dry run exit 0); fix-ledger 3 rows; PLAN line; builds.json note names the lane. page-files, save-matrix, reach-check self-checks ok.
- Next (not done here): `node tools/selftest-all.ts --base 75a37317a`, gate, chain `--after gap2-faraway-1219`, autoshare, PR #3 verdict.
- Optional later (build): log `deferred` instead of `rc-fail` for a deferred save page-in; label `travel` for the travel-hold flush.
