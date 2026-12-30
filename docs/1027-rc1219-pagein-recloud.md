# 1027. RC 12-19 lane A1: page-in stall ip / mf / su, census queues ol / france

Branch `bugfix/rc1219-pagein-recloud`, based on `integration/clouding-1216-main` (a13e7c886f), 8 commits, 20 files. NOT RUN in game.
Handoff: `docs/handoff/rc1219-pagein-recloud.md`. Counter slot `fixes-9577`. Ledger: docs/51 section 866.

## What changed
- ip (Nautical Museum 0x08F30052956C2AB0) was a sweep false FAIL [verified, ts3native.log lines in the handoff]: `clouded-sweep.ts` `latestInLine`
  judges an early lot by its latest page-in / re-cloud-in line in the whole job log (`fromSweep` dropped). 13 mutants killed.
- rc=-21 with `create-fail-msg-on-fiber live=0` is not a bug [verified, docs/384 15.1].
- mf / su: Duet AW34 rows 1-3 + 7 cherry-picked. A settle-wait page-in (`CbPageIn`) goes back in the sliced queue (`SpiRequeueLag`,
  `CloudedSlicedCore.RequeueLag`), `recloud-in` names a lot it does not queue (`WantNo`, `NotQueuedLine`), `recloud-instate:<hex>` read-only
  state op, `LagLine` once per settle run. Which row hits mf / su is [inferred] until a run prints `requeued` / `not queued:`.
- Queues `rc1219-A-{ip,mf,su,ol,france}.json` reproduce; the census bug (ol 502/527, france 976/1067 Ingredient poses) is NOT fixed here.

## Household / selected-Sim exemption
None of these paths teleports, fakes a result or changes save data: the requeue only asks the existing page-in again with its existing
settle ceiling (60 tries, 600 household), the new lines are diagnostics. Throttle-like paths apply to all Sims. No exemption needed.

## Static review
Diff read against the design above (docs/handoff/aw34-sweep-pagein-stall-1215.md rows 1-3, 7): `RequeueLag` requeues only when settling,
still clouded and not already queued, so no double entry; `WantNo` keeps the old one-line test order, so the queued set is unchanged and
only the reason is named; the `notQ` suffix only extends the `recloud: in asked ...` line, the existing regexes anchor on its prefix.
`hexOf` uses BigInt (64-bit ids). Switches: no new one, all under the existing clouding switches (ON when folded).

## Pre-mortem
- A requeued flight loops without end: bounded by `CloudedCore.SettleWait` ceilings; a lot still stuck is dropped with `DroppedLine`.
- A held fill never lets the requeue finish: the lot stays clouded and the line `requeued ... tries=N` shows it; sweep FAILs on the first retry.
- The sweep reads a stale early line: `latestInLine` takes the latest line after the latest `recloud out`; self-test pins both orders.
- Census missing objects (ol, france) stay: queues only reproduce; a run must show which objects go missing before any fix.
- Merge conflict with the Duet branch in `clouded-sweep.ts`: kept `latestInLine`, dropped AW34 row 6.
