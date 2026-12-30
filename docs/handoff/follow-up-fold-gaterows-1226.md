# Follow-up fold: batch for the failed gate rows (12-26)

Worktree `.claude/worktrees/merge-follow-up-fold-1224`, branch `merge/follow-up-fold-1224`. Not pushed, not landed.
Gate log of 21a48e0c61: `probe-out/gate-1226.log`. No full selftest, gate or mutant run since; no run of this session is alive
(one finished background `ls/find` only).

## Done
- Item 6: 33b5f10aa7 cherry-picked as 47c9e470f9. Self-check of rewind-smoke was started with `--self-check` and printed nothing; verify the right flag.
- recreatelostsim: one line added to PLAN.md (why off; confirm with Rodney that it is not a clouding switch).

## Diagnosed, not yet fixed
- build+queues row: gate-check `checkBuild` wants an added `docs/data/builds.json` line containing the branch slug `follow-up-fold-1224`.
  Precedent: aad5c5e23f (rename set to slug), 362143e7ec (extra row under slug). Do it last, after all C#/native edits:
  build a set `*.follow-up-fold-1224[-ea169]`, `builds.ts register --lineage followfold` (auto repin), `builds.ts check`.
- Six failing queues: the real failure is `V superseded` (pins followfold1224b, lineage has followfold1226), NOT the pending ledger.
  `P pending-ledger` lines are proposals only; gate detail shows just the last two output lines. The repin above fixes them
  (or `node tools/harness/repin.ts <newset> --queues <names>`).
- `feature/farsim-life-1222` was never merged: not an ancestor of HEAD (dev tip 90eb74d536, 20 unmerged patches), `far_due`/`farlifelog`
  absent from the tree. Its ledger row stays `pending`; do not fill a commit. Several other rows are `pending` too (same, harmless).

## Not started
- Item 3: `pet-recreate-rerun7-1224.json` misses `game-copy/ts3fixes.package.lostsim-petregex-1224a`. Check for a verdict or newer rerun,
  else repin to the fold set and list it as owed. Related: recreatelostsim has not been run in game.
- Item 4: CloudedHouseboatsCore.cs, CloudedLeftoversCore.cs, CloudedRetryRefsCore.cs. Their run.ts already hold mutant tables
  (retryrefs `C`, only with `--mutants`; leftovers `mutants`, on unless `--quick`; houseboats `mutants`, always on). Copy the Core entries
  as `// mutant: [..]` lines at the END of each Core file (run.ts anchors take the first match). Run each with
  `TS3_SELFTEST_FULL=1 node tools/harness/run-mutants.ts <file> --check "<cmd>"` where the check does NOT run the in-file tables
  (leftovers: `run.ts --quick`; houseboats needs a quick flag added), else a missing inner anchor counts as a false kill.
- Item 5: household sites (list in the gate log, lines after `WARN household`, 7 truncated). First read: CloudedRecloudTrigger.cs:756-766
  only counts a snapshot (likely no change needed); FarGroup/FarLease/FarScene/CloudedRecSkip exemptions flagged as creep, check each
  against docs/1024 (exempt only teleports, fakes, save changes). `side` rows: 3d17aebc4c selftest-inputs.json; dbe87c2993 clearnpc and
  saveaudit run.ts; 6a5cab2014, a06e6472f3 UnloadDesimTest.cs; 635b684907 registry.md, CloudedSaveGuard(.cs|Core.cs), clouded-carry.inl,
  clouded-test.h, savewrite.cpp, SaveGuardTest.cs (most likely to matter). 16 queues in `queues/lenovo/` not checked.
- Coordinator item 2: past-due rows of "Clouding switched off, to fix", PLAN.md near line 2830 (second list near 5413). Seen: `[Clouded] Offload`
  due 12-15, `[MonoJit] CloudWarm` due 12-14, lot-without-active-household catch-up due 12-15; 12-22 rows not yet located. Check ini defaults
  and the sweep verdicts; invent no dates.
- Mutant run plan (32 files, 651 mutants): records reuse via `tools/harness/mutation-store.ts` (accepted only while inputs hash and
  mutantCount match; `dev/records/mutation` has no merge base, it is a store branch). Not analysed.

## Second agent, 12-26 (stopped at the context cap; no run alive)

- Mutant lines done (commit "Mutant lines for the houseboats..."): houseboats 53/53, leftovers 36/36, retry refs 7/7 killed, records
  written under probe-out/mutation (blobs fc8153aab2, dd681b7e25, c0574b64c1).
- `pet-recreate-rerun7-1224`: still owed, not superseded. Never run; the 1224a fix (8e804cb512, tip of `bugfix/lostsim-petregex-1223`)
  is an ancestor of HEAD, so repin it to the fold set with the six queues (`repin.ts <set> --queues ...`) and drop "NOT ARMED" from its note.
- Household warnings (22 sites, tools/hh-lint.ts): no code change. CloudedRecloudTrigger.cs:756-766 only counts a snapshot; CloudedRecSkip.cs:253
  keeps a lot with a household Sim out of the record skip (save data path); the Far* sites are far-Sim faked or teleport paths. Read from the
  flagged lines and docs/1024 section heads, not a full per-row proof. No `hh-allow` added (would void those files' mutation records).
- `side` rows: nothing to restore. 635b684907 kept the third fold's newer rule on purpose (its commit body; counters 9581/9582 are in the
  registry). clearnpc, saveaudit, unloaddesim, saveguard run.ts: all rc=0, 0 FAIL at this head. selftest-inputs.json is generated traces.
- Lenovo queues: not changed by this fold (no diff against master); they pin packages that exist only on that machine. Nothing to do here.
- PLAN.md past-due rows: NOT edited. Seen: `offload-cloudwarm-sweep-1213` is in queues/archive/ with no results file in docs/data/results;
  monojit.cpp:3519 reads `[MonoJit] CloudWarm` default 0; CloudedCatchUp.cs:192 still exempts every lot when no household is active. So the
  three 12-14/12-15 rows stay open. Shipped ini values of Offload/CloudWarm and the 12-22 rows are unchecked.
- NOT done: rewind-smoke self-check of 47c9e470f9 (`node tools/harness/rewind-smoke.ts --self-check`, exit code without a pipe, 261 checks
  expected, else revert); build set `*.follow-up-fold-1224`, register `--lineage followfold`, repin six queues plus rerun7, dry-run those;
  the mutant run plan.

## Third agent, 12-26 (no run alive)

- Item 6: rewind-smoke self-check with 47c9e470f9 exited 1 (toy selftest, case files: `FAIL gone != nullptr`). Reverted; then exit 0,
  261 checks. One run each, so the known flake is not ruled out as the cause.
- Built at 55455d714c: ts3fixes (`--tag follow-up-fold-1224`, sha ee38f611876c) and ts3agent (11b8fb2b7043); asi / ini are the followfold1226
  bytes (native changed only in `monothread-test.h` since 2954cffc34), version read-back stays `0.36.376-followfold1224b`.
  Registered `follow-up-fold-1224`, `-ea169`, `ts3fixes.package.follow-up-fold-1224-ea169-arrive`; `builds.ts check` OK for all 9.
- Auto repin moved 19 queues; `pet-recreate-rerun7-1224` repinned with `--include-pinned` (never run, job owed). The six `V superseded`
  queues and rerun7 dry-run exit 0, with `P pending-ledger` warnings (feature/farsim-life-1222, bugfix/chain-audit-lane-builds-1221).
- Not run since: full selftest, gate-check, mutant batch, game.
