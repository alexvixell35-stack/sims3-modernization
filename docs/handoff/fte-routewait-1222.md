# fte-routewait-1222 handoff (2026-12-22, WIP, stopped at the context limit)

Branch `bugfix/fte-routewait-1222`, worktree `C:\ts3wt\fte-routewait-1222`, from 55e14c47b.

Done (WIP, not compiled, tests not confirmed):
- Route wait `cloudedrecloudroutewait` ported from ff98500bf / 41e2d6f97 by hand, not merged: `bugfix/cancel-first-rerun5-1222` differs from the common base 8b14c1258 by the whole cancel-first feature and preplancbgreet, and ff98500bf also holds two ports that need cancel-first.
- CloudedRecloud.cs, RecloudCore.cs, Fixes.cs, Instantiator.cs, build-fixes.ts, registry row 9668-9670, recloud tests + mutants.
- FarTake.cs farcensus reply now has `routewait=waits/cleared/retry` before `eligible-teen=` (0/0/0 = wait not needed, n>0 = used).

Open:
1. `tools/selftest/recloudtrigger/run.ts` checks and mutants: script `C:\ts3wt\_selftest-logs\rwport.cjs.2.cjs` was run; verify with `git diff --stat` and run `node tools/selftest/recloud/run.ts`, `node tools/selftest/recloudtrigger/run.ts` and the changed mutants (`--mutate`).
2. Build ts3fixes (and check the agent package) as `...-fte-routewait-1222-ea169` with build-fixes.ts, version read-back, register in docs/data/builds.json (lineage far-take-teen-elder-1221), stage to the main game-copy.
3. repros.json `far-take-teen-elder-sv`, the "after" farcensus step: take count `fte takes=(?:[0-9]*[1-9][0-9]*/[0-9]+|[0-9]+/[0-9]*[1-9][0-9]*)` (today it accepts 0/0), with a regexCases entry that has 0/0 in noMatch.
4. Queue `far-take-teen-elder-rerun3-1221.json` from rerun2: new package and pin, logRequire `settings on: ... kCloudedRecloudRouteWait` and `far census .* routewait=\d+/\d+/\d+ eligible-teen=`, with regexCases. The lot-limit never-log check stays. A mods/ change means no gateWaived. Dry run.
5. Slot script `ftrw-all.cjs` modelled on epslice2-all.cjs, naming bcfix, epslice2, seasonfu, impcp, shrgt; `slots-graph-1222.cjs` with no cycle; start detached, last in line.

## Update 2026-12-22 (second agent, head after 3c7fced32)

- Port review (by eye, not compiled): `mods/ts3fixes/src` matches ff98500bf. Two pieces were missing and are added: `cloudedrecloudroutewait` in the ts3agent patch names (PatchHandlers.cs, so the agent package needs a rebuild too) and the exempt entry in fix-repro-check.ts (passes). sites.json entries of 41e2d6f97 are cancel-first only.
- repros.json `far-take-teen-elder-sv` "after" farcensus rejects takes=0/0 (open item 3 done).
- registry.md next free is 9671+. `registry.ts check`: same output as base 55e14c47b, exit 1 on both.
- Selftests `recloud`, `recloudtrigger`, `frozenpageout`: run started by the second agent, results not read yet (rerun them if no result is recorded below).
- Left: the three selftest results, route-wait mutants, EA builds (ts3fixes + agent), queue rerun3 + dry run, slot script.

### Selftest results (2026-12-22)

- `recloudtrigger`: exit 0. `frozenpageout`: exit 0 (core and wiring ok).
- `recloud`: exit 1. Seen: `FAIL wiring: docs/399 S2 off path` (wants 10 `if (stepped` guards, CloudedRecloud.cs has 9). The same predicate is false on base 55e14c47b (9 there too), so not from this port. Output was cut to the last 8 matching lines: earlier failures and the route-wait mutant lines (first five added) were not seen. Rerun with the full output kept and compare with base.

## Update 2026-12-22 (third agent)

- `recloud` exit 0 after pinning 9 `if (stepped` guards (7452da07f replaced one with `RecloudSlicedWalk`).
- EA builds registered and staged: `ts3fixes.package.fte-routewait-1222-ea169` (2dcf4e2cbbb7, refs-resolve 0/0/0/0), `ts3agent.package.fte-routewait-1222-ea169` (806eb3183624), lineage far-take-teen-elder-1221.
- Queue `far-take-teen-elder-rerun3-1221` written, dry run exit 0 (1 WARN: farcensus regex over the check budget, older).
- `register` auto-repinned the agent pin of the 1221, rerun1 and rerun2 queues; set back by hand (already run). A later `register` of this lineage may move them again.
- Left: route-wait mutants (merger), Steam builds, slot script `ftrw-all.cjs` + `slots-graph-1222.cjs`, gate-check.
