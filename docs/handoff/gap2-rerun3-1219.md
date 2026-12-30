# gap2 rerun3 (2026-12-19/20): handoff

Lane branch `bugfix/gap2-rerun3-1219` (dev), worktree `C:\ts3wt\gap2-rerun3-1219`, from `bugfix/gapa2-protest-lights2-1219` @e84a910a5.
Input: queue clouding-gap2-rerun2-1219, logs in `C:\ts3wt\gap2-rerun2-fixes-1219\probe-out\queue` (triage packs there).

## Done
- **gap2-claims-tied: hollow repro (control half).** Not our fix code. Evidence (ts3native.log of job 1835):
  - `desimrefs: kept sim=Jamie Jolina situation=VisitSituation lot=0x6C11001CBF267060 home=1` (farnpc moved Erin Kennedy onto
    the Jolina home; EA started a visit, desimsitkeep keeps its host, correct).
  - after `tied-clear-arm`: `recloud refused lot=0x6C11001CBF267060: a household lives here (desim kept: keep Jamie Jolina; )`
    then `far repro check: WRONG: Erin Kennedy body True, lot loaded True, taken False ... (tied-control expect fixed)`.
  - Fix: `tools/harness/recloud-free.ts` new arg `clearKept`: on a "desim kept: keep X" refusal whose X has a "desimrefs: kept"
    situation line, X's visit is ended through situation_clear (household refused, as for route blockers). Set only on the control
    step of repro far-claims-tied-sv (repros.json); the tied step still takes that refusal as its answer. Self-check cases on the
    real lines (match, no kept line = hollow, "far in flight" non-match). No mod code changed: package stays gapa2-protest-lights3-1219-ea169.

## Not done (next agent)
1. **gap2-destroy-gate FAIL** (no `native-defer kind=pagein ... src=ourdestroy`): classify from job 1816 logs (grep `ourdestroy`,
   `native-defer`, `destroy-gate`, `recloud`, the repro clouded-destroy-gate-run-sv steps). Our gate vs repro never reaching the destroy.
2. **gap2-festival HOLLOW**: `recloud: REFUSED lot 0x7D6F001A00D62480 is held by the preload ring (docs/384 sec. 4)`. Teach
   recloud-free.ts to wait for the ring to release (bounded, like the busy slot) or pick a lot outside the ring; regex case on that real line.
3. Rerun queue `tools/harness/queues/clouding-gap2-rerun3-1219.json` (failed jobs, `gateBranch` = this branch, package
   gapa2-protest-lights3-1219-ea169 unless mod code changes), dry run exit 0; builds.json note, fix-ledger, docs/405 entry.
4. `node tools/selftest-all.ts --base 75a37317a`, gate, chain at the real tail, autoshare; PR #3 short verdict.

## 12-20 night (agent 2): findings, WIP
- **gap2-destroy-gate: hollow repro** (job 1816 ts3native.log): recloud-here of Stoney Falls refused, so no drop ran under the visitor:
  `farrebuild: tied lot=0x0908001FDB5CDC40 sim=Justine Keaton why=pregnant ...` then
  `recloud refused lot=0x0908001FDB5CDC40: a household lives here (desim kept: keep Justine Keaton; )`. The gate itself works
  (`native-defer kind=flush ... src=sacs` present). Fix committed: agent `npc_home_recloud` choose skips pregnant picks
  (ReproHandlers.cs). **Agent package changed: build `game-copy/ts3agent.package.<tag>` still TODO** and pin it in the rerun queue.
- **gap2-festival: hollow repro**, waiting will NOT help: the ring holds a loaded member while any anchor is inside kCldFarM+120 m
  (CloudedPreloadCore.Verdict); `clouded-preload: done lot=0x7D6F001A00D62480 ... hh-m=302` = household 302 m away, so held forever.
  Existing precedent (CloudedPreload.cs line ~231, p2gc-recloud-sv-1207: Central Park 278 m from the household): the harness-only op
  `reflect_call Ts3Fixes.Fixes.CloudedPreloadCheck ["off"]` (mustMatch `clouded-preload: harness off`) stops joins/holds; ring code
  untouched. TODO: add that step before the first recloud_free of repro clouded-festival-sv and `["on"]` at its end; add the real
  REFUSED line as a hollow-reason case if recloud-free gets a regex for it (not needed with the off step).
- Remaining: steps 3-4 of "Not done" above (rerun queue with the new agent package, ledger, docs/405, selftest-all, gate, chain, push, PR #3).

## 12-20 night (agent 3): done
- Festival: repro clouded-festival-sv calls `CloudedPreloadCheck ["off"]` before its first recloud_free and `["on"]` as its last step
  (one span: an "on" between cycles would let the ring page the out lot back in), 2 regexCases. Ring code unchanged.
- Agent `game-copy/ts3agent.package.gap2-rerun3-1219-ea169` (sha 1d90c92d, EA 1.69 refs, refs-resolve-check 0/0/0/0), builds.json.
- Queue `tools/harness/queues/clouding-gap2-rerun3-1219.json` (destroy-gate, festival, claims-tied), dry run exit 0; fix-ledger 3 rows,
  docs/405 §20, PLAN.md line. Then selftest-all, gate-check, push, chain, PR #3 (see the agent report for which ran).
- selftest-all --base 75a37317a: 113 PASS, 0 FAIL (log C:/ts3wt/_selftest-logs/gap2-rerun3-selftest.log). Native untouched: no native selftest.
- gate-check --branch bugfix/gap2-rerun3-1219 --base 75a37317a started on 681725725; result in C:/ts3wt/_selftest-logs/gap2-rerun3-gate.log
  (read it; if it did not finish, rerun it: no other node selftest-all/gate-check/run-mutants first).
- Autoshare ready: C:/ts3wt/_selftest-logs/chain-autoshare-gap2rerun3.ts (its self-check needs the chain json, so it only runs after chain start).
## Next agent (agent 4)
1. Gate on 681725725 was GATE FAIL on paperwork only: no selftest record for the committed tree (selftest ran before the commit) and "branch moved" (handoff commit). Rerun selftest-all --base 75a37317a on HEAD, then gate-check; on PASS push (personal token credential helper) `HEAD:bugfix/gap2-rerun3-1219`, verify ls-remote.
2. Chain at the real tail: `TS3_PROPAGATE=0 node tools/harness/chain.ts start gap2-rerun3-1219 --after <tail> C:/ts3wt/gap2-rerun3-1219/tools/harness/queues/clouding-gap2-rerun3-1219.json`;
   start the autoshare detached with the chain pid as argv[2], verify alive.
3. PR #3 short note.
