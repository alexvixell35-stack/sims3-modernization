# Own PR sweep 2026-11-28

Repo rodneypantonial/sims3-modernization, author rodneypantonial, 51 open at start. Class from patch-id, added-line coverage vs master (e7377905f) and branch/subject checks. Close only; branches kept.

| # | Title | Draft | Class | Reason | Action |
|---|---|---|---|---|---|
| 199 | EA path: restore LoadOption.ini selectedflags from the launcher record | yes | MERGED-ELSEWHERE | Content already in master (added-line coverage 100%, tree at e7377905f). | closed |
| 202 | ✨ EA app 1.69 port of ts3native and managed mods (draft handover) | yes | SUPERSEDED | EA 1.69 port is in master through the EA parity merges (560cf0807, dfca1721e); this handover draft is superseded. | closed |
| 226 | ✨ harness: queue.ts mod mode runs the EA app 1.69.47 build | yes | UNSURE | harness/EA tooling not in master (7-35% coverage); not verified obsolete | left open |
| 234 | ✨ [ImageGuard]: size check on the image decode's raster buffer, log and reject huge images (docs/232 Run 8d) | yes | MERGED-ELSEWHERE | ImageGuard is in master (BlackListCapKB/ImageGuard work, e.g. 178b5651c; tree at e7377905f). | closed |
| 235 | 🐛 harness: CAS/Buy steps wait until ts3agent's timing of the action ended | yes | UNSURE | harness/EA tooling not in master (7-35% coverage); not verified obsolete | left open |
| 286 | 🐛 crash-symbolize: name EA app 1.69.47 frames from EA names, not Steam 1.67 | yes | UNSURE | harness/EA tooling not in master (7-35% coverage); not verified obsolete | left open |
| 289 | 👷 CI builds the D3D9On12 test proxy | yes | SUPERSEDED | D3D9On12 track is parked; the CI proxy build is not needed. | closed |
| 291 | ✨ ts3native: the method compiler behind [MonoJit], off by default | yes | MERGED-ELSEWHERE | Method compiler (MonoJit) is in master: bde90bf69; all 6 commit subjects present. | closed |
| 305 | 📝 v0.2.9 notes on main | no | MERGED-ELSEWHERE | v0.2.9 notes are in master (added-line coverage 93%); old release notes PR. | closed |
| 387 | 📝 v0.2.11: EA app 1.69.47 build, tested arms and known issues | yes | SUPERSEDED | EA 1.69 v0.2.11 build folded into master through 49ea058b9 (EA fixes from public #391) and the EA parity merges. | closed |
| 389 | ✨ AutShadow G-M6: accept EA app 1.69.47 IL as a checked build | yes | SUPERSEDED | EA 1.69 AutShadow hashes folded into master through 49ea058b9 and the EA parity merges. | closed |
| 390 | 🐛 Fold the EA app 1.69.47 port into main | yes | SUPERSEDED | EA 1.69 fold-main is in master through 49ea058b9 and the EA parity merges. | closed |
| 391 | 🔖 EA app 1.69 port of rc1111g for v0.2.12 | yes | SUPERSEDED | EA 1.69 rc1111g port is in master as 49ea058b9 (EA fixes from public #391) plus later EA parity merges. | closed |
| 415 | 📝 Sync: local master aff4d27b after queue lane-L9-1115 | no | MERGED-ELSEWHERE | Old publish-public sync, superseded by the later sync #782 (master tree). | closed |
| 566 | 📝 JIT list docs: MintFuse Sub and ClauseLazy ON, RetTeardown closed, FaultRecover gate passed | no | UNSURE | Mono JIT work 0-5% in master, branch unmerged; Mono lane parked, decision pending | left open |
| 567 | 🔧 binder-typehandle: the 3 FAILs were the tdOn delta rule; rerun queue for the two on arms | no | UNSURE | Mono JIT work 0-5% in master, branch unmerged; Mono lane parked, decision pending | left open |
| 568 | 🔧 MonoJit table grow: queue builds from source (mono-jitsmall-table-1118), T4096 queue dropped | no | UNSURE | Mono JIT work 0-5% in master, branch unmerged; Mono lane parked, decision pending | left open |
| 569 | ✨ [MonoJit] LazyRetVt: ret.vt in a lazy body returns natively (default 0) | no | UNSURE | Mono JIT work 0-5% in master, branch unmerged; Mono lane parked, decision pending | left open |
| 570 | ✨ MonoJit YieldBodies: region compile inside yielding methods (J9, default 0) | no | UNSURE | Mono JIT work 0-5% in master, branch unmerged; Mono lane parked, decision pending | left open |
| 571 | ✨ MonoJit YieldBodiesClauses: yield bodies with exception clauses (J9 step 2, default 0) | no | UNSURE | Mono JIT work 0-5% in master, branch unmerged; Mono lane parked, decision pending | left open |
| 594 | 🧪 Handover: v0.3.0 RC rc-1119b EA 1.69 test (draft, do not merge) | yes | OBSOLETE | EA rc-1119b test handover finished; the PR said close after the report, and the report is in the comments. | closed |
| 595 | 🧪 Handover: Eli diagnostics kit EA 1.69 smoke (draft, do not merge) | yes | OBSOLETE | EA diag kit smoke handover finished; fixes continue in #597. | closed |
| 597 | 🧪 Handover: EA 1.69 tester diag kit source, fix FrameDiag/ModTime on EA (draft, do not merge) | yes | UNSURE | EA tester diag kit source, 39 commits on the v0.2.12 EA tree, 3% in master; fixes pending | left open |
| 598 | ✨ EA 1.69 feature parity: 153 rows mapped, no sections zeroed on EA | yes | KEEP | EA 1.69 parity or harness fix for the EA laptop, not in master yet (0-69% coverage) | left open |
| 599 | 🐛 Harness: EA RC test fixes (fixesPackage on saveReload, sampler hang, move-offer dialog) | yes | KEEP | EA 1.69 parity or harness fix for the EA laptop, not in master yet (0-69% coverage) | left open |
| 621 | 📝 Sync: local master b61f6842 after queue hotfix-v031b-ctl-1121 | no | MERGED-ELSEWHERE | Old publish-public sync, superseded by the later sync #782 (master tree). | closed |
| 629 | 📝 Sync: local master c36f9f60 after queue master-smoke-m1121b | no | MERGED-ELSEWHERE | Old publish-public sync, superseded by the later sync #782 (master tree). | closed |
| 660 | 🐛 harness: EA parity run fixes (move offer, sampler stop on throw, dialog log, --no-marks) | yes | KEEP | EA 1.69 parity or harness fix for the EA laptop, not in master yet (0-69% coverage) | left open |
| 661 | ✨ EA laptop carry-over: reg-liveness checker (docs/237) and cc-image-scan | yes | KEEP | EA 1.69 parity or harness fix for the EA laptop, not in master yet (0-69% coverage) | left open |
| 690 | 🐛 ea-ini: write keys the EA asi SKIPs as 0 in every EA ini | yes | MERGED-ELSEWHERE | EA ini SKIP-key handling is in master: 560cf0807 (ea-ini SKIP-key scan). | closed |
| 693 | 🔖 Experimental build v0.3.2-exp.20261123.2 | no | MERGED-ELSEWHERE | Experimental build sync for v0.3.2-exp.20261123.2, superseded by the later sync #782. | closed |
| 698 | ✨ EA 1.69 parity lane A: map SlaveUnlink, VbFreeDelay, HeightsInfLoop, BridgeHeightNaN, QuitStop, BoundCall, Races bits 0-1 | yes | KEEP | EA 1.69 parity or harness fix for the EA laptop, not in master yet (0-69% coverage) | left open |
| 699 | 🐛 builds.ts: asiVersion reads build tags with an uppercase letter (0.36.299-eaparA) | yes | KEEP | EA 1.69 parity or harness fix for the EA laptop, not in master yet (0-69% coverage) | left open |
| 700 | ✨ EA 1.69 parity lane B: ThumbStall, UnseenAnim, EqualsFast, GoalValidRO, Binder, GC, SavedFrameGuard, TaskServe rows | yes | KEEP | EA 1.69 parity or harness fix for the EA laptop, not in master yet (0-69% coverage) | left open |
| 701 | 🐛 EA 1.69 parity for the pause gate (C1) | yes | KEEP | EA 1.69 parity or harness fix for the EA laptop, not in master yet (0-69% coverage) | left open |
| 702 | 🐛 tune isolate: EA app 1.69 rows for both IL specs | yes | MERGED-ELSEWHERE | EA tune-isolate rows are in master through the EA parity merge (560cf0807, added-line coverage 91%). | closed |
| 703 | 🐛 GC mark verify: skip the NULL normal black list (every verify gave up) | yes | KEEP | EA 1.69 parity or harness fix for the EA laptop, not in master yet (0-69% coverage) | left open |
| 704 | 🐛 save-reload.ts: menu reload fails fast when the load never starts, with a hang capture | yes | KEEP | EA 1.69 parity or harness fix for the EA laptop, not in master yet (0-69% coverage) | left open |
| 705 | ✨ EA 1.69: [OutfitFirst] rows mapped, runs on EA | yes | KEEP | EA 1.69 parity or harness fix for the EA laptop, not in master yet (0-69% coverage) | left open |
| 719 | RC candidate m1124b (v0.3.2 maintenance release) for EA verification | no | MERGED-ELSEWHERE | RC m1124b is superseded by RC m1124d (#724); content is in master (coverage 100%). | closed |
| 720 | 🐛 EA 1.69 parity into m1124b (EA-only, Steam asi byte-identical) | yes | MERGED-ELSEWHERE | EA parity into m1124b is in master: 560cf0807, dfca1721e (6 of 7 patches match, coverage 100%). | closed |
| 722 | 🔖 RC m1124c: EA parity (#720), hook flattening (#92), early log UTF-8 fix | no | MERGED-ELSEWHERE | RC m1124c is superseded by RC m1124d (#724); content is in master (coverage 100%). | closed |
| 723 | ✅ force-defaults rerun2: lineswitch aging-off + Use poll, reactoverlay FAIL rule | no | MERGED-ELSEWHERE | force-defaults rerun on RC m1124c is superseded by RC m1124d (#724); content is in master (coverage 100%). | closed |
| 724 | 🔖 RC m1124d: DoorMemoX allowlist fix + writer-hook counter fix | no | KEEP | RC m1124d; external comments from alexvixell35-stack today (11-28); not to merge before Steam+EA verify | left open |
| 725 | ✅ S3PP gctest1 compat smoke queue + s3ppLogRequire/Forbid rules | no | MERGED-ELSEWHERE | S3PP compat smoke queue is in master (coverage 99%); the RC chain moved on to #724. | closed |
| 726 | 🐛 wdasync stuck repro v6: strand Wogan on East Tradewinds | no | MERGED-ELSEWHERE | wdasync repro v6 is in master (coverage 100%); superseded by later repro versions. | closed |
| 727 | 🐛 lineswitch-force repro v7: poll each teleport home before the next setup step | no | MERGED-ELSEWHERE | lineswitch repro v7 is in master (coverage 100%). | closed |
| 728 | 🐛 m1124d repro fixes: venueclock regex escape, wdasync-stuck v7 setup | no | MERGED-ELSEWHERE | m1124d repro fixes are in master (bugfix/m1124d-repro-fixes-1125 merged, coverage 100%). | closed |
| 730 | 🐛 wdasync-stuck repro v9: enclosed strand + forced idle check (test-only) | no | MERGED-ELSEWHERE | wdasync-stuck repro v9 is in master (coverage 100%). | closed |
| 775 | 📝 Sync: local master ee853df7 after queue atlas-cawstitched-farlot-1128 | no | MERGED-ELSEWHERE | Sync superseded by the later sync #782 (master tree). | closed |
| 782 | 📝 Sync: local master a059c741 after queue atlas-poc-gate-wn2-1128 | no | KEEP | current Lenovo sync PR, stays open until the RC verify passes | left open |
