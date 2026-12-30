# Save matrix 2026-12-24

Tool: `tools/harness/save-matrix.ts` (docs/TESTING.md). Times UTC. Save ms = ts3native `save:` total per save.

## 2026-12-24T11:20 UTC NewDowntownWorld, start save null, build 8f12100049+dirty

| time | case | result | saves | save ms | failed checks / notes |
|---|---|---|---|---|---|
| 11:21:15 | control | PASS | Matrix-NewDowntownWorld-off-1, Matrix-NewDowntownWorld-off-2 | 10442, 11251 | info unstable types: d84e7fc6 (ridgeport_0x09ffe3d7.nhd d84e7fc6:00000000:6c1100337657b720 changed) |
| 11:21:38 | identical | **FAIL** | Matrix-NewDowntownWorld-off-3, Matrix-NewDowntownWorld-on-1 | 8098, 7301 | off vs on identical: differs: 06b981ed (ridgeport_0x09ffe3d7.nhd 06b981ed:00000000:0000000000000001 changed); ignored (unstable in control): d84e7fc6 |
| 11:22:21 | per-fix | PASS | Matrix-NewDowntownWorld-pf-off-1, Matrix-NewDowntownWorld-pf-routeasync-1, Matrix-NewDowntownWorld-pf-discourage-1, Matrix-NewDowntownWorld-pf-off-2 | 7611, 7311, 7354, 7784 | info routegate: N/A: no runtime switch, installed on both sides; its gates wait only while an async job runs (none with routeasync 0) |
| 11:22:52 | overwrite | PASS | Matrix-NewDowntownWorld-ow-1, Matrix-NewDowntownWorld-ow-1, Matrix-NewDowntownWorld-ow-1 | 7342, 7292, 7708 | all checks pass |
| 11:23:16 | back-to-back | PASS | Matrix-NewDowntownWorld-b2b-1, Matrix-NewDowntownWorld-b2b-2 | 7911, 9794 | info flush waits: +0 (0 means the worker had finished before the second save) |
| 11:23:33 | unpaused | PASS | Matrix-NewDowntownWorld-run-1 | 8706 | all checks pass |
| 11:24:05 | build-mode | PASS | Matrix-NewDowntownWorld-build-1 | - | skip save in build mode: game refuses: the game cannot save right now |
| 11:24:16 | verify-counters | PASS | Matrix-NewDowntownWorld-verify-1 | 8289 | skip compress verify ran: save compress not loaded<br>skip footprint verify ran: verify off: set [FootprintIndex] Verify=1 in ts3native.ini (read at game start only) |
| 11:24:39 | reload | pending | Matrix-NewDowntownWorld-reload-off-1, Matrix-NewDowntownWorld-reload-on-1 | 7985, 9488 | info routegate: N/A: no runtime switch, installed on both sides; its gates wait only while an async job runs (none with routeasync 0) |

8 cases, 7 passed, 1 failed (identical), pending: reload

## 2026-12-24T11:27 NewDowntownWorld reload check of Matrix-NewDowntownWorld-reload-on-1 (ON), build 8f12100049+dirty

| time | case | result | saves | save ms | failed checks / notes |
|---|---|---|---|---|---|
| 11:27:43 | reload | pending |  |  | info sims in world: 270 before save, 270 after load (NPCs come and go)<br>info Sims reset at load: household 0, others 0 (known limit, not a FAIL)<br>info lost other Sims: 0 of 92 not in the world after load (NPCs come and go)<br>info ScriptError files (ON): none since the save at 11:24:39 |

0 cases, 0 passed, 0 failed, pending: reload

## 2026-12-24T11:30 NewDowntownWorld reload check of Matrix-NewDowntownWorld-reload-off-1 (OFF), build 8f12100049+dirty

| time | case | result | saves | save ms | failed checks / notes |
|---|---|---|---|---|---|
| 11:30:54 | reload | PASS |  |  | info sims in world: 270 before save, 270 after load (NPCs come and go)<br>info Sims reset at load: household 0, others 0 (known limit, not a FAIL)<br>info lost other Sims: 0 of 92 not in the world after load (NPCs come and go)<br>info ScriptError files (OFF): none since the save at 11:24:39<br>info ScriptError files per save: ON 0, OFF 0 |

1 cases, 1 passed, 0 failed
## 2026-12-24T12:03 UTC NewDowntownWorld, start save null, build 0a89234ae6+dirty

| time | case | result | saves | save ms | failed checks / notes |
|---|---|---|---|---|---|
| 12:04:10 | control | PASS | Matrix-NewDowntownWorld-off-1, Matrix-NewDowntownWorld-off-2 | 10535, 8306 | info unstable types: d84e7fc6 (ridgeport_0x09ffe3d7.nhd d84e7fc6:00000000:6c1100337657b720 changed) |
| 12:04:44 | identical | **FAIL** | Matrix-NewDowntownWorld-off-3, Matrix-NewDowntownWorld-on-1, Matrix-NewDowntownWorld-off-4 | 7412, 8104, 7771 | off vs on identical: differs: 06b981ed (ridgeport_0x09ffe3d7.nhd 06b981ed:00000000:0000000000000001 changed); ignored (unstable in control): d84e7fc6 |

2 cases, 1 passed, 1 failed (identical)

## 2026-12-24T12:06 UTC NewDowntownWorld, start save null, build 0a89234ae6+dirty

| time | case | result | saves | save ms | failed checks / notes |
|---|---|---|---|---|---|
| 12:07:21 | control | PASS | Matrix-NewDowntownWorld-off-5, Matrix-NewDowntownWorld-off-6 | 9206, 12583 | info unstable types: d84e7fc6 (ridgeport_0x09ffe3d7.nhd d84e7fc6:00000000:6c1100337657b720 changed) |
| 12:07:59 | identical | **FAIL** | Matrix-NewDowntownWorld-off-7, Matrix-NewDowntownWorld-on-2, Matrix-NewDowntownWorld-off-8 | 9787, 7975, 8816 | off vs on identical: differs: 06b981ed (ridgeport_0x09ffe3d7.nhd 06b981ed:00000000:0000000000000001 changed); ignored (unstable in control): d84e7fc6 |

2 cases, 1 passed, 1 failed (identical)

## 2026-12-24T12:10 UTC NewDowntownWorld, start save null, build 0a89234ae6+dirty

| time | case | result | saves | save ms | failed checks / notes |
|---|---|---|---|---|---|
| 12:11:01 | control | PASS | Matrix-NewDowntownWorld-off-9, Matrix-NewDowntownWorld-off-10 | 11343, 9520 | info unstable types: d84e7fc6 (ridgeport_0x09ffe3d7.nhd d84e7fc6:00000000:6c1100337657b720 changed) |
| 12:11:46 | identical | **FAIL** | Matrix-NewDowntownWorld-off-11, Matrix-NewDowntownWorld-on-3, Matrix-NewDowntownWorld-off-12 | 14656, 10887, 7744 | off vs on identical: differs: 06b981ed (ridgeport_0x09ffe3d7.nhd 06b981ed:00000000:0000000000000001 changed); ignored (unstable in control): d84e7fc6 |

2 cases, 1 passed, 1 failed (identical)
