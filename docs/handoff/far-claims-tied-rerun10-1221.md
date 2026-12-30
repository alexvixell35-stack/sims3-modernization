# far-claims-tied rerun10 handoff (2026-12-21)

Done on bugfix/far-claims-tied-wake-1221:
- ca914df93: RcRouteClear applies the route-cross pass-by check (RtCrosses, switch cloudedrecloudroutecross) to the §187 feed op (Cb2Feeding) too; RtFeedScan gives the feed its fresh scan and lot box. Household, selected, unknown-scope Sims unchanged. Selftest: recloudtrigger pin + 3 mutants; householdexempt lists the two RouteCancelsKeeper sites from 58837ae7e.
- 28824759c: ts3fixes.package.claims-tied-cross-1221-ea169 registered (lineage bugfix-far-claims-tied-wake-1221), staged in game-copy.
- Queue tools/harness/queues/far-claims-tied-rerun10-1221.json, dry-run OK. selftest-all (incremental, 324 checks): 0 FAIL.

Open (next agent):
1. `node tools/harness/gate-check.ts --branch bugfix/far-claims-tied-wake-1221 --base 8b14c1258`
2. Push to dev (GH_TOKEN="$PERSONAL_GITHUB_TOKEN").
3. Chain: `chain.ts start far-claims-tied-rerun10-1221 --after gapa2-timestatue5-1221c,t4-wake-reentry-1221d,gapa2-lights8-1221c tools/harness/queues/far-claims-tied-rerun10-1221.json` from this worktree. The first try printed nothing and wrote no chain file: check why. The t4 chain is now 1221d; cancel-first-ab-1221 does not exist.
4. Autoshare poster (if any): WT/FOLDER from queues[0].cwd of the chain json.
5. PR #3 comment: cause + fix + rerun.
6. propagate.ts add after push.

t4 lane (gapb2-generic-decay, lot 0x7D6F001A00D62480): same "route cancel in flight" pattern, but the op there is the ep-venue re-cloud (EvrQueue, CloudedBorn.cs ~2571-2612), not the feed, so this change does not cover it. Porting it needs `|| <ep-venue op is running for this lot>` in `cross` (and the scan), as for Cb2Feeding.
