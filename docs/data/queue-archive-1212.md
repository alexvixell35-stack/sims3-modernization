# Queue archive 2026-12-12

181 queues that failed the dry run in the stage A gate of merge/integration-1212c. Facts: result rows of all worktrees (probe-out/queue, docs/data/results), pins on disk, backlog and chain scripts.
A finished (a row is PASS or FAIL: most of these FAILED, finished does not mean green). B replaced, pin present. C stays, repair. D old build, question still open. EA superseded EA set. L moved to queues/lenovo/.
Counts: {"B":45,"C":6,"A":26,"EA":52,"D":42,"L":10}. "Replaced" compares repro ids only, not switches or ini arms.

| queue | class | new folder | jobs with a result | proof |
|---|---|---|---|---|
| clouded-1208z-fixes-1212 | A | archive/ | 3/3 | 3/3 jobs have a PASS/FAIL row |
| clouded-alarmcarry-1209 | A | archive/ | 1/1 | 1/1 jobs have a PASS/FAIL row |
| clouded-bp-rerun1-1205 | A | archive/ | 2/2 | 2/2 jobs have a PASS/FAIL row |
| clouded-bp-rerun2-1205 | A | archive/ | 2/2 | 2/2 jobs have a PASS/FAIL row |
| clouded-bp-rerun3-1205 | A | archive/ | 2/2 | 2/2 jobs have a PASS/FAIL row |
| clouded-bp-rerun6-1205 | A | archive/ | 2/2 | 2/2 jobs have a PASS/FAIL row |
| clouded-careers-settle-1208z | A | archive/ | 5/5 | 5/5 jobs have a PASS/FAIL row |
| clouded-careers-settle-1210 | A | archive/ | 5/5 | 5/5 jobs have a PASS/FAIL row |
| clouded-careers-settle-rerun1-1210-1208x | A | archive/ | 5/5 | 5/5 jobs have a PASS/FAIL row |
| clouded-census-tb-1209 | A | archive/ | 2/2 | 2/2 jobs have a PASS/FAIL row |
| clouded-far-gate-1208z | A | archive/ | 3/3 | 3/3 jobs have a PASS/FAIL row |
| clouded-frozen-pageout-1210 | A | archive/ | 4/4 | 4/4 jobs have a PASS/FAIL row |
| clouded-frozen-pageout-rerun1-1210 | A | archive/ | 2/2 | 2/2 jobs have a PASS/FAIL row |
| clouded-frozen-pageout-rerun2-1210-1208x | A | archive/ | 2/2 | 2/2 jobs have a PASS/FAIL row |
| clouded-integ-1205 | A | archive/ | 9/9 | 9/9 jobs have a PASS/FAIL row |
| clouded-p2-rerun1-1204 | A | archive/ | 2/2 | 2/2 jobs have a PASS/FAIL row |
| clouded-p2-rerun3-1204 | A | archive/ | 2/2 | 2/2 jobs have a PASS/FAIL row |
| clouded-p2-rerun4-1204 | A | archive/ | 2/2 | 2/2 jobs have a PASS/FAIL row |
| clouded-p2-rerun5-1204 | A | archive/ | 2/2 | 2/2 jobs have a PASS/FAIL row |
| clouded-season-settings-1210-1208x | A | archive/ | 1/1 | 1/1 jobs have a PASS/FAIL row |
| clouded-season-settings-1210-1208zf | A | archive/ | 1/1 | 1/1 jobs have a PASS/FAIL row |
| clouded-tpgate-rerun2-1208-cost1208 | A | archive/ | 2/2 | 2/2 jobs have a PASS/FAIL row |
| clouded-venues-resort-1211 | A | archive/ | 3/3 | 3/3 jobs have a PASS/FAIL row |
| clouded-worlds-sweeps-1208v | A | archive/ | 2/2 | 2/2 jobs have a PASS/FAIL row |
| clouded-worlds-sweeps-1208x | A | archive/ | 2/2 | 2/2 jobs have a PASS/FAIL row |
| far-rh-l1-1210-1208z | A | archive/ | 3/3 | 3/3 jobs have a PASS/FAIL row |
| clouded-1208v-rerun1-1210-1208x | B | archive/ | 0/11 | replaced by clouded-savematrix-1208z, clouded-repro-fixes-rerun1-1212, clouded-1208v-rerun1-1210-1208zf, clouded-1208v-rerun1-1210-1208x3, ea-pins-keep-1211-1208zf, clouded-sweep-a-1208zf, clouded-hbdock-ip-1209-1208y, pin present |
| clouded-1208v-rerun1-1210-1208x2 | B | archive/ | 0/11 | replaced by clouded-savematrix-1208z, clouded-repro-fixes-rerun1-1212, clouded-1208v-rerun1-1210-1208zf, clouded-1208v-rerun1-1210-1208x3, ea-pins-keep-1211-1208zf, clouded-sweep-a-1208zf, clouded-hbdock-ip-1209-1208y, pin present |
| clouded-1208z-harness-rerun1-1212 | B | archive/ | 0/5 | replaced by clouded-1208z-harness-rerun1-1212f, clouded-repro-fixes-rerun1-1212, pin present |
| clouded-all-gapb-1205 | B | archive/ | 0/3 | replaced by clouded-allon-compare-1210-1208x, clouded-hbvis-ip-1208, pin present |
| clouded-all-gapbc-1205 | B | archive/ | 0/3 | replaced by clouded-allon-compare-1210-1208x, clouded-hbvis-ip-1208, pin present |
| clouded-all-gape-1205 | B | archive/ | 0/3 | replaced by clouded-allon-compare-1210-1208x, clouded-hbvis-ip-1208, pin present |
| clouded-all-gape2-1205 | B | archive/ | 0/3 | replaced by clouded-allon-compare-1210-1208x, clouded-hbvis-ip-1208, pin present |
| clouded-all-gape3-1205 | B | archive/ | 0/3 | replaced by clouded-allon-compare-1210-1208x, clouded-hbvis-ip-1208, pin present |
| clouded-bp-rerun4-1205 | B | archive/ | 0/2 | replaced by clouded-allon-compare-1210-1208x, clouded-hbvis-ip-1208, pin present |
| clouded-bp-rerun5-1205 | B | archive/ | 0/2 | replaced by clouded-allon-compare-1210-1208x, clouded-hbvis-ip-1208, pin present |
| clouded-bp-rerun7-1205 | B | archive/ | 0/2 | replaced by clouded-allon-compare-1210-1208x, clouded-hbvis-ip-1208, pin present |
| clouded-bp-rerun8-1205 | B | archive/ | 0/2 | replaced by clouded-allon-compare-1210-1208x, clouded-hbvis-ip-1208, pin present |
| clouded-bp-rerun9-1205 | B | archive/ | 0/2 | replaced by clouded-allon-compare-1210-1208x, clouded-hbvis-ip-1208, pin present |
| clouded-careers-settle-1208y | B | archive/ | 0/5 | replaced by clouded-repro-fixes-rerun1-1212, clouded-1208z-movieset-diag-1212b, pin present |
| clouded-careers-settle-1210-1208w | B | archive/ | 0/5 | replaced by clouded-repro-fixes-rerun1-1212, clouded-1208z-movieset-diag-1212b, pin present |
| clouded-careers-settle-rerun1-1210 | B | archive/ | 0/5 | replaced by clouded-repro-fixes-rerun1-1212, clouded-1208z-movieset-diag-1212b, pin present |
| clouded-careers-settle-rerun1-1210-1208w | B | archive/ | 0/5 | replaced by clouded-repro-fixes-rerun1-1212, clouded-1208z-movieset-diag-1212b, pin present |
| clouded-desimfar-1207 | B | archive/ | 0/1 | replaced by clouded-modplaced-desimfar-rerun1-1209, pin present |
| clouded-imposter-veto-1206 | B | archive/ | 0/2 | replaced by clouded-allon-compare-1210-1208x, ea-1208l-smoke, pin present |
| clouded-modguard-g-1210 | B | archive/ | 0/2 | replaced by clouded-1208z-harness-rerun1-1212f, clouded-1208z-movieset-diag-1212b, pin present |
| clouded-modguard-g-1210-1208z | B | archive/ | 1/2 | replaced by clouded-1208z-harness-rerun1-1212f, clouded-1208z-movieset-diag-1212b, pin present |
| clouded-npchome-1205 | B | archive/ | 0/2 | replaced by clouded-allon-compare-1210-1208x, pin present |
| clouded-p2-1204 | B | archive/ | 0/2 | replaced by clouded-allon-compare-1210-1208x, pin present |
| clouded-p2-rerun2-1204 | B | archive/ | 1/2 | replaced by clouded-allon-compare-1210-1208x, pin present |
| clouded-saveload-1208 | B | archive/ | 0/2 | replaced by clouded-savematrix-1208z, clouded-1208v-rerun1-1210-1208x3, pin present |
| clouded-saveload-1208-clouded-1208s2 | B | archive/ | 0/2 | replaced by clouded-savematrix-1208z, clouded-1208v-rerun1-1210-1208x3, pin present |
| clouded-saveload-source-1209 | B | archive/ | 2/3 | replaced by clouded-savematrix-1208z, clouded-1208v-rerun1-1210-1208x3, pin present |
| clouded-saveload-source-1209-1208w | B | archive/ | 0/3 | replaced by clouded-savematrix-1208z, clouded-1208v-rerun1-1210-1208x3, pin present |
| clouded-saveload-source-1209-1208x | B | archive/ | 1/3 | replaced by clouded-savematrix-1208z, clouded-1208v-rerun1-1210-1208x3, pin present |
| clouded-season-settings-1210 | B | archive/ | 0/1 | replaced by clouded-season-settings-1212c, pin present |
| clouded-season-settings-1210-1208z | B | archive/ | 0/1 | replaced by clouded-season-settings-1212c, pin present |
| clouded-smoke-ea-half-1208z | B | archive/ | 0/12 | replaced by clouded-smoke-ea-half-1208zf, pin present |
| clouded-sweep-1205 | B | archive/ | 0/3 | replaced by ea-1208l-smoke, ea-pins-keep-1211-1208zf, clouded-sweep-a-1208zf, pin present |
| clouded-sweep-a-1208z | B | archive/ | 0/7 | replaced by clouded-sweep-a-1208zf, pin present |
| clouded-tpgate-rerun2-1208 | B | archive/ | 0/2 | replaced by clouded-far-gate-1208z-rerun1-1211, pin present |
| clouded-tpgate-rerun3-1209 | B | archive/ | 1/2 | replaced by clouded-far-gate-1208z-rerun1-1211, pin present |
| clouded-veh-1205 | B | archive/ | 0/2 | replaced by clouded-allon-compare-1210-1208x, pin present |
| clouded-worlds-sweeps-1208u | B | archive/ | 0/2 | replaced by ea-pins-keep-1211-1208zf, clouded-sweep-a-1208zf, pin present |
| clouded-worlds-sweeps-1208w | B | archive/ | 0/2 | replaced by ea-pins-keep-1211-1208zf, clouded-sweep-a-1208zf, pin present |
| clouded-worlds-sweeps-ipaool-1208u | B | archive/ | 0/3 | replaced by clouded-sweep-a-1208zf, ea-pins-keep-1211-1208zf, pin present |
| clouded-worlds-sweeps-ipaool-1208v | B | archive/ | 0/3 | replaced by clouded-sweep-a-1208zf, ea-pins-keep-1211-1208zf, pin present |
| ea-identity-keep-1211-1208z | B | archive/ | 0/4 | replaced by integration-1212c-smoke, ea-identity-keep-1211-1208zf, pin present |
| ea-pins-keep-1211-1208z | B | archive/ | 0/6 | replaced by ea-pins-keep-1211-1208zf, ea-identity-keep-1211-1208zf, clouded-sweep-a-1208zf, pin present |
| far-career-step-1210 | B | archive/ | 0/1 | replaced by far-career-step-1210-1208zf, pin present |
| household-wishes-1210 | B | archive/ | 0/1 | replaced by household-wishes-1210-1208zf, pin present |
| clouded-1208v-rerun1-1210-1208x3 | C | - | 0/11 | stays in the folder, repaired 2026-12-12 |
| clouded-smoke-ea-half-1208zf | C | - | 0/12 | stays in the folder, repaired 2026-12-12 |
| clouded-sweep-a-1208zf | C | - | 0/7 | stays in the folder, repaired 2026-12-12 |
| ea-identity-keep-1211-1208zf | C | - | 0/4 | stays in the folder, repaired 2026-12-12 |
| ea-pins-keep-1211-1208zf | C | - | 0/6 | stays in the folder, repaired 2026-12-12 |
| fold-smoke-1211 | C | - | 2/4 | stays in the folder, repaired 2026-12-12 |
| clouded-far-gate-1208y | D | archive/ | 0/3 | old build, pin present; 1/3 jobs without a live newer queue |
| clouded-far-gate-fst1211 | D | archive/ | 0/4 | old build, pin present; 2/4 jobs without a live newer queue |
| clouded-frozen-pageout-1210-1208w | D | archive/ | 0/4 | old build, pin present; 3/4 jobs without a live newer queue |
| clouded-frozen-pageout-rerun1-1210-1208w | D | archive/ | 0/2 | old build, pin present; 1/2 jobs without a live newer queue |
| clouded-frozen-pageout-rerun2-1210 | D | archive/ | 0/2 | old build, pin present; 1/2 jobs without a live newer queue |
| clouded-frozen-pageout-rerun2-1210-1208w | D | archive/ | 0/2 | old build, pin present; 1/2 jobs without a live newer queue |
| clouded-frozen-pageout-s3-1209 | D | archive/ | 0/2 | old build, pin present; 1/2 jobs without a live newer queue |
| clouded-frozen-pageout-s4-1210 | D | archive/ | 0/3 | old build, pin present; 2/3 jobs without a live newer queue |
| clouded-frozen-pageout-s5-1210 | D | archive/ | 0/4 | old build, pin present; 3/4 jobs without a live newer queue |
| clouded-integ-1205b | D | archive/ | 1/32 | old build, pin present; 13/32 jobs without a live newer queue |
| clouded-integ-1205c | D | archive/ | 8/25 | old build, pin present; 3/25 jobs without a live newer queue |
| clouded-integ-1205c11 | D | archive/ | 1/25 | old build, pin present; 3/25 jobs without a live newer queue |
| clouded-integ-1205c12 | D | archive/ | 1/27 | old build, pin present; 5/27 jobs without a live newer queue |
| clouded-integ-1205c13 | D | archive/ | 15/28 | old build, pin present; 3/28 jobs without a live newer queue |
| clouded-integ-1205c13b | D | archive/ | 0/28 | old build, pin present; 5/28 jobs without a live newer queue |
| clouded-integ-1205d1 | D | archive/ | 14/20 | old build, pin present; 1/20 jobs without a live newer queue |
| clouded-integ-1205d2 | D | archive/ | 3/22 | old build, pin present; 3/22 jobs without a live newer queue |
| clouded-integ-1205d3 | D | archive/ | 1/21 | old build, pin present; 7/21 jobs without a live newer queue |
| clouded-integ-1205d4 | D | archive/ | 1/19 | old build, pin present; 7/19 jobs without a live newer queue |
| clouded-integ-1205d4-rerun1-1207 | D | archive/ | 0/19 | old build, pin present; 7/19 jobs without a live newer queue |
| clouded-integ-1205d4-rerun1-1207-clouded-1207m | D | archive/ | 0/19 | old build, pin present; 7/19 jobs without a live newer queue |
| clouded-integ-1205d4-rerun1-1207-clouded-1207r1 | D | archive/ | 0/19 | old build, pin present; 7/19 jobs without a live newer queue |
| clouded-integ-1205d4-rerun1-1207-clouded-1207r1c | D | archive/ | 0/19 | old build, pin present; 7/19 jobs without a live newer queue |
| clouded-integ-1205d4-rerun1-1207-clouded-1207r1d | D | archive/ | 0/19 | old build, pin present; 7/19 jobs without a live newer queue |
| clouded-integ-1205d4-rerun1-1207-clouded-1207r1e | D | archive/ | 0/19 | old build, pin present; 7/19 jobs without a live newer queue |
| clouded-integ-1205d4-rerun1-1207-clouded-1207r1f | D | archive/ | 0/19 | old build, pin present; 10/19 jobs without a live newer queue |
| clouded-integ-1205d4-rerun1-1207-cost1208 | D | archive/ | 1/11 | old build, pin present; 4/11 jobs without a live newer queue |
| clouded-integ-rerun1-1205 | D | archive/ | 0/9 | old build, pin present; 3/9 jobs without a live newer queue |
| clouded-modguard-g-1210-1208zf | D | archive/ | 1/2 | old build, pin present; 1/2 jobs without a live newer queue |
| clouded-modguard-m-1210 | D | archive/ | 0/2 | old build, pin present; 1/2 jobs without a live newer queue |
| clouded-modguard-m-1210-1208w | D | archive/ | 0/2 | old build, pin present; 1/2 jobs without a live newer queue |
| clouded-rerun-tail-rerun1-1209 | D | archive/ | 1/5 | old build, pin present; 3/5 jobs without a live newer queue |
| ea-stone-keep-1211-1208z | D | archive/ | 0/3 | old build, pin present; 1/3 jobs without a live newer queue |
| far-rh-l1-1210 | D | archive/ | 0/3 | old build, pin present; 3/3 jobs without a live newer queue |
| far-rh-l1-1210-1208x2 | D | archive/ | 0/3 | old build, pin present; 3/3 jobs without a live newer queue |
| far-rh-l1-1210-1208x3 | D | archive/ | 0/3 | old build, pin present; 3/3 jobs without a live newer queue |
| far-rh-l1-1210-1208y | D | archive/ | 0/3 | old build, pin present; 3/3 jobs without a live newer queue |
| generic-cloud-1205 | D | archive/ | 0/7 | old build, pin present; 1/7 jobs without a live newer queue |
| lane-d-alarms-1205 | D | archive/ | 0/3 | old build, pin present; 1/3 jobs without a live newer queue |
| pagein-extra-fx-rerun1-1206 | D | archive/ | 0/5 | old build, pin present; 1/5 jobs without a live newer queue |
| quit-cancel-1210 | D | archive/ | 0/4 | old build, pin present; 3/4 jobs without a live newer queue |
| quit-cancel-1210-1208w | D | archive/ | 0/4 | old build, pin present; 3/4 jobs without a live newer queue |
| clouded-alarmcarry-store-1209-ea | EA | archive/ | 0/1 | EA set superseded, not proven gone (missing on this machine: game-copy/ts3agent.package.clouded-1208l-ea169-sp-ac) |
| clouded-alarmcarry-store-fix2-1209-ea | EA | archive/ | 0/1 | EA set superseded, not proven gone (missing on this machine: game-copy/ts3agent.package.clouded-1208l-ea169-sp-fix2-ac) |
| clouded-alarmcarry-store-fix2-rerun1-1209-ea | EA | archive/ | 0/1 | EA set superseded, not proven gone (missing on this machine: game-copy/ts3agent.package.clouded-1208l-ea169-sp-fix2-ac) |
| clouded-alarmcarry-store-fix3-1209-ea | EA | archive/ | 0/2 | EA set superseded, not proven gone (missing on this machine: game-copy/ts3agent.package.clouded-1208l-ea169-sp-fix2-ac2) |
| clouded-alarmcarry-store-fix4-1209-ea | EA | archive/ | 0/2 | EA set superseded, not proven gone (missing on this machine: game-copy/ts3agent.package.clouded-1208l-ea169-sp-fix2g-ac) |
| clouded-saveload-rv-1208-ea | EA | archive/ | 0/1 | EA set superseded, not proven gone (missing on this machine: game-copy/ts3agent.package.clouded-b3r1f1208-ea169-fx-nomt) |
| clouded-saveload-rv-1208l-ea | EA | archive/ | 0/1 | EA set superseded, not proven gone (missing on this machine: game-copy/ts3agent.package.clouded-1208l-ea169) |
| clouded-saveload-rv-1208l-sp-ea | EA | archive/ | 0/1 | EA set superseded, not proven gone (missing on this machine: game-copy/ts3agent.package.clouded-1208l-ea169-sp) |
| clouded-saveload-rv-slice-1208-ea | EA | archive/ | 0/1 | EA set superseded, not proven gone (missing on this machine: game-copy/ts3agent.package.clouded-b3r1f1208-ea169-slice-nomt) |
| clouded-sweep-sv-1208-ea | EA | archive/ | 0/1 | EA set superseded, not proven gone (missing on this machine: game-copy/ts3agent.package.clouded-b3r1f1208-ea169-fx-nomt) |
| ea-1208w-fold-france-rerun1-1211 | EA | archive/ | 0/2 | EA set superseded, not proven gone (missing on this machine: game-copy/ts3agent.package.clouded-1208w-ea169-fold) |
| ea-1208w-fold-france-rerun2-1211 | EA | archive/ | 0/1 | EA set superseded, not proven gone (missing on this machine: game-copy/ts3agent.package.clouded-1208w-ea169-fold) |
| ea-1208w-fold-france-rerun3-1211 | EA | archive/ | 0/1 | EA set superseded, not proven gone (missing on this machine: game-copy/ts3agent.package.clouded-1208w-ea169-fold) |
| ea-1208w-fold-hbdock-rerun1-1211 | EA | archive/ | 0/1 | EA set superseded, not proven gone (missing on this machine: game-copy/ts3agent.package.clouded-1208w-ea169-fold) |
| ea-1208w-fold-quitstone-rerun1-1211 | EA | archive/ | 0/1 | EA set superseded, not proven gone (missing on this machine: game-copy/ts3agent.package.clouded-1208w-ea169-fold) |
| ea-1208w-fold-quitstone-rerun2-1211 | EA | archive/ | 0/1 | EA set superseded, not proven gone (missing on this machine: game-copy/ts3agent.package.clouded-1208w-ea169-fold) |
| ea-1208w-fold-rerun1-1210 | EA | archive/ | 0/7 | EA set superseded, not proven gone (missing on this machine: game-copy/ts3agent.package.clouded-1208w-ea169-fold) |
| ea-1208w-fold-rerun2-1211 | EA | archive/ | 0/1 | EA set superseded, not proven gone (missing on this machine: game-copy/ts3agent.package.clouded-1208w-ea169-fold) |
| ea-1208w-fold-rerun3-1211 | EA | archive/ | 0/4 | EA set superseded, not proven gone (missing on this machine: game-copy/ts3agent.package.clouded-1208w-ea169-fold) |
| ea-1208w-proof-1210 | EA | archive/ | 0/9 | EA set superseded, not proven gone (missing on this machine: game-copy/ts3agent.package.clouded-1208w-ea169-on) |
| ea-arrdefer-proof-1210 | EA | archive/ | 0/11 | EA set superseded, not proven gone (missing on this machine: game-copy/ts3agent.package.clouded-1208t-ea169-arrdefer-on) |
| ea-china-defer-rerun1-1210 | EA | archive/ | 0/2 | EA set superseded, not proven gone (missing on this machine: game-copy/ts3agent.package.clouded-1208w-ea169-on) |
| ea-france-rc7-rerun1-1210 | EA | archive/ | 0/1 | EA set superseded, not proven gone (missing on this machine: game-copy/ts3agent.package.clouded-1208w-ea169-on) |
| ea-hbdock-pose-rerun1-1210 | EA | archive/ | 0/1 | EA set superseded, not proven gone (missing on this machine: game-copy/ts3agent.package.clouded-1208w-ea169-on) |
| ea-hbdock-rerun-1210 | EA | archive/ | 0/1 | EA set superseded, not proven gone (missing on this machine: game-copy/ts3agent.package.clouded-1208t-ea169-natdefer-qd2) |
| ea-hbdock-rerun2-1210 | EA | archive/ | 0/1 | EA set superseded, not proven gone (missing on this machine: game-copy/ts3agent.package.clouded-1208t-ea169-natdefer-qd2) |
| ea-natdefer-proof-1210 | EA | archive/ | 0/5 | EA set superseded, not proven gone (missing on this machine: game-copy/ts3agent.package.clouded-1208t-ea169-natdefer-on) |
| ea-quitdiag-1210 | EA | archive/ | 0/2 | EA set superseded, not proven gone (missing on this machine: game-copy/ts3agent.package.clouded-1208t-ea169-natdefer-qd) |
| ea-quitstone-rerun1-1210 | EA | archive/ | 0/1 | EA set superseded, not proven gone (missing on this machine: game-copy/ts3agent.package.clouded-1208w-ea169-on) |
| ea-tb-kept-rerun1-1210 | EA | archive/ | 0/2 | EA set superseded, not proven gone (missing on this machine: game-copy/ts3agent.package.clouded-1208w-ea169-on) |
| world-census-ep-1208l-sp-fix2-ea | EA | archive/ | 0/12 | EA set superseded, not proven gone (missing on this machine: game-copy/ts3agent.package.clouded-1208l-ea169-sp-fix2) |
| world-census-ep-1208l-sp-fix2-ea-rerun1-1209 | EA | archive/ | 0/6 | EA set superseded, not proven gone (missing on this machine: game-copy/ts3agent.package.clouded-1208l-ea169-sp-fix2) |
| world-census-ep-fix2c-rerun-1209-ea | EA | archive/ | 0/7 | EA set superseded, not proven gone (missing on this machine: game-copy/ts3agent.package.clouded-1208l-ea169-sp-fix2c) |
| world-census-ep-fix2d-1209-ea | EA | archive/ | 0/9 | EA set superseded, not proven gone (missing on this machine: game-copy/ts3agent.package.clouded-1208l-ea169-sp-fix2d) |
| world-census-ep-fix2e-1209-ea | EA | archive/ | 0/10 | EA set superseded, not proven gone (missing on this machine: game-copy/ts3agent.package.clouded-1208l-ea169-sp-fix2e) |
| world-census-store-1208-ea | EA | archive/ | 0/22 | EA set superseded, not proven gone (missing on this machine: game-copy/ts3agent.package.clouded-b3r1f1208-ea169-fx-nomt) |
| world-census-store-1208l-ea | EA | archive/ | 0/22 | EA set superseded, not proven gone (missing on this machine: game-copy/ts3agent.package.clouded-1208l-ea169) |
| world-census-store-1208l-sp-ea | EA | archive/ | 0/22 | EA set superseded, not proven gone (missing on this machine: game-copy/ts3agent.package.clouded-1208l-ea169-sp) |
| world-census-store-1208l-sp-ea-rerun1-1209 | EA | archive/ | 0/12 | EA set superseded, not proven gone (missing on this machine: game-copy/ts3agent.package.clouded-1208l-ea169-sp-fix1) |
| world-census-store-slack-1208-ea | EA | archive/ | 0/22 | EA set superseded, not proven gone (missing on this machine: game-copy/ts3agent.package.clouded-b3r1f1208-ea169-slack-nomt) |
| world-census-store-slice-1208-ea | EA | archive/ | 0/22 | EA set superseded, not proven gone (missing on this machine: game-copy/ts3agent.package.clouded-b3r1f1208-ea169-slice-nomt) |
| world-census-store-sweeps-rerun1-1209-ea | EA | archive/ | 0/12 | EA set superseded, not proven gone (missing on this machine: game-copy/ts3agent.package.clouded-b3r1f1208-ea169-slack-nomt) |
| world-egypt-china-fix2j-1210-ea | EA | archive/ | 0/4 | EA set superseded, not proven gone (missing on this machine: game-copy/ts3agent.package.clouded-1208l-ea169-sp-fix2j-on) |
| world-ep-fix2f-all-1209-ea | EA | archive/ | 0/17 | EA set superseded, not proven gone (missing on this machine: game-copy/ts3agent.package.clouded-1208l-ea169-sp-fix2f) |
| world-ep-fix2g-rerun-1209-ea | EA | archive/ | 0/10 | EA set superseded, not proven gone (missing on this machine: game-copy/ts3agent.package.clouded-1208l-ea169-sp-fix2g) |
| world-ep-fix2l-1210-ea | EA | archive/ | 0/5 | EA set superseded, not proven gone (missing on this machine: game-copy/ts3agent.package.clouded-1208l-ea169-sp-fix2l-on) |
| world-gaps-ep-fix2e-1209-ea | EA | archive/ | 0/4 | EA set superseded, not proven gone (missing on this machine: game-copy/ts3agent.package.clouded-1208l-ea169-sp-fix2e) |
| world-roundtrip-ep3-fix2e-1209-ea | EA | archive/ | 0/3 | EA set superseded, not proven gone (missing on this machine: game-copy/ts3agent.package.clouded-1208l-ea169-sp-fix2e) |
| world-steamside-1208t-ea | EA | archive/ | 0/9 | EA set superseded, not proven gone (missing on this machine: game-copy/ts3agent.package.clouded-1208t-ea169-on) |
| world-steamside-1208t-rerun-ea | EA | archive/ | 0/4 | EA set superseded, not proven gone (missing on this machine: game-copy/ts3agent.package.clouded-1208t-ea169-on) |
| world-su-station-fix2h-1209-ea | EA | archive/ | 0/3 | EA set superseded, not proven gone (missing on this machine: game-copy/ts3agent.package.clouded-1208l-ea169-sp-fix2h-ac) |
| world-su-station-fix2k-1210-ea | EA | archive/ | 0/2 | EA set superseded, not proven gone (missing on this machine: game-copy/ts3agent.package.clouded-1208l-ea169-sp-fix2k-on) |
| ea-identity-keep-1211 | L | lenovo/ | 0/4 | package only on the Lenovo, open until the Lenovo reports |
| ea-idkeep-china-rerun2-1211 | L | lenovo/ | 0/1 | package only on the Lenovo, open until the Lenovo reports |
| ea-idkeep-france-rerun1-1211 | L | lenovo/ | 0/1 | package only on the Lenovo, open until the Lenovo reports |
| ea-idkeep-france-rerun2-1211 | L | lenovo/ | 0/1 | package only on the Lenovo, open until the Lenovo reports |
| ea-idkeep-france-rerun3-1211 | L | lenovo/ | 0/1 | package only on the Lenovo, open until the Lenovo reports |
| ea-pins-keep-1211 | L | lenovo/ | 0/6 | package only on the Lenovo, open until the Lenovo reports |
| ea-pins-recloud-1211 | L | lenovo/ | 0/3 | package only on the Lenovo, open until the Lenovo reports |
| ea-save-barrier-matrix-1211 | L | lenovo/ | 0/6 | package only on the Lenovo, open until the Lenovo reports |
| ea-stone-keep-1211 | L | lenovo/ | 0/3 | package only on the Lenovo, open until the Lenovo reports |
| ea-stone-keep-r1-1211 | L | lenovo/ | 0/3 | package only on the Lenovo, open until the Lenovo reports |

## 2026-12-14 (merge/fold-mbx-1214 gate)
Gate selected four queues (changed repros) whose pinned builds are not on this machine.
- clouded-carrysave-e-1211: archived (build integration-1212b replaced by the fold set; no PLAN.md task names it).
- atlas-rings-fog-1126, atlas-rings-fog-1126-m1126c: archived (Atlas pins main20g / m1126b replaced by newer atlas-main20n; PLAN.md only lists them as a 11-26 history line).
- save-empty-lot-1212: stays (PLAN.md names it as the first game run), repinned to fold-mbx-1214-ea169 with --include-pinned (its control job pinned the same build).

## 2026-12-18 (fold/rc1219b-1218)
Ten queues inherited from fold/rc1219-1218 failed the gate dry-run (pinned builds lack later ledger fixes, no rewind key, world-coverage sweep split). Superseded by the rc1219 rcfold / rerun queues of the fold set, archived:
- clouded-1208v-rerun1-1210-{1208x3,1208z,1208zf}, clouded-allon-compare-1210{,-1208w,-1208x}: 12-10 clouded ladder, replaced by the rc1219 clouded queues.
- clouding-1215-steam{,-clouding-1216-main}: replaced by rc1219-A/B/C rcfold queues.
- saveload-resave-1214-steam{,-clouding-1216-main}: pins miss fix 86c588d2 (school/gotoworkstale); replaced by rc1219-school-rerun2.
Same gate (lane gates of china-hold / afrance-until / school-stepsrequire): clouded-sweep-a-1208zf and clouded-sweep-allworlds-1208x3 (12-08 sweeps, pinned builds miss later ledger fixes; replaced by the rc1219 sweep and census queues), rc1219-school-rcfold (replaced by rc1219-school-rerun2-2026-12-18-fold2, pins the superseded set).
