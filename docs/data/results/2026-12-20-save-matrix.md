# Save matrix 2026-12-20

Tool: `tools/harness/save-matrix.ts` (docs/TESTING.md). Times UTC. Save ms = ts3native `save:` total per save.

## 2026-12-20T18:18 UTC SunsetValley, start save null, build 740b18447d+dirty

| time | case | result | saves | save ms | failed checks / notes |
|---|---|---|---|---|---|
| 18:18:59 | control | PASS | Matrix-SunsetValley-off-1, Matrix-SunsetValley-off-2 | 7447, 7212 | info unstable types: none<br>info known per-save type d84e7fc6: did not differ in this world |
| 18:19:18 | identical | PASS | Matrix-SunsetValley-off-3, Matrix-SunsetValley-on-1 | 6838, 6733 | info routegate: N/A: no runtime switch, installed on both sides; its gates wait only while an async job runs (none with routeasync 0) |
| 18:19:56 | per-fix | PASS | Matrix-SunsetValley-pf-off-1, Matrix-SunsetValley-pf-routeasync-1, Matrix-SunsetValley-pf-discourage-1, Matrix-SunsetValley-pf-off-2 | 6822, 6811, 6815, 6871 | info routegate: N/A: no runtime switch, installed on both sides; its gates wait only while an async job runs (none with routeasync 0) |
| 18:20:24 | overwrite | PASS | Matrix-SunsetValley-ow-1, Matrix-SunsetValley-ow-1, Matrix-SunsetValley-ow-1 | 7107, 6762, 6903 | all checks pass |
| 18:20:42 | back-to-back | PASS | Matrix-SunsetValley-b2b-1, Matrix-SunsetValley-b2b-2 | 6758, 6696 | info flush waits: +0 (0 means the worker had finished before the second save) |
| 18:20:57 | unpaused | PASS | Matrix-SunsetValley-run-1 | 7519 | all checks pass |
| 18:21:29 | build-mode | PASS | Matrix-SunsetValley-build-1 | - | skip save in build mode: game refuses: the game cannot save right now |
| 18:21:39 | verify-counters | PASS | Matrix-SunsetValley-verify-1 | 7778 | skip compress verify ran: save compress not loaded<br>skip footprint verify ran: verify off: set [FootprintIndex] Verify=1 in ts3native.ini (read at game start only) |
| 18:21:58 | reload | pending | Matrix-SunsetValley-reload-off-1, Matrix-SunsetValley-reload-on-1 | 6982, 7280 | info routegate: N/A: no runtime switch, installed on both sides; its gates wait only while an async job runs (none with routeasync 0) |

8 cases, 8 passed, 0 failed, pending: reload

## 2026-12-20T18:24 SunsetValley reload check of Matrix-SunsetValley-reload-on-1 (ON), build 740b18447d+dirty

| time | case | result | saves | save ms | failed checks / notes |
|---|---|---|---|---|---|
| 18:24:49 | reload | pending |  |  | info sims in world: 247 before save, 247 after load (NPCs come and go)<br>info ScriptError files (ON): ScriptError_LAPTOP-M15__12-21-2026__02-24-46__CF8B60C0.xml |

0 cases, 0 passed, 0 failed, pending: reload

## 2026-12-20T18:27 SunsetValley reload check of Matrix-SunsetValley-reload-off-1 (OFF), build 740b18447d+dirty

| time | case | result | saves | save ms | failed checks / notes |
|---|---|---|---|---|---|
| 18:27:39 | reload | PASS |  |  | info sims in world: 247 before save, 247 after load (NPCs come and go)<br>info ScriptError files (OFF): ScriptError_LAPTOP-M15__12-21-2026__02-27-36__3D8D3A11.xml<br>info ScriptError files per save: ON 1, OFF 1<br>info known EA errors: known EA error nraas-errortrap-correction-log x2 (ignored): ON 1, OFF 1 |

1 cases, 1 passed, 0 failed
