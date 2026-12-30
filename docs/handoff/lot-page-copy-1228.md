# Handoff: lot-page-copy-1228 (step 6b, second source for a damaged clouded lot page)

WIP. Branch `feature/lot-page-copy-1228`, worktree `C:\ts3wt\lot-page-copy-1228` (game-copy is a junction). Base fcc0bc3a8 merged.
Design, pre-mortem, static review: docs/1061 section 9.

## Done
- Copy, fallback, renewal of the damaged page, orphan-copy prune, cap log with counts.
- Harness: page_files and repro.ts taken from test/damaged-page-repro-1228 (18b832a16), plus op `healed` (self-test ok);
  repro `clouded-damaged-page-copy-sv`; queues `tools/harness/queues/lot-page-copy-1228-{steam167,ea169}.json`.
- PLAN.md, fix-ledger, index line.

## After the review FAIL of 680f3e162 (fixes in the tree)
- Copy used only with the page's own header, byte for byte; unreadable page header refuses it (lot marked bad by the -4 path).
  Good page with a different copy: copy rewritten. Retries read/post once per (lot, generation). A failed open while a copy
  job runs returns -8, not -6. Failed writes delete their .tmp; older .tmp swept at prune. PageCopy state log line.
- Item 1 (renewal and 1 GB cap log): both already in the code.

## Step 6b (head 838e7e3cc)
Done: stamp = the page header CRC in the paged manifest row (9th column, `ClLot.seal`; born.<ticks>.txt, never the save).
87843d820: copy loads with header unreadable or page gone only if it matches the seal; native --clouded PASS.
838e7e3cc: repro clouded-damaged-page-hdr-copy-sv + a job in both queues; page-files.ts --self-test ok.

## Now (2026-12-28 ~11:50 PHT, after 9146d38ab)
- Mutants: all caught (the 14 left, `seal-mismatch-free` added to out-pc/mut.py). `--clouded` PASS on the head.
- Builds registered (from b80c1ea59): asi.lotpagecopy1228 42b3d67cb50e (full native selftest ok), -ea169 8caaf0a96c1d (EA selftest
  not run); damaged-page repro inis now carry PageCopy=1.
- FvcRoad fix d7e43c7a6 already in the pinned 1227 packages (reverse apply clean, mods/ equals 90815ba2d). No package build.
- Both queues dry-run OK (8 ok, 0 warn, 0 fail per job). test-audit --at write: no lines. --at gate: rc 2, one V
  (save-matrix: diff touches the save path via the merged base, no queue has a saveMatrix job), one P (flake candidates).

## Left
Clear the save-matrix V (saveMatrix job or show it is base-only), then run queues, selftest-all, push, gate, merge with 6a
(docs/1061 9.3). `out-pc/` and `native/m-*` are scratch: never commit.

## Second rule review minors (2026-12-28, 44c0a138f)
All 5 fixed. Builds asi.lotpagecopy1228b aae5ec2c7614 (full native selftest ok), -ea169 6d67f24d1c23 (EA selftest not
run); both queues repinned and dry-run OK (8 ok per job). Mutants: fix 1 (clouded-test.h:581) and fix 2 (:579) fail without the fix; fix 4 (:482) too. Not pushed.
