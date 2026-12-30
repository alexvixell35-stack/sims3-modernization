# far-claims-tied rerun12 handoff (2026-12-21, second update)

Done on bugfix/far-claims-tied-wake-1221 (pushed to dev):
- 832c2cc11: visitor-out fix (docs/405 §29).
- 18e46c702: ts3fixes `ts3fixes.package.claims-tied-visitor-1221-ea169` (sha256 0f9f441b50e3..., tuning d4546417f53c, EA 1.69 refs, staged in game-copy), registered with lineage bugfix-far-claims-tied-wake-1221 (auto-repin: 0 queues moved). Queue tools/harness/queues/far-claims-tied-rerun12-1221.json (dry run clean; repro far-claims-tied-sv turns unloaddesimhomewake ON, logRequire reads wake-home=True; gateWaived removed). Fix-ledger row, docs/405 §29 header, PLAN line 1.
- selftest-all incremental: 217 PASS, 0 FAIL (73 TIMING deferred). Mutants unloaddesim: 115 killed, 0 survived, recorded with gate-check --record-mutation.

Open:
1. gate-check: first run hit my own 25 min timeout while waiting for the shared selftest lock (gate-check gap2-rerun7-1220 held it). Rerun started detached, log probe-out/claims-visitor-gate2.log (main checkout). Read its verdict; never restart while it runs (exit 4).
2. On PASS: `node tools/harness/chain.ts start far-claims-tied-rerun12-1221 --after gap2-faraway-rerun12-1221 --after gapa2-timestatue7-rerun5-1221 tools/harness/queues/far-claims-tied-rerun12-1221.json` from this worktree (check first for a newer chain, e.g. a savematrix rerun), plus one autoshare (pattern C:\ts3wt\_selftest-logs\start-slot4-1221g.cjs).
3. PR #3 comment (rodneypantonial/sims3-modernization-dev issue 3, GH_TOKEN="$PERSONAL_GITHUB_TOKEN"): cause + fix + rerun12.

- At fold: `unloaddesimhomewake` defaults ON (Rodney standing rule: clouding features ON).
