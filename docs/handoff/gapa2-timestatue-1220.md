# Handoff: gapa2-timestatue (2026-12-20, part 2)

Verdict (part 1): hollow repro + verify timing race, NOT our bug. Source logs: C:\ts3wt\gapa2-timeportal-1219\probe-out\queue\clouding-gap-a2-rerun2-1219-2026-12-19-gapa2-timestatue*.

## Done (committed on bugfix/gapa2-timestatue-1220)
- repros.json `clouded-gapa2-statue-ol`: all 5 verify/build reads got `until` polling `verify` until `differs 0` (everyS 5, maxS 120; build steps poll verify, not build, so no extra passes).
- Trip 2 (steps 25-31): hold, `CloudedPreloadCheck off`, `recloud:0x5DE50055482D9E50` (until recloud-poll `recloud out lot=` or `idle`, retryOn refused/REFUSED/FAIL 240 s, hollow), `reflect_set Ts3Fixes.Fixes.sCtsBorn = null` (test only: private cache, agent reflect_set takes NonPublic Static, null passes ConvertTo), `build` (forced pass), log_match `pass served=[1-9]` (hard, hollow), `CloudedPreloadCheck on`.
- 6 regexCases added and self-checked; repro-wiring-selftest ok.
- No code change: no build. Pins as rerun2 (preload harness off op a8e6a877d is in the pinned 24563313b build).
- Queue tools/harness/queues/clouding-gap-a2-timestatue-1220.json (gateBranch this lane), dry run exit 0 with a `V wait-progress` note (until steps > 60 s without progress/sameMaxS: #13, #27, #29 +3); check whether a V line blocks the gate; if so add `sameMaxS` 150 to those untils.
- fix-ledger line added. docs/405 entry NOT added (docs/405 is native-event-reentry-audit; find the right results doc for gap-a2 first).

## Not done (next agent)
1. docs entry (gap-a2 lane doc), then `node tools/selftest-all.ts --base 75a37317a` (only when no selftest-all/gate-check/run-mutants node runs; check twice 10 s apart), gate-check, push (brief's credential-helper command), ls-remote.
2. Chain: wait for "REORDER DONE" at top of C:\ts3wt\_selftest-logs\rc4-ea-handoff.md; then `TS3_PROPAGATE=0 node tools/harness/chain.ts start gapa2-timestatue-1220 --after <real tail> tools/harness/queues/clouding-gap-a2-timestatue-1220.json` from this worktree; line at that handoff top; autoshare from chain-autoshare-gap2rerun3.ts. PR #3 short verdict.

## Unproven
- Recloud of the statue lot may be refused (venue/lecture Sims on it); CwtRowOf of a re-clouded lot must carry the statue type bits (row written at re-cloud mark) or the pass gives born-lots=0 again: both show as HOLLOW with clear lines. Lot id taken from the rerun2 log (world lot ids are stable per world).

## Part 3 (2026-12-20, finish)
- wait-progress lint (rule 22) made the dry-run fail: added `until.progress {cmd time, path minutes_total, maxS 300}` to the 6 reflect_call verify/build/recloud untils (#13 #27 #29 #35 #36 #40); dry run exit 0. docs/403 entry added (gapa2-timestatue-1220 section).
- Gate base: branch sits on gap2-rerun3 tip 834bfa153 (not on master), so `--base 75a37317a` counts rerun3's 14 inherited native/mods files and demands a builds.json row for this lane (none: no code change here). Gate this lane with `--base 834bfa153`.
