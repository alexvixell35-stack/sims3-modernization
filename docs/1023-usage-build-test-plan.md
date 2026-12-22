# 1023. Usage, build and test plan (week from 2026-12-17)

Date: 2026-12-17. Kind: plan and build spec, no code changed, no game run.
Goal (Rodney 12-17): stop wasting usage, and get faster builds, tests and releases by removing redundant work. This doc is the spec: each row of the task table in section 8 is one agent task with its acceptance check.

Sources: four read-only audits of 2026-12-17 (usage, builds and tests, build split, token tools and logs) over the window 12-10 to 12-17 on the Alienware, plus spot checks made while writing this doc. The audit files are session scratch and are not in the repo; the numbers that matter are copied here.

Tags: **[M]** measured, **[C]** computed today from measured data, **[I]** inferred or estimated, **[V]** verified by reading the repo today.

Unit: **W** = input + 1.25 x cache-write + 0.1 x cache-read + 5 x output tokens. Last week was 1000M W in the window, 896M after the reset [M]. W tracked the reported weekly percentage at 0.100 to 0.110 % per M at five check points [M], so 100 % is about 950M W and one even day is about 135M W [C]. W does not weigh models differently, and Lenovo and Duet usage are not in it.

## 1. Root causes of the usage drain, ranked

The week was spent in 3.5 days: 218M, 280M and 295M W on 12-10, 12-11 and 12-12, 80 % reached on 12-13 06:00 [M]. Sub-agents were 86.7 % of W, 1032 agents in total, 335 started on 12-12 alone [M]. No single agent was large (top 25 together 8.6 %) [M]. The cost is turns x context, across a long tail.

| # | Root cause | Numbers | Rule or mechanism that failed |
|---|---|---|---|
| 1 | **Every turn re-reads a large context.** | Cache-read is 60 % of W (602M). Turns above 100k context are 72.8 % of W, above 150k are 40 % [M]. 655 agents (63 %) passed 120k, 508 (49 %) passed 150k, 61 passed 200k [M]. | The written rule says stop at about 120k, but the hook (`.claude/hooks/orchestrator-guard.ts`) warns at 180k and denies at 200k [V]. Everything between 120k and 200k is allowed, and that band is where the money went. The 11-30 audit found the same shape; the 12-07 and 12-09 caps did not change it [M]. |
| 2 | **The fixed prompt is 53k tokens before an agent does anything.** | First-turn context of a sub-agent: p10 51.5k, median 53.1k, p90 55.2k, over 1032 agents [C]. That base is re-read on each of 43k sub-agent turns: about 228M W of cache-read plus about 68M W of first cache-writes, close to 30 % of the week [C, upper bound: the first turn also holds the brief]. | Nobody measured it. Every sub-agent gets the global and project CLAUDE.md, the full MEMORY.md index, about 100 skill descriptions (most are PostNord skills that never apply here), 30 agent types, the deferred tool lists of rea, chrome, artifacts, postman and platform docs, and the ponytail, caveman and context-mode injections [V, from this agent's own prompt]. |
| 3 | **Agents are resumed and continued instead of replaced.** | 1572 SendMessage calls from main to 377 agents; 200 of the targets were already above 150k, total 298M W [M count, "resumed" I]. 101 agents labelled part N, continuation or restart cost 135M [M]. | The hook checks a sub-agent's own tool calls. It does not look at the size of the agent that main is about to message, and SendMessage is always allowed [V]. |
| 4 | **The gate, merge and wait loop produces turns, on Opus.** | Agents named gate, selftest, mutation, queue, smoke or test: 268 agents, 235M W [I, keyword]. Merge and fold agents: 160M, 104M of it on Opus [M]. 4801 selftest calls in 612 agents, 461 full runs, 49 % red [M]. 1639 sleep or poll calls in 351 agents, 2050 tool calls blocked over 2 min (101 agent-hours) [M]. 477 cache rebuilds after idle gaps cost 65M [M]. Opus was 63.8 % of W [M]. | "No agent waits" and "Sonnet for mechanical work" are memory rules only. The agent files pin `model: opus` for `ts3-merger`, `ts3-lane-builder`, `ts3-fail-triage`, `ts3-crash-triage` and `ts3-player-report` [V], so the file overrides the rule every time. Gates are hand-run step by step (about 72 hand-written chain and waiter scripts [M]) instead of by one script that ends with one result. |
| 5 | **Main sessions ran for days at 300k to 400k context.** | 133M W (13.3 %); two sessions were 112M of it [M]. 565 one-line acknowledgement turns in main cost 14.5M [M]. | The context cap exists for sub-agents only. The main session has a call budget per turn but no size limit [V]. |
| 6 | **No budget meter.** | 281 and 335 agents on two days, about twice the even daily share on each of the first three days [M]. | Usage was read by hand from the percentage, after the fact. Nothing stops spawning when a day is spent. |

What is not a root cause [M]: big tool results (517 results over 20 KB, about 3M tokens raw) and log reading (4 to 14.5 MB, about 1 to 3.6M tokens raw, against 6021M tokens of cache-read).

Open point on models [M]: the percentage per M W was 0.11 on 12-14 to 12-15 when work was Sonnet only, the same as on the Opus-heavy days. Three data points with rounding, so it proves nothing, but the saving from moving Opus work to Sonnet is **unproven** on the weekly meter. Task U8 measures it. The pins still change, because the rule was decided long ago and Opus adds nothing to mechanical work.

## 2. This week's budget rules

Rules that last week lived in memory failed; rules in the hook held (61 of 1032 agents passed 200k, and the Sonnet-only decision on 12-14 cut the daily W from about 280M to 17 to 45M [M]). So every rule below names its enforcement.

| Rule | Value | Enforced by |
|---|---|---|
| Sub-agent context cap, Sonnet and Opus | warn at 110k, deny at 150k (was 180k / 200k). Fable stays 360k / 400k (Rodney 12-13). | `orchestrator-guard.ts`: change `capOf` and the warn fraction; update its self-check cases. Task U1. |
| Main session cap | warn at 120k, at 180k deny Agent and SendMessage until a new session starts from `STATUS.md`, except 23:00-08:00 PHT, when the block is lifted and only a warning shows (Rodney 2026-12-19). | Same hook, new branch for calls without `agent_id` (the hook already tells main from sub-agent). Task U1. |
| No resume of a large agent | SendMessage from main to an agent above 100k context is denied: start a fresh agent from its handoff. | Same hook; add `SendMessage` to its matcher in `.claude/settings.json`; reuse `subCtx` for the target id. Task U2. |
| Model per task | Sonnet: build, merge, fold, repin, gate, queue writing, docs, release, cleanup, first-pass fail triage. Opus: static RE, root cause of an UNKNOWN failure, design, adversarial review. Fable: plans and plan reviews only. | Agent files: `ts3-merger`, `ts3-lane-builder`, `ts3-fail-triage`, `ts3-crash-triage`, `ts3-player-report` to `model: sonnet`; `ts3-static-re` stays Opus. Hook on the Agent tool: an Opus or Fable spawn needs a description that starts with `RE:`, `Root cause:`, `Design:`, `Review:` or `Plan:`. Tasks U3, U4. |
| Daily budget | 135M W a day (14 %). At 100 % of the day, new agent spawns are denied until the next day or until Rodney creates `.claude/budget-override`. At 70 % the hook adds a warning. | New `tools/usage-meter.ts` (section 6) plus the Agent branch of the hook. Tasks U5, U4. |
| Waiting | No agent waits longer than 60 s on anything. A gate, selftest, build or queue that takes longer is started detached by a script that writes one RESULT file, and the agent ends with a handoff. Only the main session is woken, by the background-task notification. | `tools/harness/gate-run.ts` (section 6). Hook: in a sub-agent deny `waitfor.ts`, `live-wait.ts` and `sleep` above 60 s, with the `gate-run.ts` command in the denial text. Tasks T1, U6. |
| Fixed prompt | Fresh sub-agent first turn at or below 30k tokens (today 53k). | Project settings: plugins and MCP servers that this repo does not use are switched off here; agent files get a `tools:` list; MEMORY.md index cut to the lines agents need. Task U7, measure first. |
| Parallel agents | At most 3 sub-agents alive, 2 of them heavy (existing 12-09 lesson). | The daily budget is the hard stop. A live count in the hook is fragile, so it stays a rule in the brief. [I] |
| One task per agent | A brief names one deliverable and one acceptance check. "Part N" briefs are only allowed with a handoff file path in them. | `AGENTS.md` wording, and the 150k cap makes long tasks end early. Task U9. |

Rules that stay as text because no hook can see them: one final report per agent and no progress notices (998 one-line acknowledgement turns cost 22M last week [M]).

## 3. Builds and tests: what to trim and what to build

Facts first. A native build is 125 s, of which the compile of `ts3native.asi` is 9.4 s and running `selftest.exe` is 83 s; the managed build is about 10 s [M]. So builds are not slow. What is slow and repeated: full `selftest-all` runs (461 in the week at a median of 14 min, 49 % red, 168 of the 225 red runs with at most 2 failing checks, 54 with a TIMEOUT) [M], mutation runs (about 21 h of machine time [I], 61 % of mutants repeated an earlier site [M]), and game jobs (47.2 h, 62 % of the minutes on jobs that ended FAIL, 42 % on reruns) [M]. Build duration and failure cause are recorded nowhere, and the selftest stamp keeps only counts, not the names of the failing checks [M].

### 3.1 Trims that apply now (rules, no tooling needed)

1. No `selftest-all` when no code changed. A queue-only or doc-only change reuses the green stamp of its tree.
2. Lane and bugfix merges use `selftest-all --carry` (120 s against about 17 min, docs/1015 F1) [M]. A fresh full `--timing` run is needed only for a release and once a night on master.
3. After a red run, rerun with `--failed`, never a second full run.
4. No mutants for queue, repro, doc and test-only changes. Small fixes get the coverage check (3.4).
5. A job that passed with the same asi, package, ini, agent package and save is not run again: 9 rows, 97 min last week [M].
6. A job that did not pass is not rerun unchanged unless the failure was classified as machine noise, and then once: 9 rows, 87 min [M].
7. While a fix is iterated, run only the failing job plus one confirming world. The full sweep runs once on the build that passes. The cloudedborn and careers assertions failed about 40 rows and 450 min across successive builds [M].
8. World sweeps run once per release build, not once per fix: clouded-sweep ran 28 times, 287 min [M].
9. No separate smoke queues; `queue.ts` already runs the smoke for a timing queue: 22 rows, 168 min [M].
10. One edition is enough (rule of 12-14). The EA rebuilds of the Steam release sets (earc-1211b, earc-1211c) are dropped unless the change is edition-specific.

Expected: about 750 of 2835 game minutes (26 %) [I], and most of the 107 h of agent wall time spent in full selftest runs [I].

### 3.2 Proof ledger (duplicate and rerun guard)

One append-only file in the main checkout, found through the git common dir so that worktrees share it and worktree cleanup no longer loses results (today's counts are lower bounds for that reason [M]): `probe-out/ledger/jobs.jsonl`.

- Row: time, queue, job id, `proofKey`, verdict, minutes, first FAIL line, cause class.
- `proofKey` = sha256 of the normalised job definition plus the hashes of asi, fixes package, ini, agent package and save.
- `queue.ts` before each job: same `proofKey` with PASS gives `SKIP already PASS <date>` and the old result is linked into the results file. Same `proofKey` with a non-PASS verdict refuses unless `--rerun noise:<cause>` is given, once.
- `--rerun <reason>` always overrides and is written into the row.
- `test-audit.ts` reports both cases at `--at start`.

### 3.3 Selftest reuse

- Land the parked `--cache` from `bugfix/selftest-scope-1212` on master. Last week it had 1135 cached PASS entries at a median of 0.46 s [M]. It was parked without a recorded reason, so the first step is a review of its input closure: a cached PASS is valid only if the hash covers the script, every file it imports and every fixture it reads. A wrong closure gives a stale PASS, which is worse than a slow run.
- `gate-check.ts` accepts a carried or cached stamp for lane and bugfix merges and asks for a fresh full run only with `--release`.
- The stamp (`probe-out/selftest/<tree>.json`) records the names of FAIL and TIMEOUT checks. After one week this gives the list of checks that fail repeatedly; today it is a guess.
- TIMING checks (48, serialised under the machine lock) stay deferred on lanes.

### 3.4 Mutation scoping and the small-fix coverage check

Rule (Rodney 12-17): mutants for new builds and features and for the changed code of fixes; a small targeted fix gets a coverage check only.

Today `run-mutants.ts` keys its record on the blob of the whole file, so one changed line reruns every mutant of that file [V]. Change:

- `run-mutants.ts <file> --since <ref>`: take the changed line ranges from `git diff -U0 <ref> -- <file>`. Select a mutant when the line that holds its `from` text, or its own `// mutant:` line, is inside a changed range or within 3 lines of one. A mutant whose `from` text is no longer found is always selected (it is broken and must be fixed or removed).
- Mutants not selected are copied from the record of the file's blob at `<ref>` with `carried: true`. If that record does not exist, all mutants run.
- New files and files named with `--feature` run all mutants, as today.
- The record gets `seconds` per mutant, so machine time is measured from now on.
- `gate-check.ts --run-mutants` passes `--since <merge-base with master>` by default.

Small fix = at most 30 changed non-test lines in at most 3 files, no new switch, no new file. `gate-check.ts --fix-class small` verifies that from the diff and then runs `tools/harness/fix-cover.ts` instead of mutants:

- TypeScript: run the file's selftest with `NODE_V8_COVERAGE`, read the V8 coverage JSON and require every changed executable line to be executed. No new dependency.
- C# and native: red-green. The commit names its check (`Covered-by: <command or job id>`); `fix-cover.ts` runs that check with the fixed file at `<ref>` and expects FAIL, then at HEAD and expects PASS. A check that passes on the old code does not cover the fix.

Hand-written mutation records (149 last week [M]) stay possible but are listed by `gate-check` in its output; docs/1014 showed they can pass the gate without a run.

Expected: about 3550 of 5867 mutants not rerun, 12 to 13 h of about 21 h machine time [I]. The token effect is small (mutant calls were about 1.5 % of W [I]); the gain is machine time, lock time and shorter gates.

### 3.5 Failure-cause recording

`probe-out/ledger/builds.jsonl`, same place as 3.2. `build.cmd`, `build-fixes.ts` and `build-agent.ts` append one row at exit: time, kind, tree, commit, seconds per step, PASS or FAIL, first error line. `node tools/harness/ledger.ts summary --days 7` prints build count, fail rate, top causes, repeated builds of one tree, repeated jobs and minutes by cause class. The next audit reads this instead of 1046 transcripts.

## 4. Build split: decision

**Decision: accept the audit's hybrid, with three changes.**

1. **Split by the proof a change needs, not by bugfix against performance.** A module is worth splitting when its changes are proven by a different, smaller test set than the rest. That gives four classes: core (timing queues and clouding sweeps), EA fixes (one repro job per fix), saves (save matrix), diagnostics (test-only, no player proof).
2. **Drop the pure build-speed items.** Splitting the unity translation unit, `cl /MP` and skipping `csc` are not built: the asi compile is 9.4 s and the managed build 10 s [M]. Skipping the six helper test exes saves 21 s a build [M] and is left out too.
3. **Stage it and defer the save module.** Test selection by area comes first because it needs no new binary. The save module comes last and only on evidence.

Why split at all, when a file-to-test map already selects tests in one binary: with one binary every edit makes new bytes for everything, so skipping the perf queues after an EA fix rests on trusting the map. With separate modules, the core's hash is unchanged, and the proof ledger (3.2) carries its PASS rows by hash. The split turns "probably unaffected" into "byte-identical". Evidence that this case is common: 7 of the 12 registered build sets last week were small-change rebuilds of an earlier set (three were fixes-package only, two agent-package only), 15 of 37 registered files were byte-identical copies under a new set name, and 28 % of all package rows are tuning-only rebuilds [M].

Why not a full per-area split: the native core is one translation unit with 601 cross-file uses of globals, 50 include-order rules and deliberate same-site hook chains between Mono, autonomy, routing, clouding and saves; 673 of 900 managed files are `partial class Fixes` [V]. Cutting through that costs days and saves nothing measured.

### Stages

| Stage | What | Proof class | Notes |
|---|---|---|---|
| 1 | `tools/area-map.json`: ini section or tuning key to source files to selftests to queue tags. `repin.ts --areas-changed <ref>` repins only queues whose area changed. Job `proofKey` (3.2) uses the hashes of the modules a job's areas need. Nightly full run on master stays as the safety net. | all | No new module. Biggest test saving. |
| 2a | `ts3eafix.package`: `Batch*`, `Ep*`, `Fire*`, `Pet*`, `Stair*`, `Wishes*` and one-off EA gameplay fixes. Shared helpers come from one source folder compiled into both packages (no cross-assembly reference). Own namespace, own `Instantiator` tuning, own counter block under AppDomain key `ts3eafix.counters`. | repro per fix | Packages already load side by side (ts3fixes with ts3agent in every job) [V]. Lowest risk, highest churn. |
| 2b | `ts3n-eafix.asi`: one-site EA crash fixes and guards (dirwatch, swarmguard, cullrace, keepopts, imgguard, saveframes, launcherfix, thumbstall, audio dup, hostmapiter, lot-remove guard). | repro per fix | Rule: it shares no hook site with the core. Enforced at build time by a site-list diff that fails the build, so no runtime site registry is needed. ABI line in the log plus version read-back. |
| 2c | `ts3n-diag.asi`: LoadProf, InstProbe, the probes, Verify, Watchpoint, Fgl and Pair profilers. Test-only, never shipped. | none for players | Needs read access to core globals through a small export table. Only after 2b proves the module pattern. |
| 2d | `ts3n-save.asi` (savewrite, saveflush, saveslim, savecompress, decompress). **Deferred.** | save matrix | Shares the `[RouteGate]` Save_WritePackage entry with the core, touches the save path (full backup, save matrix). Decide after one week of ledger data shows how many builds were save-only. |

Needed for stage 2, shared by 2a to 2c: a builds.json bundle row (all modules of one commit; queues pin the bundle, never a mix), a per-module version read-back line and `regexCases`, `build.yml` zipping every shipped module, the PLAYERS.md switch check reading every module ini, and retired-module cleanup on install. The Apex installer manifest cleanup and the on-load retired-module cleanup are already being built by other agents; stage 2 hands them the module names and does not rebuild that.

Costs [I]: stage 1 about 3 to 5 h of agent work. Stage 2a about 4 to 6 h plus one game chain of about 2 h. Stage 2b about 5 to 8 h plus one clean night. Stage 2c about 4 to 6 h. In usage, lane builds of this size were 3 to 6M W each last week [M], so stage 2 is roughly 40 to 60M W, about 5 % of a week. Stage 2 saves test and release wall time, not usage; it starts only after the budget guards of section 2 are in and after the 12-19 clouding release.

Risks: two `Fixes` types in two assemblies (namespace must differ, and any type lookup by name must be assembly-qualified) [I]; a module that silently stands down when `PatchCalls` sees a foreign hook, hence the no-shared-site build check [V code, I consequence]; version skew, hence the bundle row; whether the ASI loader sorts by file name on every install is only seen in practice [I]; each extra 32-bit DLL with a static CRT costs about 0.3 to 1 MB of address space [I].

## 5. Logs and token tools

### 5.1 Token tools: keep or drop

| Tool | Evidence | Decision |
|---|---|---|
| RTK | 41,385 commands in the window, 182.8M tokens in, about 8.5M out [M]. "Saved" is against raw output, not against what an agent would otherwise have done, so the real figure is lower. It is the only tool with a measurement. Reaches sub-agents. | Keep. |
| caveman | 1.47M output tokens recorded, the tool itself reports "Savings: unknown" [M]. It trims prose only; output is 15 % of W and most of it is tool calls and code [M, I]. | Keep, costs little. Do not count on it. |
| ponytail | Its "gain" page is a published benchmark, not measured here; the skill was never called [M]. | Keep, it matches how we want code written. Unproven for usage. |
| context-mode | 307 calls in the week against 40.9k Bash calls; 34 of 1039 agents (3 %) used it, the main session never; savings not measurable; 27 hook stdin timeouts [M]. Agents wrote `node -e` 3,996 times for the same purpose [M]. It adds an instruction block and a deferred tool list to every agent. | Switch off for this project (part of U7). Turn back on if the first-turn measurement shows it is free. |
| context7 | Enabled, zero calls [M]. | Switch off for this project. |

None of the five touches root causes 1 to 4. RTK lowers what enters the context; nothing they do lowers how often the context is re-read.

### 5.2 Log tooling

Log bytes are small (section 1), so a log tool saves at most 1 to 3M tokens a week directly [I]. The real cost is turns: after 198 guard refusals only 50 next calls (25 %) used a sanctioned script, 39 wrote a helper and 20 retried raw [M]; raw-ish log shell commands outnumber the summariser scripts 13 to 1 [M]. Each of those turns re-reads the whole context (about 21k W per average turn [C]). So the aim is one call that answers the question.

**`tools/harness/log-digest.ts`** (new, Node, no dependency, about 100 lines; template counting as in Drain3 and logzip, which are Python and Rust and therefore not adopted):

```
node tools/harness/log-digest.ts <file | --queue <q.json> --job <id>> [--top 20] [--grep <re>] [--around <line> [--ctx 5]] [--since-line <n>] [--budget 2000]
```

It replaces digits, hex, GUIDs and timestamps by placeholders to form a template key, then prints per template the count and the first and last line number, the top N, every line matching the job's `logRequire` and `logForbid` rules, and the first error or FAIL lines. Output is capped at `--budget` tokens. `--around` gives a bounded raw slice, so no reason is left to `sed -n` a log. `log-lines.ts` and `log-sinks.ts` supply the file locations.

**`log-read-guard.ts` changes:** the denial text prints the exact `log-digest.ts` command for the file that was refused, ready to paste. The false positives are fixed: it matches file path arguments, not the words `.log` or `head` inside a `node` command string (it refused the audit's own commands twice [M]); two regex cases are added for that.

### 5.3 Home-made scripts that become shared tools

218 scripts were written by agents in the week, with the same names rewritten across sessions (mkqueue x3, mkrepro x3, jmerge x2, docs x3, renum x2) [M].

| Cluster (scripts written) | Shared tool | CLI |
|---|---|---|
| Gate, chain and waiter runners (about 72), mutation and gate helpers | `tools/harness/gate-run.ts` (new): runs selftest carry, scoped mutants or fix-cover, gate-check, then optionally starts a chain; detached; writes one RESULT line and a digest. | `node tools/harness/gate-run.ts --branch <b> [--fix-class small] [--then-chain <chain.json>] [--max-hours 3]`, result in `probe-out/gate/<branch>.RESULT` |
| Doc, ledger, registry and index row edits (27+) | `tools/docs-row.ts` (new): adds one line or row in the right place and file encoding, reserves the number through `registry.ts`, idempotent. | `node tools/docs-row.ts index\|ledger\|registry\|plan --add "<text>" [--after <anchor>]` |
| Merge and conflict helpers (8 plus inline) | No new tool. `tools/agent-merge.cjs` learns the two cases agents kept rewriting: keep-both for append-only jsonl and for index lines. | `node tools/agent-merge.cjs <branch>` as today |
| Queue and repro writers (mkqueue, mkrepro, arm) | `tools/harness/mkqueue.ts` (new): a queue from an existing one. | `node tools/harness/mkqueue.ts --from <q.json> --jobs a,b --pin <bundle> --out <q.json>` |
| Log parsing (few files, about 3.9k inline snippets) | `log-digest.ts` above. | above |
| PR thread parsing (about 10, plus untracked dumps) | `tools/pr-digest.ts` (new): new comments since the last call, one line each, state kept in `probe-out/`. | `node tools/pr-digest.ts <pr> [--repo dev\|public] [--since <iso>]` |

### 5.4 Steering agents to the tools

- `docs/agent-tools.md`: at most 40 lines, "task: command". Injected into every sub-agent by a SubagentStart hook, the route ponytail and caveman already use [V]. It replaces part of what U7 removes, so the net prompt still shrinks.
- The agent files (`.claude/agents/ts3-*.md`) name the tools for their job in their first lines.
- Hook on Write in a sub-agent: a new script in a scratchpad or `.claude/` whose name matches a known cluster (`chain-*`, `*waiter*`, `mkqueue*`, `mkrepro*`, `jmerge*`, `renum*`, `docs.cjs`, `keepboth*`) is denied with the shared tool's command in the text.
- Guard denials always carry the replacement command (5.2).
- Clean-up: the 21 untracked scripts in the main checkout's `.claude/` are deleted through the `ts3-cleanup` skill once the shared tools exist.

## 6. New tools in one list

| Tool | Purpose |
|---|---|
| `tools/usage-meter.ts` | W today, this week and by model from the transcripts, estimated % (0.105 % per M W), `--json` for the hook, `--calibrate <percent>` to store a reading. Built from the audit's extract script. |
| `tools/harness/gate-run.ts` | One detached gate, one RESULT. |
| `tools/harness/ledger.ts` plus `probe-out/ledger/{jobs,builds}.jsonl` | Proof ledger, build ledger, weekly summary. |
| `tools/harness/fix-cover.ts` | Coverage check for small fixes. |
| `tools/harness/log-digest.ts` | Log answers in one bounded call. |
| `tools/docs-row.ts`, `tools/harness/mkqueue.ts`, `tools/pr-digest.ts` | Replace rewritten helpers. |
| `tools/area-map.json` and its generator | Area to files to tests to queues. |

Every new script gets a `--self-check` and is listed in `tools/selftest-pure.txt`, per the existing rule.

## 7. Rodney's ideas: verdict

| Idea | Verdict | Evidence |
|---|---|---|
| 1. Split builds into separate mods to speed up builds | **Refuted for build speed, supported for test and release time, in a different shape.** | Builds are 125 s native (9.4 s compile, 83 s self-test) and 10 s managed [M]; a split cannot save meaningful build time. What it can do is keep the core's bytes unchanged so that passed jobs carry over by hash (section 4). Fixes against performance is close but not the right cut: the split follows the proof a change needs, and the core cannot be cut by area at all (601 shared globals) [V]. Test selection by area map comes first and needs no split. |
| 2. Mutants only for new builds and changed code, coverage only for small fixes | **Supported.** | 61 % of runner mutants repeated an earlier site, about 12 to 13 h of about 21 h machine time [M, I]. The runner cannot do it today (file-level key), so the rule needs the tooling of 3.4. It saves machine and gate time, not much usage (about 1.5 % of W). |
| 3. Turn the log guard into shared low-token log tools | **Supported in part.** | Logs are not a usage sink: 1 to 3.6M tokens raw in a week [M]. But the guard alone does not steer: 25 % of refusals led to a sanctioned script [M]. A digest tool plus better denial text is cheap and worth it for the saved turns. The bigger gain of the same kind is in the gate and waiter cluster (72 scripts, 235M W of gate-named agents), not in logs. |
| 4. The token tools reduce usage | **Supported for RTK only.** | RTK: about 174M raw tokens kept out, measured by the tool [M, upper bound]. caveman and ponytail: no measurement exists. context-mode: used by 3 % of agents. context7: never used. And all of them sit in a fixed prompt that is itself 53k tokens per agent, about 30 % of the week [C]. |

## 8. Task table

One row is one agent task. Effort is wall-clock time for the agent. "Saving" is per week at last week's activity, in W or in machine time; this week has less building, so absolute savings will be lower. Order is the build order; tasks with the same letter prefix and no dependency can run in parallel, at most 3 agents at once.

| ID | Task | Model | Effort | Depends on | Acceptance check | Expected saving |
|---|---|---|---|---|---|---|
| U1 | `orchestrator-guard.ts`: sub-agent cap 110k warn / 150k deny (Fable unchanged); main session 120k warn, at 180k deny Agent and SendMessage (not 23:00-08:00 PHT, Rodney 2026-12-19). Fix 12-17 (bugfix/u1-cap-allow-commit-1217): past the cap also allow `git stash` (bare, push, list, show) and memory handoff file writes so agents can save work; new work stays denied. | Sonnet | 45 min | - | `node .claude/hooks/orchestrator-guard.ts --self-check` green with new cases for 149k allow, 150k deny, Fable 399k allow, main 180k deny. | About 124M W net: 158M from turns above 150k running at 80k, minus 34M for extra agent starts [C]. Plus part of the 133M of main sessions [I]. |
| U2 | Hook denies SendMessage from main to an agent above 100k; matcher updated in `.claude/settings.json`. | Sonnet | 45 min | U1 | Self-check cases: target at 99k allowed, at 101k denied with the handoff path in the text. | Part of the 298M W of resumed large agents; overlaps U1. Counted as 30 to 60M beyond U1 [I]. |
| U3 | Agent files: `ts3-merger`, `ts3-lane-builder`, `ts3-fail-triage`, `ts3-crash-triage`, `ts3-player-report` to `model: sonnet`; add the tool lines of 5.4. | Sonnet | 20 min | - | `grep ^model: .claude/agents/*.md` shows Opus only for `ts3-static-re`. | Up to 241M W moves from Opus to Sonnet [I]. Effect on the weekly meter unproven, see U8. |
| U4 | Hook branch for the Agent tool: Opus or Fable needs a tagged description; spawn denied when `usage-meter.ts --json` says the day is spent and no override file exists; warning at 70 %. Capture one real Agent PreToolUse input first to confirm the field names. | Sonnet | 1 h | U1, U5 | Self-check cases for each tag, for an untagged Opus spawn (deny), for day at 99 % (allow) and 100 % (deny), and with the override file (allow). Fails open on a meter error. | Stops a repeat of 12-10 to 12-12 (about 390M W above the even share) [C]. |
| U5 | `tools/usage-meter.ts` from the audit's extract script; `--json`, `--calibrate`. Runs in under 5 s by reading only files changed today. | Sonnet | 1 h | - | `--self-check` green; on last week's transcripts it prints 12-12 within 5 % of 295M W. | Enables U4 and U8. |
| U6 | Hook: in a sub-agent deny `waitfor.ts`, `live-wait.ts` and `sleep` above 60 s; denial text names `gate-run.ts`. | Sonnet | 30 min | T1 | Self-check cases; `sleep 30` allowed, `sleep 120` denied. | Part of 58M W of waiting and 65M W of cache rebuilds; counted as 40 to 60M [I]. |
| U7 | Measure what the 53k first turn consists of (one probe agent per setting, read the first usage row), then trim: project-level off for context7, context-mode, postman, chrome, artifacts, platform docs; `tools:` lists in the ts3 agent files; MEMORY.md index reduced to what agents need (the full index stays for the main session if the harness allows the split). Report the table before and after. | Sonnet (measure), Fable (review of what is cut) | 1 h + 30 min | - | A fresh `ts3-lane-builder` agent's first-turn context is at or below 30k; `rea` still available to `ts3-static-re`. | Up to about 130M W if the base halves [C from 296M]; counted as 80 to 130M. |
| U8 | Calibration: Rodney gives the weekly % twice a day for three days; `usage-meter.ts --calibrate` stores it with the model mix. | Sonnet (script only) | 10 min a day | U5 | A table of % per M W against Opus share with at least 6 rows in this doc's follow-up note. | Tells whether U3 saves quota. |
| U9 | `AGENTS.md` "Token discipline": new caps, the no-resume rule, the wait rule, the model tags, the trims of 3.1, the mutation rule of 3.4. `CLAUDE.md` one-line pointer. Run `sync-copilot.ts` only if the global file changed. | Sonnet | 30 min | U1 to U4 decided | `check-docs-code.ts` green; every number in the text equals the hook's constants. | Keeps text and hook the same. |
| T1 | `tools/harness/gate-run.ts` (5.3). | Sonnet | 2 h | - | `--self-check` green; a dry run on a scratch branch writes one RESULT line for PASS and for a forced FAIL, and exits while the gate still runs. | About half of the 235M W of gate-named agents: 80 to 120M [I]. |
| T2 | Proof ledger and build ledger (3.2, 3.5): `ledger.ts`, `queue.ts` skip and refuse logic, build scripts append, `test-audit.ts` lines. | Sonnet | 2.5 h | - | Self-check: second run of a PASSed dry-run job is SKIP; unchanged FAIL refuses without `--rerun`; `ledger.ts summary` prints both. Rows written from a worktree land in the main checkout. | 184 game minutes of exact duplicates [M], and the data for the next audit. |
| T3 | Selftest stamp records failing check names; `gate-check.ts` accepts carried stamps for merges, `--release` asks for a full fresh one. | Sonnet | 1.5 h | - | Self-check cases for merge with carried stamp (pass) and release with carried stamp (fail). | Most of 107 h of agent wall time in full runs [I]; with T1 the token share is in T1's number. |
| T4 | Review the parked `--cache` on `bugfix/selftest-scope-1212`: is the input closure complete (imports, fixtures, tools invoked)? Verdict land, fix or drop. | Opus (`Review:`) | 45 min | - | A findings list with file and line; for "land": one mutated imported file proven to miss the cache. | Guards T5 against stale PASS. |
| T5 | Land `--cache` on master per T4. | Sonnet | 1 h | T4 | Full run twice on an unchanged tree: second run under 3 min and all checks reported as cached or run. | Full runs from about 14 min to a few minutes [I]. |
| T6 | Mutation scoping (3.4): `run-mutants.ts --since`, carried entries, per-mutant seconds; `gate-check` default. | Sonnet | 2 h | - | Self-check on a fixture file with 3 mutants: a one-line change selects exactly the near mutant, the other two are carried; a missing base record runs all. | 12 to 13 h machine time [I]. |
| T7 | `fix-cover.ts` and `gate-check --fix-class small` (3.4). | Sonnet | 2 h | T6 | Self-check: TS fixture with an unexecuted changed line fails; red-green fixture where the check passes on the old code fails; a 31-line diff is refused as not small. | Removes mutant runs for small fixes; part of T6's number. |
| L1 | `log-digest.ts` and the two `log-read-guard.ts` changes (5.2). | Sonnet | 1.5 h | - | Self-check with a fixture log of 2,000 lines: output under the budget, the planted error line shown; guard cases: `node -e "...'.log'..."` allowed, `cat x.log` denied with the digest command in the text. | 1 to 3M tokens direct, 10 to 20M W in saved turns [I]. |
| L2 | `docs-row.ts`, `mkqueue.ts`, `pr-digest.ts`, and the two keep-both cases in `agent-merge.cjs` (5.3). | Sonnet | 3 h (may be split into two agents) | - | Each `--self-check` green; `docs-row.ts index --add` run twice adds one line and keeps CRLF. | 10 to 30M W of rewritten helpers and edit turns [I]. |
| L3 | `docs/agent-tools.md`, the SubagentStart injection and the Write-name hook (5.4); delete the untracked `.claude/` scripts through `ts3-cleanup`. | Sonnet | 1 h | T1, L1, L2 | A fresh agent's first prompt contains the sheet; writing `chain-x.sh` in a scratchpad is denied with the `gate-run.ts` command. | Makes T1, L1 and L2 used. |
| S1 | Stage 1: `area-map.json` generator, `repin.ts --areas-changed`, area hashes in `proofKey`. | Opus (`Design:` the map rules, 45 min), then Sonnet (build, 3 h) | 4 h | T2 | Self-check: a change in one `Ep*` fix file selects only queues tagged EA fixes; an unmapped file selects all queues. | Repin and rerun of unaffected queues; a large share of the 42 % rerun minutes [I]. |
| S2 | Stage 2a: `ts3eafix.package`, bundle row in builds.json, queues pin the bundle, version read-back. | Sonnet build, Opus `Review:` of counters and namespace | 5 h + 30 min review + one game chain of about 2 h | S1, after the 12-19 release | Both packages load in one job with their read-back lines; after an edit in `ts3eafix` the `ts3fixes.package` hash is unchanged and its PASS rows are SKIP in the ledger. | Fix-only release retests repro jobs only: hours of game time per release [I]. |
| S3 | Stage 2b: `ts3n-eafix.asi` with the build-time site-list diff, `build.yml` and PLAYERS.md check for all modules; module names handed to the installer-cleanup agents. | Opus `RE:` for the site list (1 h), Sonnet build (5 h) | 6 h + one clean night | S2 | Build fails when a test site is added to both modules; core asi hash unchanged after an eafix edit; EA crash-fix repro jobs PASS on the bundle. | As S2 for native fixes. |
| S4 | Stage 2c: `ts3n-diag.asi`. | Sonnet, Opus `Review:` | 5 h | S3 | Shipped asi contains no diag section; timing queue smoke passes with the module absent. | Diag churn no longer changes the shipped asi hash [I]. |
| S5 | Decide stage 2d (save module) from one week of `ledger.ts summary`. | Fable (`Plan:`) | 20 min | T2 + 7 days | A go or no-go line in this doc with the count of save-only builds. | - |

Order: U1, U3, U5 first (in parallel, about 1 h), then U2, U4, U7, T1, T2 (three at a time), then U6, T3, T4, T6, L1, then T5, T7, L2, L3, U9, then S1. S2 to S4 after the 12-19 release. U1 to U7 and T1 together are about 8 h of agent time and carry almost all of the usage saving.

Savings overlap (U1, U2, U6, U7 and T1 all act on the same turns), so they do not add up. A fair combined estimate for last week's workload is 300 to 400M W, 30 to 40 % [I].

## 9. Not checked

- What the 53k first turn consists of, item by item (U7 measures it).
- Whether the Agent tool's hook input carries the model and description fields as assumed (U4 captures one).
- Whether sub-agents can get a shorter MEMORY.md than the main session.
- Why `--cache` was parked (T4).
- Lenovo and Duet usage.
- Per-model weight on the weekly meter (U8).
- The number of group A native sites that the core also hooks (S3).
