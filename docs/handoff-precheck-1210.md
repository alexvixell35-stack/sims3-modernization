# Handoff precheck-1210 (WIP commit)

Built: tools/harness/precheck.ts (needs checkers, PreGuard, self-check), queue.ts (needs key, offline N/A row, in-game preGuard, failStop exempt), verdict.ts, triage-pack.ts, preflight.ts, repro.ts (preNeed), clouded-sweep.ts (precheck lines), 9 queues given needs, docs/400.
Open at stop: selftest-all and the 43 dry-runs (clouded 1208r/1209 queues) were still running; results in the TEMP dir (selftest-all.txt, dry-*.txt). Rerun: node tools/selftest-all.ts; node tools/harness/queue.ts <queue> --dry-run.
Passed alone: precheck, verdict, triage-pack, clouded-sweep, queue --self-check.

## Results (read after the WIP commit)
- selftest-all: 2 FAIL, both outside this change: tools/harness/repro-loop.ts (diff 'simple', file untouched here) and tools/selftest/cloudedhouseboats/run.ts (mutant anchor missing, C# side); not rerun alone, not triaged. Everything else PASS, incl. precheck, verdict, triage-pack, clouded-sweep, queue --self-check.
- Dry-runs of the 1208r/1209 queues: parse ok with needs; preflight FAIL only for pin files absent in this worktree (EA-laptop store queue pins, jit-warm). PRECHECK-FAIL WARN shown for the 3 SV wbData jobs (careers-park-all sv, clouded-careers-rhhh sv-clouded-proxy / sv-clouded-rhhh), by design.
- Final (1210): repro-loop.ts self-check expected the old soft-gate string (now with the HOLLOW-PRE prefix, fixed); cloudedhouseboats anchors made CRLF-agnostic. selftest-all 507 PASS, 0 FAIL. The 9 needs-queues dry-run exit 0 (store-ea exit 2: pins from another machine, env; saveload-source preflight: rewind-spike.exe not built here, env).
