# Handoff: gap2-festival rerun12 (2026-12-21)

## Done on bugfix/gap2-rerun7-1220
- Hidden-spawn deps cherry-picked (not the 90-commit merge): 3da3a6467 (detach.ts), 02a6a334a (windowsHide sweep, conflicts in TESTING.md/selftest-all/cloudedcensus resolved keep-both), 88a0f38c8, cfcd76786, c2f919c4b (hide-spawns.ts; chain.ts lintHide dropped as in the commit; claude-clear-probe/claude-handoff-lab files not in this lane were removed from the pick). 87a491b69 adds windowsHide on 18 lane-only spawn sites; `node tools/harness/hide-spawns.ts --self-check` prints ok.
- Queue tools/harness/queues/clouding-gap2-rerun12-festival-1221.json (5120f10d1): copy of rerun10, same pins, gateWaived (repro-only). `queue.ts --dry-run` exit 0.

## Open
1. Selftest running: `node tools/selftest-all.ts` log probe-out/selftest-gap2.log (601 checks, slow under load; waiter log in agent task brfgeda3w). Need 0 FAIL, else fix and rerun with --failed.
2. Push: `git -c credential.helper= -c 'credential.helper=!f(){ echo username=x-access-token; echo "password=$PERSONAL_GITHUB_TOKEN"; }; f' push dev bugfix/gap2-rerun7-1220` (+ refs/notes/gates).
3. Start chain: none of the six named pending chains exist yet (chain.ts --after refuses unknown chains), so no --after: `node <main>/tools/harness/detach.ts --out probe-out/queue/chain-gap2-festival-rerun12-1221.start.log -- node <main>/tools/harness/chain.ts start gap2-festival-rerun12-1221 C:\ts3wt\gap2-rerun7-1220:tools/harness/queues/clouding-gap2-rerun12-festival-1221.json`. Re-check `chain.ts status` for the six chains first and add --after for those that exist then. Queue also waits for idle machine itself.
4. PR #3 comment to redpantonial02 after the chain started: rerun10 cause (festival kick re-pending after hour-only clock jumps restart the season at day 0), fix af5c199fb (season keep on repro steps 13-15, 28-31, 34, 36-39), chain gap2-festival-rerun12-1221.

## Update (later 12-21)
- Selftest run 1 (log probe-out/selftest-gap2.log, still running at 523 lines of ~700): one FAIL so far, dryrun-memo.ts --self-check. Cause: hide-spawns.ts had an `import ... from '../csc-shim.ts'` inside a template string, which dryrun-memo codeText followed (ENOENT). Fixed in a57bd992f (also an upstream bug in c2f919c4b on dev/master; tell its owner). After the run ends: `node tools/selftest-all.ts --failed` must show 0 FAIL, then push, start chain, PR #3 comment (steps 2 to 4 above).
- The waiter task for the log matched too early; ignore it. No process of mine is still alive except the selftest-all run (log above, --max-hours 2).
