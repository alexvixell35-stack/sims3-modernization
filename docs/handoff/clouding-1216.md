# Handoff clouding-1216 (2026-12-16, part 2) - set registered, selftest FAILs fixed, NOT published

Branch `merge/clouding-1216` (worktree `.claude/worktrees/merge-clouding-1216`), pushed to `dev` up to 7ae6ff3d18; this commit on top.
Decisions: probe-out/queue/morning-decisions.md (12-16 block). Comment drafts: scratchpad of the 12-16 session (c1084.md, c3.md),
reproduced in the steps below.

## Done
- Commit messages rewritten without `Claude-Session:` (be80887190, 517fc4a434, 976e07fdf5, 07b7566688).
- 7ae6ff3d18: ON comments of the 19 EA-fix twins, far.cpp header, docs/2020 + index; repros hhtwins-readback,
  hhtoo-twins-readback, hhtoo-twins-readback-off; queue tools/harness/queues/hhtwins-readback-1216.json (dry-run ok);
  set clouding-1216-steam167 registered (lineage clouded-save-steam167, builds.ts check OK x4; agent = 1215 bytes);
  auto repin moved clouding-1215-steam, save-matrix-csfix-1214-steam, saveload-resave-1214-steam; the 3 save-matrix jobs
  of clouding-1215-steam repinned by hand (auto repin skipped them).
- This commit: selftest fixes (proven-fixes.txt: 30 switches now default ON removed; liveness selftest: farsimaway ON;
  repros moved before the sweep-* block); queue clouded-sweep-allworlds-1208x3: jobs egypt- and mf-clouded-sweep-1208x3 added.
- Preview source commit 12fd313084 (branch preview-src/clouding-1216, local only) = 7ae6ff3d18 + ini HouseholdToo=1: STALE,
  rebuild it on this commit (same plumbing: ini blob edit `[Experimental]` HouseholdToo=0 -> 1 + one comment line).

## Next (in order)
1. `node tools/selftest-all.ts --timing --max-hours 3` (no external timeout) to 0 FAIL. The 7ae6ff3d18 run showed 3 FAILs
   (fixed here); rest unknown. Known pre-existing queue dry-run V rows: wait-progress in sweep/travel repros.
2. Rebuild preview-src/clouding-1216, then from THIS worktree (main checkout's publish-public.ts lacks --branch-only):
   `node tools/publish-public.ts sync --branch-only --branch preview/clouding-1216 --ref <sha> --strip-extra tools/public-strip-preview.json --readme-notice <f> --message-file <f>`.
   The dry run reached step 10 (297 stripped) and failed in `selftest-all --ci --only tools/harness/*.ts` of the stripped
   tree: likely the selftest lock held by the concurrent run or the 3 FAILs above; rerun when idle, then `--yes` with
   GH_TOKEN="$PERSONAL_GITHUB_TOKEN". Public main: do NOT push.
3. Comment public #1084 and dev PR #3 "For Redemptor:" (drafts: thanks; branch + tip; ON list; asks bp-far-search-clouded
   then clouded sweep sv tb bp ap ip ol china france egypt ss mf su with job `<w>-clouded-sweep-1208x3` / repro
   `clouded-sweep-<w>`, skip rv; PR #3: R6 19/9/7 per docs/271 §5, big-merge ask + conflicts, aw28/29/32/33/34/keep-rotate/
   save-fix-texts lack gate records, pub main waits, R2/R3 unverified).
4. `node tools/agent-merge.cjs finish merge/clouding-1216` after the push.
