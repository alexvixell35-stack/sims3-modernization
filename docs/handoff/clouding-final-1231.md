# Clouding release build, fold part two, first half

Branch `merge/clouding-final-1231`, from 0f736d15a0. Not pushed, not gated, no set built.

- Merged: f8c77fb845, ae3dc9805f, dd4c3f8d56 (repros.json: kept both sides).
- Fixed: neutral names in the 1229 hhcleanup results doc, DestroyRecord comment, dialog_expect 900 s in three repros, census=differs forbidden in the on-proof queue, two cloudedini rows.
- Not added: the route check log line. `Patch` already logs `Sim.IsPointInLotSafelyRoutable: ok`.
- Open: native selftest assertion at gcmark-test.h:512 on the first run, rerun passed (exit 0). repro-order-check prints 2 hits (directsim-items-held-bp, directsim-items-present-bp), 0 not known.
- Not merged yet: epvenue repro follow-up, home wake, on-proof lines, rabbit hole, catch-up.

# Fold part two, second half

- Merged: 7866b1a791, 11b1f3d95d, 8edcc6d1a4, 1af070fbb9, 609cdbb461; cherry-picked 436343a0a8 (39a1a40b90).
- Conflict: repros.json on 7866b1a791 only. Rows spliced by id onto our text: far-homewake-on-sv, far-homewake-off-sv added, none changed on both sides. 2314 rows, no duplicate id.
- ts3fixes and ts3agent compile; no native file changed.
- Not merged: feature/proof-lines-1231, test/release-matrix-1231, rabbit hole, catch-up.
- Checks: unloaddesim, visitorcount, householdexempt, farrepro, reprostep, recloud, savebarrier, contribfix1210, player-baseline self-check, repro-order-check exit 0.
- Dry-runs: recloud-commit-savematrix-rerun1-1230-ea and stereo-keep-savematrix-rerun3-1230-ea exit 0; homewake-force-1231-ea169 exit 2 (OPEN pins only).
- Open: save-join-rerun3-1230 dry-run exit 2, three `V dialog-window` lines (save-join-overwrite-sv, save-join-saveas3-sv, save-join-travel-sv: dialog_expect 1800 s, the agent caps at 900 s). Same values in repros.json at 28d6f8eea1.

# Fold part three, first half

- Merged: e7985807cd, 47fe2188e4 (not contained in e7985807cd). All 7 release queue files present.
- Conflicts: repros.json by id (11 rows from 47fe2188e4, none changed on both sides); save-matrix.ts, queue.ts, release-1-matrix-ea.json kept ours (the trip-pagein port descends from 47fe2188e4; page-in wait is lotRows); builds.json and change ledger union; PLAN.md and save matrix results both sides; selftest-lock.ts longer glob list.
- save-join repros: window 900 s, armed again before each reload and travel home. rerun3 audit and dry-run exit 0.
- Checks ok: save-matrix, queue, repro-wiring, fixes-require, player-baseline self-checks, repro-order-check (2 hits, 0 not known).
- Open: release queues 2, 3, 4, 4b, 5, resortstaff fail test-audit `dialog-window` (repros arm 1800 s); release 2 also `save-name` (Repro-family-switch-1227 used by two jobs). Release queue dry-runs exit 2: inis differ from shipped (StaleRestore, OlderPage, and in some ProbeSnap.CallSites, CrashReport.Enabled, UserDiag.LinesPerPrefix); recheck once the final set is pinned. release-1 audit exit 0.
- Not merged: release-matrix-1231 (newer), release-matrix-alarmfix-1231, homewake-port-1231, proof-lines-1231, gcmark-flake-1231.

## Selftests at 726385eec6 (stopped at the context cap)
- 108 affected selftests run one at a time (`--quick` where accepted); 4 FAIL, all fixed and rerun green: stale anchors in cloudedcensusflags and rhquery, `cloudedini` takes no `--quick`, waitinglocals needed an allow line for the `SepList` local in `SeparateSaveHook::SaveHook` (same proof as its `SaveRun` line).
- Logs: `%TEMP%\clouding-final-1231-st\` (summary.txt).
- Not done by this session after that: full TIMING stamp (`TS3_SELFTEST_FULL=1 node tools/selftest-all.ts --full`), mutants, fold gate, build set, register, queue repins and dry-runs, chain script, master fast-forward. Check this file's earlier sections for what was already done.

# Second fold, part three, second half (ready lanes)

- Merged: 28af4119aa, 7e0ac964fe, 41ed46bb72, 77dbcd39bc, 890fafe436 (with its own 01b1507d29 only), 0619f600e1, e46ba25294. Then fef0480865: epvenue second new game step 37 marked `"soft": "ok"` (record only).
- Conflicts: repros.json on 7e0ac964fe spliced by id (+2 rows); release-1-matrix-ea.json on 41ed46bb72 (lane's alarmcarry row, our damaged row, union of regexCases); repro.ts twice (far-repro branch, stepFailText, camera_away hollow all kept). No row lost: 2316 to 2319 repros rows, matrix jobs 2 to 4.
- Build: ts3fixes and ts3agent build (portalplan-test skipped: monopatcher not unpacked). Selftests of touched files: logs in `%TEMP%\clouding-final-1231-build\`.
- Open test-audit (--at write): release-3-lotrepair-ea `shortcut-only` x3 (save retry logRequire needs DsTrace); lot-repair-page-1228-ea169 and -steam167 `dialog-window` (clouded-lot-repair-trip-sv arms 1800 s). `save-name` and release 2-5 `dialog-window` are gone.
- `registry.ts check`: 34 overlap problems; this fold touched no registry file.
- Not merged: proof-lines-1231, proof-stone-1231, proof j2, j3, j4, j6, proof-errortrap, third fold lanes.
- Not done: full TIMING stamp, mutants, fold gate, build set, register, repins, chain, master.

# Third fold, part one

- Merged: fa862fad28 (J3), bc9872694b (J6), b7fc13b48d (shopstock), 6ffcc09f55 (errortrap), a9c4c1e2f4 (audit-logmatch). repros.json 2319 to 2324 (J6, shopstock, errortrap spliced by id); matrix jobs 4; builds.json 3106 to 3107.
- J3 step 50 wait 900 s, orphan regexCases dropped. Lot repair trip: 900 s windows armed again. Release 3 save-retry rule kept: the line is now also a DiagLine.
- Second fold native build and selftest PASS. ts3fixes and ts3agent build; saveguard selftest and release-3 audit exit 0.
- NOT run (context cap): other selftests of merged files (cloudedcensus, errortrapcloud and the other CloudedBorn users, harness self-checks, verdict --self-test, queue --self-check, lint-repro, test-audit --self-check), fix-repro-check, test-audit --at write on the other merged and release queues.

# Third fold, part two

- Save retry rule restored in release-1 (damaged job) and both lot-repair-page-1228 queues (all four jobs); every one reaches a retry.
- Merged proof-j4-1231 @ bf214ed093: repros.json joined by id, 2324 to 2328; builds.json 3107, no lane row missing.
- Fixed: recloudrefusalrelease exemption dropped (far-homewake-refuse-sv covers it); homewake repros first window 900 s.
- Checks at 23a40db702: 74 selftest run.ts and fixes-require, verdict --self-test, queue --self-check, lint-repro, test-audit self-check exit 0; fix-repro-check exit 0 after the fix. ts3fixes and ts3agent build. Logs `%TEMP%\clouding-final-1231-st2\`.
- test-audit --at write and dry-run on 30 queues: audit 0 and dry 0 on 13; dry 2 only (preflight) on release queues (ini differs: StaleRestore/OlderPage, release-0 more) and lot-repair steam167 (Steam asi on EA): recheck with the final pins.
- Open: audit 2 on homewake-force (OPEN pins) and proof-shopstock (its own unregistered pin) until the final set; resort-staff-1228-ea (RsStaffFix-1228 used by two jobs, two 1800 s windows), superseded by release-resortstaff-ea (inferred), not changed.
- Not done: full TIMING stamp, mutants, fold gate, build set, register, repins, chain, master; more lanes follow.
