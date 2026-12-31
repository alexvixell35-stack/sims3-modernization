# Save matrix 2026-12-30

Tool: `tools/harness/save-matrix.ts` (docs/TESTING.md). Times UTC. Save ms = ts3native `save:` total per save.

## 2026-12-30T00:30 UTC NewDowntownWorld, start save null, build 5a2ffd6cfe+dirty

| time | case | result | saves | save ms | failed checks / notes |
|---|---|---|---|---|---|
| 00:31:01 | control | PASS | Matrix-NewDowntownWorld-off-1, Matrix-NewDowntownWorld-off-2 | 13340, 13455 | info unstable types: none<br>info known per-save type d84e7fc6: did not differ in this world |
| 00:31:43 | identical | PASS | Matrix-NewDowntownWorld-off-3, Matrix-NewDowntownWorld-on-1 | 10950, 13692 | info routegate: N/A: no runtime switch, installed on both sides; its gates wait only while an async job runs (none with routeasync 0) |
| 00:33:02 | per-fix | PASS | Matrix-NewDowntownWorld-pf-off-1, Matrix-NewDowntownWorld-pf-routeasync-1, Matrix-NewDowntownWorld-pf-discourage-1, Matrix-NewDowntownWorld-pf-off-2 | 10685, 11747, 12599, 12562 | info routegate: N/A: no runtime switch, installed on both sides; its gates wait only while an async job runs (none with routeasync 0) |
| 00:34:01 | overwrite | PASS | Matrix-NewDowntownWorld-ow-2, Matrix-NewDowntownWorld-ow-2, Matrix-NewDowntownWorld-ow-2 | 10779, 12520, 13383 | all checks pass |
| 00:34:41 | back-to-back | PASS | Matrix-NewDowntownWorld-b2b-1, Matrix-NewDowntownWorld-b2b-2 | 14535, 11860 | info flush waits: +0 (0 means the worker had finished before the second save) |
| 00:35:05 | unpaused | PASS | Matrix-NewDowntownWorld-run-1 | 12156 | all checks pass |
| 00:35:39 | build-mode | PASS | Matrix-NewDowntownWorld-build-1 | - | skip save in build mode: game refuses: the game cannot save right now |
| 00:36:00 | verify-counters | PASS | Matrix-NewDowntownWorld-verify-1 | 14205 | skip compress verify ran: save compress not loaded<br>skip footprint verify ran: verify off: set [FootprintIndex] Verify=1 in ts3native.ini (read at game start only) |
| 00:36:40 | reload | pending | Matrix-NewDowntownWorld-reload-off-1, Matrix-NewDowntownWorld-reload-on-1 | 13027, 11969 | info routegate: N/A: no runtime switch, installed on both sides; its gates wait only while an async job runs (none with routeasync 0) |

8 cases, 8 passed, 0 failed, pending: reload

## 2026-12-30T00:40 NewDowntownWorld reload check of Matrix-NewDowntownWorld-reload-on-1 (ON), build 5f07032f8d+dirty

| time | case | result | saves | save ms | failed checks / notes |
|---|---|---|---|---|---|
| 00:40:20 | reload | pending |  |  | info sims in world: 274 before save, 274 after load (NPCs come and go)<br>info Sims reset at load: household 0, others 0 (known limit, not a FAIL)<br>info lost other Sims: 0 of 96 not in the world after load (NPCs come and go)<br>info ScriptError files (ON): none since the save at 00:36:40 |

0 cases, 0 passed, 0 failed, pending: reload

## 2026-12-30T00:44 NewDowntownWorld reload check of Matrix-NewDowntownWorld-reload-off-1 (OFF), build 5f07032f8d+dirty

| time | case | result | saves | save ms | failed checks / notes |
|---|---|---|---|---|---|
| 00:44:39 | reload | PASS |  |  | info sims in world: 274 before save, 274 after load (NPCs come and go)<br>info Sims reset at load: household 0, others 0 (known limit, not a FAIL)<br>info lost other Sims: 0 of 96 not in the world after load (NPCs come and go)<br>info ScriptError files (OFF): none since the save at 00:36:40<br>info ScriptError files per save: ON 0, OFF 0 |

1 cases, 1 passed, 0 failed

## 2026-12-30T00:56 UTC NewDowntownWorld, start save null, build 40455fcd4e+dirty

| time | case | result | saves | save ms | failed checks / notes |
|---|---|---|---|---|---|
| 00:56:20 | recloud-first | **FAIL** |  |  | case ran: FAIL: hollow repro: recloud-first: recloud: REFUSED frozen lot cancelled (household) (accept ^recloud: recloud out lot=0x[0-9A-F]{16} objects=[1-9][0-9]* ) |

1 cases, 0 passed, 1 failed (recloud-first)
# Save matrix 2026-12-30

Tool: `tools/harness/save-matrix.ts` (docs/TESTING.md). Times UTC. Save ms = ts3native `save:` total per save.

## 2026-12-30T06:07 UTC NewDowntownWorld, start save null, build 9fdf3ce8ed+dirty

| time | case | result | saves | save ms | failed checks / notes |
|---|---|---|---|---|---|
| 06:07:52 | refuse-first | **FAIL** |  |  | case ran: FAIL: hollow repro: refuse-first: seed: no reply to 'reflect_call' (game paused, loading or blocked?) |

1 cases, 0 passed, 1 failed (refuse-first)

## 2026-12-30T06:42 UTC NewDowntownWorld, start save null, build 30a8483a25+dirty

| time | case | result | saves | save ms | failed checks / notes |
|---|---|---|---|---|---|
| 06:42:07 | refuse-first | **FAIL** |  |  | case ran: FAIL: hollow repro: refuse-first: seed: cloudedborn: spawngate check seed FAIL no community lot with a spawner that RecloudDecide accepts (found: class query 220, interface query +0, lot queries +0) |

1 cases, 0 passed, 1 failed (refuse-first)

## 2026-12-30T06:47 UTC NewDowntownWorld, start save null, build 30a8483a25+dirty

| time | case | result | saves | save ms | failed checks / notes |
|---|---|---|---|---|---|
| 06:50:06 | reload | pending | Matrix-NewDowntownWorld-reload-off-1, Matrix-NewDowntownWorld-reload-on-1 | 11356, 15212 | info routegate: N/A: no runtime switch, installed on both sides; its gates wait only while an async job runs (none with routeasync 0) |

0 cases, 0 passed, 0 failed, pending: reload

## 2026-12-30T06:53 NewDowntownWorld reload check of Matrix-NewDowntownWorld-reload-on-1 (ON), build 30a8483a25+dirty

| time | case | result | saves | save ms | failed checks / notes |
|---|---|---|---|---|---|
| 06:53:32 | reload | pending |  |  | info sims in world: 277 before save, 277 after load (NPCs come and go)<br>info Sims reset at load: household 0, others 0 (known limit, not a FAIL)<br>info lost other Sims: 0 of 104 not in the world after load (NPCs come and go)<br>info ScriptError files (ON): none since the save at 06:50:05 |

0 cases, 0 passed, 0 failed, pending: reload

## 2026-12-30T06:56 NewDowntownWorld reload check of Matrix-NewDowntownWorld-reload-off-1 (OFF), build 30a8483a25+dirty

| time | case | result | saves | save ms | failed checks / notes |
|---|---|---|---|---|---|
| 06:56:48 | reload | PASS |  |  | info sims in world: 276 before save, 276 after load (NPCs come and go)<br>info Sims reset at load: household 0, others 0 (known limit, not a FAIL)<br>info lost other Sims: 0 of 104 not in the world after load (NPCs come and go)<br>info ScriptError files (OFF): none since the save at 06:50:05<br>info ScriptError files per save: ON 0, OFF 0 |

1 cases, 1 passed, 0 failed

## 2026-12-30T07:29 UTC NewDowntownWorld, start save null, build b66deab530

| time | case | result | saves | save ms | failed checks / notes |
|---|---|---|---|---|---|
| 07:29:55 | refuse-first | **FAIL** |  |  | case ran: FAIL: hollow repro: refuse-first: refused before the old clear point, lot 0x6C1100342B1C14A0: recloud: recloud refused lot=0x6C1100342B1C14A0: objects not started (ensure held) |

1 cases, 0 passed, 1 failed (refuse-first)

## 2026-12-30T08:29 UTC NewDowntownWorld, start save Repro-spawnclear-born.sims3, build 07a80a23c1

| time | case | result | saves | save ms | failed checks / notes |
|---|---|---|---|---|---|
| 08:29:39 | refuse-first | **FAIL** |  |  | case ran: FAIL: hollow repro: refuse-first: refused before the old clear point, lot 0x6C1100342B1C14A0: recloud: recloud refused lot=0x6C1100342B1C14A0: object FFD200F6D140D920 (id 18433797284853504288) runs a script task the save would end |

1 cases, 0 passed, 1 failed (refuse-first)
# Save matrix 2026-12-30

Tool: `tools/harness/save-matrix.ts` (docs/TESTING.md). Times UTC. Save ms = ts3native `save:` total per save.

## 2026-12-30T09:14 UTC SunsetValley, start save null, build 3c062e45e8+dirty

| time | case | result | saves | save ms | failed checks / notes |
|---|---|---|---|---|---|
| 09:15:24 | overwrite | PASS | Matrix-SunsetValley-ow-1, Matrix-SunsetValley-ow-1, Matrix-SunsetValley-ow-1 | 10459, 9729, 10253 | all checks pass |

1 cases, 1 passed, 0 failed


## 2026-12-30T06:28 UTC NewDowntownWorld, start save null, build fe62505bf4+dirty

| time | case | result | saves | save ms | failed checks / notes |
|---|---|---|---|---|---|
| 06:32:46 | travel | **FAIL** | Matrix-NewDowntownWorld-travel-start-1, Matrix-NewDowntownWorld-travel-away-1 | 10128, 18317 | trip back: Error: travel-home: no lot could be put out: FAIL: hollow repro: recloud-first: recloud: REFUSED frozen lot cancelled (household) (accept ^recloud: recloud out lot=0x[0-9A-F]{16} objects=[1-9][0-9]* ); recloud: recloud refused lot=0x6C11003475223B90: a Sim refers to the lot (accept ^recloud: recloud out lot=0x[0-9A-F]{16} objects=[1-9][0-9]* ); recloud: recloud refused lot=0xF59000345CBEA790: a Sim is on the lot (accept ^recloud: recloud out lot=0x[0-9A-F]{16} objects=[1-9][0-9]* ); recloud: recloud refused lot=0x6C110033E84B4190: near a household Sim (before the freeze acts) (accept ^recloud: recloud out lot=0x[0-9A-F]{16} objects=[1-9][0-9]* ); recloud: recloud refused lot=0x28590035BEC1DF80: a Sim is on the lot (accept ^recloud: recloud out lot=0x[0-9A-F]{16} objects=[1-9][0-9]* ) |

1 cases, 0 passed, 1 failed (travel)

## 2026-12-30T07:06 UTC NewDowntownWorld, start save null, build 0e6e926ae5+dirty

| time | case | result | saves | save ms | failed checks / notes |
|---|---|---|---|---|---|
| 07:18:36 | travel | **FAIL** | Matrix-NewDowntownWorld-travel-start-1, Matrix-NewDowntownWorld-travel-away-1, Matrix-NewDowntownWorld-travel-home-1 | 11461, 21006, 12972 | Matrix-NewDowntownWorld-travel-home-1 lots in at save: save #5: lot 0xF5900032D8AD2250 was put out for this save but not loaded back by it (no `recloud save page-in` line) |

1 cases, 0 passed, 1 failed (travel)

## 2026-12-30T08:40 UTC NewDowntownWorld, start save null, build 256d5de9c5+dirty

| time | case | result | saves | save ms | failed checks / notes |
|---|---|---|---|---|---|
| 08:51:42 | travel | **FAIL** | Matrix-NewDowntownWorld-travel-start-1, Matrix-NewDowntownWorld-travel-away-1 | 12069, 25825 | Matrix-NewDowntownWorld-travel-start-1 lots in at save: save #1: lot 0xF5900033F11ED680 was put out for this save but not loaded back by it (no `born pagein-native rc=0 objects=160`)<br>trip back: Error: travel-home: no lot could be put out: FAIL: hollow repro: recloud-first: 0xF59000345CBEAE40: recloud: REFUSED frozen lot cancelled (household) (accept ^recloud: recloud out lot=0x[0-9A-F]{16} objects=[1-9][0-9]* ); 0xF5900033F11ED680: recloud: REFUSED frozen lot cancelled (household) (accept ^recloud: recloud out lot=0x[0-9A-F]{16} objects=[1-9][0-9]* ); 0x6C11003475223B90: recloud: REFUSED frozen lot cancelled (household) (accept ^recloud: recloud out lot=0x[0-9A-F]{16} objects=[1-9][0-9]* ); 0xF59000345CBEA790: recloud: recloud refused lot=0xF59000345CBEA790: a Sim is on the lot (accept ^recloud: recloud out lot=0x[0-9A-F]{16} objects=[1-9][0-9]* ); 0x6C110033E84B4190: recloud: recloud |

1 cases, 0 passed, 1 failed (travel)

## 2026-12-30T10:20 UTC NewDowntownWorld, start save null, build de7e9cd247+dirty

| time | case | result | saves | save ms | failed checks / notes |
|---|---|---|---|---|---|
| 10:27:28 | travel | pending | Matrix-NewDowntownWorld-travel-start-1, Matrix-NewDowntownWorld-travel-away-1, Matrix-NewDowntownWorld-travel-home-1 | 14840, 24325, 14918 | info trip route: travel_vacation: queued car on the world lot<br>info travel saves target:  untouched (travel saves went to the Matrix save) |
| 10:27:28 | page-in-retries | PASS |  |  | all checks pass |

1 cases, 1 passed, 0 failed, pending: travel

## 2026-12-30T10:31 NewDowntownWorld reload check of Matrix-NewDowntownWorld-travel-home-1 (ON), build de7e9cd247+dirty

| time | case | result | saves | save ms | failed checks / notes |
|---|---|---|---|---|---|
| 10:31:01 | reload | **FAIL** |  |  | clouded lot objects: not compared: lot 0xF5900033F11ED760 has 0 objects before, 0 after |

1 cases, 0 passed, 1 failed (reload)

## 2026-12-30T10:34 France reload check of Matrix-NewDowntownWorld-travel-away-1 (OFF), build de7e9cd247+dirty

| time | case | result | saves | save ms | failed checks / notes |
|---|---|---|---|---|---|
| 10:34:28 | reload | PASS |  |  | info sims in world: 72 before save, 72 after load (NPCs come and go)<br>info Sims reset at load: household 0, others 0 (known limit, not a FAIL)<br>info lost other Sims: 0 of 48 not in the world after load (NPCs come and go)<br>info ScriptError files (OFF): none since the save at 10:27:27<br>info ScriptError files per save: ON 0, OFF 0 |

1 cases, 1 passed, 0 failed

## 2026-12-30T14:24 UTC NewDowntownWorld, start save null, build e20af582cb+dirty

| time | case | result | saves | save ms | failed checks / notes |
|---|---|---|---|---|---|
| 14:30:28 | travel | **FAIL** |  |  | case ran: Error: travel-start: no lot could be put out: FAIL: hollow repro: recloud-first: refusals: a Sim refers to the lot x10, a Sim is on the lot x1, near a household Sim (before the freeze acts) x5; lots: 0xF59000345CBEAE40: recloud: would lot=0xF59000345CBEAE40 refuse already out; 0xF5900035A77CC6D0: recloud: recloud refused lot=0xF5900035A77CC6D0: a Sim is on the lot (accept ^recloud: recloud out lot=0x[0-9A-F]{16} objects=[1-9][0-9]* ); 0xF59000337EE2C7B0: recloud: recloud refused lot=0xF59000337EE2C7B0: near a household Sim (before the freeze acts) (accept ^recloud: recloud out lot=0x[0-9A-F]{16} objects=[1-9][0-9]* ); 0xF590003344965790: recloud: recloud refused lot=0xF590003344965790: a Sim refers to the lot (accept ^recloud: recloud out lot=0x[0-9A-F]{16} objects=[1-9][0-9]* ); 0xF59000346014B4C0: recloud: recloud refused lot=0xF59000346014B4C0: a Sim refers to the lot (accep |

1 cases, 0 passed, 1 failed (travel)
