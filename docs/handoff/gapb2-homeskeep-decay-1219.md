# gapb2 homeskeep + generic-decay triage (2026-12-19, EA 1.69)

Queue clouding-gap-b2-1219 (chain clouding-gaps-lenovo-1219, worktree C:\ts3wt\clouding-gaps-lenovo-1219 @75a37317a).
Branch bugfix/gapb2-homeskeep-decay-1219 from e271d3961 (bugfix/gapb-farwake-occult-1219, FpIdle fix). Triage done, no code changed yet (agent hit its context cap).

## gapb2-homeskeep: harness bug (strict relationship compare)
- Failed step: npc_ledger check after the reload (repro clouded-desim-return-homeskeep-sv, check without "rel" skip):
  `ERROR 2 difference(s): Sam Sekemoto (held): relationship 13063 Stranger 0 -> none; Sam Sekemoto (held): relationship 3185171000374104960 Stranger 0 -> none; needs moved (report only): Sam Sekemoto (held): no body, EA's ChildPlaceholder stands in`
- The proving condition did happen: `homes-kept=17`, `removed=6 back=5`, `save: ... held 1: Sam Sekemoto home 364 m`.
- Sam is a baby/toddler held by EA's ChildPlaceholder (family out); only two Stranger/liking-0 relationships are missing after the load. A missing relationship reads in game as Stranger 0, so no information was lost.
- Not explained by FpIdle (relationship read-back has no far-park path).
- Proposed fix (harness only): tools/harness/npc-ledger.ts `check()`, treat a missing relationship as "Stranger 0": compare against `a.rel[o] ?? 'Stranger 0'`, so a lost Stranger 0..5 relationship passes and any other lost one still prints `-> none`. Keep the self-test `{ rel: {} } -> /relationship z Friend 40 -> none/` and add a case `{rel:{z:'Stranger 0'}} -> {}` passes, `{rel:{z:'Stranger 9'}} -> {}` fails. Mutant line 42 must still kill.

## gapb2-generic-decay: hollow repro (re-cloud flushed by the mod guard, lot paged straight back)
- Hard FAIL is step 28, not the soft step 19: `FAIL: repro step reflect_call answer does not match /recloud: in asked [0-9]+ started [1-9]/: recloud: in asked 0 started 0 pending 0 deferred 0`.
- Cause in ts3native.log (gapb2-generic-decay-1400): `recloud: guard act=flush entry=E3 by=ea phase=D lot=0x0908001D2809F2B0` (E3 = EA ParentToSlot/UnParent on a lot object mid-slice, ModGuard.cs MgSlotHook), then `recloud: frozen cancel ... why=guard-E3`, `pagein-after-flush ... deferred`, `recloud in lot=0x0908001D2809F2B0 census=equal`, `clouded-catchup: ... mechanisms=none dt=0.0h`. The guard did its job (our safety design, census equal); the repro never had the lot clouded during the clock jumps.
- Step 22 accepted `recloud out lot=` although the drop was then cancelled; same family as af4c40856 (BP repros, guard-E[35] cancel).
- Soft step 19: `place item=chocolatespoil ... created=none tried=0` (no chocolate fountain catalog candidate on this install); soft, not the FAIL cause. Terrarium placed fine (`created=TerrariumLizard placed=True armed=True alarms=2`).
- Not explained by FpIdle (FpIdle = far-Sim park; the guard gate is sFpoId, frozen page-out).
- Proposed repro fix: after step 22 add a check that the lot is still clouded before the clock jumps (e.g. `recloud-instate:<lot>` or `catchupstate` mustMatch `born=True`), and on a guard-E3/E5 cancel retry the re-cloud once (until loop on catchuprecloud + recloud-poll, as c6843af3d did for '(retry)'). Candidate E3 source: the TerrariumLizard placed one step before the re-cloud (slot parenting) or harvest fruit on the 5 Harvest plants; letting 5 s of normal speed run between step 20 and 21 should settle it. Needs a regexCases entry built from the real lines above.

## Remaining steps
1. Edit npc-ledger.ts (+ self-test) and repros.json (clouded-catchup-generic-decay-sv) as above; regexCases from real lines.
2. No mod code change: reuse package gapb-rerun2-1219-ea169 (sha 5e16d6cd).
3. Rerun queue tools/harness/queues/clouding-gap-b2-rerun1-1219.json with jobs gapb2-homeskeep and gapb2-generic-decay only; `node tools/harness/queue.ts <file> --dry-run` exit 0.
4. builds.json row note (lane clouding-gaps B2), fix-ledger row, docs/405 §12-style pre-mortem + static review.
5. `node tools/selftest-all.ts --base 75a37317a`, gate on the same base, `chain --after gapb-rerun2-1219`, autoshare, PR #3 verdict post.

## Done (2026-12-19 night, @ this commit)
- npc-ledger.ts check(): a relationship that was exactly `Stranger 0` and is missing after the load passes (EA reads missing as Stranger 0); any other missing one still prints `-> none`. Self-check cases Stranger 0 (pass), Stranger 9/3, Friend 0 (fail); new mutant line "lost non-zero relationship passes". Both that mutant and line 42 killed (checked by hand; run-mutants needs TS3_SELFTEST_FULL).
- repro.ts: `retryOn.cmd`/`retryOn.args` (optional) re-send another command instead of the step's own (default unchanged). Harness change: merge between game runs.
- repros.json clouded-catchup-generic-decay-sv: a 5 s normal-speed settle before catchuprecloud; after the recloud-poll step a log_match check: the picked lot's last `recloud: frozen (done|cancel) lot=<pick>` after its last `recloud out lot=<pick>` must be `done`; a `why=guard-*` cancel re-sends catchuprecloud (retryOn, everyS 12, retries for 100 s); maxS 150 then `hollow repro:` with the last answer (names the guard). regexCases from the real 1400 log lines (pick, recloud out, frozen cancel guard-E3, frozen done), incl. another lot's out/done and a cancel without a later out. repro-loop --self-check PASS.

## Still open (next agent)
1. Queue tools/harness/queues/clouding-gap-b2-rerun1-1219.json: copy clouding-gap-b2-1219.json, keep jobs gapb2-homeskeep + gapb2-generic-decay, fixesPackage `game-copy/ts3fixes.package.gapb-rerun2-1219-ea169` (sha 5e16d6cd; builds.json row lives on commit 65fcd9917, not an ancestor of this branch: add the row/note naming lane gapb2-homeskeep-decay-1219 the 55703f334 way), other pins as b2; `node tools/harness/queue.ts <file> --dry-run` exit 0.
2. fix-ledger row, docs/405 §12-style pre-mortem + static review (risks: log_match regex cost on a 16 MB log is one lookahead scan per `recloud out` line of the pick; a retried recloud while the page-back is still pending answers a refusal and the next poll retries again; a non-guard cancel ends hollow at 150 s, not at once), PLAN line.
3. selftest-all --base 75a37317a, gate same base, chain --after gapb-rerun2-1219, autoshare, PR #3.
