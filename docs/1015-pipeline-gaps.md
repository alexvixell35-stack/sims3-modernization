# 1015. Pipeline gaps: build, merge, stamp and agent workflow (2026-12-12)

Read-only gap hunt on dev master d3dceafd8. No game run, no code change, no selftest run. docs/1011 (audit) and docs/1014
(verify) looked at the test RULES; the gaps that kept surfacing afterwards sit in the build / merge / stamp PIPELINE and in the
agent workflow around it. This doc lists the 15 gaps hit on 12-12, 16 more of the same shapes that were not hit yet, a ranking
by hours saved, and who should own the class.

Marks: **[verified]** = read in the code or measured by a command on this tree; **[handoff]** = stated in a handoff doc of
12-12 (`docs/handoff/*.md` on `merge/integration-1212`, `merge/integ-d-1212`, `bugfix/audit-gaps-1212`, `audit-gaps2-1212`,
`selftest-scope-1212`), an agent's own account, not re-checked; **[inferred]** = my estimate. All "cost today" hours are
[inferred] unless they carry a measured number. Effort is wall-clock for one agent.

## 1. Measured today (12-12 PHT) [verified]

| What | Number | How |
|---|---|---|
| Selftest stamps written | 469, of which 57 full runs | `probe-out/selftest/*.json` by mtime |
| Time in full runs | 16.4 h, 17 min average | sum of `durationS`; runs are one at a time machine-wide, so this is serial lock time |
| Repeated full runs on the same branch | 24 (branches with 2 to 5 full runs) | same files, grouped by `branch` |
| Stamps with a TIMEOUT | 24 | `timeout > 0` |
| Commits on all refs | 295: 65 merges, 34 handoff commits, 23 repin, 16 stamp | `git log --all --since` subject match |
| Registered worktrees | 212 | `git worktree list` |
| Local branches with commits not on dev | 9 with unpushed commits, 3 with work that are not on dev at all (§3 N2) | against the last fetched `dev/*` refs, no fetch done |

The selftest lock was held by full runs for about two thirds of the day. That is the main bottleneck, ahead of any single bug.

## 2. The 15 gaps hit today

| # | Gap | Root cause | Cost today | Deterministic fix (tool, moment) | Effort |
|---|---|---|---|---|---|
| 1 | Any commit after a full `--timing` stamp voids it | The stamp key is the hash of the WHOLE tree (`gate-check.ts:56`, `selftest-all.ts:727`) [verified]. A handoff, PLAN or ledger line changes the tree. Agents also commit the handoff while the run is going [handoff: "if the stamp refuses the docs-only HEAD, rerun once"]. | 3-5 h of lock time (part of the 24 repeat runs) | **Stamp carry** (§4 F1): `selftest-all.ts --carry` at stamp time | 1.5-2 h + 1 full run |
| 2 | Context cap mid-merge, about 10 handoffs; 150k tokens per large lane | Folds carry the same mechanical conflicts every time (builds.json, repros.json, fix-ledger.jsonl, selftest-pure.txt, PLAN.md, registry) and the agent resolves them by reading. Two merge bases make whole files conflict [handoff integ-d]. | 2.5 h + about 1.5M tokens | Git merge drivers for keyed files (§4 F3), at merge. Fold size (one lane per agent) stays **judgment**. | 1.5-2 h |
| 3 | Commits left local, not pushed | Agent definitions forbid it: `ts3-merger.md:32` "No push", `ts3-lane-builder.md:30` "No merge, push" [verified], while briefs ask for a push. Nothing checks at the end. | 0.5-1 h; real risk is one disk holding a day of folds | gate-check row `pushed` + `agent-merge.cjs finish` refusal (§4 F4), at gate and at finish; fix the two agent files | 30-45 min |
| 4 | An agent took a side (CloudedCatchUp.cs) | No check that a merge result differs from both parents where both changed the file. The integ-d recipe even prescribes `git checkout --ours` for a file list [handoff]. | 0.5 h (a selftest caught it) | gate-check row `side` on merge commits (§4 F5), at gate | 1 h |
| 5 | builds.json reformatted to about 850k lines | `saveDb` writes one row per line (`builds.ts:51`) but `loadDb` accepts any JSON and nothing compares the text [verified]. The union was a scratch `jmerge.cjs`, not in git [verified: no such tracked file]. | 0.5 h | `builds.ts --self-check`: file text equals `saveDb(loadDb())`; generic reformat row in gate-check (§4 F6) | 30 min |
| 6 | repin.ts moves version read-backs only at line start | The plain-form pair was `ts3native <ver> ` with a trailing space (`repin.ts:80`) [verified]. | 0.3 h of hand edits | Fix exists, unmerged: `bugfix/repin-inline-1212` 8b41aa923. Merge it. | 10 min |
| 7 | Rule 22 may print as V before `PROMOTE_AT` | Not checked here. `PROMOTE_AT` is a clock date in `audit/env.ts:30`, now 2026-12-15 12:00 PHT (docs/1014 read 12-13: it was moved) [verified]. | 0 | test-audit fixture: rule 22 kind before and after the date; see N5 | 20 min |
| 8 | Hook misses queue runs via npx, tsx, node -e | The `queue-live` regex needs the word `node` before `queue.ts` (`orchestrator-guard.ts:182`) [verified]. A regex over launchers is a list that is never complete. | 0 | Enforce in the tool: `queue.ts` refuses a live run unless started by `chain.ts` (env set by chain.ts) or `--i-am-not-a-chain`. Hook stays as a second line. | 30 min |
| 9 | Night chain without `--cutoff` gets the 4 h day budget | `--cutoff` is optional and has no default by time of day (`chain.ts:42`, `:291`) [verified]. | 0 today; one lost night when it bites | `chain.ts start` between 20:00 and 06:00 PHT without `--cutoff`: refuse and print the flag | 20 min |
| 10 | Baseline-Rivervue.sims3 vanished | Nothing checks that a job's save exists when the queue is written or repinned; nothing watches the baseline saves [handoff: gone from Saves, game-copy/saves and the backup]. | 0.3 h, one job dropped | test-audit rule `input-exists` at write, start and in `repin.ts`; baseline save manifest (name + sha) checked by `cleanup.ts gate` | 45 min |
| 11 | Fixed-timeout checks time out under load | Timeouts are hand-set constants (19 `TIMEOUT_S` rows, default 60 s, 4 in parallel) [verified]. Each row carries a comment like "16 s alone, 61 s under load". | 2-4 h (24 stamps with a TIMEOUT, each a rerun) | **Retry alone** (§4 F2) in `selftest-all.ts`, at run end | 30-45 min |
| 12 | track.ts counts selftest chains as chains | `CHAIN` matches any script under `probe-out/queue/` (`track.ts:76`) [verified]; no game / non-game kind. | 1 h of blocked harness merges | Chain kind in the chain state (`game` or `tool`); merge gates look at `game` only | 30 min |
| 13 | Worktree deleted mid-run; selftest ran in a non-git folder | Fixed: running marker and `foreignCheckout` (`selftest-lock.ts:48-70`, `selftest-all.ts:589`) [verified]. | 1 h | none left | - |
| 14 | Per-lane gates too slow, sub-folds with one stamp by hand | Same cause as 1: a full stamp cannot be reused for a tree that differs by one lane. | 2 h | Same as 1: a lane on a stamped fold head gets a carried stamp | with F1 |
| 15 | verdict.ts bug fixed twice on two branches | No record of who is fixing what. `registry.ts reserve` has kinds for numbers only [verified]. 44 `*1212` branches on dev. | 0.7 h | gate-check WARN row `also-changed` (§4 F7), at gate; a `reserve work` claim at lane start | 45 min |

## 3. Gaps of the same shapes, not hit yet

Shapes searched: void-by-touch, local-only state, silent reformat, take-a-side, unguarded inputs, fixed timeouts, duplicate
parallel work, handoff loss. Files read (by targeted search, not line by line): `tools/agent-merge.cjs`, `harness/gate-check.ts`,
`selftest-all.ts`, `selftest-lock.ts`, `builds.ts`, `harness/repin.ts`, `harness/cleanup.ts`, `harness/chain.ts`,
`harness/track.ts`, `registry.ts`, `.claude/hooks/orchestrator-guard.ts`, `.claude/agents/ts3-merger.md`,
`ts3-lane-builder.md`, `AGENTS.md`.

| # | Shape | Gap | Evidence | Fix | Effort |
|---|---|---|---|---|---|
| N0 | false green | **A stamp can cover content that was never tested.** The tree is hashed once, after all checks ran (`selftest-all.ts:724-729`); there is no hash at the start. A file edited or committed during the 17 min run, after its check ran, gets a PASS stamp. | [verified] no start hash on master; the parked `selftest-scope` branch has this guard for cache entries only | Hash at start and end; different = no stamp, print the changed files. F1 includes it. | 20 min |
| N1 | void-by-touch | Untracked files count in the stamp tree ("index + untracked", `selftest-all.ts:722`). A log or scratch file left in the worktree gives a stamp for a tree that is never committed, so the gate says "no stamp". | [verified] 12-12: `workTree` ran `git add -A` on a temp index, so any untracked file that is not ignored (`.claude/*.log` is not) entered the tree; fixed in F1 (fixture in `selftest-lock.ts --self-check`) | Stamp the tree of tracked + staged files only, list ignored untracked files in the stamp | 20 min |
| N2 | local-only | Right now: `merge/integration-1212` +1, `merge/harness-1212` +3, `bugfix/selftest-timing-reclass-1212` +7, `feature/clouded-recloud-trigger-1211` +6, `merge/v034-1211` +6, `feature/clouded-houseboat-live-1211` +3, `merge/1208z-1211` +111 and two more have local commits not on dev; `bugfix/clouded-careers-park-1210` (905 ahead of master) and two import branches are not on dev at all. | [verified] against last fetched refs | F4; one push sweep now | 10 min sweep |
| N3 | local-only | Gate evidence lives only in `<main>/probe-out` (selftest stamps, mutation records, gate json; `gate-check.ts:219`), untracked and per machine. The Lenovo or a new clone cannot see that a branch was gated; a probe-out cleanup voids every gate. | [verified] | gate-check pass appends one line to a tracked `docs/data/gates.jsonl` (tree, branch, stamp digest), `merge=union` | 45 min |
| N4 | local-only | No `refs/remotes/dev/master` exists locally (`git rev-parse dev/master` fails); master is pushed without a fetch. Any tool or agent that compares with `dev/master` errors or uses a stale ref. | [verified]; ls-remote shows dev master = local master today | `agent-merge.cjs finish` fetches `dev master` after its push check | 10 min |
| N5 | void-by-clock | At `PROMOTE_AT` every P line of rules 3, 7, 8, 9, 12, 13, 16, 34, 64 becomes V. Queues and backlog scripts that passed the audit at write time fail at chain start from that minute, possibly at night. | [verified] date in code; effect per docs/1014 §1 | Before the date: `test-audit.ts` over all held and backlog queues with `TS3_AUDIT_NOW_MS` after it; fix or waive the V lines | 30 min + fixes |
| N6 | silent reformat | `tools/harness/repros.json` is 7 MB, 233k lines, CRLF, 2-space indent. One script that rewrites it with LF or another indent gives a 233k-line diff and a conflict in every open lane. It already needs a scratch union script in every fold. | [verified] size and format; [handoff] union | F3 merge driver by `id`; F6 reformat row | with F3, F6 |
| N7 | silent reformat | Queue JSON editors each keep the format their own way: `repin.ts` only handles `JSON.stringify` shapes and else says "repin by hand" (`:98-99`); a scratch `rc-apply.mjs` rewrote whole files. `householdexempt/sites.json` has rows split by lone `,` lines that must not be normalised. | [verified] repin; [handoff] the rest | F6 reformat row covers all JSON files | with F6 |
| N8 | handoff loss | Pipeline work is done by scratch scripts that are not in git: `jmerge.cjs`, `rc-apply.mjs`, `mut.sh`, `p7.cjs`, and 17 backlog `.hold` scripts in probe-out with originals in a scratchpad. A scratchpad belongs to one session; the next agent cannot read it. | [handoff] | Handoff lint (§4 F8): a scratchpad or temp path named in a handoff = FAIL; move `jmerge` into `builds.ts merge` | 45 min |
| N9 | handoff loss | Handoffs name running background runs by pid and a scratchpad log. The next agent can check the pid but not the log. | [handoff] three cases | `selftest-all.ts` and `gate-check.ts` write their log to `<main>/probe-out/selftest/logs/<branch>-<time>.log` themselves | 20 min |
| N10 | handoff loss | Friction lines ("tool bug, not fixed", "by hand", "rerun once", "gone everywhere") sit in handoff docs on fold branches. Every gap in §2 was written down by the agent that hit it; nothing collected them. | [handoff] | `open-items.ts` (it already reads `docs/handoff`) lists these phrases across all dev branches | 30 min |
| N11 | unguarded input | `builds.ts add` takes only asi and ts3fixes; ini and agent rows are added by hand. | [handoff] | add the two kinds | 30 min |
| N12 | unguarded input | `-on` tuning variants are not rebuilt when a set is superseded. A held queue that pinned `<set>-on` gets the plain package from repin; here a `logRequire` happened to catch it. **Built 2026-12-12 in `repin.ts` (`variantGap`), not in register: see docs/1010 step 5.** | [handoff] | `builds.ts register` lists variants of the old set with no counterpart in the new one and refuses `--auto` repin for queues that pin them | 45 min |
| N13 | unguarded input | Backlog scripts keep worktree path and set name in shell variables outside git; a fold that renames the worktree means 17 hand edits. | [handoff] | backlog scripts read set and worktree from the chain state; `repin.ts --auto` rewrites it | 1 h |
| N14 | false green | `checkTip` only WARNs when the worktree has uncommitted edits the dry-runs may have read (`gate-check.ts:164`). | [verified] | FAIL under `--full-timing` | 10 min |
| N15 | stale doc | `gate-check.ts:9` and `selftest-all.ts:18` still say the stamp is `<head sha>.json`; the key is the tree. Agents plan around "head". | [verified] | fix the two comments | 5 min |

Not a gap, noted: 212 worktrees. `cleanup.ts` can already remove clean idle ones even when unmerged; nobody runs that mode.

## 4. Fixes, ranked by expected hours saved per week

Hours per week are [inferred]: today's cost times about three fold days a week, plus the expected cost of rare events.

| Rank | Fix | Covers | Saves / week | Effort |
|---|---|---|---|---|
| F1 | **Stamp carry.** `selftest-all.ts --carry`: find the nearest ancestor commit whose tree has a full PASS stamp, run the existing `--changed --base <it>` selection, and on 0 FAIL write a full stamp for the new tree with `carriedFrom` and the rerun list. Hash the tree at start and end. gate-check accepts a carried stamp; a release head needs a fresh one. A lane on a stamped fold head and a docs-only commit both become a run of minutes. | 1, 14, N0 | 10-15 h | 1.5-2 h + 1 full run |
| F2 | **Retry alone.** A check that hits its timeout is run once more at the end, alone, before it counts. The stamp records each check's duration; a check above 60% of its limit when run alone is listed (the 141 s of 180 s case). | 11 | 6-10 h | 30-45 min |
| F3 | **Merge drivers.** `.gitattributes`: `merge=union` for `fix-ledger.jsonl` and `selftest-pure.txt`; a keyed 3-way driver (`builds.ts merge`, by `name`; same code by `id` for `repros.json`) that writes the file in `saveDb` format and leaves a conflict only when both sides changed the same row. `cleanup.ts gate` sets the driver config in each clone. | 2, 5, N6 | 5-8 h, about 1M tokens | 1.5-2 h |
| F4 | **Pushed check.** gate-check row `pushed` (WARN on a lane, FAIL with `--full-timing`); `agent-merge.cjs finish` refuses a branch whose tip is not on dev; `track.ts status` prints the count. Remove "No push" from the two agent files. | 3, N2, N4 | 2-4 h | 30-45 min |
| F7 | **Also-changed row.** gate-check WARN: for each changed tools file, the other unmerged dev branches that changed the same file in the last 3 days. | 15 | 2 h | 45 min |
| F5 | **Side row.** For each merge commit in base..branch and each file both parents changed since the merge base (non-merge commits on both sides): result equal to one parent = FAIL unless the commit body has `Side: <file>: <reason>`. | 4 | 1-2 h (rare, but one miss costs a night) | 1 h |
| F6 | **Reformat row.** gate-check FAIL when a tracked JSON file's changed lines exceed 3 times its changed values, or its line count grows over 10 times. | 5, N6, N7 | 1 h | 45 min |
| - | Input-exists rule, night cutoff refusal, queue.ts self-refusal, chain kind | 10, 9, 8, 12 | 1-2 h | 2 h together |
| F8 | Handoff lint and the friction list in `open-items.ts` | N8, N9, N10 | 1 h, and it finds the next list | 1 h |

Order to build: F2 (smallest, no design risk), F1, F4, F3, then the rest in one lane. F1 and F2 touch `selftest-all.ts`: one
lane, between game runs. `bugfix/repin-inline-1212` merges now. The parked `bugfix/selftest-scope-1212` cache is a stronger
form of F1 (import-graph keys); F1 uses the selection agents already trust for `--changed` and can switch to those keys when
that branch lands.

Stays judgment: how large a fold one agent takes (2), and real conflicts in code (4, after the side row flags them).

## 5. Who owns this class

- **Not a standing Fable pass.** 26 of the 31 gaps have a deterministic check; they belong in `gate-check.ts` rows and
  `agent-merge.cjs finish`, where a miss blocks at the moment it happens. An agent that reads code once a day finds them late.
- **Not `ts3-test-auditor`.** It judges queues and repros (is this test hollow, what to cut). Pipeline tools are a different
  input and a different question; widening it makes both worse.
- **A thin `ts3-pipeline-auditor`, read-only, weekly**, and also after any day where a script sees one of: 3 or more full
  stamps on one branch, 5 or more handoff commits, or 5 or more stamps with a TIMEOUT (all three are the §1 queries, to go into
  `open-items.ts`). Its input is that script output plus the friction list (N10), not the code base. It ranks, names the tool
  and the moment for each new item, and writes one doc. About 30-45 min per pass. A stronger model is worth it only for this
  pass, not for building the fixes (Sonnet lanes).
- One pass like this one was worth doing now: N0 (a stamp for untested content) and N2 (unpushed fold work) were not on
  anyone's list.

## 6. Pre-mortem

- F1 trusts `selectChanged`. If it misses a check that reads a changed file without declaring it (seven tools read
  `docs/handoff`), a carried stamp is green on content that check never saw. Guard: carry depth limit (3), a fresh full run on
  release heads, and a self-check fixture where a docs file read by a check changes.
- F2 hides a check that is truly too slow: the margin list is what stops that, and it must be read.
- F3 needs the driver configured in every clone and worktree; an unconfigured clone falls back to a text merge with no
  warning. `cleanup.ts gate` must set it and gate-check must verify it.
- F5 refuses legitimate "ours" picks; the `Side:` line is the way out and can become a habit. The reviewer reads those lines.
- The hour figures are estimates from one unusual day (a harness rebuild and an integration fold together).

## 7. Static review

- Read on d3dceafd8: the files in §3, by targeted search and short ranges, not in full. `cleanup.ts`, `queue.ts` preflight
  and `track.ts` were only searched for the shapes; a full read may find more.
- Not checked: gap 7 (rule 22 output), gap 12 beyond the regex, what `bugfix/repin-inline-1212` changes beyond its title,
  whether the unpushed branches in N2 are behind a newer remote (no fetch was done), N1 (not reproduced).
- No tool was run except read-only git commands, `cleanup.ts gate`, `registry.ts reserve doc`, and one `ls-remote`.

## 8. F1 built (2026-12-12, branch `feature/stamp-carry-1212`, harness tooling only, no game run)

What was built (gaps 1, 14, N0, N1):

- **N0** [verified]: `selftest-all.ts` hashes the stamp tree at the start and again when it writes the tree stamp
  (`selftest-lock.ts treeMoved`). A different tree = no tree stamp and the line `selftest stamp VOID: tree changed mid-run
  (<start> -> <end>, N files: ...)`. Measured once: a docs line appended 3 s into a 17 s run gave the VOID line, no stamp.
- **N1** [verified]: `workTree` copies the real index and runs `git add -u` (tracked + staged files with their working-copy
  content). Untracked files no longer change the tree; the tree stamp lists them (`untracked`, first 50). An untracked new test
  file is therefore not covered by the stamp until it is committed (the stamp then misses, never a false green).
- **F1 carry**: `node tools/selftest-all.ts --carry [--timing]`.
  - Base: the nearest of the last 400 commits of HEAD whose commit tree has a tree stamp that is green, not partial, has TIMING
    run when this run runs TIMING (`carryable`), and is at most 2 carries deep (`CARRY_DEPTH` 3: the third carry in a row is
    the last; after it a fresh full run).
  - Diff: `git diff --name-only <base tree> <start tree>`, so uncommitted edits count.
  - Refused (exit 2, nothing ran) when the diff touches `selftest-all.ts`, `selftest-lock.ts`, `harness/gate-check.ts`,
    `selftest-pure.txt` or `selftest-cache.ts` (`CARRY_MACHINERY`), when no base exists, or with `--changed` / `--failed` / `--only`.
  - Rerun set (`carrySelect`): the `--changed` selection (`selectChanged`, core set included) plus every check whose inputs
    reach a changed path, inputs from the import-graph planner of the parked `bugfix/selftest-scope-1212` (`selftest-cache.ts
    planInputs`, copied with one change: inputs are listed for never-cache checks too). A check whose inputs cannot be listed (bare
    or computed import, an import that does not resolve, a path on disk but not in git) always reruns; clock, machine-state and
    known-flaky checks carry when none of their inputs changed. This is stronger than the plain `--changed` selection §4 named:
    a check that reads `docs/` as a bare name reruns on any docs change (the §6 `docs/handoff` risk).
  - Stamp: `mode: carried`, `carriedFrom` (base commit), `carriedTree`, `carryDepth`, `carried` (count), `rerun` (list),
    `changedFiles`; `pass` = fresh PASS + carried checks; `partial` false (true only with `--ci`). On a lane run TIMING stays
    deferred for the carried checks too (a deferred base never ran them).
- **gate-check** accepts a carried stamp on lane gates and on `--full-timing` gates against a fold head (`--base <fold>`).
  It refuses it (`freshStampGate`) for a `--full-timing` gate whose base is master/main (the merge to master) and on
  master/main/release/* branches: §4 says a release head needs a fresh stamp, and the merge to master is the last step before a
  release cut, so it keeps requiring a full `--timing` run. A fold branch gated against master is the merge to master.

Measured once (12-12) [verified]: a one-line docs edit on top of a stamped tree (fixture base stamp, the master stamp copied and deleted after): `--carry` reran 260 of 610 scripts (192 PASS, 5 SKIP, 35 TIMING deferred), carried 298, 120 s against about 17 min for a full run; the stamp had `carriedFrom`, `carryDepth 1`, `pass 490`, `partial false`. Many checks name `docs` as a bare top-level dir, so a docs change still reruns about 40%. Mutants: selftest-lock.ts 18 killed (6 new), gate-check.ts 4 killed (2 new), selftest-all.ts 4 killed, 0 survived; selftest-cache.ts keeps its inline MUTANTS.

Use: after a docs-only or handoff commit on a stamped tree, or a lane on a stamped fold head, run `--carry` instead of the
full run. The full run stays the rule for the merge to master.

### Static review (F1)

- Diff read against §4 F1, §6 and the brief: start and end hash (N0), tracked+staged tree (N1), nearest green ancestor with the
  same or stronger timing mode, rerun by import graph + `--changed`, carried stamp marked, machinery refusal, gate-check rules.
- `workTree` also feeds `treeStamp` (queue.ts timing preflight); both now use the same tree, so the preflight reads the same stamp
  gate-check reads.
- The commit-keyed stamp (`writeStamp`, read by `--failed`) gains `mode: carried` and `carriedFrom`; it is never a gate input.
- Not changed: `--changed` / `--failed` / `--only` runs (still partial), the TIMING deferral rule, queue.ts.

### Pre-mortem (F1)

- **A check reads a changed file the planner does not see** (a path built at run time, a file read by a spawned non-node tool).
  Guards: unlistable inputs rerun, a bare top-level name (`docs`, `mods`) is an input of the whole dir, depth 3, a fresh full
  run for the merge to master. [inferred] that this covers the 12-12 checks: docs/51 I-1015-1.
- **A machine-state check carried across a machine change** (new Node, new csc): the base stamp ran on this machine within the
  last 400 commits; a toolchain change is not in the diff. The merge-to-master full run catches it.
- **A stamp file name collision**: tree stamps and commit stamps share `probe-out/selftest/`; `findCarryBase` reads only tree
  names from `git log --format=%T`, `lastFailed` reads only stamps with a worktree field.
- **N1 hides a new untracked test**: the stamp is for the tracked tree; the gate looks up the committed tree, so an uncommitted
  file means no stamp, never a green one.

## 9. Built on `feature/pipeline-guards-1212` (2026-12-12)

| Fix | Where | Switch / default | Tests |
|---|---|---|---|
| F2 retry alone | `selftest-all.ts`: a TIMEOUT becomes `RETRY`; after all phases each retry runs once under the exclusive TIMING lock and only that result counts (`[retry alone]`, `retried alone:` summary line). Every PASS over 60% of its limit prints `MARGIN` | always on (tooling) | `verdict`, `overMargin` unit asserts + an end-to-end run with `SELFTEST_TIMEOUT_S=0.001` (tests only); mutants |
| Partial stamps (coordinator, 12-12) | `selftest-all.ts stampFile`: a partial run (`--only`, `--changed`, `--failed`, `--ci`; every `--run-mutants` is `--only`) writes `<tree>.partial.json`, never `<tree>.json`, so it cannot replace a full `--timing` stamp. `waitfor.ts stamp` ignores `.partial.json` | always on | assert + mutant |
| F3 merge drivers | `.gitattributes` (union: `fix-ledger.jsonl`, `selftest-pure.txt`; `keyed-json`: `builds.json`, `repros.json`), `tools/merge-driver.ts`, `cleanup.ts gate` sets `merge.keyed-json.driver` | per clone, set by `cleanup.ts gate` | self-check (one-sided, adds in place, deletes never carry, conflicts narrowed to the differing lines, format refusals, CRLF, text-merge fallback); 5 mutants killed |
| F4 pushed | gate-check row `pushed` (WARN lane, FAIL `--full-timing`; also WARNs on an unset merge driver), `agent-merge.cjs finish` refusal; `ts3-merger.md`, `ts3-lane-builder.md` push after each commit | always on | unit asserts; finish against a temp bare `dev` remote; mutants |
| F5 side | gate-check row `side`: WARN (brief: warning, not the FAIL of §4) naming the file and merge commit; `Side: <file>: <reason>` silences | always on | unit asserts; mutants |
| F7 also-changed | gate-check row `also-changed`: WARN listing unmerged dev branches of the last 3 days that change the same `tools/` files (fetched refs) | always on | unit asserts; mutant |

N3 built outside the tree: a tracked `gates.jsonl` would change the tree the stamp and gate name (every gate would void
itself), so a gate pass also writes a git note on the gated commit (`gate-check.ts noteGate`, `refs/notes/gates`, JSON: branch,
sha, base, fullTiming, at); the merger pushes `refs/notes/gates` to dev with master (ts3-merger.md). Self-check: temp repo, note
read back, tree unchanged; 1 mutant. `git notes --ref=gates show <sha>` reads it on any clone after `git fetch dev refs/notes/gates:refs/notes/gates`.
Killed mutant runs (12-12): a `--run-mutants` run killed mid-mutant left MUTATED gate-check.ts and reap-watchers.ts in a worktree. `run-mutants.ts` now writes a journal (`probe-out/mutation/inflight/`, original text + mutant hashes) before each mutant write; the next run restores a file still equal to one of its mutants (a hand-edited file is reported, not touched). Mutation records keep `mutantHashes`; gate-check row `mutant-left` FAILs a changed file whose head or worktree content equals a recorded mutant (CRLF-blind), or an open journal. Self-checks: simulated kill + repair, hand-edit left alone, row asserts; mutant markers on both.
Live mutant runs (12-12): the journal directory is shared by every worktree and `repairInflight()` did not check the owner, so a run started in one worktree restored the live mutant of a run in another; that check then passed and the mutant was recorded as survived (`selftest-all.ts` records of 16:20 and probably 16:32). The journal now carries the owner (pid + process start). A live owner is left alone; a dead owner or a reused pid is repaired; a journal without an owner (older `run-mutants.ts`) is repaired once it is older than a check can take (61 min). A mutant that is no longer in the file when its check ends is `no-data`: exit 2, no record. A second run on a file with a live mutant is refused. Self-check: live, dead, reused pid, old format, reverted mid-run; 8 mutants.
A `--carry` run never replaces a fresh green full stamp of the same tree (`stampName`: writes `<tree>.carried.json`).
Rule 22 (`wait-progress`, `audit/lint-repro.ts`) now goes through `finding()`, so it is a P line until `PROMOTE_AT` like the other promoted rules (assert + 1 mutant).
Merged `bugfix/repin-inline-1212` (read: it widens the
plain read-back pair to the delimiters space `,` `)` `;` `"`; a version at a regex key's end before `$` is still not moved).

Static review (diff vs §4): F2 retries only a timeout (a FAIL is not retried); a retry that times out again counts as TIMEOUT.
The retry takes the machine-wide TIMING lock, so "alone" means no other TIMING check runs; PURE/SLOW checks of other runs may.
F3: the driver reads the attribute from the working tree of the merge (ours); a branch without `tools/merge-driver.ts` never
names the driver. F4: without `$PERSONAL_GITHUB_TOKEN` both checks use the fetched ref and say "may be stale". F5 compares
blob ids per file of each merge commit's first two parents (octopus merges: first two only). F7 reads fetched refs only.

Pre-mortem (this lane):
- F2: a retry under the lock waits for other runs' TIMING checks; a busy machine makes the run longer, never greener. MARGIN lines must be read.
- F3: an unconfigured clone merges these files as text with no warning at merge time; the gate's `pushed` row WARNs on it.
- F3: never-drop means a row deleted on one side comes back; delete again after the merge.
- F5 WARN, not FAIL: a reviewer must read it; a fold agent can ignore it. Promote to FAIL once it has run a week without false hits.
- F7: a stale fetch misses a new branch; fetch before the gate.

## 10. Built on `bugfix/pipeline-gaps2-1212` (2026-12-12): gaps 10 and 9

| Gap | Where | Behaviour | Tests |
|---|---|---|---|
| 10 missing save | `audit/input-exists.ts`, rule 86 (write, start; also reached by `repin.ts` through its dry-run) | a job whose save is in neither Saves nor `game-copy/harness-saves`, and that no earlier job writes, is a proposal until `PROMOTE_AT`, then a violation | 9 mutants killed |
| 10 left-out jobs | `chain.ts auditSpec`, `queue.ts --dry-run`, `test-audit.ts skipped` | `?--only=a,b&--from=x` reaches the audit; rules 34 and 86 skip the jobs left out | chain.ts 4, test-audit.ts 10 killed |
| 10 vanished Baseline | `input-exists.ts baselineGone`, called by `cleanup.ts gate` | keeps every Baseline save name seen in `game-copy/baseline-saves.json` and WARNs when one is gone; never refuses; names only, no sha | mutants above |
| 9 night chain | `audit/history.ts nightHint` | the rule 34 line at start between 20:00 and 06:00 PHT without `--cutoff` names the flag; it does not refuse, because the backlog scripts pass no `--cutoff` | history.ts 24 killed |

Survivors of the first mutant runs, all real test gaps or a bad mutant, none from the shared-journal fault:
- `vanished baseline forgotten`: the test added one new save for one gone, so the list had the same length and was not written again. The test now adds two.
- `audit() dead` in `input-exists.ts`: its self-check only called `audit()` at a moment that returns nothing. It now checks write and start against a temp save folder (and a new mutant drops the start moment).
- `audit() dead` in `history.ts`: covered by the wiring check in `test-audit.ts`, not by the file's own self-check. Run its mutants with
  `--check "node tools/harness/audit/history.ts --self-check && node tools/harness/test-audit.ts --self-check"`; the default check always reports this one as survived.
- `spec flags dropped` in `test-audit.ts` (found by reading, before its first run): the mutant `[] && skipped(...)` equals the original, and the assert accepted `undefined`. Both fixed.

Backlog check (read-only, `--at start`, queues and pins of set integration-1212b from `merge/integration-1212`, file writes blocked):
20 scripts clean for rules 86 and 34, 0 findings, 0 errors, 0 timeouts; `00-resume-clouded-1208z-r3` names no queue and was not checked.
Positive control: `clouded-1208v-rerun1-1210-1208x3` without its `--only` reports Baseline-Rivervue for `rv-saveload`.
The exit code was 2 for all 20 because of rule 73 (the live chain's own launcher); without the machine and flake rules all 20 exit 0.

**Open, rule 34 proves little for these chains:** `estimate()` falls back to the median of the same run kind and save, and clouded jobs have
`save: menu`, so any repro from the menu gets the median of 24 short menu rows (~4 min). Example: `29-x3rest` has 35 jobs, 143 min by this
estimate and 2310 min by the queue's own timeouts. The history of these jobs is missing too (their rows were in worktrees that are gone).
A clean budget result is therefore not evidence that a chain fits the night. Not changed here: it decides which chains start.

Pre-mortem: the save check trusts names in a job's run block (`writes`), so a job that only mentions a save counts as its writer (miss, never a
false refusal). `PROMOTE_AT` (2026-12-15 12:00 PHT) turns rule 86 into a violation: a chain with a missing save then refuses to start.

## 11. Scoped TIMING on full-timing runs (2026-12-17, branch `bugfix/scoped-timing-1217`, harness tooling only, no game run)

Problem [verified, read in code]: `needsFullTiming` (master/main/HEAD/release/*/fold*/merge*) made every fold, merge and release run
all TIMING checks, one at a time under the machine-wide exclusive lock, so lane gates queued behind them for hours.

Fix: a full-set `selftest-all.ts` run that runs TIMING (full-timing branch, or `--timing`) now reruns only the TIMING checks the diff
reaches; the rest carry their PASS (`selftest-lock.ts timingCarry`).
- Base: the nearest ancestor of HEAD whose tree has a green full stamp with TIMING run (`findCarryBase(..., true)`). A lane stamp with
  TIMING deferred never counts, so a fold of lanes diffs against master's last stamp with TIMING run.
- Selection: `carrySelect` on the diff from that stamp's tree to the start tree (the `--carry` selection: changed scripts, core set,
  import graph, named paths, checks whose inputs cannot be listed).
- Full TIMING when there is no such ancestor, when the diff touches the selftest machinery (`CARRY_MACHINERY`), when the scope step throws,
  or with `--full-timing` (explicit override, runs everything).
- Every PURE and SLOW check still runs. The stamp is not partial, has `timing: 'run'`, `timingCarriedFrom`, `timingCarried` and
  `carryDepth` (so at most 3 scoped or carried stamps in a row, `CARRY_DEPTH`; then a full TIMING run).
- gate-check accepts it on every gate, including the merge to master (the stamp is fresh for every non-TIMING check) and names it in
  the detail.
- Lanes: plain `node tools/selftest-all.ts` (TIMING deferred, accepted by the lane gate). They do not pass `--timing`.

Measured scope (probe against the master stamp, 50 TIMING checks): a docs-only diff reruns 37 and carries 13. 30 of the reruns name the whole
`docs` dir as an input (`planInputs`), so any docs change reaches them. A code-only diff (`tools/registry.ts`) carries 10. Narrowing
those inputs is the next gain (selftest-cache.ts, machinery: its own full run).

### Static review (§11)
- Scope runs only for a full set: `--carry`, `--changed`, `--failed`, `--only` keep their own paths. `isPartial` sees the full selection
  (only `checks` shrinks).
- Pass count adds the carried TIMING checks, the same way `--carry` counts its carried checks.
- Error handling: the scope step has a try/catch that falls back to full TIMING and prints why.
- Self-check (`selftest-lock.ts`): changed file -> its TIMING check runs, unreached check carried, no ancestor -> full, machinery diff ->
  full. gate-check self-check: scoped stamp passes the master-merge gate. Smoke on the branch: `timing: full, all 58 TIMING checks (the
  diff touches the selftest machinery)`.

### Pre-mortem (§11)
- A TIMING check whose timing depends on files it does not name carries a stale PASS. Bounded by `CARRY_DEPTH` and by the same input
  rules `--carry` already trusts. `--full-timing` reruns all of them.
- A LOCAL_ONLY check that was SKIP on the ancestor counts as PASS when carried (same as `--carry`).
- A host with no green full TIMING stamp in history (fresh clone, CI) runs full TIMING, as before.

## 12. Traced TIMING inputs (2026-12-18, branch `bugfix/timing-inputs-narrow-1217`, harness tooling only, no game run)

Problem [verified]: every TIMING check imports shared harness hubs, so its static import-chain inputs name whole `docs`/`tools` dirs; a docs-only diff reran 43 of 63 TIMING checks, a one-line harness change 41 (§11 left it so; first design, narrowing top dirs, only got 43/41).

Fix: a traced check's inputs ARE its read set. `node tools/selftest-trace.ts [--only <check>...] [--stale [--dry]] [--self-check]` runs each TIMING check once under the preload
`tools/selftest-trace-hook.mjs` (fs reads, module loads, git args, node children), under the shared TIMING lock, and saves `tools/selftest-inputs.json`: per check `{ unit, reads: { path: hash } }`
(code reads carry their blob hash, data and dirs ''). `selftest-cache.ts planInputs` uses unit + reads while `traceValid` (unit hash equal AND every code read's hash equal); otherwise the static
inputs again (fail closed). `selftest-lock.ts carrySelect` picks a traced check only by a changed read or CORE, not by a path its source names. The json is not CARRY_MACHINERY (entries validate themselves).
`--stale` retraces only stale or missing entries; ts3-merger runs it after a fold that edits harness code.
Traced [verified]: 47 of 51 TIMING checks. night-run, queue-wiring-selftest, rewind-smoke and publish-public fail under the hook and keep static inputs.
Measured (probe, 63 TIMING checks, before = 43 docs-only / 41 code-only): docs-only diff reruns 19, one-line `tools/harness/queue.ts` 18, one `docs/data/builds.json` row 20.

### Static review (§12)
- A trace only narrows when the entry exists and unit plus code-read hashes match; no entry, edited unit or edited read, broken file -> static inputs.
- PASS-only entries; the hook never changes a check result.
- Self-checks: trace (hook, read set), cache (traced valid / unit edited / read edited / broken file), lock (traced check not picked by name). Mutants on selftest-cache.ts: 5/5 killed.

### Pre-mortem (§12)
- Node children started with a stripped env are not traced; their reads are missed.
- A data file that lists paths can shift the read set without making the entry stale; bounded by CARRY_DEPTH 3, `--stale` after folds and `--full-timing`.
- A check that reads a file only on some runs traces one path.
- 4 checks stay untraced (broad), so they rerun on most diffs.

## 13. Limits of two checks that timed out under load (2026-12-27, branch `bugfix/selftest-limits-1227`, harness tooling only, no game run)

`tools/pr-preflight.ts` (60.5 s) and `tools/selftest/cloudedhouseboats/run.ts` (62.6 s) passed the 60 s default on a machine at 85 to 100% CPU, also in the retry alone. Both now have 180 s in `TIMEOUT_S`. A PURE line may not have a `TIMEOUT_S` entry, so both moved to SLOW (`pr-preflight` keeps the runtime clock trap as SLOW-TRAP). SLOW checks still run on lanes and take no exclusive lock.
The pr-preflight self-check gathered the same two refs four times; it now does so once: 217 to 160 git calls, 23.7 s to 19.3 s at 100% CPU. The self-check of `selftest-all.ts` took 221 s under load, so its limit went from 240 to 420 s.

### Static review (§13)
- The reused gather result is read only: each case spreads it and overrides one field, and neither ref moves between the cases.
- PURE checks run below normal priority, also in the retry alone. SLOW checks run at normal priority.

### Pre-mortem (§13)
- A real hang in one of the two checks now costs up to 180 s, twice with the retry, instead of 60 s.
- Branches cut before this change keep the 60 s limit until they take it.
- The csc run per mutant in cloudedhouseboats is unchanged, so its time grows with each new mutant.

## Folder scans and the incremental scope (selftest-select-1230, 2026-12-30)

Fault [verified]: `selectChanged` picked a suite only when its text named a changed path, so a suite that reads a folder by scan was not picked for a file in it. `mods/ts3fixes/src/Batch588Logic.cs` (lane bugfix/hhnull-early-1230) did not select `waitinglocals`; the fault showed after the merge.

Rule before: core set, the changed script, `<dir>/run.ts` for a changed dir file, and scripts naming a changed path or basename (8+ chars). Rule now: all of that, plus scripts whose `SCANS` globs (tools/selftest-lock.ts), own or inherited through relative imports, match a changed path. It only adds. A scan call in any script under tools, mods or .claude/hooks, with no `SCANS` entry, fails the selftest-lock self-check (an empty entry must sit in a `NO_SCAN` group with its reason; renames are diffed with `--no-renames`) (core set, always runs). old-frames.ts has an entry without a scan call: it builds the working tree through build-fixes.ts.

Cost [verified count, inferred minutes]: a ts3fixes `.cs` change selects 101 checks instead of 8 (of 958 scripts, counted by `selectChanged` over all scripts); `native/ts3native/ts3native.cpp` 45 instead of 23. No per-check times are recorded; at about 1.5 s per check of wall time (recent incremental stamps) that is about 2 more minutes.

Scan trap (tools/selftest-scan-trap.mjs, preloaded by selftest-all into every non-CORE check): listing a tracked folder outside the check's globs (readdir, opendir, glob, cpSync, git ls-files / ls-tree / grep) fails the check, naming script and folder; untracked folders are free. It closes the second-scan gap for code a check actually runs. The audit also fixed verdict.ts (reads its golden set), swap-stack-audit.ts (walks ts3agent) and meteor-target-core.ts (git grep over the whole repo).

Pre-mortem: a scan on a path no self-check executes is not trapped; a child spawned with a from-scratch env is not watched; a suite that reads a folder through a spawned child (not an import) needs its own entry, as old-frames.ts has; a scan call the regex does not know (a shell `find`, a PowerShell listing) passes the check; the imports of broad modules (queue.ts) make many checks inherit globs, which costs time but cannot hide a fault.

Static review: `selectChanged` and `carrySelect` take `scans` as a new optional argument and only add to the result; the stamp format, carry refusal and TIMING deferral are unchanged. Traced checks in `carrySelect` are still picked by their read trace only (unchanged, not audited here). Mutants run by hand on the four new ones: all killed.

## 14. `reserve fixes --at` scan (2026-12-26, branch `bugfix/registry-reserve-scan-1226`, harness tooling only, no game run)

Rule: a slot is free only if no registry row, reservation or ts3fixes source names it, in any local or remote branch tip,
worktree HEAD, stash, index or changed worktree file, and no variable index can reach it. [verified: self-check]

- Rows and reservations come from `docs/registry.md` and `docs/data/registry-reservations.json` of all those places.
  A file absent from a commit is no error; one that cannot be read or parsed stops the reserve. [verified: self-check]
- Every integer literal and constant value in the source refuses its slot, also when the parser cannot tie it to the
  counter array. False refusals (a time in ms, say) are accepted; `check` does not report such numbers. [verified: self-check]
- `--own-branch <b>` must be the current branch. A remote copy is skipped only when it is an ancestor of the branch; after
  a rebase the old remote copy refuses the slots until it is pushed. [verified: self-check]
- Unresolvable commits, broken refs, git read warnings and a prunable worktree with its folder present stop the reserve.

### Pre-mortem (§14)
- [verified: self-check] Fixed: slot constants were merged by name across files (first definition wins), so a used slot could look free (19
  such names on 2026-12-26). Now the file's own definition wins; a name defined only in other files with different
  values counts every value. Two self-check cases fail on the old resolver. DRY scan of 9766-9783 after the fix
  (`--own-branch bugfix/cancelfirst-port-1226`, 523 worktrees, 58 s): no source holds a slot; the only holder is that
  branch's own reservation `fixes-9766`.
- [verified: self-check] Fixed by a second review: `Class.kX`, `c[kX + variable]`, `k[..]` reads and ternary offsets were not seen;
  fix rows with `and` or comma lists were skipped by `--at` and `check`; `--at` with no value allocated a normal block.
  An index with a variable part counts its constant base as used, and `--at` refuses from that base up to the next
  registered block. Every index of the counter array that is not fully constant is printed as a warning with file:line.
- A one-line helper `void F(int i) { c[kX + i]++; }` has its calls resolved. Dry scan after these fixes: 9256, 9257,
  9260, 9265, 9292, 9293, 9298, 915, 919 and 925 are used; no source holds or reaches 9766-9783; 534 distinct
  warnings over all branches; 180 s (58 s before: each source tree is now evaluated more fully).
- Open: the scan matches text; it is not a C# compiler. A slot can still look free when [inferred from the code]:
  - it is only the result of arithmetic the parser cannot follow (`*`, `<<`, a cast, `kX - i`, a helper with more than
    one line) and no literal or constant has its value; an index with no constant part is warned, never refused;
  - a variable index reaches past the next registered block that is not its own;
  - it is named only outside `mods/ts3fixes/src/*.cs`, or only in a tag, an unreferenced commit or an unfetched remote.
- Open: `reserve native|ledger|doc` still read only this worktree and the main checkout. [verified in code]
- [verified: self-check] Fixed: plain `reserve fixes` (no `--at`) ignored `and` / comma rows and the variable-index reach. It now runs the
  same scan and the same check as `--at`: it starts above the highest registered or used slot of the pool and skips
  every block that is taken or in reach. It therefore costs one scan (about 180 s).
- Reach rule for `c[kX + variable]`: from `kX` up to the next registered block (row or reservation) that starts above
  it; with none above, to the end of the block holding `kX`; with neither, 100 slots from `kX` (`OPEN_REACH`), printed
  as a warning. Before this, the last case refused everything above `kX`. An index that runs past 100 slots there is
  not seen.
- Dry scan [verified, 2026-12-26: 4006 commits, 530 worktrees, 222 s with a second scan running]: 9754-9760,
  9763-9765, 9865-9866, 9890-9976 and 9980-9997 (117 slots an earlier version gave out) are all refused. Free from
  9200 up: 9244-9245, 9457, 9464-9519, 9748-9749, 9812, 9814-9829, 9998-9999; free in 6000-6999: 6393-6399, 6401-6419.
- Plain `reserve fixes` starts above the highest taken slot (9997), so it gives 9998 for one slot and says "blocks are
  full" for 5 or 20. Larger blocks need `--at` in a gap above, or a new maintainer block.
- A broken ref, or one prunable worktree whose folder still exists, stops every `reserve fixes` until repaired.
- A worktree whose folder is gone loses its uncommitted slots; its HEAD and branch tip still count.
- A locked worktree with its folder gone still stops the scan.

### Static review (§14)
- `reserve fixes` and `check --worktrees` use the scan; `reserve native|ledger|doc`, `release` and `list` do not.
- Every new failure path throws before the registry lock, so nothing is half-reserved.
- Cost of the per-worktree step: one `git ls-files -v` per worktree; 523 worktrees scanned in 42 s.
