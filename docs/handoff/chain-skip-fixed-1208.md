# Handoff: chain skip-fixed (2026-12-08)

Branch `feature/chain-skip-fixed-1208`, worktree `.claude/worktrees/chain-skip-fixed-1208`. Stopped at the usage cap (98%). **No code is written yet.** Only this design exists. Nothing was run.

## Problem
A running chain keeps the build it started with. After a triage fix lands (pushed, plus `propagate.ts add`), the chain's later jobs still hit the same known failure. Example from chain clouded-1207r1f: `bp-clouded-proxy` failed at 03:35Z on the careers step. The fix for it is bugfix/proxy-r1f-1208 `55e3bcaaa`, which touches `mods/ts3fixes` and `repros.json`. `bp-clouded-rhhh` then failed again on that same step at 05:02Z and spent 31.6 min doing it.

## Facts read (verified)
- chain.ts runs `queue.ts` with cwd = the line's worktree, so the worktree's queue.ts runs. propagate runs only at queue start. The rhhh queue had already started before the fix existed, so the skip check has to run **per job inside queue.ts**, not only in chain.ts.
- Every rhhh and proxy job has `save: "menu"`. The world comes from the repro's first `load_world` step (`args.file`, for example `Bridgeport.world`), so the world key must be read from there.
- builds.json rows carry `commit`: 1064 of 1350 do. The r1f set has `ts3fixes.package.clouded-1207r1f` = f49dcf739. That makes it possible to tell whether a fix is in the build.
- The careers step `mustMatch` is the same text in clouded-proxy-bp (step 12, hard) and clouded-rhhh-bp/sv (step 15, hard). The rhhh step (16) is hard. The desimhome step (proxy step 21) is `soft`. `optional` steps also don't fail the job (repro.ts:205).
- In queue.ts, the job loop is at about line 3896. The N/A skip pattern to copy is the `skipIfMissing` / `miss.length` block, which appends a row and calls `clearJob(); continue`. `naRow` needs a verdict line that starts with `N/A: `.

## Design (to build)
1. **Record (fix-ledger.jsonl, no new store):** add an optional field `fixed: FailSig[]` to the row. `FailSig = { job, world, cmd?, args?, mustMatch?, logRe? }`. `world` is `*` with `--any-world`.
   - `propagate.ts add` gets new flags: `--queue <queue.json> --job <id> --fail "<FAIL text>" [--any-world]`.
   - It parses the FAIL text with `FAIL_STEP_RE = /repro step (\w+) answer does not match \/(.*?)\/: /`. If there is no step match, it falls back to `LOG_RE = /events not fired: log \/(.*?)\/ \d+ lines \(want/`.
   - It looks up the step in the job's repro (taking `repros.json` from the queue's own checkout) and stores the step's `args` and the world.
2. **New module `tools/harness/skip-fixed.ts`** with pure functions and a CLI:
   - `parseFail`, `worldOf(job, repro)`.
   - `containsFix(cwd, rev, fix)`: checks whether `rev` contains the fix. It returns true if the fix commit is an ancestor of `rev`, or if `rev-list --right-only --cherry-pick rev...commit ^base` is empty. It returns 'unknown' if a commit is missing.
   - `fixInJob`:
     - `kind` game: map the fix's changed files to pins with `needsOf`, then call `containsFix` on each pinned build's builds.json `commit`. A pin with no commit gives 'unknown'.
     - harness/setup: check the worktree HEAD.
   - `matchJob`, which returns skip / known / ambiguous:
     - **skip:** a hard step with the same cmd + mustMatch + args, in the same world (or the record's world is `*`). The same applies to a `logRequire` key equal to `logRe`.
     - **known:** a soft or optional step matches. The job runs, and `row.knownFixed` is set and logged.
     - **ambiguous:** a different world, different args, or an in-build result of 'unknown'. These are logged only and never skipped.
   - `liveChainOf(queueDir, root, file)`: finds the live chain whose `run` queue is this one. This works with the old chain.ts on master, so no env var is needed.
   - Deferred list: `probe-out/queue/<chain>-deferred.json` holds `{chain, jobs:[{at,cwd,queue,job,fix:{branch,commit},sig,why}]}`, deduplicated on cwd|queue|job.
   - CLI:
     - `check <queue.json> [--job id]`: dry run.
     - `deferred <chain>`: prints chain.ts specs as `<cwd>:<queue>?--only=a,b`, for the merger's repin.
     - `--self-test`.
3. **queue.ts:** after the `miss` block, call the gate, wrapped in try/catch so an error means the job runs. On a skip, the verdict is `N/A: SKIPPED-FIXED <record> fix <branch> <commit>`: the job is added to deferred and the loop goes on to the next job. The gate skips only inside a live chain. Outside a chain it only logs "would skip". Kill switch: `TS3_SKIP_FIXED=0`. It acts only on ledger rows that carry `fixed`, so in practice it is opt-in per record.
4. **chain.ts:** the status output gets a `deferred: N job(s)` line, and nothing else changes.
5. **Docs:**
   - docs/377: add a "Skip fixed failures" section. No new doc number is needed.
   - `.claude/agents/ts3-fail-triage.md`: add the `propagate.ts add ... --queue --job --fail` step.
   - `.claude/agents/ts3-merger.md`: the repin includes `skip-fixed.ts deferred <chain>`.
   - Update PLAN.md in the same commit.
6. **Self-test cases (real lines from 12-08 chain-clouded-1207r1f.log):**
   - careers: `FAIL: repro step reflect_call answer does not match /cloudedborn: careers equal [1-9][0-9]* differs 0 missing 0 jobs [1-9][0-9]* held 0/: cloudedborn: careers equal 0 differs 0 missing 67 jobs 0 held 0 regen 88 picks 0 first 0xF87500F61A44F070 Beau Merrick missing`. A record from bp-clouded-proxy must make bp-clouded-rhhh **skip**, and must make sv-clouded-rhhh **ambiguous** (other world).
   - rhhh: `FAIL: repro step reflect_call answer does not match /cloudedborn: rhhh parked [1-9]\d* rhout [1-9]\d* readers ok /: cloudedborn: rhhh parked 0 rhout 0 readers FAIL  guards 0 demand 0 on True`. A record from sv-clouded-rhhh must make bp-clouded-rhhh ambiguous, but skip with `*`. sv-clouded-proxy has no rhhh step, so it gets no match.
   - Soft: `SOFT FAIL step 21 reflect_call: FAIL: repro step reflect_call answer does not match /clouded-desim: gohome-check sim=.* paged=True instantiated=True/: clouded-desim: gohome-check none (gone 3)` must give **known**, not skip.
   - Also test `containsFix` in a temp git repo (ancestor, cherry-picked, absent), the deferred round trip, and `liveChainOf`.

## State
- Built: nothing. Self-tests: none yet. selftest-all has not been run on this branch.
- Left: everything in the design above. Estimate about 1-2 h for one agent.

## Merge timing
The change is in tools/harness/*.ts. Merge it only at a chain gap: `node tools/harness/track.ts status` must show no chains and no job. At 05:41Z on 12-08, chains clouded-1207r1f, saveload-1208, static-sample-1208, 1207r2j and 1207r2k were running. Chains running now use queue.ts from their own worktree. They pick this up only after the merge to master plus `propagate.ts add feature/chain-skip-fixed-1208 --kind harness --scope all`, and then only at their next queue boundary.
