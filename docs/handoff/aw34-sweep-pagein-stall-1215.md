# AW34: sweep page-in stall on a community venue (2026-12-15, NOT COMPILED, NOT RUN)

Request: PR #3 comment 7719556403 (laptop run clouding-1215-steam on ef198c807): in `ip-clouded-sweep-1215` lot
0x08F30052956C2AB0 (Nautical Museum, community venue) ends `page-in stalled: no pagein line in 120 s`; its neighbours
0x...2A80 / 2A90 paged in (rc=-21, census ok), 2AA0 was refused as a festival lot (by design). No game log was available
here: everything below is from source.

## What the sweep waits for

`clouded-sweep.ts` asks `recloud-in:<hex>` and waits for `cloudedborn: pagein lot=0x<hex>` (not a rc=-7 census=none lag line)
or `recloud in lot=0x<hex>`. `kCloudedSlicedPageIn` is on (default), so the harness op only queues the lot (`SpiWantLot`,
deadline now) and answered `started 1` for every clouded lot, queued or not. The repro holds the background fill
(`CloudedBornCheck hold`), so nothing but that one ask pages the lot in.

## Silent ends found (every one now logs a reason)

| # | Where | What happened | Now |
|---|---|---|---|
| 1 | `CbPageIn` settle wait (docs/370 §58 lag: view / destroy / household) | no line, no failure counted, "tried again next frame": the one-call callers do that, the sliced flight did not (its entry left the queue at `SpiStart`). With the fill held the lot was never asked again: no line ever. [inferred: the most likely stall for a venue lot; a lot whose native list holds objects script does not see yet, or placeholders still listed, gets `lag=view` / `lag=destroy` on its first try] | `cloudedborn: pagein-lag lot= lag= why= path=` once per settle run; `SpiFinishFlight` and the single-call `SpiStart` put the flight back in the queue (`SpiRequeueLag`, `sliced-pagein: requeued lot= lag= tries=1` once). The wait keeps its ceiling (60 tries, 600 for the household lag), then the counted path as before. |
| 2 | harness `recloud-in` on the sliced path | a lot `SpiWantLot` leaves out (save guard hold / backoff wait, stuck re-cloud drop, save-load deferred row) counted as started | `recloud: in lot=0x.. not queued: <reason>` line and in the answer, `started 0`: the sweep FAILs it as `page-in refused: ...` with the reason, never a stall |
| 3 | `SpiStart` | a lot whose re-cloud drop is stuck dropped from the queue silently | `sliced-pagein: dropped lot= reason=recloud-drop-stuck why=` |
| 4 | sweep, counted retry | a lot refused once before (first line `rc=.. census=none`) logs `cloudedborn: pagein-retry-refused` on later tries, never a `pagein lot=` line: the sweep waited 120 s | read as the page-in's end: FAIL `page-in pagein-retry-refused lot=... rc=.. tries=..` |
| 5 | sweep, first refusal read as a lag (`rc=-7 census=none`) | the sweep waited for a retry nobody asks for (fill held, one-shot ask) | asked again after the 5 s backoff (8 s), at most 2 times; line `sweep 0x..: page-in refused once (rc=-7 census=none), asked again n/2: <answer>` |
| 6 | sweep, play's page-in between the lot list and the snapshot | its line came before the offset the early path reads from | offset taken before the CbIndex reads |
| 7 | any stall left | FAIL said only "no pagein line" | the FAIL adds `state: <recloud-instate answer>` (queued / prio / asked-ms / late, flight, other flight, Loading, check passes / replayed / held / parked / wbd-left, backoff, fails, settle tries and lag, after-flush, not-queued reason, hold, save barrier, game speed and lock, must-load) and the last two log lines naming the lot |

Not found: a festival, venue, role-Sim or open-hours rule that refuses a community lot's page-in without a line. The
festival rule (`kCloudedFestivalLots`) refuses only the re-cloud (2AA0, logged). Which of rows 1-5 hit the museum is
[unverified]: the next sweep's lines say it.

## What the laptop's next sweep should show for 0x08F30052956C2AB0

One of, in `ts3native.log` / the job log:
- PASS: `cloudedborn: pagein lot=0x08F30052956C2AB0 why=recloud-in rc=0|-21 ... census=equal`, with
  `cloudedborn: pagein-lag lot=0x08F30052956C2AB0 lag=<view|destroy|household> why=recloud-in path=sliced (tried again, no failure counted)`
  and `sliced-pagein: requeued lot=0x08F30052956C2AB0 lag=<..> tries=1` before it if row 1 was the cause.
- FAIL with a reason: `page-in refused: ... not queued: <reason>` (row 2), `page-in pagein-retry-refused lot=0x08F30052956C2AB0 ...`
  (row 4; then `cloudedborn: foreign lot=0x08F30052956C2AB0 objects=.. classes ..` names the objects in the way), or
  `cloudedborn: pagein lot=0x08F30052956C2AB0 ... rc=<n> ... census=none` (a counted first refusal).
- Still a stall: `page-in stalled: no pagein line in 120 s; state: clouded=.. sliced=.. queued=.. ...; last: ...` plus the line
  `recloud: instate lot=0x08F30052956C2AB0 ...` in ts3native.log. That state line is the next thing to read.

## Counters

The new paths have no counter yet: no slot was reserved for AW34 (docs/registry.md is not touched by helpers). Needed: one
ts3fixes slot for "sliced flights requeued after a settle wait" (and optionally one for "harness recloud-in asks not queued").

## Checks

`node tools/selftest/cloudedsliced/run.ts` (core + wiring pins + 7 new mutants), `node tools/harness/clouded-sweep.ts --self-test`
(lag re-ask PASS / retry FAIL / silent stall with state, not-queued answer, early page-in before the snapshot), the sweep's
mutant lines. The managed changes outside `CloudedSlicedCore.cs` are not compiled (no game assemblies here).
