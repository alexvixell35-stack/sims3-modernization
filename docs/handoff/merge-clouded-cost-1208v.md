# Handoff: merge/clouded-cost-1208v (2026-12-10)

Worktree `.claude/worktrees/merge-clouded-cost-1208v`, branch `merge/clouded-cost-1208v` from 1208u @43a37d418. Not pushed, not on master.

## Folded (in order)
careers-settle 2907eb1e1 (docs/370 200 -> 201; keep tier ON: `[Clouded] KeepObjects=1` in the shipped ini), season-jump 935ec1641
(`kCloudedCatchUpSeasonJump` ON in source + release tuning, cloudedcensus pins follow), catchup-timed 38c28b5cd (docs/370 54.8 -> 54.9),
China stone d2409065e (docs/370 199 -> 202, ledger 770 -> 959), arrdefer 708598322 (docs/370 203), native-event-defer 89efc5f0f,
fpo-cascade 1fd41a6d8, late: left0-race 429d9fa8e (same `left [0-9]+` change applied to the 7 repros the inputs added),
sliced-stale a1a591505 (docs/370 201 -> 204, ledger sha = merge 88666b0f5), ol-census-known 56f7b1349 (pushed to dev by the merger;
brings master 60659ae5e), triage ddb0c3466 (4 frozen repros: regexCases union), EA soft-ignored verdict b8e5b725b (shared queue.ts).
EA input skips: ea-m18-late 793afd5e9 already in 1208u; ea-c8af30-check d93a46051 = EA 1.69 address overrides (docs/data/ea169-overrides.csv) + its ledger section only (EA-only).
Own fixes: repros.json sweep-* block kept last (interaction-sweep-report); known cause ea-service-car-transient (+CarServiceSedan@L0, expected, inferred).
Dev bb2461b70 (EA queues) not cherry-picked: its edits are ported to the Steam sweep copies `clouded-worlds-sweeps[-ipaool]-1208v`
(roundtrip-only requires dropped in sweep jobs, cost fill `started=\d+`).
Own fix: catch-up state regexes in clouded-catchup-plausible/season-jump accept `tanks= dirt=` between spots and fires.

## Build set clouded-cost-1208v
asi 0.36.335-cc1208v, ini (source), agent, ts3fixes main + arrive / pc / tpq / rhqoff + desimfar s2 carry carryall hb fest sliced;
builds.ts check OK on all 15. ts3fixes rebuilt after the triage fold (rows replaced).

## Checks
selftest-all 508 PASS / 1 FAIL (interaction-sweep-report: fixed in de0c4f511, self-check ok alone; cloudinggates passed). Native selftest ok (build.cmd).
Repin: 41 queues OK (chain queues first), dry-run of every chain queue: 0 fail (WARN only). rewind-spike built in the worktree.

## Chains (written, NOT started)
`probe-out/queue/chain-clouded-worlds-1208v.sh` (waits for clouded-worlds-1208u; careers-settle first) and
`probe-out/queue/chain-steam-confirm-1208v.sh` (waits for worlds-1208v; census-ep with OL first).

## Open
- `agent-merge.cjs finish bugfix/ol-census-known-1210` REFUSED: `.claude/worktrees/ol-census-known-1210/game-copy` is a real
  directory holding `analysis/` (1 real file): move it out by hand, then rerun finish.
- Scratch helpers (may vanish): `kb.cjs` (CRLF-safe ours/theirs/both), `jmerge.cjs` (repros.json / builds.json merge by id),
  `renum.cjs` (renumber a docs/370 section in incoming-only lines) in the merger's scratchpad.
