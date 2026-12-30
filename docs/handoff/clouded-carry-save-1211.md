# Handoff: clouded carry-save LAZY (2026-12-11, fifth agent stopped at the context cap after step 2)

Branch `feature/clouded-carry-save-1211` (dev remote), worktree `.claude/worktrees/clouded-carry-save-1211`. Design: docs/1001.
RE: docs/51 §827. Reserved: doc 1001, §827, fixes 6285-6288. CL_IC_VERSION 14.

## End state (Rodney 2026-12-11: test carry-save, turn it ON if it passes)
1. `[Clouded] CarrySaveArmed` stays 0 (ts3native.ini, code default 0) until ALL pass: static ctx+0x14 verify (DONE), the forced
   post-pick-failure live test (queue e) proving the previous save untouched, native mutants (DONE), gate-check PASS.
2. Queues (a)-(e) written, each sets CarrySaveArmed=1 itself; (e) sets CarryFailTest=1.
3. Arm them as ONE backlog item: copy a recent `probe-out/queue/backlog/NN-*.sh` (e.g. 31-stairnear-rerun1.sh), keep its wait
   loop, take the next free NN (33 at writing), QS = the five queues, PINS = the four builds below, run FROM this worktree, create
   its ready file. Never edit a running .sh. Runs after the current chains.
4. When the backlog finishes: (a)-(e) all PASS by `verdict.ts` (HOLLOW = not passed) -> set `CarrySaveArmed=1` in
   native/ts3native/ts3native.ini (and build-fixes if a managed twin is added), commit "ON after live PASS" with the queue result
   links, push, one-line note on dev PR #3. Any FAIL: keep it OFF, report the failure.

## Done
- Arm gate `CarrySaveArmed` (thunk installs and op 0 answers 1 only when armed) + test-only `CarryFailTest` (fails every carried
  emit after the pick). Selftests: not armed = never ready; `TestClCarryFail` (post-pick failure = EA's write once + ctx+0x14 = 0);
  `TestClCarryFile` (ClCarryFileRes on a temp .nhd); old script index 0 patched.
- I-827-5 [verified] ctx+0x14 = 0 aborts the save to 0xAB1375: previous save kept, working copy -> `<name>.sims3.bad`, error 0xC.
  I-827-4 [verified] key m-list = local=1 handles, handles start at 0. V-827-9: SaveRefuse refuses before the write only (not
  merged, not needed). V-827-10: v2 cheap probe NOT feasible. Doc 1001 §5-§8, PLAN, fix-ledger, index updated.
- Counter 6288 = carried KB (op 9) in CarryPick.
- Native mutation: 7 killed / 1 equivalent (recorded). Managed CloudedCarryCore 14/14 (earlier).
- Reserve-ids lane NOT merged: its gate-check did not finish within 400 s (no verdict); rerun it, merge only on PASS.
- Builds registered in docs/data/builds.json and parked in game-copy/ (sha256 prefix): ts3native.asi.clouded-carry-save-1211
  67282f041f30 (version 0.36.343-cc1208z; first build hit the rwait-test timing flake at BelowNormal, rerun green),
  ts3native.ini.clouded-carry-save-1211 e681ffd35e07, ts3fixes.package.clouded-carry-save-1211 a109a3a24f0d (tuning a62a3f38db6d),
  ts3agent.package.clouded-carry-save-1211 d44a71350dd7. Queue pins use these names; asi version regex 0.36.343-cc1208z.

## Left
1. Queues `tools/harness/queues/clouded-carrysave-{a..e}-1211.json` (uncommitted harness work by the queue agent:
   `tools/harness/save-hash.ts` save_hash/save_check steps + selftest, repro.ts, reach-check.ts LOCAL_OPS, 6 repros in
   repros.json): dry-run each green once the builds are in game-copy; add the asi version regex (+ regexCases).
2. Gaps before the backlog (else (a)/(d) risk HOLLOW): no byte-diff step for the carried 0x4D1A5589 record, 0x05ED1226 key
   table and 0xB125533A; no touched-lot repro for (d) (needs an op placing a live object on a deferred lot, e.g. a
   CloudedBornCheck "saveload-touch"); no read-back for counters 6285-6287 (log twins used); (c) has no T0 read-back.
3. `node tools/selftest-all.ts --changed`, then `node tools/harness/gate-check.ts --branch feature/clouded-carry-save-1211 --json`.
4. Backlog item and the ON flip per the end state above.

## Fifth agent (2026-12-11) - done, left
- DONE e76a5035a (pushed): Left items 1-2 closed. (a) `carry_diff` step (tools/harness/carry-diff.ts, selftest, 7/7 mutants;
  record its mutant result with gate-check --record-mutation). (d) `carry-touch` / `carry-touchcheck` + logRequire why=touched;
  `CloudedCarryCore.Near` (cloudedcarry selftest 17/17 mutants). Fixes rebuilt + registered `ts3fixes.package.clouded-carry-save-1211b`
  (parked in game-copy), all five queues repinned, asi version read-back `^ts3native 0.36.343-cc1208z ` + regexCases; all five
  dry-run exit 0 (only the usual picker_play WARN). c still has no T0 read-back; counters 6285-6287 still log twins.
- LEFT step 3: `git -c rerere.enabled=false merge dev/master` (has f84bd91cb farobj TIMING) conflicts: queue.ts 5 hunks (imports,
  Job type, JOB_KEYS, recordGif check, self-check asserts) and selftest-all.ts 3 hunks: take the UNION (HEAD keeps needs/lotTypePair/
  agentDbProblem/run.repro recordGif/--no-compile/EXCLUSIVE rewind-smoke; master adds memAtLoad, mem-at-load import, selftest-clock-trap
  line, runPhases lock; keep the rewind-smoke exclusive run before runPhases). Then `selftest-all --changed`, gate-check.
- LEFT steps 4-5 as in "End state" above (backlog NN = next free, QS = the five queues, PINS asi/ini .clouded-carry-save-1211,
  fixes .clouded-carry-save-1211b, agent .clouded-carry-save-1211).

## Sixth agent (2026-12-11) - done, left
- DONE: merged dev master f84bd91cb (queue.ts / selftest-all.ts union; rewind-smoke runs alone first inside the TIMING phase);
  lane files diffed against 09354ec0a, nothing lost. Counters 6285-6288 read back through `patches` (ts3agent names
  `cloudedcarry_carried/_fallback/_refused/_kb`) as mustMatch steps in repros a/b1/b2/c/d; (c) T0 read-back `carry-t0`
  (`CloudedCarryCore.RowT0Bad`, cloudedcarry selftest 19/19 mutants). Builds: `ts3fixes.package.clouded-carry-save-1211c`
  d4a6ff01bf7e, `ts3agent.package.clouded-carry-save-1211b` 62465ce3cd69 (registered, parked in game-copy); queues repinned,
  regexCases for every new mustMatch, (a)-(e) dry-run exit 0 (usual picker_play reach WARN; stale-pin WARN is mtime only, the
  package was built from the committed source, build-fixes is not byte-deterministic).
- ARMED: `probe-out/queue/backlog/33-carrysave-1211.sh` + `probe-out/queue/carrysave-1211.ready` (runs after the current chains).
- END STATE (next agent, after the backlog chain `carrysave-1211` ends): `node tools/harness/verdict.ts` on each of the five
  queues. All 5 PASS (HOLLOW, VOID, N/A = not passed) -> set `CarrySaveArmed=1` in native/ts3native/ts3native.ini (code default
  stays 0; build-fixes only if a managed twin exists, none today), register the ini, commit "✨ clouded carry-save: ON after live PASS"
  with the five results links (docs/data/results/...), push to dev, one-line note on dev PR #3. Any FAIL/HOLLOW: keep it OFF,
  triage with ts3-fail-triage, report.
- LEFT (sixth agent stopped at the context cap): `selftest-all --changed` showed FAIL hook-sites.ts --check (0x00AB4A06 has
  no docs/68-hook-conflict-map.md row: add one, the carry thunk at lot vt +0x28 per-lot write) and ts3addr-check (FIXED: zero
  rows for the carry addresses in ts3addr-ea169.h / ts3addr-retail167.h, counts bumped), TIMEOUT cloudedidentity/run.ts and
  rhhousehold/run.ts (60 s, load from parallel lanes: rerun alone). Then rerun `selftest-all --changed` and
  `gate-check --branch feature/clouded-carry-save-1211 --json` (mutations recorded: carry-diff 7/7, CloudedCarryCore 19/19).

## Seventh agent (2026-12-11, stopped at the context cap) - done, left
DONE in this commit (agent and ts3fixes COMPILE, `build-agent.ts` / `build-fixes.ts` exit 0; nothing registered or repinned):
- Report-only save numbers (Rodney: a save never pages clouded lots in, memory stays low while saving). ts3fixes `save-report: kind=
  carried= pagedin= sims=A>B r= <lot:why/carry reason>` (CloudedSaveBarrier.cs SbRun, CloudedCarry.cs CarryWhyOf). ts3native
  `[UserDiag] SaveMemPeakMs` (default 0; N ms sampler, from carry op 10 at the barrier start to UdSaveEnd): `save: memory peak: free
  before > worst > after, largest free ..., committed ...`. queue.ts: a job with `memAtLoad: true` gets both as REPORT verdict lines
  (mem-at-load.ts `saveLines`, self-check PASS).
LEFT, in order:
1. Native build: `cmd.exe /c ".\build.cmd out-carry"` (MSYS_NO_PATHCONV=1, or PowerShell; `build.cmd` without `.\` is not found).
   New selftest lines in userdiag-test.h have not been run unless the commit body says so.
2. Register + park the four as `.clouded-carry-save-1211d` (asi, ini, ts3fixes, ts3agent, all from this commit; new asi from out-carry),
   `builds.ts check`; repin the 5 queues. In every job also set `"memAtLoad": true` and ini `"UserDiag.SaveMemPeakMs": 250`.
3. Real "without our mod" job is MISSING: b2 only turns the switch off with ts3native + ts3fixes still installed. Add one that loads
   CloudedCS-b1 with neither (queue.ts `ourMods: false` / vanilla, docs/236; its own queue f if the keys cannot mix).
4. docs/1001 §9 (two log lines above), index line, PLAN, then selftest-all --changed, gate-check on the final head, push, dry-run 5.
5. hook-sites 0x00AB4A06 row and selftest timeouts: state unknown, see the sixth agent's list.
6. `probe-out/queue/backlog/33-carrysave-1211.sh.hold` (main checkout) was NOT changed: fix AGENT + PINS to 1211d, then write it as
   `24-carrysave.sh` (Write/Read tools only). Its early `mk "chain ... END"` trap, ready file and Bin restore are as before.

### What must PASS before CarrySaveArmed=1 is the default
All five queues PASS on the same registered set (HOLLOW, VOID, N/A are not a pass): (a) round trip + byte diff, (b) switch-off load,
(c) 3-day catch-up, (d) touched lot + travel, (e) forced failure keeps the previous save. Plus the missing true no-mod load (item 3), and the
save matrix: more than Bridgeport (one more Steam world), overwrite of the same name with backup, back-to-back saves, travel save, reload +
short play, output equal with the switch off. Covered today: travel (d), reload (a, c, d), overwrite only in the failure case (e).
NOT covered: second world, good overwrite, back-to-back saves. Memory: no number exists yet. Compare b1 (carry) with b2 (all page in):
"before" minus "worst" of the memory peak line; b1 and b2 differ in process history, so use the deltas, not the absolute values.

### desimsave (bugfix/desimsave-1211) at the fold [read in code, not run]
- Order: both sit in SbRun. desimsave's `DsBeforeSave` runs BEFORE the settle; CarryPick runs inside it (`CslPageInDeferred`). Keep
  that order: the NPC is made, then each lot is judged with the NPC standing there.
- Same NPC twice: v1 carries only save-load deferred lots, listed only when a community lot or an EMPTY vacant home (CslStage:
  Occupied == no, no NPC homes), so the stored bytes hold no resident. A carried lot is re-listed by `CarryStage` WITHOUT those checks:
  v1 relies on a move-in paging the lot in. If NPC homes become carriable (v2), bytes + a remade NPC WOULD double: check first.
- NPC beside a carried lot: if the footpath spot counts as the lot, `CarryTouched` sees a live object and the lot pages in (safe, but a
  page-in at save, which Rodney does not want). desimsave's second try (home entry point) pages the home in on purpose: safe, same cost.
  Both show in `save-report` as pagedin. A spot on the world lot costs nothing.
- Refused save: desimsave returns before the settle and before CarryReset; no carry marks exist yet, so nothing is left over. At the
  fold put the op 10 start, `sSbPagedIn.Clear()` and the first Sim count BEFORE DsBeforeSave (so "sims=" counts the made NPCs), and call
  `CloudedIc.Carry(10, 1, 0)` on the refuse path (else the sampler runs 10 min).
- Double work: none on lots. Cost adds up: every remade NPC is a Sim built at the save, against the low-memory goal; measure it.

## Eighth agent (2026-12-11)
- Save-complete skip built (docs/1001 §9), builds `.clouded-carry-save-1211d`, the five queues repinned with the save numbers, extra
  jobs: overwrite / back-to-back (a), second world (a, `sv-carrysave-roundtrip`), load without our mods (b3).
- "What must PASS" stays as above; the second world, overwrite, back-to-back and no-mod rows are now jobs of (a) and (b).
- DONE: native build + selftest ok, asi / ini / ts3fixes / ts3agent `.clouded-carry-save-1211d` registered (all from c641e8458),
  `builds.ts check` OK x4, the five queues dry-run exit 0. `probe-out/queue/carrysave-1211.ready` already exists in the main checkout,
  so the backlog script is live as soon as it is renamed: gate first.
- Traps fixed on the way: (d) forbade any carry write (the untouched lots are carried at d1), (a) wanted "pending 0" after a carry save.
- LEFT: 1. `selftest-all --changed` at low priority (needs its summary line); fix stale pins (the old 1211 / 1211b / 1211c names);
  rerun timeouts alone. 2. `gate-check.ts --branch feature/clouded-carry-save-1211` on the final head, no commits after, push. Gate rule 5
  wants a FULL selftest stamp for the head. 3. `33-carrysave-1211.sh.hold` (main checkout, Read / Write tools only): AGENT, PINS and the
  header to 1211d, write it as `24-carrysave.sh`, remove the .hold.
