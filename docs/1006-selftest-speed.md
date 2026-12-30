
## verdict.ts chain paths (2026-12-12, bugfix/verdict-chainpath-1212)
- Bug: `chain-<name>.json` stores queue paths (`tools/harness/queues/<name>.json`, maybe `?only=`); `verdict.ts <chain>` looked for jsonl named after the path and found nothing. `chainQueues` now reduces each entry to the queue name; self-test case `pathx` added.
- Pre-mortem: a queue name containing `?` or a non-`.json` suffix would be mangled; chain.ts only writes `<name>.json[?query]`, so none exists. Plain names (older chain files) pass through unchanged.
- Static review: one map in `chainQueues`, one caller path (verdict chain mode), no household or game-state code touched.
- Mutants (3, all killed by the self-test): drop the `.json` strip, drop `basename`, drop the `?` split. Recorded with gate-check `--record-mutation`.

## Self-check limits under load, restart guard, window place (2026-12-28, merge/harness-small-1228)
- Default self-check limit 60 s to 120 s, because of load, no hang: cloudedhouseboats timed out at 60.6 s (34.4 s by hand) and publish-public at 60.7 s (44.9 s by hand). cloudedcensus 240 s to 450 s (220.4 s in a full run; a duplicate 300 s entry removed). test-audit gets 300 s, selftest-all 240 s to 900 s. The checks are unchanged.
- Open follow-up (next likely timeouts): contribfix1210 at 118.4 s of 120 s, cloudedhouseboats once over 120 s.
- queue.ts `closeGame` drops the fail-fast `jobGuard`: a deliberate restart over 60 s was killed as "probe server exited". `startProbe` re-arms it.
- ts3probe.py: a new game window goes to the top right of a 4K monitor (position only, no focus); without one, the saved place as before.
- Pre-mortem: a really hung check now takes up to 120 s (twice with the retry) to be called; a restart that hangs after `closeGame` is no longer caught by the guard, only by the job deadline and cycle.ts limits; the guard stays off if `startProbe` never runs again, which is also the case where no job is running a game; `SetThreadDpiAwarenessContext` changes the probe thread only; a saved window place recorded by the old DPI-unaware code can be off once on a scaled monitor.
- Static review: diff read against master: two harness lines plus one assert in queue.ts, limit values only in selftest-all.ts, one pure function with self-test asserts plus the move call in ts3probe.py, regenerated selftest-inputs.json. No mod, native, household or save code touched. The window move is not tested by a self-check (only `top_right`).
