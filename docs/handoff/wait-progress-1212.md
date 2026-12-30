# Handoff: progress guards for the 1212b backlog (audit rule 22), 2026-12-12

Branch `bugfix/wait-progress-guards-1212` (worktree `.claude/worktrees/wait-progress-1212`), based on bd5323e43. Not merged.

Scope: 30 queues, 28 affected, 73 distinct repros, 189 waits, 37 distinct wait conditions. All 189 are guarded; the caps (`maxS`) are unchanged.
Rule 22 lines with the date after PROMOTE_AT: 86 in 28 queues before, 0 after [verified, `check()` of lint-repro.ts on all 30].

## Runner (tools/harness/repro-loop.ts, repro.ts)
- `until.progress {cmd, args?, path?, maxS}`: fails when neither the wait's own answer nor the signal moved for maxS. No answer restarts the clock.
  Host signals: `native_log {match}` (matching lines since the wait began), `saves_mark` (the two newest save folders). A bad entry fails the step.
- `sameMaxS`: no answer now restarts its clock too (more lenient for all existing users). `untilMet` (profile runs) now honours it; it refuses `progress`.

## Limits (measured = 21 days of repro logs, until met)
| Wait (count) | Signal | Limit s | Measured s |
|---|---|---|---|
| menu dialog (70) | game_state sub_state | 150 | 566 met, max 46 |
| re-cloud job (40), teleport gate result (3) | `recloud` log lines | 75 | whole job 536, max 147; the op's own quiet wait is 60 |
| save done (18) | saves_mark | 120 | 105 met, max 18 |
| CloudedBornLeft cap 120 (11) / 1200 (2) | `recloud` log lines / own value | 100 / 660 | 284 met, max 808; 660 = docs/370 sec. 210 |
| RecloudPending (8) | own value | 150 | 129 met, max 78 |
| live mode (6) | game_state sub_state | 150, 100 where the cap is 120 | max 74 |
| second pass (4) | own answer (feed count, lot) | 300 | 8 met, max 95 |
| born status (3) / checks 0 (1) | own answer | 75 / 200 | max 23 |
| spawn (2), tpgate pick (1) | own answer (skip reasons) | 90 | 0 / 3 |
| markworld (3) | own answer | 75 | 2 met, 0 |
| rhwork (1) | own sample count | 120 (6 samples) | none |
| liveness 2 sim days (2) | sim minutes | 180 | none |
| sim-time events: portal (2), hbsail (7), hbdock status out (1), rhplayer, rhnpc, NRaas held (2) | sim clock | 120 | portal 60 met, max 61; others none |

Weak: the sim-time events wait for EA or the live feed to act. Nothing shows "nearer"; the guard only catches a stopped clock. An event that never
comes still runs to maxS.
Gaps between `recloud` log lines were not measured (the log has no timestamps).

## Open
1. Mutants: 6 of 6 printed KILLED, but another run-mutants process started during the run, so this is no data (record deleted). Rerun
   `run-mutants.ts tools/harness/repro-loop.ts` with no other run alive before and after; then `git status` must be clean.
2. test-audit and dry-run per queue: only clouded-rabbithole-1211 had a dry run (rc 0). test-audit before/after comparison incomplete.
3. Other rules also become violations at the same date, see the V lines of `TS3_AUDIT_NOW_MS=1797307200000 node tools/harness/test-audit.ts <queue> --at start`
   (seen on the first 11 queues: lane-gate, clouded-group, rewind, smoke-stop, superseded). Not from this branch; they refuse a start as well.
4. `untilMet` has no `delta`: the world-liveness repros run as profiles, so `minutes_total atLeast 2880` is compared as an absolute value there [from code].
5. bugfix/lenovo-merge-mutants-1212 changes the same three files.

## Apply
Hold at a job boundary (`hold.ts on`, `hold.ts wait-job-end`), merge this branch into merge/integration-1212, rerun the audits and dry runs, `hold.ts off`.
It reaches master with the merge of merge/integration-1212. Before 2026-12-15 12:00 PHT.
Proof job first: `clouded-rabbithole-1211 --only sv-rh-on` (~45 min): menu, born fill, job, pending, rhplayer / rhnpc and rhwork guards. It has no save wait:
add one desimsave-fix-1211 job with a save. No `no progress` or `sameMaxS` FAIL may appear in a wait that would have been met.

## Review round 2 (2026-12-12 ~17:00 PHT), supersedes the rows above where they differ
Not ready to apply: no valid mutant run, no after-audit of all 30 queues, no dry runs on this head.

- Found and fixed: the 54 `native_log` guards matched `^ts3fixes: recloud ` and so missed every `recloud: ...` line (slicing, frozen F steps). They now
  match `^ts3fixes: recloud`. A sliced drop logs nothing between its first and last slice (RcSliceTick, from code); jobs of 133 and 147 s were met on a
  726-object lot (1207r2 builds), so 75 s could fail a good wait under the 120-180 s caps. The limit is now cap - 5 s, at most 150 s; born fill stays 100 s.
- Restart of the `sameMaxS` clock: cannot pass `maxS` (its clock t0 is separate and checked each poll, repro.ts and untilMet); stallGuard still runs in repro.ts.
  All 131 older users poll CloudedBornLeft (limits 660, 300, 120). [verified in code]
- rhwork: the sample count rises on every poll (CloudedRabbitHoleLive.cs:553), so 120 s is generous, but the guard hardly ever fires. Sim-time waits: a pause
  over 120 s fails them. Limits still to prove live: sim-time events except portal, the two liveness waits, the re-cloud limits above.
- Merge of 694d32ec7: resolved on `bugfix/wait-progress-merge-wip-1212` (6aab2f8c7), kept off this branch. It brings the whole pipeline-guards batch, and
  `builds.ts --self-check` is red there: 822 set builds since 2026-11-28 have no lineage (367 derivable, 455 not). Run the mutants from that branch
  after merging this one into it, or wait until integration takes master.
- Liveness (open point 4) confirmed: `untilMet` calls condMet without `delta`; the Baseline-BP logs seen show minutes_total ~20350-20870, so `atLeast 2880` is met on
  the first poll. Only world-liveness-bp and world-liveness-party-bp use delta. The run goes on to its profile cap (12 or 45 min), so data is still logged, but
  nothing proves 2 sim days. No liveness run was found: no livecensus hour/end line in probe-out/queue, docs/1002 says NOT run.
- bugfix/lenovo-merge-mutants-1212: real conflicts in repro.ts and repros.json among ~40 files (it carries the Lenovo EA merge). repro-loop.ts merges
  by itself. Merge it after this branch: repros.json by id, repro.ts keep both sides.

### Refusals from 2026-12-15 12:00 PHT, besides rule 22 (audit-start-1212b.txt, integration branch, 30 of 30 queues rc 0, no V line for them today)
| Rule | Queues | Right? | Fix, estimate |
|---|---|---|---|
| clouded-group | 15 | right | snapshot-worlds.ts per queue, dry-run: ~45 min |
| rewind | 11 | right for correctness queues; timing queues not checked one by one | `"rewind": "auto"` or false with a reason: ~20 min |
| lane-gate | 7 (28 lines) | right: the 1212b set is registered on the integration branch only | gateBranch plus a gate stamp, or merge to master: ~10 min edits, gate run apart |
| smoke-stop | 1, direct-sim-save-1211 | right | `"stopQueueOnFail": true` on bp-dsave-smoke: ~2 min |
| superseded | 1, clouded-hbsail-live-1211 | looks like a rule bug [inferred]: integration-1212b-on is a variant of the same set | let the rule skip variants of the set: ~15 min |
wait-progress: 84 lines in 28 queues there. After: only clouded-rabbithole-1211 was audited on this head (0 wait-progress; rewind and clouded-group remain).

## Audit refusals, build round 3 (2026-12-12), supersedes the refusal table and open point 4 above
Rewind and clouded-group were only analysed here; built in round 4 below.

| Fix | State |
|---|---|
| `delta` in profile runs | 61159031a. `untilAll()` in repro-loop.ts, used by untilMet and both until loops of repro.ts. Only world-liveness-bp and -party-bp use delta. Two new mutants, not run |
| superseded | 7356e2eef. Rule bug confirmed: -on and the plain set share srcDigest, the plain one was built 12 s later. Two new mutants in audit/pins.ts, not run |
| smoke-stop | direct-sim-save-1211: job-level stopQueueOnFail on bp-dsave-smoke |
| rewind (11 queues) | done in round 4 |
| clouded-group (15 queues) | done in round 4 |

delta: 2 sim days take about 5 min at ultra (~11 sim minutes per s in other logs), so the 12 min window is long enough [inferred, not run
on these repros]. An until cut by the window end now logs "until NOT met: the window ended"; it is not a FAIL.

Facts for the two open fixes [from code unless marked]:
- None of the 11 rewind queues is a timing queue by its own note (clouded-query-ls and clouding-apex-ls say CORRECTNESS ONLY, the liveness ones a
  ratio gate). `"rewind": "auto"` fits all of them, with one open question: in world-liveness-abba/-s4 the second ON arm would start from a rewind of
  the first, the same start state. Decide whether the repeats may share a start state before setting auto there.
- queue.ts accepts only "auto" or "off" at queue level; `"rewind": false`, which the rule text offers, makes it throw. The opt-out is "off" plus
  `rewindReason`. The rule does not ask a reason for "off" (hole, not fixed: it would flag more queues).
- carrysave-a/-b/-e have "rewind": "off" without a stated reason. Every job there has a load_save step, so rewindBlock keeps it cold and in place:
  auto changes neither order nor start. carrysave-b is not independent (b2 and b3 load the save of b1): no independentJobs there,
  although snapshot-worlds.ts --out would add it.
- movieset-diag: two of three jobs have a job-level rewind false, the third then has no partner; auto changes nothing.
- clouded-query-ls: queue-level stopQueueOnFail true stays (the tool does not add independentJobs then).
- snapshot-worlds.ts --out rewrites the file with 1-space indent. The queue files are CRLF with their own layout: set the keys by hand and
  check that the parsed JSON equals the tool's output, to keep merges with the integration branch small.
- Reordering by rewindGroupBySave can change run order: 1208v-rerun1, careers-settle-rerun2. Note it per queue after the dry run.

Also seen: `repro.ts list` throws on a repro without `save` (line 45), before this branch's change. Not fixed.

### For the verification agent
Run mutants with run-mutants.ts of 694d32ec7 only: tools/harness/repro-loop.ts (8) and tools/harness/audit/pins.ts (7, check
`node tools/harness/test-audit.ts --self-check`). Then the 30 audits with TS3_AUDIT_NOW_MS=1797307200000 and the dry runs, after the two open fixes.

## Round 4 (2026-12-12): rewind and clouded-group, supersedes both "open" rows of round 3
Commits, in this order (the last one is separate on purpose):
1. Tools: rule 9 names the opt-out that queue.ts accepts (`"rewind": "off"` plus `"rewindReason"`). `snapshot-worlds.ts` leaves `independentJobs` out when
   a job loads a save another job of the queue writes (`saveDeps`), and keeps a stated rewind opt-out. Self-check extended.
2. clouded-group, 15 queues. Only clouded-carrysave-b-1211 has a save dependency (b2, b3 load CloudedCS-b1 of b1): no `independentJobs`.
   clouded-query-ls-1212 keeps its queue-level stop, so none either. The other 13 have it.
3. Opt-outs `"off"` with a reason: world-liveness-abba-1211, world-liveness-s4-1211 (below); clouded-carrysave-a/-b/-e and clouded-1208z-movieset-diag,
   which were "off" already (no job there can rewind; "auto" would only move the chain from Bin state apex to apex-rewind).
4. LAST commit of the branch, "rewind auto in 9 queues": **may reach the live queues only once the fixed rewind tool
   (bugfix/rewind-catch-toy-1212) is on the integration branch.** The tool can report `verify` passed while a thread is in the wrong wait
   (1-2 of 20 gap rewinds on the toy, not checked in the game). To hold it back, merge its parent commit, not the branch tip.

**Holding commit 4 back does not stop rewinds.** Without a queue-level key, queue.ts defaults to "auto" when the Bin's bridge pair has rewind mode
(`rwPlayer`, queue.ts). [verified by dry run of the old files: "Bin state player-rewind at the start"; that Bin state apex has the same pair is from code,
turbo-compat.ts STATES]. Only `"rewind": "off"` (or TS3_REWIND=off) avoids the tool.

| Queue of rule 9 | Rewinds with auto, and by default before | Now |
|---|---|---|
| world-liveness-correct-1211 | 2 of 3 jobs | auto (commit 4) |
| clouded-query-ls-1212, clouding-apex-ls-1212 | 1 of 3 jobs each (the one after the smoke) | auto (commit 4) |
| clouded-sweep-allworlds-1208x3 | no job starts; every sweep rewinds per lot (`sweepRewind`) | auto (commit 4) |
| clouded-careers-settle-rerun2, clouded-rabbithole, clouded-season-settings-1212c, ea-pins-recloud, ea-stone-keep | none | auto (commit 4) |
| world-liveness-abba-1211 | lv-on-b from lv-on-a's snapshot | off |
| world-liveness-s4-1211 | jobs 2-4 from job 1's snapshot | off |

If commit 4 is held on 2026-12-15 12:00 PHT, rule 9 refuses those 9 queues. They can start before that only with the default rewind above. To run them
without the tool, set `"off"` with a reason; that also passes the rule.
Queues outside rule 9 that say "auto" already and do rewind: clouded-sweep-b-1208z and the two sweeps of clouded-1208v-rerun1 (per lot).

Comparable with earlier runs:
- clouded-sweep-allworlds-1208x3: 10 of 11 jobs move (grouped by save). Compare per job, not by position or time in the run. No other queue changes order.
- world-liveness-abba/-s4: never run; every arm now loads fresh. A run made with the default would not compare.
- commit 4 makes chain scripts that ask `queue-rewind.ts state` set Bin state apex-rewind instead of apex.

Not in the 30 audited queues, not changed: clouded-smoke-ea-half-1208x3 (in 29-x3rest.sh.hold and 30-x3rest-alienware.sh) fails both rules too.

Checks on the final files (all 22 changed queues):
- Audit at 2026-12-15 12:00 PHT: 0 findings of `rewind` and `clouded-group`. All still exit 2: `lane-gate` in 5 (4 lines each: 1208v-rerun1, careers-settle-rerun2,
  sweep-allworlds, sweep-b-1208z, venues-resort-1208z) and `launcher-cmdline` in all 22, two lines about the live chain's own launcher (pids of chain
  `rabbithole`, started 17:15), so machine state, not the queue.
- Dry run: 21 rc 0. clouded-1208v-rerun1 rc 2 as a whole file ("save Baseline-Rivervue missing in Saves/", rv-saveload); rc 0 with the `--only` list of
  29-x3rest.sh.hold, which leaves that job out.
- `snapshot-worlds.ts --self-check` and `test-audit.ts --self-check` ok. No mutants run, no game run.

Verification agent: the round 3 list above, plus mutants for tools/harness/snapshot-worlds.ts (`saveDeps`, `withFlags`: no mutant lines exist yet, write them)
and tools/harness/audit/queue-lint.ts (3); the audits of the 8 backlog queues this round did not change; dry runs of those. Run audits with no other chain
launcher alive, or ignore `launcher-cmdline` lines that name one.

## Round 5 (2026-12-12 ~18:00 PHT): fold branch, rewind-off branch, trial merge. NOT ready to fold: mutants open

Branches (wait-progress-guards-1212 stays at 175612d84, "rewind auto", held back):
- `bugfix/wait-progress-fold-1212`, from eadda92ce: the one to fold once the list below is done.
- `bugfix/wait-progress-rewind-off-1212` (755078e51, from eadda92ce): the same 9 queues with `"rewind": "off"` and a reason. Merge this OR 175612d84.
  Extra run time against auto (dry run, 120 s per fresh start): world-liveness-correct ~4 min, clouded-query-ls ~2, clouding-apex-ls ~2, other six 0.
  The sweeps of sweep-allworlds lose per-lot isolation: lots after a failed lot can be tainted. All 9 dry runs rc 0, 0 V lines.
- `bugfix/wait-progress-trial-1212` (worktree wait-progress-trial-1212): f56c6e98e + eadda92ce + 694d32ec7 + the ea-half commit. No conflicts. Self-checks
  ok: snapshot-worlds, repro-loop, test-audit, run-mutants, builds. Not pushed; not for integration. 694d32ec7 is merged only here (a direct merge
  into the fold branch conflicts in 5 files without f56c6e98e).

ea-half-1208x3: also failed wait-progress (25 waits in 12 repros), now guarded like the clouded-sweep twins. Only lane-gate is left. Only 29-x3rest starts it;
30-x3rest-alienware names it in a comment.

launcher-cmdline: does not refuse a normal watchdog start [verified: chain `rabbithole` was started that way on 12-12 and armed; code: the caller's own
ancestors are left out]. Any OTHER live `bash -c` that names a chain script refuses it, also an agent's shell.

Still running when this was written (scratchpad of the session, `aud/summary.txt` and `mut.log`, both end with ALLDONE):
- aud.cjs: audit at the deadline plus dry run (own --only) of every backlog spec, on the fold branch. 4 done: launcher-cmdline only for hbdock-live-rerun1 and
  hbsail-live; lane-gate 4 lines each for desimsave-fix and direct-sim-save (dry rc 2 for that reason).
- mut.cjs in the trial worktree: snapshot-worlds (10), repro-loop (8), queue-lint (4), pins (10), env (7), test-audit (7), each only when no other run-mutants
  lives. mut.log has older lines of another agent above the first `## ` line. A killed run leaves a mutant in the file; the next run repairs it.
  Run them in the trial worktree: pins, queue-lint, env and test-audit have other blobs there than here, and records go by blob.

Open, in order:
1. Read both logs; kill survivors, rerun no-data.
2. repro.ts has no mutant marker and no record, so gate-check fails it (rule 2). It has no self-check and talks to the fixed port 47891, which a live game uses.
   Proposal: a repro-wiring-selftest with a preloaded fetch stub, as queue-wiring-selftest.ts does for queue.ts.
3. gate-check.ts --branch bugfix/wait-progress-trial-1212 --base f56c6e98e: not run. The selftest stamp needs the full run anyway.
4. Live proof: `clouded-rabbithole-1211 --only sv-rh-on` (~45 min) and one desimsave-fix-1211 job with a save (see Apply), on the folded head.

## Round 6 (2026-12-12 ~18:05 PHT): NOT ready to fold, mutant runs and gate-check open. Supersedes the open list of round 5
Done on `bugfix/wait-progress-fold-1212`:
- Merged the rewind-off branch (755078e51); 175612d84 stays out.
- `repro-wiring-selftest.ts` (12 cases, ~2 s, class TIMING): real repro.ts, stubbed fetch, virtual clock. 12 mutant markers in repro.ts, NOT run yet.
  Not covered: the reload loop in `sweepDeps` (needs a real rewind session); its `untilAll` call has no marker.
- Guards for clouded-householdwish-sv and farcareer-bp (9 waits): the two 29-x3rest queues that still failed wait-progress. Re-audited: lane-gate only
  (plus launcher-cmdline, machine state).
- snapshot-worlds: the first run ended "file was not restored", rc 2, no record: 9 killed, 1 survived. The survivor's marker text also matched
  `worldOf`, earlier in the file. Marker narrowed, second marker and an assert added (11 markers now), NOT rerun.

Does clouded-sweep-allworlds really rewind between lots? Yes, the "no" of the other agent is wrong. [code] Every job has `sweepRewind: true`; without a
queue key queue.ts defaults to "auto" when the Bin's bridge pair has rewind mode (`rwPlayer`), also in Bin state apex, and then turns player-rewind on.
[verified by dry run on today's Bin: all 11 sweeps "hold their own rewind session per lot"]. Only a dirty lot (FAIL, new script error) is rewound: every
sweep summary found in the logs says `rewound 0`, so the isolation has not been used so far. With "off" it is lost: rerun lots after a failed lot.
Queues that still say "auto" and sweep with rewind: clouded-sweep-b-1208z and the two sweeps of clouded-1208v-rerun1. Not changed; needs a decision.

Open, in order:
1. `mut.log` (trial worktree) still runs: repro-loop, queue-lint, pins, env, test-audit. Wait for ALLDONE. `aud/summary.txt` too; its lines from before
   this round for the 9 rewind queues and the two guarded queues are out of date, audit those again.
2. Then merge the fold branch into `bugfix/wait-progress-trial-1212` (first look at its dirty snapshot-worlds.ts: discard it, the fold version is
   newer). That merge is the one for integration: it has builds-lineage and the fixed run-mutants.ts, and pins, queue-lint, env, test-audit have their
   final content only there. Records go by blob.
3. Run there: `run-mutants.ts tools/harness/snapshot-worlds.ts`, and
   `run-mutants.ts tools/harness/repro.ts --check "node tools/harness/repro-wiring-selftest.ts --self-check"`. Rerun any no-data of step 1.
4. `gate-check.ts --branch bugfix/wait-progress-trial-1212 --base f56c6e98e`, then push it to dev.
5. Live proof as in round 5, item 4.

## Round 7 (2026-12-12 10:15 UTC): trial branch final, checks stopped for the landing. NOT gate-ready yet. Supersedes the open list of round 6
Work only in the trial worktree (`.claude/worktrees/wait-progress-trial-1212`); the fold branch is merged there. Integration tip bd5323e43 is an
ancestor, so every tested file version is also the version after the integration merge.

Done: clouded-sweep-allworlds-1208x3 back to `"rewind": "auto"` (a sweep rewinds only after a FAILed lot; lots after a rewound FAIL lot count as
unconfirmed until the rewind tool is fixed, see its note). clouded-sweep-b-1208z and the rerun1 sweeps unchanged; the other 8 queues of the
rewind-off commit stay `off`. The snapshot-worlds.ts leftover was marker lines only, no mutant; discarded, the fold version is newer.

Mutation records, by blob of the final version:

| file | markers | record |
|---|---|---|
| repro-loop.ts | 8 | 8 killed, 0 survived (60123570cf) |
| audit/history.ts | 21 | 21 killed, 0 survived (ecf75c1a08) |
| run-mutants.ts | 26 marker lines | 16 killed, 0 survived (a7c3bfbcd5) |
| snapshot-worlds.ts | 11 | not run on this version |
| repro.ts | 12 | not run |
| test-audit.ts | 7 | not run on this version |
| audit/queue-lint.ts | 4 | not run on this version |
| audit/pins.ts | 10 | not run on this version |
| audit/env.ts | 7 | not run on this version |

The older audit results (`aud/summary.txt`) are void: the run stopped after part of the set and the branch changed under it. Only
clouded-sweep-allworlds-1208x3 was audited after its change: 4 lane-gate and 2 launcher-cmdline lines, nothing else.

Open, after the hold "landing harness batch" is gone (`node tools/harness/track.ts status`), in the trial worktree, one at a time:
1. `node tools/harness/run-mutants.ts tools/harness/snapshot-worlds.ts`; the same for audit/queue-lint.ts, audit/pins.ts, audit/env.ts, test-audit.ts;
   `node tools/harness/run-mutants.ts tools/harness/repro.ts --check "node tools/harness/repro-wiring-selftest.ts --self-check"`.
   Do not stop it halfway: it changes the file in place. Kill survivors with better tests, then rerun that file. repro-loop took ~8 min.
2. Commit first, then audit the final tip: `node <main checkout>/probe-out/wait-progress-aud2.cjs <trial worktree, absolute> <out dir>` in the
   background. It takes every merge-integration-1212 backlog script (also .hold, so 35 to 43 and carrysave-d and -e), audit plus dry run with `--only`,
   at the deadline date; resumable, and `summary.txt` ends with `ALLDONE <tip> specs=N errors=N`. Lines with ERROR or TIPCHANGED do not count.
   test-audit.ts has no `--only`, so it audits the whole queue. Expected: lane-gate, and launcher-cmdline from the live chain.
   25-proof-block and 31-stairnear use other worktrees and 00-resume has no queue list: listed as SKIP. The script itself has not been run yet.
3. `node tools/harness/gate-check.ts --branch bugfix/wait-progress-trial-1212 --base f56c6e98e` in the background. If integration moved past bd5323e43
   with the landing, merge it here first and check that the blobs above did not change.
4. Live proof as in round 5, item 4.

Integration merge, only when 1 to 3 are green and no queue job runs (main session or merger):
```
git -C .claude/worktrees/merge-integration-1212 status --short          # must be empty
git -C .claude/worktrees/merge-integration-1212 merge --no-ff bugfix/wait-progress-trial-1212 -m "🔀 Merge bugfix/wait-progress-trial-1212: progress guards, queue grouping and rewind settings, run-mutants fix" -m "Assisted with AI"
git -C .claude/worktrees/merge-integration-1212 diff --stat bugfix/wait-progress-trial-1212   # empty when integration was still an ancestor
```
