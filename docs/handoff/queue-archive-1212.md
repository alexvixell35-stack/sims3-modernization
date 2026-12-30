# Handoff: queue archive (bugfix/queue-archive-1212, from b8a48ca05)

Decisions of 2026-12-12: superseded EA sets and replaced Steam queues to queues/archive/, the 1211 EA sets to queues/lenovo/, old builds without a replacement as class D with their open repros listed.

Done: git mv of all A, B, D, EA and L queues, README in both folders, docs/data/queue-archive-1212.md (class and proof), docs/data/open-questions-archive-1212.md. merge/integration-1212c @ae275e99c merged in.
- Class C: all 6 stay in queues/ and pass the dry run. The four 1208zf queues are Steam queues on packages that exist here (clouded-1208z-fix-1212): regexCases added, most lines from real logs. fold-smoke-1211: version read-back 0.36.343-cc1208z. clouded-1208v-rerun1-1210-1208x3: job rv-saveload dropped, its save Baseline-Rivervue is gone everywhere (open question listed).
- frozenpageout and modguard selftests, public-strip.json: paths point to archive/.
- cleanup.ts: every queue-json lookup also reads archive/ and lenovo/ (queueDirs), so pinned packages stay.
- verdict.ts loadQueueJson: also reads archive/ and lenovo/, else old results lose their pin and counter rules.
- gate-check.ts: row "lenovo", WARN with count and names, print only.
- world-coverage.json: baseline rewritten, only queue names left it (no world or feature lost).

Not changed, on purpose:
- status.ts: a run of an archived queue is not found by its log, and its job list comes from the rows only. No crash.
- triage-pack.ts: for an archived queue the ini read-back check is skipped (no job definition). Archived queues do not run any more.
- fix-repro-check.ts: passes without the archive.
- PLAN.md and older docs still name old paths. docs/index.md has no line for the two data files.
- bugfix/backlog-repin-1212c still has the job rv-saveload in clouded-1208v-rerun1-1210-1208x3 with pins to 1212c: on merge keep its pins and drop the job.

Moved to lenovo/ (old path to new path):
- tools/harness/queues/ea-identity-keep-1211.json to tools/harness/queues/lenovo/ea-identity-keep-1211.json
- tools/harness/queues/ea-idkeep-china-rerun2-1211.json to tools/harness/queues/lenovo/ea-idkeep-china-rerun2-1211.json
- tools/harness/queues/ea-idkeep-france-rerun1-1211.json to tools/harness/queues/lenovo/ea-idkeep-france-rerun1-1211.json
- tools/harness/queues/ea-idkeep-france-rerun2-1211.json to tools/harness/queues/lenovo/ea-idkeep-france-rerun2-1211.json
- tools/harness/queues/ea-idkeep-france-rerun3-1211.json to tools/harness/queues/lenovo/ea-idkeep-france-rerun3-1211.json
- tools/harness/queues/ea-pins-keep-1211.json to tools/harness/queues/lenovo/ea-pins-keep-1211.json
- tools/harness/queues/ea-pins-recloud-1211.json to tools/harness/queues/lenovo/ea-pins-recloud-1211.json
- tools/harness/queues/ea-save-barrier-matrix-1211.json to tools/harness/queues/lenovo/ea-save-barrier-matrix-1211.json
- tools/harness/queues/ea-stone-keep-1211.json to tools/harness/queues/lenovo/ea-stone-keep-1211.json
- tools/harness/queues/ea-stone-keep-r1-1211.json to tools/harness/queues/lenovo/ea-stone-keep-r1-1211.json

Moved to archive/ (same file name, EA queues):
- tools/harness/queues/clouded-alarmcarry-store-1209-ea.json to tools/harness/queues/archive/clouded-alarmcarry-store-1209-ea.json
- tools/harness/queues/clouded-alarmcarry-store-fix2-1209-ea.json to tools/harness/queues/archive/clouded-alarmcarry-store-fix2-1209-ea.json
- tools/harness/queues/clouded-alarmcarry-store-fix2-rerun1-1209-ea.json to tools/harness/queues/archive/clouded-alarmcarry-store-fix2-rerun1-1209-ea.json
- tools/harness/queues/clouded-alarmcarry-store-fix3-1209-ea.json to tools/harness/queues/archive/clouded-alarmcarry-store-fix3-1209-ea.json
- tools/harness/queues/clouded-alarmcarry-store-fix4-1209-ea.json to tools/harness/queues/archive/clouded-alarmcarry-store-fix4-1209-ea.json
- tools/harness/queues/clouded-saveload-rv-1208-ea.json to tools/harness/queues/archive/clouded-saveload-rv-1208-ea.json
- tools/harness/queues/clouded-saveload-rv-1208l-ea.json to tools/harness/queues/archive/clouded-saveload-rv-1208l-ea.json
- tools/harness/queues/clouded-saveload-rv-1208l-sp-ea.json to tools/harness/queues/archive/clouded-saveload-rv-1208l-sp-ea.json
- tools/harness/queues/clouded-saveload-rv-slice-1208-ea.json to tools/harness/queues/archive/clouded-saveload-rv-slice-1208-ea.json
- tools/harness/queues/clouded-sweep-sv-1208-ea.json to tools/harness/queues/archive/clouded-sweep-sv-1208-ea.json
- tools/harness/queues/ea-1208w-fold-france-rerun1-1211.json to tools/harness/queues/archive/ea-1208w-fold-france-rerun1-1211.json
- tools/harness/queues/ea-1208w-fold-france-rerun2-1211.json to tools/harness/queues/archive/ea-1208w-fold-france-rerun2-1211.json
- tools/harness/queues/ea-1208w-fold-france-rerun3-1211.json to tools/harness/queues/archive/ea-1208w-fold-france-rerun3-1211.json
- tools/harness/queues/ea-1208w-fold-hbdock-rerun1-1211.json to tools/harness/queues/archive/ea-1208w-fold-hbdock-rerun1-1211.json
- tools/harness/queues/ea-1208w-fold-quitstone-rerun1-1211.json to tools/harness/queues/archive/ea-1208w-fold-quitstone-rerun1-1211.json
- tools/harness/queues/ea-1208w-fold-quitstone-rerun2-1211.json to tools/harness/queues/archive/ea-1208w-fold-quitstone-rerun2-1211.json
- tools/harness/queues/ea-1208w-fold-rerun1-1210.json to tools/harness/queues/archive/ea-1208w-fold-rerun1-1210.json
- tools/harness/queues/ea-1208w-fold-rerun2-1211.json to tools/harness/queues/archive/ea-1208w-fold-rerun2-1211.json
- tools/harness/queues/ea-1208w-fold-rerun3-1211.json to tools/harness/queues/archive/ea-1208w-fold-rerun3-1211.json
- tools/harness/queues/ea-1208w-proof-1210.json to tools/harness/queues/archive/ea-1208w-proof-1210.json
- tools/harness/queues/ea-arrdefer-proof-1210.json to tools/harness/queues/archive/ea-arrdefer-proof-1210.json
- tools/harness/queues/ea-china-defer-rerun1-1210.json to tools/harness/queues/archive/ea-china-defer-rerun1-1210.json
- tools/harness/queues/ea-france-rc7-rerun1-1210.json to tools/harness/queues/archive/ea-france-rc7-rerun1-1210.json
- tools/harness/queues/ea-hbdock-pose-rerun1-1210.json to tools/harness/queues/archive/ea-hbdock-pose-rerun1-1210.json
- tools/harness/queues/ea-hbdock-rerun-1210.json to tools/harness/queues/archive/ea-hbdock-rerun-1210.json
- tools/harness/queues/ea-hbdock-rerun2-1210.json to tools/harness/queues/archive/ea-hbdock-rerun2-1210.json
- tools/harness/queues/ea-natdefer-proof-1210.json to tools/harness/queues/archive/ea-natdefer-proof-1210.json
- tools/harness/queues/ea-quitdiag-1210.json to tools/harness/queues/archive/ea-quitdiag-1210.json
- tools/harness/queues/ea-quitstone-rerun1-1210.json to tools/harness/queues/archive/ea-quitstone-rerun1-1210.json
- tools/harness/queues/ea-tb-kept-rerun1-1210.json to tools/harness/queues/archive/ea-tb-kept-rerun1-1210.json
- tools/harness/queues/world-census-ep-1208l-sp-fix2-ea.json to tools/harness/queues/archive/world-census-ep-1208l-sp-fix2-ea.json
- tools/harness/queues/world-census-ep-1208l-sp-fix2-ea-rerun1-1209.json to tools/harness/queues/archive/world-census-ep-1208l-sp-fix2-ea-rerun1-1209.json
- tools/harness/queues/world-census-ep-fix2c-rerun-1209-ea.json to tools/harness/queues/archive/world-census-ep-fix2c-rerun-1209-ea.json
- tools/harness/queues/world-census-ep-fix2d-1209-ea.json to tools/harness/queues/archive/world-census-ep-fix2d-1209-ea.json
- tools/harness/queues/world-census-ep-fix2e-1209-ea.json to tools/harness/queues/archive/world-census-ep-fix2e-1209-ea.json
- tools/harness/queues/world-census-store-1208-ea.json to tools/harness/queues/archive/world-census-store-1208-ea.json
- tools/harness/queues/world-census-store-1208l-ea.json to tools/harness/queues/archive/world-census-store-1208l-ea.json
- tools/harness/queues/world-census-store-1208l-sp-ea.json to tools/harness/queues/archive/world-census-store-1208l-sp-ea.json
- tools/harness/queues/world-census-store-1208l-sp-ea-rerun1-1209.json to tools/harness/queues/archive/world-census-store-1208l-sp-ea-rerun1-1209.json
- tools/harness/queues/world-census-store-slack-1208-ea.json to tools/harness/queues/archive/world-census-store-slack-1208-ea.json
- tools/harness/queues/world-census-store-slice-1208-ea.json to tools/harness/queues/archive/world-census-store-slice-1208-ea.json
- tools/harness/queues/world-census-store-sweeps-rerun1-1209-ea.json to tools/harness/queues/archive/world-census-store-sweeps-rerun1-1209-ea.json
- tools/harness/queues/world-egypt-china-fix2j-1210-ea.json to tools/harness/queues/archive/world-egypt-china-fix2j-1210-ea.json
- tools/harness/queues/world-ep-fix2f-all-1209-ea.json to tools/harness/queues/archive/world-ep-fix2f-all-1209-ea.json
- tools/harness/queues/world-ep-fix2g-rerun-1209-ea.json to tools/harness/queues/archive/world-ep-fix2g-rerun-1209-ea.json
- tools/harness/queues/world-ep-fix2l-1210-ea.json to tools/harness/queues/archive/world-ep-fix2l-1210-ea.json
- tools/harness/queues/world-gaps-ep-fix2e-1209-ea.json to tools/harness/queues/archive/world-gaps-ep-fix2e-1209-ea.json
- tools/harness/queues/world-roundtrip-ep3-fix2e-1209-ea.json to tools/harness/queues/archive/world-roundtrip-ep3-fix2e-1209-ea.json
- tools/harness/queues/world-steamside-1208t-ea.json to tools/harness/queues/archive/world-steamside-1208t-ea.json
- tools/harness/queues/world-steamside-1208t-rerun-ea.json to tools/harness/queues/archive/world-steamside-1208t-rerun-ea.json
- tools/harness/queues/world-su-station-fix2h-1209-ea.json to tools/harness/queues/archive/world-su-station-fix2h-1209-ea.json
- tools/harness/queues/world-su-station-fix2k-1210-ea.json to tools/harness/queues/archive/world-su-station-fix2k-1210-ea.json

## Open at the stop (context limit)
- Mutant runs of gate-check.ts, then verdict.ts, then cleanup.ts run in the background in this worktree and edit the file in place while they run. Do not commit those three files from the working copy until they end. No survivor so far, but no file has a full record yet. If they stopped: `node tools/harness/gate-check.ts --run-mutants tools/harness/<file>.ts`.
- Not run: `selftest-all.ts --only` for frozenpageout, modguard, public-strip, gate-check, verdict, cleanup. Run by hand: the self-checks of gate-check.ts and cleanup.ts pass; the new verdict.ts case was not run.
