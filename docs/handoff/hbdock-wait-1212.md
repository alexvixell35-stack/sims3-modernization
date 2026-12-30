# hbdock-live triage 12-12 (bugfix/hbdock-wait-secondpass-1212)

Branch off `feature/clouded-houseboat-live-1211` @6f4b2090e. Harness only, no game code changed. NOT RUN.

## Cause (verdict: harness bug, a race in the repro)
- The 12-11 19:25Z run of queue `clouded-hbdock-live-1211` failed at step `reflect_call` `recloud-unit-npc`. The answer was
  `recloud: REFUSED busy with recloud:0x08F300536B484CF0`. Every later "events not fired" line (`clouded: born list`, etc.) is collateral.
- In ts3native.log the born second pass ran with a played family: `born-second-pass world IslaParadiso n=43 ... fed=43`.
  `CloudedSecondMark.Cb2FeedStep` starts the next re-cloud op in the same tick the last one answers. The harness never sees a free
  slot until the feed is done. The busy flag clears normally: each lot shows begun, then refused or out, then the next lot begins.
  So this is not our bug and not a fix result.

## Fix (commit 4d58d3b8d)
- `repros.json` `clouded-hbdock-live`: before the first `recloud-unit-npc`, the repro now waits for `secondpass ... done=True`
  (everyS 10, maxS 900). Both `recloud-unit-npc` steps get `mustMatchRetryS: 90`, which covers the live feed race.
  regexCase `done=True` uses real Cb2Status lines for the match and the non-match.
- `verdict.ts` `chainQueues`: chain.ts writes `{queue: "tools/harness/queues/<n>.json"}`, and that path was used as the queue name.
  So `verdict.ts <chain name>` was always VOID ("no results rows"), and the hbsail gate could never pass. It uses the basename now.
  Self-test case added.
- Docs (commit 8dbba9d85): PLAN.md line, a fix-ledger entry, and a "Triage 12-12" section in docs/handoff/clouded-houseboat-live-1211.md.

## Checks
- Full selftest at 4d58d3b8d: 527 PASS, 0 FAIL, 3 TIMEOUT (cloudedhouseboats, cloudedidentity, dump-stacks).
  Another selftest held the lock while it ran. Run alone, all three PASS (13 s, 21 s, 8 s).
- I stopped the selftest of the docs head 8dbba9d85 when the coordinator asked (context cap). The integration build stamps it.
- verdict.ts mutants 3/3 killed, recorded (`--record-mutation`). The repro regex lint (`reproRegexErrors`) and fix-repro-check are ok.
- Rerun queue dry-run ok.
- gate-check `--base feature/clouded-houseboat-live-1211`: the first run failed. Two of its causes are fixed since: the mutation is
  recorded and the docs are added. What is left: a selftest stamp for the head with 0 TIMEOUT.

## Rerun
- Queue `tools/harness/queues/clouded-hbdock-live-rerun1-1212.json`: same pins as 1211, runs from this worktree. The worktree has a
  `game-copy` junction to the main game-copy; remove only the link before you remove the worktree.
- Backlog `probe-out/queue/backlog/27-hbdock-live-rerun1.sh.hold` (on hold).
- `29-hb-sailing-live.sh.hold` and its `.json` now wait for `chain clouded-hbdock-live-rerun1-1212 END` and that queue's PASS.
  They use this worktree's verdict.ts. Open item: its worktree `.claude/worktrees/clouded-hbsail-live-1211` does not exist, so the
  script will STOP until it is recreated. The hbsail repros use no `recloud-unit` op, so they do not need the wait.

## Same cause?
- Lenovo France sweep (`france-clouded-sweep`, EA ack comment 12-12 00:56Z): no. It was a SOFT FAIL at step 23 on
  `clouded-ids: check lots ... equal`, a different check, and nothing was refused as busy. France was dropped from the sweeps anyway.
- season-settings (`clouded-season-settings-1210-1208zf`, 12-11 21:11): no. 0 `REFUSED busy` lines. Its lot 0x0908001D21C2C960 was
  paged in early (`pagein ... why=clouded-create`), so `clouded-catchup: page ... born=False`. That is a different cause.

## Fix reach (branches without these commits)
- The repro race is on `feature/clouded-houseboat-live-1211`, `feature/clouded-hbsail-live-1211` and `merge/integration-1212`.
- The verdict.ts chain-name bug is on all three, plus `master` and `merge/fold-world-1212`.
