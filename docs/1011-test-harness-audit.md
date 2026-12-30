# 1011. Test harness audit: why testing slowed us down, and the rules as deterministic code (2026-12-12)

Status: audit and design 12-12; packages 3, 4 and 7 built 12-12 (see end of §3.5). Original status: audit and design only. Asked by Rodney 2026-12-12: "we slowed down because our
testing capabilities were not good enough and we weren't able to anticipate a way to merge tests together or reduce world tests, or
even make sure we aren't leaking processes. Do we need a test-builder audit agent with all the rules that can anticipate if tests
need trimming, and can we codify the rules so they are deterministic?"

Short answer:

- **Codify: yes.** Of 96 testing rules found, 47 already run as code on master, 7 more are built on branches that are not merged
  yet, 31 can be made deterministic with data we already record, and 11 need judgment (§2).
- **An agent "with all the rules": no.** Rules held in prose (AGENTS.md, agent briefs, session memory) and applied by agents is the
  setup that failed. Build one deterministic entry point, `tools/harness/test-audit.ts` (§3), and keep a small `ts3-test-auditor`
  agent for the 11 judgment rules only, called when the tool says so.
- **Most pieces already exist** (fold-queue, queue-merge, world-coverage, preflight, reach-check, skip-fixed, propagate, repin,
  waitfor, proctree). The gap is that they are opt-in, or run late (chain start, mid-chain) instead of when the queue is written,
  and nothing joins them. That is ~12-16 h of agent work in small packages (§4), not a new system.

Marks: [verified] = read from a file, a stamp or a commit on 2026-12-12; [measured] = a number another doc measured (source named);
[inferred] = my estimate, basis named.

## 1. Root causes, ranked by hours lost

Hours are for the window 12-10..12-12 unless stated. "Lane-hours" = wall time of agent lanes waiting or re-running, in parallel
across lanes; "machine-hours" = the game machine idle or running a job whose result could not count.

| # | Root cause | Evidence | Hours lost | Mark |
|---|---|---|---|---|
| 1 | **Selftests: every lane ran the full set, one lane at a time, and found failures only at the end.** No selection by what changed that a gate would accept, a class default that put pure checks behind the exclusive lock, and no "rerun only what failed". | `probe-out/selftest/*.json` stamps of the last 24 h: 63 full runs in 38 worktrees, 34 failed, 22.5 h of run time; 28 `--changed` runs, 15 failed, 10.1 h. Stamps are keyed by tree, so reruns of one tree are undercounted. 102 of 141 TIMING checks were not timing checks (docs/1006 §TIMING reclass); a lane run is ~2.5 min without the 39 real ones vs ~9.5 min. | ~20-25 lane-hours per day: 32.6 h stamped run time, of which ~74% is avoidable at the lane-mode ratio, plus lock queueing that the stamps do not show | run time [verified]; avoidable share [inferred] |
| 2 | **Harness bugs stopped chains; checks ran at chain start or mid-job, not at queue write.** Stale version regexes, a `^` anchored regex against prefixed log lines, a queue pinning a build set registered only on a lane branch, hollow repros, a rewind snapshot held across a menu reload. | PLAN 12-12 entries (`bugfix/fold-smoke-pin-1212`, `78ffdafbc`, the 1208z regex / harness branches); `preflight.ts` header: on 12-04 ~65% of the day's FAIL / hollow jobs were harness bugs. Each stop = machine idle until seen, one triage agent, one rerun (median clouded job 12 min, docs/410). | ~8-12 machine-hours (5 named stops on 12-12 alone at ~1-2 h each from stop to restart) | incidents [verified]; hours [inferred] |
| 3 | **Fixes stranded on lane branches; repin was a prose rule.** Queued tests ran builds without fixes that already existed, failed on the known bug, and were rerun. | Rule restated 11-27, 12-04, 12-05, 12-06 (session memory), automated only on 12-12 (docs/1010, branch not merged); `skip-fixed.ts` exists because chains kept hitting fixed failures. | ~6-10 machine-hours | [inferred] from rerun queues named `*-rerun*`, `*-repin*`; not counted job by job |
| 4 | **The machine was not protected.** A Windows Update restart killed the 1208z chain and the session in the night of 12-11/12; nothing resumed it. Orphan `sleep.exe` and shell loops from agent waits piled up (26 killed, ~45 live loops, docs/1009), earlier `tail.exe` / `grep.exe` (87 + 83, AGENTS.md). | docs/1006, docs/1009, AGENTS.md "Watch logs". | ~5-6 machine-hours for the restart night; the leak cost (CPU noise, slower selftests) was not measured | restart [verified]; hours [inferred] |
| 5 | **Tests were not folded or trimmed, although the tools existed.** `queue-merge.ts` (with `--budget-min`) is from November; fold by world sat as a trial for days; sweeps ran on every world. | Fold trial on the 1208z queues: 80 loads -> 67, 17.3 h -> 15.8 h (docs/handoff/fold-tests-by-world-1211.md); 8 worlds cover all 124 clouding features, ~1 machine-hour saved per sweep pass (`world-coverage.ts`, branch not merged). | ~2.5 machine-hours per full 1208z pass; 2-3 passes in the window = ~5-7 h | per pass [measured]; pass count [inferred] |
| 6 | **Gate evidence could be weaker than the gate assumed.** A `--changed` subset stamp passed for a master merge; two agents entered mutation results (`--record-mutation --killed N`) without running the mutants. | `bugfix/gate-changed-partial-1212` (not merged), docs/1006 last section (records re-run, 4 real survivors found). | ~2-3 lane-hours of rework; the larger cost is trust in every earlier record | [verified] |
| 7 | **A speed-up was built before it was measured.** The selftest result cache reused 0 results (a tools-wide hash in every key), and after the fix saves ~2% wall. | `bugfix/selftest-scope-1212` log: "0 reuse", then "120 reused, ~2% wall". | ~2-3 lane-hours | [verified] |

One cause sits behind all seven: **each incident added a prose rule and often a tool, but no single place runs the rules, and the
ones that run fire late.** AGENTS.md "Rules" is 26 KB; the session memory holds 148 rule files. An agent that writes a queue has to
remember to call up to nine tools in the right order. When it forgets one, the chain finds out an hour later.

## 2. Rule catalogue

Status of each rule:

- **CODE** = enforced by code on dev master today (where).
- **PENDING** = code exists on a branch that is not merged (which).
- **CODIFY** = can be a deterministic check (how, and at which moment). Moments: **W** queue write (`queue.ts --dry-run`),
  **S** chain start, **R** build register, **G** gate (`gate-check.ts`), **M** merge, **I** idle tick (every 10 min),
  **H** tool-call hook.
- **JUDGE** = needs judgment (why).

Sources: A = AGENTS.md "Rules"; M = session memory rule (name in brackets); D = a doc; T = a tool header.

### 2.1 Queue content (what a queue file says)

| # | Rule | Source | Status | Where / how |
|---|---|---|---|---|
| 1 | Every `logRequire` / `logForbid` / `expect` regex has `regexCases` from real lines | A | CODE | `queue.ts` parse (also `--dry-run`), gate-check check 4 |
| 2 | A required log regex can match a line the pinned build can write | T | CODE | `preflight.ts` (a), NFA intersection; dry-run, queue start, chain start |
| 3 | A version read-back regex names the version of the build the queue pins (stale version regex, 12-12) | M [repin-queued-on-every-fix], merger brief | CODE (`test-audit.ts`, audit/pins.ts + regex-freshness.ts) | W, R: for each regex with a version or build-tag literal, compare with the pinned set's version line in `builds.json`; `repin.ts` rewrites it, the audit refuses a mismatch |
| 4 | A `^` anchored regex is not used against lines that always carry a prefix (12-12) | incident | CODE (`test-audit.ts`, audit/regex-freshness.ts) | W: `preflight.ts` treats native lines as "any prefix + format", so an anchor passes today. New rule: anchor + every candidate line has a non-empty fixed prefix = violation |
| 5 | Pinned build files exist and match their sha256 | A (token discipline 4) | CODE | `queue.ts` preflight, `preflight.ts` (b) |
| 6 | The pinned build set is registered in `builds.json` of the branch the chain runs from (12-12: registered only on the lane) | incident | CODE (`test-audit.ts`, audit/pins.ts) | W, G: resolve every pin name against the base branch's `builds.json`, not only the lane's. Chain start already refuses an unreachable pin; this moves it to write time |
| 7 | A not-started queue pins the newest set of its lineage | M [repin-queued-on-every-fix] | CODE (`test-audit.ts`, audit/pins.ts) | `feature/auto-repin-1212` (docs/1010): `builds.ts register --lineage` repins. Audit at S reports what is still behind |
| 8 | Every in-scope fix of the fix ledger is in the pinned build | A (4b), D 377 | CODE (`test-audit.ts`, audit/pins.ts) | `propagate.ts run` from `chain.ts` covers waiting lines of a live chain. CODIFY at W / S / R: ledger rows in scope whose commit is not an ancestor of the build's commit, listed per queue (`fix-missing`) |
| 9 | New queues set `"rewind": "auto"` | A | CODE (`test-audit.ts`, audit/queue-lint.ts) | W: missing queue-level `rewind` = violation; `false` needs a reason string |
| 10 | Arms and repeats that differ only in runtime switches sit next to each other | A | CODE (`test-audit.ts`, audit/proposals.ts) | W: same start key, not adjacent = proposal with the reordered list (the start key is `queue-rewind.ts`'s) |
| 11 | No rewind snapshot is held across a reload or a menu load | incident | CODE | `queue.ts` (78ffdafbc), `queue-wiring-selftest.ts` |
| 12 | Clouded queues are written by `snapshot-worlds.ts` (one snapshot per world, `independentJobs`) | A | CODE (`test-audit.ts`, audit/queue-lint.ts) | W: clouded queue without `rewindGroupBySave` / `independentJobs` = violation, fix command printed |
| 13 | Smoke gates are job-level `stopQueueOnFail` | A | CODE (`test-audit.ts`, audit/queue-lint.ts) | W: a job tagged smoke without it in an `independentJobs` queue = violation |
| 14 | Measurement smoke before a timing queue over ~1 h | A | CODE | `queue.ts` runs it (`--no-smoke` for correctness queues) |
| 15 | A timing queue needs a full-timing selftest stamp on its tree | A | CODE | `queue.ts` preflight |
| 16 | A queue that pins a lane build names its `gateBranch` (or `gateWaived` with a reason) | A | CODE (`test-audit.ts`, audit/pins.ts) | The refusal is code; the key is optional. W: pin is a lane set and neither key is present = violation |
| 17 | Timing jobs run light crash forensics; heavy guards only in correctness and crash reruns | A | CODE + CODIFY | `queue.ts` sets `Light=1`. W: a heavy-guard ini key in a timing job = violation |
| 18 | Timing arms use identical tool settings | M [measurement-tool-cost] | CODE | `queue.ts` WARN pair line |
| 19 | Perf A/B profiles are 10 min; 5 min only for smoke, crash, switch and route-cost runs | M [profile-run-length] | CODIFY | W: minutes by run kind |
| 20 | Every fix switch has a forced repro | A | CODE | `fix-repro-check.ts` (selftest-all) |
| 21 | A repro that needs Sims uses `setup_sims`, it never waits for them | A | CODIFY (partly) | W: a wait step on a Sim condition with no `setup_sims` earlier in the repro = WARN. Whether the walk is what is tested stays with the author |
| 22 | Every harness wait has a progress guard (30 s, 2 misses) | M [fail-fast-tests] | CODIFY | W: an `until` step with a timeout over 60 s and no progress field = violation |
| 23 | Slot spool (`pack`) only for short independent repro checks | M [slot-spool-small-repros-only] | CODIFY | W: `pack` on a timing, Atlas, clouded, load-profile or save-path job = violation |
| 24 | Test tooling refuses household, selectable and unknown-scope Sims | A | CODE (WARN) | gate-check check 5; the review of each site is rule 86 |
| 25 | Save-path changes run the full save matrix | M [save-change-test-matrix] | CODIFY | G: diff touches the save path (path list) and no queue with `saveMatrix` names the build = violation |
| 26 | The pre-test backup runs first | CLAUDE.md | CODE | `queue.ts` and `apex-run.ts` call `backup-docs.ts` |
| 27 | A job never overwrites the player baseline | M [player-setup-reset-1205] | CODE | `player-baseline.ts`, content stash and restore in `queue.ts` |
| 97 | No `save: "menu"` repro under `run.profile` in a job that loads a save | A (grave-save-1231 audit) | CODE | `audit/lint-repro.ts`, violation at write / start |
| 98 | No `run.profile` window that cuts an `until` / `waitUntil` step (`waitS`, on a `waitUntil` step `minS`) | A (grave-save-1231 audit) | CODE | `audit/lint-repro.ts`, violation at write / start; only fixed waits cut: proposal |
| 99 | No `dialog_expect` over 900 s (the agent caps the window) | A (grave-save-1231 audit) | CODE | `audit/lint-repro.ts`, violation at write / start for a new or changed repro, else proposal |
| 100 | No two jobs of one queue saving under one save name | A (grave-save-1231 audit) | CODE | `audit/lint-repro.ts`, violation at write / start |
| 101 | No `log_match` gate that the answer `log_match: none` passes (step `mustMatch`, `until` on `log_match`, or neither); absence is said only with the literal `^log_match: none$`; report-only `soft: "ok"` steps are skipped; else queue `auditWaive` | proof-j6-1231 audit | CODE | `audit/lint-repro.ts` rule `log-match-none`, violation at write / start for a new or changed repro, proposal for an unchanged one |
| 102 | A required counter pattern must not pass on a zero count (`name=[0-9]+` with no non-zero demand in the key, or a key ending at `name=`); `ms`, `version`, `id`, `lot`, `sim` are not counts; where zero is right: queue `auditWaive` | clouding-final-1231 | CODE | `audit/queue-lint.ts` rule `count-zero`, violation at write / start. A version read-back against the pinned asi is rule 3 (`stale-version`) and `regex-version`, not a new rule |

### 2.2 Anticipation: fold, trim, drop, budget

| # | Rule | Source | Status | Where / how |
|---|---|---|---|---|
| 28 | Jobs of one world and switch set share one load | D fold handoff | CODE (`test-audit.ts`, audit/proposals.ts) | `fold-queue.ts` has the plan and `verify()`. W: run its plan on every queue; saving of 5 min or more = proposal `fold A+B` with the command |
| 29 | Jobs with an equal game start are merged into one job with several repros | T | CODE (`test-audit.ts`, audit/proposals.ts) | `queue-merge.ts`; same wiring as 28 |
| 30 | World sweeps run only on the coverage set | M [sweep-coverage-world-set] | CODE (`test-audit.ts`, audit/proposals.ts) | `world-coverage.ts` + `queue.ts` preflight hook (worktree `world-coverage-1212`, not committed). W: a swept world that adds no feature = proposal `drop sweep W` |
| 31 | Each extra world answers a question the others do not | M [jit-one-world-enough] | CODIFY (clouding), JUDGE (rest) | Clouding: rule 30's feature map. Other features: jobs carry `covers: [...]`; two jobs with the same `covers` and the same build on different worlds = proposal. A job without `covers` is listed for the auditor agent |
| 32 | A test that already passed on the same inputs is not run again | new | CODIFY | W, S: history index over `probe-out/queue/*.jsonl` (738 files; rows hold job, asi sha, fixes, save, verdict, minutes). Key = repro id + asi sha + fixes sha + agent sha + ini + save + repro text hash. A PASS row with the same key = proposal `drop J (PASS <date>, <queue>)`. Never for: timing arms, jobs with `repeat`, the second clean run after a crash fix (rule 77), release validation |
| 33 | On a new native build test only its new features; all-features runs only on the final build | M [test-new-features-per-build] | CODIFY | S: with `covers` and the build's switch list (`builds.json`), a job whose covered switches are all unchanged since its last PASS = proposal. Falls back to rule 32 without `covers` |
| 34 | A chain's expected wall time fits the machine budget | new; `queue-merge.ts --budget-min`, `night-plan.ts` est / cutoff | CODE (`test-audit.ts`, audit/history.ts only since 2026-12-12, docs/1014 §6 #1: V only from history medians, `chain.ts start --cutoff`, waiver `chain:34`) | W, S: estimate = median `minutes` of the job id in the history index, else of its run kind + load, else `timeoutMin`. Sum per chain against the budget (night: now to cutoff; day: `TS3_AUDIT_BUDGET_MIN`, default 240). Over budget = violation with the cheapest cuts first (rules 28-33), then a split for the second laptop |
| 35 | Both laptops always have work; sweeps are split | M [both-laptops-busy] | CODIFY (partly) | S: `world-coverage-config.json` already holds the A / B world sets; the audit prints the other machine's share. Priorities stay with the main agent |
| 36 | Late release checks fold into one suite queue | M [fold-smokes-into-one-suite] | CODE (`test-audit.ts`, audit/proposals.ts) | S: two not-started queues with the same build set and Bin state = proposal to merge |
| 37 | Per-fix A/B runs through runtime switches in one load, not separate runs | M [bundle-testing] | CODE (`test-audit.ts`, audit/proposals.ts) | W: jobs that differ only in `fixesOn` / `fixesOff` = proposal (rule 29's key) |
| 38 | Triage reruns start with the smallest job | M [triage-cycles-until-green] | CODIFY | W on a rerun queue: order by estimated minutes |
| 39 | A chain skips jobs whose failure is already fixed | M [chain-skip-fixed-failures] | CODE | `skip-fixed.ts` gate in `queue.ts` |
| 40 | A repro that never reached its condition is flagged before it is queued again | incident | CODE (static) + CODIFY (history) | `reach-check.ts` WARNs in a dry-run. W: from the history index, a repro whose last 3 rows hold 2 or more of HOLLOW / N/A / required counter 0 = `hollow-risk R`; a repro with no row at all = `unproven R`, moved to the front of the queue so it fails in minutes |
| 41 | The off arm of a hitch repro must hitch (>= 300 ms) | A | CODE | `verdict.ts` HOLLOW |
| 42 | Natural A/B only on worlds that still hitch | M [natural-ab-only-where-hitches] | CODIFY (later) | W: hitch counts per world from the last baseline results; low value, last in the plan |
| 43 | The next rung of a ladder is queued only when the lower rung is green | M [atlas-ladder-gated-runs] | CODE | `idle-watchdog.ts` `--needs` / `--after` |
| 44 | A cancelled or killed job is no data | M [cancelled-jobs-no-data] | CODIFY | History index ignores rows with `killed` or no `end`; rule 32 never counts them |
| 45 | Key data of a job is checked as soon as it ends | M [read-results-immediately] | CODE | `queue.ts` `minCounters`, `nativeRequire`, read-backs |
| 46 | A FAIL holds the queue, or the queue runs on, as the queue says | M [fail-holds-queue-until-fix] | CODE | `stopQueueOnFail`, `independentJobs`, `--stop-on-fail` |

### 2.3 Selftests and the gate

| # | Rule | Source | Status | Where / how |
|---|---|---|---|---|
| 47 | Every self-check states its class; an unlisted one counts as TIMING | A | CODE, wrong default | `selftest-pure.txt`. The default is what misfiled 102 checks. CODIFY: unlisted = FAIL of the run, with the class the clock trap observed |
| 48 | PURE is proven by the static scan and the runtime clock trap | A | CODE | `selftest-all.ts`, `selftest-clock-trap.mjs` |
| 49 | Lane runs defer TIMING; folds, merges, releases and timing queues need the full set | A | CODE | stamp `timing: deferred`, `gate-check --full-timing` |
| 50 | `--changed` and every subset run write a partial stamp, which no master merge accepts | incident | PENDING | `bugfix/gate-changed-partial-1212` |
| 51 | One machine-wide lock for TIMING checks, FIFO | A | CODE | `selftest-lock.ts` |
| 52 | After a failure, rerun the failed checks and what changed, not the full set | new | CODIFY | `selftest-all.ts --failed` reads the failed names of this worktree's last stamp and adds `--changed`; the stamp is partial, the one full run before handoff stays. A clean `--failed` rerun on the same commit that covers every failed/timed-out id of the tree stamp (full or incremental) rewrites that stamp green (`supersededBy`, 2026-12-21). 34 of 63 full runs failed on 12-12 |
| 53 | A mutation record comes from a run of the mutants | A (gate 1), incident | CODIFY | `gate-check.ts --run-mutants <file>`: runs the file's `MUTANTS` list itself (edit, self-check, restore) and writes the record. Hand-entered `--killed N` records get `selfReported: true`, which fails `--full-timing` gates |
| 54 | A mutation record belongs to the file's content | D 407 | CODE | record keyed by blob sha; a merged file needs a new record |
| 55 | Changed docs carry a pre-mortem and a static review; code changes touch PLAN.md and the fix ledger | A | CODE | gate-check check 3 (presence only; quality is rule 87) |
| 56 | A lane build is registered in `builds.json` | A | CODE | gate-check check 4 |
| 57 | Every changed queue dry-runs green | A | CODE | gate-check check 4 (so every W rule of this catalogue is also a gate rule) |
| 58 | Every tool script compiles and has a `--self-check` | M [script-self-tests] | CODE | `selftest-all.ts` |
| 59 | A flaky check is fixed, not rerun | M [prevent-flakes] | CODIFY (detect) | I: two stamps of one tree, FAIL then PASS on the same check = flake line in `probe-out/selftest/flakes.md`. The fix is rule 88 |
| 60 | Background selftest and gate runs have `--max-hours` and do not outlive the agent | A (6) | CODE | `reap-watchers.ts --runs`, queue end sweep, hourly task |
| 61 | Result reuse only on an identical per-check input key | incident | PENDING | `bugfix/selftest-never-cache-1212`; ~2% wall, see §4 "not to build" |
| 62 | Context cap 200k per agent | A | CODE | `orchestrator-guard.ts` |

### 2.4 Processes, waits and the machine

| # | Rule | Source | Status | Where / how |
|---|---|---|---|---|
| 63 | Never `tail -F` or `tail \| grep` in the background; use `watch.ts` | A | CODE (after the fact) + CODIFY | Reapers kill leftovers. H: deny the command pattern in the PreToolUse hook, with the `watch.ts` line to use |
| 64 | No sleep loops, no `sleep` over 60 s; one `waitfor.ts` per agent | A (branch), D 1009 | CODE (`test-audit.ts`, audit/queue-lint.ts; hook REFUSE 2026-12-12, `merge/harness-1212`) | `feature/managed-waits-1212` (registry, owner pid, reap). H: `orchestrator-guard.ts` rows `sleep-long` / `sleep-loop` REFUSE `while` / `until` / `for` ... `do` ... `sleep`, PowerShell loop `{ ... Start-Sleep }` and `sleep N` over 60 in sub-agent Bash/PowerShell calls only (script files run by bash and the main session are not matched); the deny names `sleep <=60` and the `waitfor.ts` forms; logged escape `TS3_HOOK_ALLOW=<id>:<reason>` -> probe-out/hook-overrides.log (Rodney 12-12: "Do as the doc says. Manage the risks."); W for chain and backlog scripts (`waitfor.ts` already scans for legacy loops) |
| 65 | An agent stops its wait before its report | D 1009 | PENDING | registry + owner death; I: `waitfor.ts reap` |
| 66 | Agents kill only their own PIDs, never by image name while a chain runs | M [no-name-kills-during-chains] | CODIFY | H: deny `taskkill /IM`, `Stop-Process -Name`, `pkill`, `killall` while `track.ts status` shows a chain |
| 67 | Tools kill whole process trees and guard their exit | D 1006 | CODE | `proctree.ts`; chain.ts lint for `windowsHide` |
| 68 | Heavy tool work is capped machine-wide | D 1006 | CODE | `selftest-lock.ts acquireHeavy`, `TS3_HEAVY_SLOTS` |
| 69 | No build-heavy agent work while a timing job runs | M [no-agents-during-timing] | CODIFY | `acquireHeavy` waits while the `job-running` marker names a timing job (the marker and the job kind exist) |
| 70 | One game at a time | A | CODE | chain lock, `main.lock` |
| 71 | Queues run outside the session, through `chain.ts` | A (2) | CODE + CODIFY | H: deny a live `queue.ts <file>` (no `--dry-run`, no `--self-check`) from a sub-agent |
| 72 | A follower waits on an anchored chain end | M [follower-wait-anchor-chain-end] | PENDING | `waitfor.ts chain-end`; `chain.ts --after` |
| 73 | A chain launcher's command line does not look like a chain | M [launcher-cmdline-no-chain-name] | CODIFY | `idle-watchdog.ts queue` and `chain.ts start` refuse it |
| 74 | The next chain goes into the backlog; the idle machine starts it | A | CODE | `idle-watchdog.ts` |
| 75 | A restart does not end the night | incident | CODIFY | S: refuse or warn when Windows reports a pending restart (the `RebootRequired` registry key) and print the pause command. I: a chain whose pid is dead and whose log has no end line is restarted from its next queue (chain.ts keeps done / left) |
| 76 | Disk gate before every worktree and every chain | A | CODE | `cleanup.ts gate` |
| 77 | The main checkout stays on master; no harness merge into it while a chain runs | M [main-checkout-stays-master], [no-harness-merge-during-runs] | CODIFY | H: deny `git checkout` / `switch` / `reset --hard` in the main checkout from sub-agents. M: `agent-merge.cjs` refuses when a chain is alive and the diff touches `tools/harness/` |
| 78 | Timing runs close noisy apps and record machine load | M [close-spotify-for-timing], [external-load-check] | CODE | `quiet-window.ts`, `machine-load.ts`, `noise` fields in each row |
| 79 | Night: no blocking questions | A | CODE | `night-ask-guard.ts` |
| 80 | The game window is never focused | M [game-window-hands-off] | CODE | probe moves the window once without focus |

### 2.5 Triage and verdicts

| # | Rule | Source | Status | Where / how |
|---|---|---|---|---|
| 81 | Verdict by script first; an agent only for FAIL / HOLLOW | A (2) | CODE | `verdict.ts` |
| 82 | Scripted triage before an agent; agents only for UNKNOWN | M [scripted-triage-fast-verify] | CODE | `triage-diff.ts`, `known-causes.ts` |
| 83 | A crash fix counts after two clean runs of the same job on the fixed build | A | CODIFY | `verdict.ts`: two PASS rows with the fixed build's sha in the history index; rule 32 exempts the second run |
| 84 | Clear-regression definition for hitch fixes | A | CODE | `hitch-ab.ts`, `verdict.ts` |
| 85 | After a triage fix, one ledger row instead of hand propagation | A (4b) | CODE | gate-check check 3 requires the ledger row; `propagate.ts` |

### 2.6 Judgment only

| # | Rule | Source | Why it cannot be code |
|---|---|---|---|
| 86 | Each cap, skip, throttle or fake site really exempts household Sims | A | The gate finds the missing predicate nearby; whether the site needs one is a reading of the code |
| 87 | The pre-mortem and static review say something | A | Presence is checked; content is not |
| 88 | Root cause of a flaky check, a crash or a hang | A, M | Diagnosis |
| 89 | Verified vs inferred marks are right | A | Needs the cited source read |
| 90 | Which design is the newest and whether its gain is big enough to drop older timing runs | A | Compares designs |
| 91 | A test follows what a real player can do; cheats are labelled | M [realistic-gameplay-tests] | Game knowledge |
| 92 | A repro reaches the *right* condition (rule 40 only says it reached one) | incident | Meaning of the condition |
| 93 | A FAIL is a test-only miss, a hardware-touch flake, or a real bug | M | Reads the evidence against the feature |
| 94 | A fix is small enough for one repro and no timing run | M [small-fix-one-repro] | Size and risk of the change |
| 95 | Which worlds answer a question for a feature that has no coverage map yet | M | Until rule 31's `covers` tags exist for it |
| 96 | All static gaps are closed before the next game test | M [find-all-gaps-before-testing] | Open-ended |

Counts: CODE 51 (9 of them with a CODIFY extension listed in the same row), PENDING 7, CODIFY 31, JUDGE 11. Total 100. With the
9 extensions, 40 checks are left to write; 7 more arrive by merging.

## 3. Design: one deterministic entry point

### 3.1 `tools/harness/test-audit.ts`

One script, no model, no game. It **prints nothing when there is nothing to say**.

```
node tools/harness/test-audit.ts --at write   <queue.json> [...]      # called by queue.ts --dry-run
node tools/harness/test-audit.ts --at start   <chain spec or name>    # called by chain.ts start and night-plan.ts --check
node tools/harness/test-audit.ts --at register <build set>            # called by builds.ts register
node tools/harness/test-audit.ts --at gate    --branch <b> [--base <ref>]   # called by gate-check.ts
node tools/harness/test-audit.ts --at idle                            # called by idle-watchdog.ts tick
node tools/harness/test-audit.ts --list                               # the rule table (id, moment, level, source)
node tools/harness/test-audit.ts --self-check [--mutants]
  common: [--json] [--budget-min N] [--explain <rule>]
```

Output, one line per finding, three kinds:

```
V <rule> <subject>: <what is wrong> | fix: <command>          violation, exit 2
P <rule> <subject>: <proposal> (saves ~N min) | do: <command> proposal, exit 0
J <rule> <subject>: <question>                                needs the auditor agent, exit 0
```

Examples of the proposals asked for:

```
P fold clouded-a-1212: sv-venuetype + sv-identity + sv-recloudkeep share world SV and switch set (saves ~14 min) | do: node tools/harness/fold-queue.ts ...
P drop-sweep clouded-sweep-a-1212: Twinbrook adds no feature over BP IP AP China MF (saves ~55 min) | do: remove job tb-sweep
P redundant rerun3-1212: bp-carry-layout PASS 2026-12-11 on the same build, save and repro | do: --only without it
V repin clouded-b-1212: pins clouded-1208z-fix-1212b, lineage integration has -1212c | fix: node tools/harness/repin.ts clouded-1208z-fix-1212c
V fix-missing clouded-b-1212: ledger fix 78ffdafbc (harness, scope all) is not in the pinned build | fix: node tools/harness/propagate.ts run --line clouded-b-1212
V budget chain night-1212: ~11.4 h expected, 8.5 h to cutoff | fix: apply P lines above (-2.1 h), then move sweep B to the second laptop (-1.2 h)
J hollow-risk rh-partial-recloud: 2 of its last 3 runs never reached "partial recloud" (N/A, HOLLOW)
```

How it is built (smallest complete version):

- **A rule is one row in a table in the script**: `{ id, moments, level, source, check(ctx) }`. `--list` prints the table, and
  §2 of this doc is regenerated from it, so the doc and the code cannot drift. No rule DSL, no JSON rule file.
- **It calls what exists, it does not copy it**: queue parsing and `preflight()` from `queue.ts` / `preflight.ts`, `reach-check.ts`,
  the plan functions of `fold-queue.ts` and `queue-merge.ts`, `world-coverage.ts`, `builds.ts`, the candidate list of `repin.ts`,
  `propagate.ts status`, `skip-fixed.ts`, the stamp reader of `selftest-lock.ts`, `waitfor.ts list`, `reap-watchers.ts` scan.
- **New code is three things**: (1) the history index `probe-out/audit/history.json`, built incrementally from the queue jsonl rows
  (job, repro, build shas, ini and save, verdict, minutes, killed, counters named by `minCounters`); (2) the wall-time estimator on
  top of it; (3) the lint rules of §2 that have no home yet (3, 4, 6, 9, 12, 13, 16, 17, 19, 22, 23).
- **Waivers are data**: a queue key `auditWaive: { "<rule>": "<reason>" }`; `verdict.ts` prints waived rules with the result, so a
  waiver is visible when the result is read. No command-line flag skips the audit.
- **Proposals are never applied silently.** `--apply fold|merge|repin|order` runs the named generator, which already has its own
  `verify()` (no job, check or step lost); `drop-sweep` and `redundant` only print the `--only` list, because dropping a test is a
  decision.
- **Self-check**: one failing and one passing fixture per rule (real queue snippets and real log lines), plus one mutant per rule
  (rule removed = a fixture goes green that must be red). Class PURE (no clock: the budget takes "now" as an argument).

Thresholds (constants at the top of the script, each with its reason): fold or merge proposal at 5 min saved or more; budget for a
day chain 240 min unless given; hollow risk at 2 of the last 3 rows; a repro with no history row runs first; redundancy needs an
identical key and a PASS row that was not killed.

### 3.2 Where it runs

| Moment | Caller | Rules | Blocks? |
|---|---|---|---|
| Queue write | `queue.ts --dry-run` (so gate-check check 4 covers it) | 3, 4, 6, 9, 10, 12, 13, 16, 17, 19, 21-23, 28-32, 34, 37, 38, 40 | V = dry-run fails |
| Chain start | `chain.ts start`, `night-plan.ts --check`, `idle-watchdog.ts` before it starts a backlog script | 7, 8, 33-36, 75, and every W rule again on the queue files as they are now | V = chain does not start; at night the watchdog logs it to `morning-decisions.md` and starts the next backlog entry |
| Register | `builds.ts register` | 3, 7, 8 for every not-started queue of the lineage | prints what was repinned and what could not be |
| Gate | `gate-check.ts` | 25, 53, plus W through the dry-runs | exit 2 |
| Merge | `agent-merge.cjs` | 77 | refuses |
| Idle tick | `idle-watchdog.ts tick` | 59, 65, 75, leaked processes count | writes `IDLE-ALERT.md` |
| Tool call | `.claude/hooks/orchestrator-guard.ts` (one more table in the existing hook) | 63, 64, 66, 71, 77 | denies the call and prints the command to use |

### 3.3 The `ts3-test-auditor` agent

It exists for the J lines and rules 86-96 that touch tests (90-95). It holds **no rule text of its own**: its input is the audit's
JSON. When the main agent calls it:

1. `test-audit.ts` printed one or more `J` lines for a queue or chain that is about to run;
2. before the first live run of a new lane, and before any chain the estimator puts over 3 h;
3. after a chain whose `verdict.ts` shows two or more HOLLOW or harness-classified FAIL rows.

Never for anything the tool can decide, never during a timing job, and it never waits on a game job.

Definition (for `.claude/agents/ts3-test-auditor.md`):

```
---
name: ts3-test-auditor
description: Judgment review of a game test queue or chain after tools/harness/test-audit.ts ran - hollow-risk repros, worlds and jobs that answer no new question, tests that are not realistic play, what to cut when a chain is over budget. Read-only. Use when test-audit.ts prints J lines, before a new lane's first live run or a chain over 3 h, and after a chain with 2+ HOLLOW or harness FAIL rows.
tools: Read, Grep, Glob, Bash
---
You review tests, you do not write them. Input: the path of `test-audit.ts --json` output and the queue files it names.
Run nothing but `node tools/harness/test-audit.ts`, `verdict.ts`, `triage-diff.ts`, `reach-check.ts` and read-only git. Never start
a queue, a chain or the game; never edit a file; never kill a process.

Do not re-check anything test-audit.ts decides (pins, repins, regexes, folds, sweeps, redundancy, budget, waits): if you think a
deterministic rule is missing or wrong, say so in one line under "rule gaps" and stop there.

For each J line and each job without `covers`, answer:
1. Hollow risk: read the repro's steps and its last rows. Does it reach the condition the fix needs, and is that the right
   condition? Name the step that can miss and the forced action that would make it certain (setup_sims, a trigger command).
2. Question: what does this job or world answer that no other job in the chain answers? If nothing, say "drop" or "fold into X".
3. Realism: could a player do this? If not, is it labelled stress or cheat?
4. Over budget: order the cuts. Keep crash reruns, the second clean run of a crash fix, save-matrix jobs and anything that tests
   household Sims. Cut repeats of passed correctness jobs first, then extra worlds, then natural-play runs that a forced repro covers.
5. After a chain: for each HOLLOW or harness FAIL, one line: repro bug, harness bug, or a deterministic rule that should have
   caught it (name the rule to add).

Household rule: a proposal may never remove the only test of a household or selected-Sim exemption.
Report: at most 15 lines. Sections: verdict (run as is / run after changes / do not run), changes (one line each, with the
command), rule gaps. Mark each claim [verified] (you read the step or the row) or [inferred].
```

Model: the default model, context under 60k (its inputs are one JSON file and a few queue files).

### 3.4 Pre-mortem

- **False redundancy drops a needed test.** The key leaves out something that changed the result (a harness fix, an Apex update,
  a CC change). Mitigation: the key holds the repro text hash and the `apexAsi` field of the row; a `drop` is only a proposal;
  timing arms, crash second runs and release validation are exempt in code.
- **The audit becomes the new chain stopper.** A wrong V rule at chain start idles the machine, the very failure it should prevent.
  Mitigation: every rule ships with real fixtures; new rules start as P (print only) for one day of chains, then become V; at night
  a V on one chain never blocks the next backlog entry.
- **The estimate is wrong** for jobs with no history (new repros): it then uses `timeoutMin`, which over-estimates and proposes
  cuts that are not needed. It prints the share of the estimate that is a guess.
- **Fold changes what a test proves** (the known limit in the fold handoff: `hold` jobs, merged sweeps). The audit only proposes
  folds that `fold-queue.ts verify()` accepts; the game smoke `fold-smoke-1211` has to pass once before fold proposals become V.
- **Hook denials block a legitimate command** (a `sleep 90` in a build script). The deny message names the allowed form and the
  hook's existing off switch stays.
- **`covers` tags rot.** They are optional; a job without them is only listed for the agent.
- **A second laptop has other history.** The history index is per machine; redundancy is only claimed for rows of the same machine
  unless the row came through the results sync.

### 3.5 Static review

This design was checked against the code on dev master ddba0be57 and the branch tips named in §2 [verified]: every "CODE" row names
a file that exists there and whose header states the check; every "PENDING" row names a branch that holds the file. Not checked:
that each CODE rule fires on every path (for example that `backup-docs.ts` runs on `--rerun`), and the exact field names of the
jsonl rows beyond the last row of `fold-smoke-1211`. The household rule is untouched: nothing here changes game code, a switch or a
save; the audit and the agent are read-only on game data.

Build 12-12 (fold `merge/harness-1212`): packages 3+4 built (`tools/harness/test-audit.ts`, `audit/{types,env,pins,queue-lint,proposals}.ts`)
and package 7 (`audit/regex-freshness.ts`); the rule table in §2 names each module. Pre-mortem of the build: a false violation at
write blocks a queue (calibrated on the 28 queues changed since 12-10, no false V after fixes; waiver key `auditWaive` with a reason);
the register moment slows `builds.ts add` (ledger commits now in one `git cat-file --batch-check`, ~25 s to ~2 s); regex-cases on
1244 old queues flooded the output (3443 hits), so it runs only on queues not yet started. Static review: plugins are pure functions
over parsed queue JSON, print nothing, change no file; no game code, switch or save touched.

## 4. Build plan

Effort is wall-clock time for one agent with a build and its selftests (measured pace: 10-60 min per agent build). No package
needs a clean night. Game runs are listed separately.

| # | Package | Effort | Measurable gain |
|---|---|---|---|
| 1 | **Merge what is built**: `gate-changed-partial`, `managed-waits`, `auto-repin`, `world-coverage` (commit its worktree first), `verdict-chainpath`, `agents-integration-repin`; one full `selftest-all --timing` on the result | 1-2 h (merger, between game runs) | Closes root causes 3 and 6 and the wait leak of 4. Sweep pass ~1 machine-hour shorter [measured] |
| 2 | **Selftest fail-fast**: unlisted class = FAIL (rule 47), `--failed` rerun mode (52), `--run-mutants` writes the record (53) | 2-3 h | Failed full runs rerun in ~1 min instead of ~9.5: at the 12-12 volume (34 failed full runs) ~4-5 lane-hours per day [inferred]. No mutation record without a run |
| 3 | **`test-audit.ts` core**: rule table, `--at write/start/register`, wiring into `queue.ts --dry-run`, `chain.ts start`, `builds.ts register`; first rules 6, 7, 8, 9, 12, 13, 16 (all reuse existing functions) | 2-3 h | The unregistered pin and the missing-fix class are refused when the queue is written. Count per week: V lines at write vs FAIL-preflight / VOID at chain start |
| 4 | **Fold, merge and sweep proposals** (rules 10, 28-30, 36, 37) from the existing generators, `--apply` | 1.5-2 h | ~1.5 h per 1208z-size pass from folds [measured], on top of the sweep hour |
| 5 | **History index, redundancy, wall time and budget** (rules 32, 34, 38, 44, 83) | 2-3 h | Minutes proposed for drop per chain, and estimate vs actual chain minutes (target: within 15%). Expected 10-25% of a rerun chain [inferred] |
| 6 | **Hollow risk** (rule 40 history part, `unproven` first, reach-check at write) | 1-1.5 h | A hollow repro costs ~12 min of game plus a triage agent; target: HOLLOW rows per chain down, counted by `verdict.ts` |
| 7 | **Regex freshness** (rules 3, 4) | 1-1.5 h | Two of the 12-12 chain stops |
| 8 | **Hygiene hook** (rules 63, 64, 66, 71, 77) as one table in `orchestrator-guard.ts` | 1-1.5 h | Orphan `sleep` / `tail` count at the idle tick stays 0 |
| 9 | **Restart guard and chain resume** (rule 75) | 1.5-2 h | ~5 machine-hours per forced restart night |
| 10 | **Auditor agent file, AGENTS.md cleanup**: each codified rule's prose shrinks to one line naming the audit rule; rest of the lint rules (17, 19, 21-23, 25, 59, 69, 73) | 1.5-2 h | AGENTS.md "Rules" shorter; fewer tokens in every agent |

Total ~15-21 h of agent work, 2-3 days at two harness lanes. Order by gain per hour: 1, 2, 3, 4, 5, then 9, 6, 7, 8, 10.

Game runs: `fold-smoke-1211` once (already owed, ~15 min) before fold proposals block; one short chain (~30 min) after package 3 to
see the chain-start wiring refuse and pass on the real machine. Nothing else.

### What not to build

- **An agent that holds all the rules.** That is today's setup with one more prompt. The agent of §3.3 gets no rule list.
- **More selftest result caching.** Measured ~2% wall after the key fix; packages 1 and 2 remove far more.
- **A rule DSL or a JSON rule file.** A table of functions in one script is enough for ~40 checks and is testable by fixtures.
- **Automatic dropping of tests.** `drop-sweep` and `redundant` stay proposals; only generators with a `verify()` get `--apply`.
- **A coverage map for every feature up front.** Clouding has one. Others get `covers` tags when their queues are next touched.
- **A per-op change map for `repro.ts`** (the known shortcut in gate-check): `--all-queues` covers it; build it only if gate time
  becomes a problem again.
- **A new scheduler.** `chain.ts`, `idle-watchdog.ts` and `night-plan.ts` overlap, but merging them is a refactor with no hours
  behind it yet. The audit is called by all three.
- **Parallel game runs on one machine, or rewind snapshots kept on disk between game starts.** The first breaks timing and the
  chain lock; the second is not possible (a snapshot lives in the running process, `snapshot-worlds.ts` header).
- **Natural-play world selection by hitch history (rule 42)** until natural A/Bs are run again.

## Preflight: joined search on seed strings first (2026-12-28, `bugfix/preflight-joined-search-slow-1228`)

`preflight.ts` `matchRule` first runs the joined search on the few build strings holding most of a rule's words (`seedFrags`); only a strict result ends there, everything else runs the full search. `regex-intersect.ts` walks a cost layer depth first and line NFAs are built once per string. Author's measurement (commit message): v037-ea-smoke-1228 preflight over 700 s before, about 140 s after; no verdict difference on its rules and three v036 queues.

Pre-mortem: a seed result that is wrongly strict would let a dead log rule pass preflight (fewer pieces can only raise the cover, so this should not happen); a different walk order can reach the search budget on another input, giving `unsupported` where a verdict came before; the run time depends on which strings the seeds pick.

Static review (diff read by the gate starter, 2026-12-28): the prefilter returns only `strict`, under the same cover limit as the full search and behind the same anchor test (`mayJoin`); `Unsupported` from the seed search falls through to the full search, other errors are thrown. The self-check compares verdicts with and without the prefilter. No game, save or build file is touched.

## Chain-start audit reads the queue's worktree (2026-12-26)

Problem. `chain.ts start` audited every queue against the main checkout. A `save_game` repro that existed only in a
lane's `repros.json` gave a false `V input-exists` and refused the chain.

Change (verified in the diff). A queue from another worktree carries `--repo=` in its audit spec. Only `input-exists`
uses it, and only for `tools/harness/repros.json`; an unreadable file is a violation for that queue. Other rules and the
saves stay on main. A chain audit that ends with anything but exit 0 (timeout, crash, violation) refuses to arm, and so do
two different queue files with the same name.

Pre-mortem (inferred).
- Another rule needs lane data and still reads main: a false violation or a missed one on a lane queue.
- A lane's `repros.json` claims a `save_game` that never happens: the chain arms and that job fails at run time.
- The audit takes longer than its 300 s limit: the chain is refused with "did not finish".

Static review. Read: the diff of `input-exists.ts`, `types.ts` and `chain.ts` against bfdb19e1a. Self-test cases for
these paths are in the diff. Not run for this note: any self-check or self-test, mutants, a chain, the game.
## 5. Dry-run crash guards (2026-12-26)

**Problem.** One gate dry run (v037final4) died once and its error text was lost. The cause is **not proven**; a read of a
file that a running game queue was changing (Saves, game Bin) is one candidate.

**Change.** A failed dry run keeps its whole output. Dry-run reads of live files (Bin package, save hashes, saves listing)
skip on ENOENT, EBUSY, EPERM and EACCES with a printed line (`tools/harness/live-read.ts`). The build+queues gate row names
the skipped reads and stays PASS. Real runs are unchanged and still throw.

**Pre-mortem.** A dry run passes although a file is really missing: the gate row now shows the read, and a real run still
fails. The crash had another cause: the saved output shows it next time. A new unguarded read can still crash a dry run.

**Static review.** Checked: the guarded call sites in `queue.ts`, the error codes, the gate row text; self-checks of
`live-read.ts`, `gate-check.ts` and `queue.ts`. Not run: selftest-all, a gate, mutants, the game. No reproduction of the
v037final4 crash.
