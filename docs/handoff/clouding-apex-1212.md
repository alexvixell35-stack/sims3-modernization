# Handoff: clouding vs Apex lot streaming (2026-12-12)

Branch `feature/clouding-apex-streaming-1212`, design docs/1007. Built + registered `*.clouding-apex-1212` (builds.json), native mutants done
(3 killed, m2 equivalent), cloudedcensus 69/69, queue `tools/harness/queues/clouding-apex-ls-1212.json` dry-run green, backlog `.hold` written.
Open: wait for dev master to contain bugfix/selftest-scope-1212, merge master (3-way, rerere off), `node tools/selftest-all.ts --cache`,
`gate-check.ts --record-mutation` for clouded.cpp / CloudedCore.cs (after final edits), `gate-check.ts --branch ... --base master`.
Runs alive: none.

Next steps (fresh agent, after dev master contains bugfix/selftest-scope-1212; the wait loop is stopped):
1. `git fetch dev` (token helper), merge master in, real 3-way, rerere off.
2. `node tools/selftest-all.ts --cache` for the stamp.
3. Re-record mutants (`gate-check.ts --record-mutation`) if clouded.cpp or CloudedCore.cs changed (native: 3 killed, m2 equivalent; managed 3).
4. `node tools/harness/gate-check.ts --branch feature/clouding-apex-streaming-1212 --base master`.
5. Release `probe-out/queue/backlog/42-clouding-apex.sh.hold` (rename to .sh) once the gate passes and tests resume.
