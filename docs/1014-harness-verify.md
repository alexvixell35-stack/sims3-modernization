# 1014. Independent check of the test harness build against docs/1011 (2026-12-12)

Read-only check of dev master 29b0de4a9 (after `merge/harness-1212`). No game run, no code change. Everything below is
**[verified]** by a command run on that tree unless it says [inferred] or "not checked". Scratch outputs were not kept.

How it was checked: `test-audit.ts --list`, `--self-check --mutants` (18 fixtures, 19 of 19 mutants killed), the self-check of every
`audit/*.ts` module (all pass), `--at write` on the 28 queues changed since 12-10, `--at start` on three of them, a hand-made
queue and chain script with known violations (with `TS3_AUDIT_NOW_MS` after the promotion date), 18 own mutants on the modules
that have no mutant list, the hook table called with 30 command lines, the mutation records in `probe-out/mutation`, and
`git diff ddba0be57 HEAD` for AGENTS.md and the file list.

## 1. Summary

- The core works: the pin, queue-lint, timing-lint and proposal rules fire on a bad queue, exit 2, and their tests kill mutants.
- **Nothing new blocks yet.** `PROMOTE_AT` (audit/env.ts:30) is 2026-12-13 12:00 PHT. Until then rules 3, 7, 8, 9, 12, 13, 16,
  34 and 64 print as P. Three problems below turn into chain stoppers at that moment.
- Counts over the 44 rules checked: **OK 28, weak 11, wrong 2, missing 3** (§2).
- Several speed tools are still proposals that nobody has to act on (§3).

## 2. Rule table

Moments: W write, S start, R register, G gate, H hook, I idle. "Test" = a fixture that fails when the rule is removed.

| Rule | Where | Moment found | Test | Verdict |
|---|---|---|---|---|
| 3 stale version | audit/pins.ts:42 `stale-version` and audit/regex-freshness.ts:21 `regex-version` | W S R | fixture + mutant | OK. Built twice: one bad regex prints two lines, one promoted and one not |
| 4 anchored regex | audit/regex-freshness.ts:51 | W S | fixture | **weak, passes vacuously.** It needs a source string that starts with `<tag>: word`. Our logs add `ts3fixes: ` in the logger, so only 7 such strings exist. `^routefail autonomyfailcooldown` and `^stonepin \d+` in the test queue gave no finding |
| 6 unregistered pin | audit/pins.ts:31 | W S R | fixture + mutant | **weak.** `pinName` (audit/env.ts:35) only knows `game-copy/ts3*.<set>`. Folder pins (`game-copy/<dir>/ts3native.asi`) are skipped by every pin rule: 227 of 440 pins in the 28 recent queues (all EA, release-verify, perf-hourly) |
| 7 superseded set | audit/pins.ts:33 | W S R | fixture + mutant | **weak, passes vacuously.** 0 of 1239 entries in `builds.json` have a `lineage` |
| 8 fix missing | audit/pins.ts:47 | W S R | fixture + mutants | OK for named pins |
| 9 rewind auto | audit/queue-lint.ts:47 | W S | fixture + mutant | OK |
| 10 order | audit/proposals.ts | W S | fixture + mutant | OK (proposal) |
| 12 clouded group | audit/queue-lint.ts:49 | W S | fixture + mutant | OK |
| 13 smoke stop | audit/queue-lint.ts:51 | W S | fixture + mutant | OK |
| 16 lane gate | audit/pins.ts:32 | W S | fixture + mutant | OK for named pins |
| 17 heavy guard | audit/lint-timing.ts:44 | W S | own mutants killed | OK, V today (not behind the promotion date) |
| 19 A/B minutes | audit/lint-timing.ts:47 | W S | own mutants killed | OK, V today |
| 21 Sim wait | audit/lint-repro.ts:38 | W S | **none: rule removed, self-check still passes** | weak |
| 22 wait progress | audit/lint-repro.ts:37 | W S | own mutants killed | OK |
| 23 pack scope | audit/lint-timing.ts:49 | W S | own mutant killed | OK, V today |
| 25 save matrix | audit/lint-save.ts:27 | G only | check() tested, wiring not | **wrong moment: never runs.** `gate-check.ts` does not call `test-audit.ts`; nothing passes `--at gate` |
| 28 fold, 29/37 merge, 36 suite | audit/proposals.ts | W S (36: S) | fixtures + mutants | OK (proposals) |
| 30 sweep | audit/proposals.ts, queue.ts:3233 | W S, queue start | fixture + mutant | OK (prints only) |
| 31 `covers`, 33 new features only | - | - | - | **missing** (no `covers` key anywhere in the audit) |
| 32 redundant, 38 rerun order, 44 no-data rows | audit/history.ts:125-143, rowOf:46 | W S | fixtures | OK (proposals). Rule ids print as numbers (`P 32`), not names |
| 34 budget | audit/queue-lint.ts:54-56 `budget` and audit/history.ts:137-149 `34` | W (P), S (V) | fixture + mutant | **wrong.** Two estimators disagree. The one that becomes V uses `timeoutMin` / queue-merge, not history: `fold-smoke-1211` is "160 min" against a history median of 15. Budget is always 240 min (no night cutoff). Its subject is `chain`, which no `auditWaive` key can waive |
| 35 both laptops | - | - | - | **missing** (no line about the other machine's share) |
| 40 hollow risk | audit/hollow.ts:25 | W S | fixtures | weak: prints P, never J; no `unproven` line for the unknown repro in the test queue; the queue is not reordered |
| 47 unlisted class = FAIL | tools/selftest-all.ts:646 | selftest run | self-check | OK |
| 50 partial stamp | gate-check.ts:58 | G | self-check line 251 | OK |
| 52 `--failed` | tools/selftest-all.ts:610 | by hand | self-check 557-563 | OK, but no agent brief or AGENTS.md line names it |
| 53 mutation record from a run | run-mutants.ts, gate-check.ts:79 | G | self-check | **weak**, see §2.1 |
| 59 flake | audit/lint-flake.ts:31 | S (G never) | check() tested, wiring not | weak: **116 `P flake` lines at every chain start**; `flakes.md` is never written |
| 63 tail -f | orchestrator-guard.ts HYGIENE `tail-follow` | H refuse | table cases | OK |
| 64 sleep loops | HYGIENE `sleep-long`, `sleep-loop`, `sleep-background`; audit/queue-lint.ts:43 for chain scripts | H refuse, S | table cases, fixture + mutant | OK |
| 65, 72 managed waits | waitfor.ts, idle-watchdog.ts:490 reap | I | idle-watchdog self-check 455 | OK (wiring read, not run) |
| 66 name kills | HYGIENE `name-kill` | H | table case | weak: warn only, and not tied to a running chain |
| 69 heavy work during timing | audit/lint-machine.ts:27 | S | own mutant killed | weak: checked once at chain start; `acquireHeavy` does not wait on a timing job as the doc says |
| 71 live queue.ts | HYGIENE `queue-live` | H refuse | table cases | **weak: false refusals**, see §4 |
| 73 launcher cmdline | audit/lint-machine.ts, HYGIENE | S, H warn | own mutant killed | OK |
| 75 restart guard + resume | chain-resume.ts, idle-watchdog.ts:221 | S (warn), I | self-check | OK (warns, holds nothing, by design) |
| 77 main checkout | HYGIENE `main-checkout-switch` | H | table case | weak: warn only; warns on every `git -C ../wt-x checkout` because it only exempts paths with `worktrees`; the `agent-merge.cjs` refusal is not built |

Not re-checked: the rules that were already CODE before this build (1, 2, 5, 11, 14, 15, 18, 20, 24, 26, 27, 39, 41, 43, 45, 46,
48, 49, 51, 54-58, 60, 62, 67, 68, 70, 74, 76, 78-82, 84, 85), 61 (pending by choice), 42 (deferred by choice), 83 (only the
"never drop the second clean run" half is in history.ts).

Wiring is the common hole. With `audit()` replaced by `return []`, the self-checks of `pins.ts`, `hollow.ts`, `history.ts`,
`lint-flake.ts` and `lint-save.ts` still pass: the pure `check()` is tested, the path from a real queue to a finding is not.
That is how a dead moment (25) and two vacuous rules (4, 7) got through 541 PASS.

### 2.1 Gaming patterns

- **Hand-written mutation records pass the full-timing gate.** gate-check.ts:79 refuses only `selfReported: true`. Of 185
  records, 34 have `ran: true`, 0 have `selfReported`, 151 have neither. For the tool files changed by this merge: 16 run
  records, **12 hand records** (history, hollow, lint-flake, lint-machine, lint-repro, lint-save, lint-timing, lint-util,
  chain-resume, night-plan, track, verdict; written 09:30-10:16 PHT today), 5 with no record. The six `lint-*` files claim 4 to 9
  killed mutants and contain no mutant list at all.
- **"Inline mutants" exemption is a word match.** gate-check.ts:77 accepts a file with no record if its source contains
  `MUTANTS` or `mutants` (waitfor.ts, world-coverage.ts, regex-freshness.ts, test-audit.ts pass this way).
- **One mutant for a large file** counts as covered: chain.ts and cleanup.ts have 1 kill each.
- Mutants in quoted marker lines: fixed and tested (run-mutants.ts masks markers; test-audit.ts does the same).
- Dropped survivors: no file's mutant count shrank between run records.
- **A module that throws becomes a P line** (test-audit.ts `run`), and chain.ts:279 / queue.ts:3447 only react to exit 2. A
  crashed or timed-out audit arms the chain. Deliberate (the audit must not idle the machine), but it is silent.
- `TS3_AUDIT_EXIT=0` (queue.ts:3447) skips the dry-run exit. The doc says no flag skips the audit.

## 3. Speed tools: wired or manual

| Tool | Wiring today | Still manual |
|---|---|---|
| Rewind (9-12) | `rewind` missing = V at write from 12-13; rule 11 in queue.ts | Clouded grouping is a V with the `snapshot-worlds.ts` command; the author runs it |
| Fold by world (28) | P line at dry-run and chain start | **Applying it.** `--apply` is not built; `fold-queue.ts` is run by hand. Sub-agents cannot run it at all (hook, §4) |
| Queue merge (29, 37) | P line | Applying it |
| Skip-fixed (39) | Automatic in the job loop (queue.ts:4173), chain.ts shows the count | - |
| Propagate (8) | Automatic from chain.ts; `fix-missing` V at write | Rebuild + repin when the fix is a game fix |
| Auto-repin (7) | `builds.ts register <set> --lineage` repins; chain.ts takes the repinned copy at a job boundary | **The register call.** `builds.ts add` stamps no lineage and no entry has one, so auto-repin has never fired on real data |
| World-coverage sweep trim (30) | queue.ts prints the diff at queue start, P line at write; never blocks | Removing the world |
| Redundancy and drop proposals (32) | P line with the `--only` list | The drop (by design) |
| Hollow-risk ordering (40) | P line | Moving the repro to the front; the auditor agent is never triggered because no J line exists |
| Both-laptop split (35) | none | All of it |
| Selftest lane mode | Automatic: TIMING deferred on a lane branch | - |
| Selftest `--failed` | Flag exists | Agents do not know it: not in AGENTS.md, ts3-merger, ts3-lane-builder or ts3-fail-triage |
| Per-TIMING lock | Automatic, FIFO tickets | - |
| Restart resume (75) | Idle tick queues `00-resume-<name>.sh`, once per chain per 24 h | Needs the idle-watchdog task to be running (not checked) |

What a chain can still waste time on: an older build of a lineage (no lineage stamped); cold loads that a fold or merge would
remove; a job that already passed on the same inputs; a hollow repro that runs last instead of first; sweep worlds that add
nothing; EA and release queues with folder pins that no pin rule reads; a second laptop with no share.

## 4. Standards

- **Household and safety rules: untouched.** AGENTS.md went from 25862 to 25840 bytes; counts of household, selected, exempt,
  backup, decompiled are unchanged. The removed text is rewind, repro setup, watch and selftest prose. Two new bullets (fix
  propagation, managed waits) ate the saving, so the "shorter Rules" goal of package 10 was not met (22 bytes).
- **No switch changed.** The 64 changed files are tools, hooks, agent briefs and docs; nothing under `native/` or `mods/`.
- **docs/index.md** has lines for 1009 to 1013.
- **Hook refusals with false hits** (`hygieneHits`, sub-agent Bash and PowerShell):
  - `queue-live` refuses `node tools/harness/fold-queue.ts <queue.json> --out ...`, and any command that names `queue.ts` followed
    by another word: `grep ... queue.ts | head`, `sed -n ... queue.ts | cut`, `wc -l queue.ts chain.ts`, `git diff -- queue.ts chain.ts`,
    `git add tools/harness/queue.ts docs/x.md`. It hit this check twice. The regex is `\bqueue\.ts\s+(?!--)\S+` and `\b`
    matches after the `-` of `fold-queue.ts`. No table case covers a negative of this kind.
  - `sleep-long` fires on `sleep 90` inside a shell comment; quoted text in `printf '...'` also trips `sleep-loop`.
  - `sleep-loop` refuses a bounded retry (`for i in 1 2 3; do curl x || sleep 2; done`). By design, but worth a named exception.
  - Not caught: `ping -n 90`, `timeout /t 300`, `python -c time.sleep(300)`, and a busy loop with no sleep.
  - `timeout 300 node tools/selftest-all.ts` is only a warning, although it caused false FAILs today.

## 5. Gaps the doc missed

| Evidence from 12-12 | State now | Fix |
|---|---|---|
| Per-lane gate loop was slow; folds were done as sub-folds with one stamp | No rule, no tool; the gate cost was not measured here | A fold mode in the merge tool: lanes merge on partial stamps, one full stamp at the end, written down as the rule |
| Agents hit the context cap mid-merge | The 200k cap stops the agent; the merge has no state file to resume from | Merge driver writes done / left per branch, as chain.ts does |
| `builds.json` reformatted to 850k lines | `saveDb` writes one entry per line, but nothing refuses another layout; the file is 6.4 MB | Gate check: line count = entries + 3 |
| Worktree deleted mid-run | Fixed: cleanup.ts reads the in-use marker of selftest-lock.ts (87d54563a). Presence checked, not run | - |
| Selftest ran in a non-git folder | selftest-all.ts:718 and selftest-lock.ts:30 carry on with no stamp | Refuse with one line |
| Long test lock line | Not checked | - |
| Agent wrapped selftest in `timeout` | Hook warns only | Make it a refusal |
| (new) 208 worktrees are registered | - | `cleanup.ts worktrees` pass after the merges |
| (new) Two docs are numbered 1006 | - | Renumber one |
| (new) `--list` shows 24 rules; history, hollow and regex-freshness export no `rules`, so their findings cannot be waived by number | - | Add the export |
| (new) §3 parts not built: J lines, `--apply`, `--explain`, `--at idle`, `--at gate`, the doc table generated from the rule table, the `night-plan.ts --check` call | - | Build or strike from the doc |
| (new) test-audit.ts is classed TIMING in `selftest-pure.txt`; the doc says PURE | - | Reclass after a clock-trap run |

## 6. Must fix before game tests resume

The first three change behaviour at 2026-12-13 12:00 PHT, when the print-only day ends.

| # | Fix | Effort |
|---|---|---|
| 1 | Budget (34): one estimator (history first), night budget from the cutoff, a chain-level waiver. Today's three-queue test chain is "7.7 h against 4.0 h" and would be refused | 30-45 min |
| 2 | Hook `queue-live`: match only `node ... /queue.ts` as its own file name; add the negatives above to the table | 15-20 min |
| 3 | Flake lines at chain start: one summary line, details to `flakes.md` | 15 min |
| 4 | Gate: a full-timing gate needs `ran: true`; drop the word-match exemption; add marker lines to the 12 hand-record files and run them | 15 min code, 1-2 h markers |
| 5 | Call `test-audit.ts --at gate` from gate-check.ts so rule 25 runs | 20-30 min |
| 6 | Lineage: stamp the live sets, make `builds.ts add` take or inherit a lineage | 30 min |
| 7 | Folder pins: resolve `game-copy/<dir>/ts3native.asi` through `builds.json` sha, or refuse them in new queues | 30-45 min |
| 8 | Rule 4: use the logger's prefix (the `ts3fixes: ` the Log call adds), with a fixture taken from a real source line | 30-45 min |
| 9 | One wiring test per module: a real temp repo and queue through `test-audit.ts`, so `audit()` cannot be dead | 45-60 min |

No game run is needed for any of these.

**Status 2026-12-12 (branch `bugfix/audit-stoppers-1212`):** 1 to 3 fixed. (1) Rule 34 has one estimator (audit/history.ts); a V
needs the history-backed minutes alone over the budget, timeout-only estimates stay P (fixture: the three-queue chain of 7.7 h with
15 min from history is a P); night budget from `chain.ts start --cutoff HH:MM` / `test-audit.ts --cutoff`; chain waiver
`"auditWaive": { "chain:34": "<reason>" }`. (2) `queue-live` matches only `node [flags] [path/]queue.ts <file>` (13 new table rows:
fold-queue, queue-merge, grep, sed, wc, git diff, git add, cat, PowerShell path). (3) Rule 59 prints one count line,
`lint-flake.ts --verbose` lists, `--write` rewrites `flakes.md`. Until 4 to 9 are merged `PROMOTE_AT` (audit/env.ts) is
**2026-12-15 12:00 PHT** (was 12-13), the stopgap of the pre-mortem below.

Fix pre-mortem: a night chain started without `--cutoff` still gets the day budget (a P/V against 240 min, never a missed block);
a live queue.ts started through `npx`/`tsx` or `node -e` is no longer refused (no such use in the repo); a `chain:34` waiver in
one queue waives the whole chain's budget line (intended: the chain has no file of its own). Static review of the fix: diff read
against §2 rows 34, 59, 71 and §4; nothing under `native/` or `mods/`, no switch, no queue changed.

**Status 2026-12-12 (audit-gaps-1212):** 1-3 landed (above); 8 on bugfix/audit-gaps2-1212; 4-7 and 9 done on bugfix/audit-gaps-1212:
- 4 **done**: the full-timing gate needs `ran: true`, no word-match exemption; history, hollow, lint-flake, lint-machine,
  lint-repro, lint-save, lint-timing and lint-util carry `// mutant:` markers, run by `gate-check.ts --run-mutants`; lint-repro
  has an assert for rule 21 (deleting the rule now fails). Every file the branch changed has a `ran: true` record.
- 5 **done**: gate-check row `test-audit` runs this checkout's `test-audit.ts --at gate --repo <branch worktree>` with the
  branch's saveMatrix queues; `--at gate` needs no queue and runs only plugins with a gate rule (25 save-matrix, 59 flake).
  Self-check: a temp repo touching `native/ts3native/savewrite.cpp` FAILs, a docs-only branch PASSes.
- 6 **done**: `builds.ts add` stamps or refuses a lineage; set builds since 11-28 backfilled.
- 7 **done**: folder pins resolve by sha256 through builds.json. Decided 12-12: old EA/perf queues that pin unregistered
  folders (e.g. `game-copy/asi-v027`) now get `V unregistered-pin`; they are left as they are and repinned when next queued.
- 9 **done**: `test-audit.ts --self-check` runs every plugin's `audit()` on a real temp git repo (builds.json, repros.json, a
  save-path commit, run rows, selftest stamps; lint-machine through the test-only `TS3_AUDIT_PROCS` input) and asserts a finding
  per plugin and the wired set == `plugins()`; each plugin has an `audit() dead` mutant marker, all killed.

Pre-mortem (audit-gaps-1212): a branch gated without a worktree FAILs the test-audit row (it cannot audit the branch tree);
lint-flake at the gate also lists other branches' flake candidates (proposals, PASS); lint-machine's live process path is
outside the wiring test (marked shortcut); history/hollow keep their internal MUTANTS lists next to the markers until
bugfix/audit-stoppers-1212 lands (avoids a clash), drop one copy then.

Static review (audit-gaps-1212, diff vs master against §6 rows 4, 5, 9): each row's fix is in the diff with a self-check that
fails without it; new behaviour is harness-only, no game code, no default switch; `TS3_AUDIT_PROCS` is read only when set.

## Pre-mortem

- A verdict here may be wrong where the check was a read of the code, not a run: 47, 50, 52, 65, 72, 75 and the in-use marker.
- The `regex-cases` V lines on 10 of the 28 recent queues look like a second definition of rule 1 (queue.ts parsed
  `plan-loops-1204d` without complaint and failed later on missing builds) [inferred]. Those queues are old and will not run
  again, so it is not in §6.
- The own mutants were 18 single edits; a rule marked OK can still have an untested branch.
- If fixes 1 to 3 slip past the promotion time, moving `PROMOTE_AT` by a day is the safe stopgap.

## Static review

Checked against dev master 29b0de4a9 in a separate worktree. The audit modules were mutated only there and restored (`git
status` clean after). Dry-runs of two old queues were run in the main checkout and stopped at preflight. No chain, worktree,
process, build, switch, save or game file was touched. Household rule: nothing here changes game code or a queue.

## Status update 2026-12-12 (branch `bugfix/audit-gaps2-1212`, tooling only, no game run)

| Item | State |
|---|---|
| §6 #8 rule 4 | **Done.** Cause [verified]: the managed `DiagLine("x")` literal carries no prefix; `userdiag.cpp` UdOtherLine writes it as `ts3fixes: x`, so the old rule saw `x` as a line start and never flagged `^x`. `regex-freshness.ts` now reads `DiagLine`/`DiagList` literals as tails of `ts3fixes: ` and ignores bare literals as starts; fixture from the real source (a word that only a `DiagLine` writes), 4 new mutants (17 of 17) |
| §5 "J lines" | **Done.** `audit/judge.ts`: `J judge <queue>: ... \| agent: ts3-test-auditor` for a hollow-risk repro (rule 40), a chain over budget by history estimate (rule 34, only when history gave numbers), a queue whose last chain (rows within 12 h) had 2 or more HOLLOW / never-reached FAIL rows. History has no cause field, so a plain FAIL is not a harness FAIL [inferred limit]. Exit 0. 10 of 10 mutants killed |
| §3 `--failed` | **Done.** One line each in ts3-lane-builder, ts3-merger, ts3-fail-triage |
| §3 `--apply` | **Done.** `fold-queue.ts --apply` and `queue-merge.ts --apply` write a NEW file (`-fold` / `-merged`, `-2`, `-3` when the name exists; create-only write), fold appends its new repros to `repros.json` (append-only, other content under the same id refused), then the dry-run of the new file runs and its path is printed. `apply-queue.ts` holds the helpers; end-to-end self-check of both tools; 6 of 6 mutants killed |
| §3 both-laptop split (35) | **Done.** `audit/split.ts`: P line naming the other machine's jobs with both `--only` lists; machine = `TS3_MACHINE` (default main). `world-coverage-config.json` did not hold the A / B sets docs/1011 says it holds: `split` (main = bp ip ap china mf, ea-laptop = tb rv ol) and `machines` added. 8 of 8 mutants killed |

Pre-mortem of this branch: a Lenovo sweep repro with another tag is not split (add the tag to the config); `--apply` on a queue name with
`-fold` already in it strips the suffix first; a refused repro id leaves the queue unwritten (repros are appended first, queue second, so a
failed queue write leaves new repros behind: harmless, ids are unique). Static review: the J and split modules only read; `--apply` never
opens an existing queue for writing (`wx`).

## Wrong-edition asi check (2026-12-28, branch `bugfix/swrenew-null-1227`)

A Steam 1.67 asi parked as `-ea169` passed the build check (name, sha and version all match) and the EA game skipped all of
it (swrenew `snb-on` FAIL). `builds.ts add` and `queue.ts --dry-run` now call `eaEditionProblem`: a `-ea169` name (or, at
the dry run, a queue with `edition: ea`) needs the `EA app 1.69.47` host string in the file, and a file with it needs one of
the two. A file missing locally is not checked. Selftest: `builds.ts --self-check`.

Found by a local survey of `game-copy`: 9 `ts3native.asi.*-ea169` files lack the string, among them `mononull-1227-ea169`
(in builds.json, pinned by `mono-null-ip-1227-ea`) and `family-switch3-1227-ea169`. Their owners must rebuild; their dry
runs now refuse.

### Static review
Read the diff: the string is `TS3A_HOST_NAME` of `ts3addr-ea169.h`; Steam (`Steam 1.67`) and retail (`retail 1.67`) builds do
not carry it [verified: the Steam file and the rebuilt EA file]. `add` for inis, agents and apex files is unaffected. No
shipped code, switch, teleport, fake or save path.

### Pre-mortem
- A later EA app version changes the host name: every add and EA dry run refuses until the string is updated (loud, safe).
- A real run without a dry run does not check edition: the job fails on its `logRequire` line, as before.
- A retail asi parked as `-ea169` is refused too (correct).
