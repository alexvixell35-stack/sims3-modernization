# recskip-reconcile2-1220 handoff (WIP, stopped at the context cap)

Branch `bugfix/recskip-reconcile2-1220`, worktree `C:\ts3wt\recskip-reconcile2-1220`, base `test/ea-recskip-reconcile-1220` @3ca7d93e7.
Claim posted on PR #3 (issuecomment-7881481209). Source triage: `docs/handoff/recskip-rec-triage-1220.md` on `bugfix/recskip-rec-triage-1220`.

## Done
- Merged `bugfix/recskip-census3-1220` @5e39aae92 (contains census2 ee43e7aec and lotlimit-takeout 1a0828d4e; none were ancestors).
  PLAN.md by tools/agent-merge.cjs; builds.json by tools/merge-driver.ts after normalizing one reconcile row that was out of
  the saveDb format (2432 rows). Native files (clouded.cpp, clouded-recskip-ops.inl) and CloudedRecSkip.cs auto-merged: NOT compiled yet.

## Done 12-20 (second agent, WIP commit at the context cap)
- Step 1: census3 steps 13-20 of clouded-recskip-sv copied into pickold and fixed (now 26 steps); playdel steps 15-17 got the
  census2 mustMatches, step 19 status outstanding 0.
- Step 2: RsPick answer ends ` ids=0x..,0x..,0x..` (CloudedRecSkip.cs, NOT compiled); pick step (9) keeps `{{picked}}` and
  mustMatches the ids; lot-check.ts `only` / `except` args (every 0x+16 hex in the text; both sides filtered, totals recomputed),
  5 self-test cases (drift on an unpicked lot dropped, picked 41->34 still fails, deleted lot alone, picked minus deleted,
  only without ids = error); `lot-check.ts --self-test` ok. Final save_lot of pickold/fixed: `only:"{{picked}}"`.
- Step 3: playdelete step mustMatch `^recskip: playdelete lot=0x.. obj=0x.. class \S+# recskip-reconcile2-1220 handoff (WIP, stopped at the context cap)

Branch `bugfix/recskip-reconcile2-1220`, worktree `C:\ts3wt\recskip-reconcile2-1220`, base `test/ea-recskip-reconcile-1220` @3ca7d93e7.
Claim posted on PR #3 (issuecomment-7881481209). Source triage: `docs/handoff/recskip-rec-triage-1220.md` on `bugfix/recskip-rec-triage-1220`.

## Done
- Merged `bugfix/recskip-census3-1220` @5e39aae92 (contains census2 ee43e7aec and lotlimit-takeout 1a0828d4e; none were ancestors).
  PLAN.md by tools/agent-merge.cjs; builds.json by tools/merge-driver.ts after normalizing one reconcile row that was out of
  the saveDb format (2432 rows). Native files (clouded.cpp, clouded-recskip-ops.inl) and CloudedRecSkip.cs auto-merged: NOT compiled yet.

, keep `{{deleted}}` (whole line; its obj id
  is no lot key, harmless). save_lot split: (a) only picked, except deleted, mustMatch same=yes; (b) only deleted, expectError
  same=NO (expectError is a plain substring and not filled; with only= the deleted lot is the only lot that can be fewer, so no fill needed).
  Old run: playdelete hit 0x7D6F0014C9E07310 and the save had it 11->10 (exact n-1).
- 41->34 verdict (from aw-recskip-reconcile-1220 logs): drift-consistent, NOT proven loss. cloudedborn marks the lot
  objects=26 random=15/4/16 in the three game-1 loads (pickold/fixed/playdel) and cloudedcensus 41/30/42 = 26 stable + random.
  Game 2 of pickold: records 18/18 after page-in (2 orphans were record children, paged back), so 34 = 18 records + 16 non-record
  = 8 stable non-record + 8 random, inside the 4..16 random range seen with nothing skipped. Not provable as drift either: no
  game-2 random count is logged. The picked-only compare WILL flag this lot again when game 1 rolls more random spawns
  (fixed run game 1 had only 4): expect a flaky pickold; to settle, log per-lot random count in game 2 or compare stable classes.

## Still open (next agent)
- Queue: copy clouding-recskip-reconcile-1220-ea.json to clouding-recskip-reconcile2-rerun1-1220-ea.json, jobs pickold/fixed/playdel
  only; logForbid: drop `clouded: create-fail lot=` and take fix3's three regexes (live=1 anywhere, live=0 on picked lots, page-in rc=-)
  BUT fix3's live=0 regex hardcodes 0x7D6F0014C9E07310|090800218A79BDF0|6C1100229223EE50; pickold's 3rd lot is 0x7D6F0019FAF78910:
  add it. Keep the rec queue's save-check forbids. logRequire: version line of the new build, pick regex stays (unanchored).
  regexCases for the new version line and changed forbids (real matching + non-matching lines from the 1220 logs).
- Build: native + ts3fixes EA 1.69 (portable MSVC, never clang-cl); ts3agent unchanged (agent package stays
  recskip-reconcile-1220-ea169). builds.json rows naming this branch; fix-ledger row.

## Old list (steps 1-3 done above)
1. Repros `clouded-recskip-sv-pickold` / `-fixed` / `-playdel` (repros.json): they still carry the pre-census3 layout. Copy steps
   13-20 of `clouded-recskip-sv` (census3: mustMatch on census/pagein/status, pageout without inline page-in, then census,
   pagein, census, status outstanding 0) into pickold and fixed; playdel takes the census2 mustMatches on steps 13-17.
2. Picked-lots-only save compare. Design (smallest):
   - `CloudedRecSkip.RsPick` result line gets ` ids=0x..,0x..,0x..` appended (pick regexes in the queues are unanchored at the end).
   - pick step: `"keep": {"picked": ""}` (repro.ts keepVars; path "" = whole answer string).
   - lot-check.ts: new arg `only` (text; every `0x[0-9A-F]{16}` in it is a lot to compare; all other lots dropped from both
     counts before `judge`), self-test cases for match / non-match; `save_lot {lot:"all", same:"ref", only:"{{picked}}"}`.
   - playdel: replace `expectError same=NO` by (a) the playdelete step mustMatch `^recskip: playdelete lot=0x[0-9A-F]{16} obj=`
     (keep the lot as `{{deleted}}`), and (b) save_lot with `only:"{{picked}}"` and `expectError` on
     `same=NO .*fewer {{deleted}} (\d+)->` plus a picked-only compare that excludes the deleted lot passing (or check the
     error names exactly one lot, n->n-1). Note fillStep fills args/until/mustMatch only, not expectError: check repro.ts.
3. 0x090800218A79BDF0 (41->34): picked in all three runs. fixed and playdel (pick, skip=3): NOT in the fewer list. pickold
   (pickold, skip=9): 41->34 while the record census says 18/18 equal after page-in, and 2 of the 7 `orphan` lines are on this lot
   (save-check `orphans=7`). The save_lot count is every lot object, the census only record objects, so the 7 are non-record
   objects or the orphan children. NOT proven drift: a picked-lots-only compare across games will still flag it; that is the
   point of the pickold arm. If it fails again with only picked lots compared, look at the non-record census lines
   (census3 logs them) before calling it drift. Same-game reference is impossible here (the skip happens at the game-2 load).
4. Rebuild EA 1.69 set (portable MSVC, never clang-cl): native (version bump), ts3fixes; ts3agent only if the agent changed.
   builds.json rows naming this branch; queue `clouding-recskip-reconcile2-rerun1-1220-ea.json` (pickold, fixed, playdel),
   census2's logForbid regexes, version read-back regex + regexCases; dry run exit 0; fix-ledger row;
   `node tools/harness/lot-check.ts --self-test`, repro.ts / queue.ts self-checks.
5. Commit, push to dev. Do not run selftest-all / gate here (heavy lock); hand the commands to the orchestrator.

## Done 12-20 (third agent, WIP commit at the context cap)
- (b) 41->34 made measurable: new op `CloudedRecSkip("random")` (CloudedRecSkip.cs RsRandomAll, NOT compiled): per lot with a
  census expectation (Pick(6) >= 0 = the picked lots) logs `recskip: random lot=0x.. objects=<live-random> random=<CbRandomObj count>`
  and answers `recskip: random lots=3 0x..:N,0x..:N,0x..:N`. pickold/fixed/playdel got a `random` step right after the pick
  (keep `rand1`, game 1) and one right before the last save_game (keep `rand2`, game 2); every `same:"ref"` save_lot got
  `randWas:"{{rand1}}", randNow:"{{rand2}}"`. regexCases for the new mustMatch added (match line is synthetic: no log has it yet).
- lot-check.ts `randWas` / `randNow` (text with `0x<16hex>:<n>` pairs, both or neither): n taken off that lot on each side after
  only/except, totals recomputed. 3 self-test cases: 41 (15 random) -> 34 (8 random) passes, a fixed loss (26->22) still fails,
  one arg alone = error; mutant comment added. `node tools/harness/lot-check.ts --self-test` ok.
- Known limit: rand1 is counted at the pick, a few seconds after the reference save (step 8); one spawn in between could mask a 1-object loss.

## Still open (next agent)
- (a) queue `clouding-recskip-reconcile2-rerun1-1220-ea.json` from clouding-recskip-reconcile-1220-ea.json, jobs pickold/fixed/playdel only.
  queue.ts has no {{var}} fill for logForbid, so list the ids: fix3's live=0 regex becomes
  `clouded: create-fail lot=0x(7D6F0014C9E07310|090800218A79BDF0|6C1100229223EE50|7D6F0019FAF78910) object=0x[0-9A-F]{16} live=0 `
  (add a regexCases match line on 0x7D6F0019FAF78910). Drop `clouded: create-fail lot=`; take fix3's live=1 and `recskip: pagein lot=0x[0-9A-F]{16} rc=-`
  with fix3's regexCases. Add logRequire `recskip: random lots=3 ` : 2 per job. gateBranch bugfix/recskip-reconcile2-1220.
- Build: bump native/ts3native/ts3native.cpp TS3NATIVE_VERSION (now 0.36.370-rk1220a from census2) to 0.36.370-rk1220b; EA 1.69
  native was built from ebba1279d0 with /DTS3A_TABLE (no EA build script found yet in tools/: check builds.json row
  ts3native.asi.recskip-reconcile-1220-ea169 lineage and tools/builds.ts, tools/ea-ini.ts for the ini). Portable MSVC, never clang-cl.
  ts3fixes rebuild (CloudedRecSkip.cs changed twice: ids= and random). ts3agent unchanged (recskip-reconcile-1220-ea169).
  Version logRequire `^ts3native 0\.36\.370-rk1220b ` with regexCases. builds.json rows naming this branch; fix-ledger row;
  queue dry run; repro.ts / queue.ts / lot-check.ts self-checks.
- Orchestrator commands (do not run here): `node tools/selftest-all.ts --base test/ea-recskip-reconcile-1220`,
  `node tools/harness/gate-check.ts --branch bugfix/recskip-reconcile2-1220 --base test/ea-recskip-reconcile-1220` (verify flags
  against its usage line first), chain start from this worktree with TS3_PROPAGATE=0.

## Done 12-20 (fourth agent)
- Queue `tools/harness/queues/clouding-recskip-reconcile2-rerun1-1220-ea.json` (generated from test/ea-recskip-reconcile-1220's
  clouding-recskip-reconcile-1220-ea.json): jobs recskip-rec2-pickold / -fixed / -playdel, gateBranch bugfix/recskip-reconcile2-1220,
  version `^ts3native 0\.36\.370-rk1220b `, `clouded: create-fail lot=` replaced by fix3's live=1, live=0 (now with 0x7D6F0019FAF78910,
  extra match/noMatch case) and `recskip: pagein ... rc=-`; logRequire `recskip: random lots=3 ` : 2. `queue.ts --dry-run` exit 0.
- Build: version 0.36.370-rk1220b; EA asi via `C:\Users\<you>\tools\msvc-dl\ea-build.bat <wt>\native\ts3native` (portable MSVC,
  /DTS3A_TABLE), sha256 2e0209699b82...; ts3fixes with TS3_REF_DIR=<main>/game-copy/assemblies-ea169 TS3_BUILD_DIR=<wt>/build-ea169,
  sha256 e295dc70ad6b..., refs-resolve-check 0 (run by hand with --game <main>/game-copy/assemblies-ea169). Staged in main game-copy as
  `*.recskip-reconcile2-1220-ea169` (asi, map, ts3fixes); ini + ts3agent stay recskip-reconcile-1220-ea169. builds.json rows added.
- Self-checks: queue.ts --self-check ok, lot-check.ts --self-test ok, repro-loop.ts --self-check PASS (repros.json), repro-wiring-selftest ok.
  repro.ts has no self-check flag (selftest-all covers it through repro-loop.ts).

## Still open
- Native Steam-side `out/selftest.exe` (ea-build.bat) was still running at commit time (log native/ts3native/out/selftest.log);
  check its last line / `selftest ok` before the gate; rerun once if a timing assert flakes.
- Orchestrator: selftest-all, gate-check, chain (commands in the agent report).
