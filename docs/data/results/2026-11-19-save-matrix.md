# Save matrix 2026-11-19

Tool: `tools/harness/save-matrix.ts` (docs/TESTING.md). Times UTC. Save ms = ts3native `save:` total per save.

## 2026-11-19T06:37 UTC NewDowntownWorld, start save null, build e7a8faba5+dirty

| time | case | result | saves | save ms | failed checks / notes |
|---|---|---|---|---|---|
| 06:39:09 | travel | PASS | Matrix-NewDowntownWorld-travel-start-1 | 9714 | info trip route: travel_vacation: queued car on the world lot<br>info stay: staying in Egypt (--stay) |

1 cases, 1 passed, 0 failed

## 2026-11-19T10:22 UTC NewDowntownWorld, start save null, build e7a8faba5+dirty

| time | case | result | saves | save ms | failed checks / notes |
|---|---|---|---|---|---|
| 10:23:55 | travel | PASS | Matrix-NewDowntownWorld-travel-start-2 | 10897 | info trip route: travel_vacation: queued car on the world lot<br>info stay: staying in Egypt (--stay) |

1 cases, 1 passed, 0 failed

## 2026-11-19T11:22 UTC NewDowntownWorld, start save null, build e7a8faba5+dirty

| time | case | result | saves | save ms | failed checks / notes |
|---|---|---|---|---|---|
| 11:24:07 | travel | PASS | Matrix-NewDowntownWorld-travel-start-3 | 19334 | info trip route: travel_vacation: queued car on the world lot<br>info stay: staying in Egypt (--stay) |

1 cases, 1 passed, 0 failed

## 2026-11-19T11:57 UTC NewDowntownWorld, start save null, build e7a8faba5+dirty

| time | case | result | saves | save ms | failed checks / notes |
|---|---|---|---|---|---|
| 12:20:13 | travel | PASS | Matrix-NewDowntownWorld-travel-start-4, Matrix-NewDowntownWorld-travel-away-1, Matrix-NewDowntownWorld-travel-home-1, Matrix-NewDowntownWorld-travel-away-2, Matrix-NewDowntownWorld-travel-home-2, Matrix-NewDowntownWorld-travel-away-3, Matrix-NewDowntownWorld-travel-home-3, Matrix-NewDowntownWorld-travel-away-4, Matrix-NewDowntownWorld-travel-home-4, Matrix-NewDowntownWorld-travel-away-5, Matrix-NewDowntownWorld-travel-home-5, Matrix-NewDowntownWorld-travel-away-6, Matrix-NewDowntownWorld-travel-home-6, Matrix-NewDowntownWorld-travel-away-7, Matrix-NewDowntownWorld-travel-home-7, Matrix-NewDowntownWorld-travel-away-8, Matrix-NewDowntownWorld-travel-home-8 | 10839, 20125, 12806, 9476, 13647, 10811, 14645, 10963, 13670, 11673, 16441, 13158, 14428, 11521, 19790, 11271, 13873 | skip fixes skipped (not in this build/ini): cachedreflection (PersistedClass.Init: already compiled; PersistedClassDB.GetPersistedClass: already compiled; Persist.GetPersistedTypeCode: already compiled; CachedReflection: not patched, off), footprint (footprint index disabled (Enabled=0)), compress (save compress off (Enabled=0)), flush (save flush off (Enabled=0))<br>info trip route: travel_vacation: queued car on the world lot<br>info vacation cooldown: trips 2+ clear the WentToLocation buff (stress shortcut)<br>info travel saves target:  untouched (travel saves went to the Matrix save) |

1 cases, 1 passed, 0 failed

## 2026-11-19T12:22 UTC NewDowntownWorld, start save null, build e7a8faba5+dirty

| time | case | result | saves | save ms | failed checks / notes |
|---|---|---|---|---|---|
| 12:22:36 | control | PASS | Matrix-NewDowntownWorld-off-1, Matrix-NewDowntownWorld-off-2 | 10552, 8098 | info unstable types: d84e7fc6 (ridgeport_0x09ffe3d7.nhd d84e7fc6:00000000:6c1100337657b720 changed) |
| 12:23:02 | identical | PASS | Matrix-NewDowntownWorld-off-3, Matrix-NewDowntownWorld-on-1 | 8228, 10898 | info routegate: N/A: no runtime switch, installed on both sides; its gates wait only while an async job runs (none with routeasync 0) |
| 12:23:38 | per-fix | PASS | Matrix-NewDowntownWorld-pf-off-1, Matrix-NewDowntownWorld-pf-routeasync-1, Matrix-NewDowntownWorld-pf-discourage-1 | 9671, 9220, 8232 | info routegate: N/A: no runtime switch, installed on both sides; its gates wait only while an async job runs (none with routeasync 0) |
| 12:24:10 | overwrite | PASS | Matrix-NewDowntownWorld-ow-1, Matrix-NewDowntownWorld-ow-1, Matrix-NewDowntownWorld-ow-1 | 8089, 8492, 8347 | all checks pass |
| 12:24:32 | back-to-back | PASS | Matrix-NewDowntownWorld-b2b-1, Matrix-NewDowntownWorld-b2b-2 | 8166, 8959 | info flush waits: +0 (0 means the worker had finished before the second save) |
| 12:24:50 | unpaused | PASS | Matrix-NewDowntownWorld-run-1 | 9928 | all checks pass |
| 12:25:23 | build-mode | PASS | Matrix-NewDowntownWorld-build-1 | - | skip save in build mode: game refuses: the game cannot save right now |
| 12:25:35 | verify-counters | PASS | Matrix-NewDowntownWorld-verify-1 | 9606 | skip compress verify ran: save compress not loaded<br>skip footprint verify ran: verify off: set [FootprintIndex] Verify=1 in ts3native.ini (read at game start only) |
| 12:25:59 | reload | pending | Matrix-NewDowntownWorld-reload-off-1, Matrix-NewDowntownWorld-reload-on-1 | 9510, 11044 | info routegate: N/A: no runtime switch, installed on both sides; its gates wait only while an async job runs (none with routeasync 0) |

8 cases, 8 passed, 0 failed, pending: reload

## 2026-11-19T14:03 UTC NewDowntownWorld, start save null, build e7a8faba5+dirty

| time | case | result | saves | save ms | failed checks / notes |
|---|---|---|---|---|---|
| 14:11:00 | travel | PASS | Matrix-NewDowntownWorld-travel-start-5, Matrix-NewDowntownWorld-travel-away-9, Matrix-NewDowntownWorld-travel-home-9, Matrix-NewDowntownWorld-travel-away-10, Matrix-NewDowntownWorld-travel-home-10, Matrix-NewDowntownWorld-travel-away-11, Matrix-NewDowntownWorld-travel-home-11 | 11857, 18736, 11846, 12227, 13054, 10722, 12909 | skip fixes skipped (not in this build/ini): cachedreflection (PersistedClass.Init: already compiled; PersistedClassDB.GetPersistedClass: already compiled; Persist.GetPersistedTypeCode: already compiled; CachedReflection: not patched, off), footprint (footprint index disabled (Enabled=0)), compress (save compress off (Enabled=0)), flush (save flush off (Enabled=0))<br>info trip route: travel_vacation: queued car on the world lot<br>info vacation cooldown: trips 2+ clear the WentToLocation buff (stress shortcut)<br>info travel saves target:  untouched (travel saves went to the Matrix save) |

1 cases, 1 passed, 0 failed

## 2026-11-19T15:10 UTC NewDowntownWorld, start save null, build e7a8faba5+dirty

| time | case | result | saves | save ms | failed checks / notes |
|---|---|---|---|---|---|
| 15:18:37 | travel | PASS | Matrix-NewDowntownWorld-travel-start-6, Matrix-NewDowntownWorld-travel-away-12, Matrix-NewDowntownWorld-travel-home-12, Matrix-NewDowntownWorld-travel-away-13, Matrix-NewDowntownWorld-travel-home-13, Matrix-NewDowntownWorld-travel-away-14, Matrix-NewDowntownWorld-travel-home-14 | 9945, 18372, 12534, 8930, 13585, 15831, 13496 | skip fixes skipped (not in this build/ini): cachedreflection (PersistedClass.Init: already compiled; PersistedClassDB.GetPersistedClass: already compiled; Persist.GetPersistedTypeCode: already compiled; CachedReflection: not patched, off), footprint (footprint index disabled (Enabled=0)), compress (save compress off (Enabled=0)), flush (save flush off (Enabled=0))<br>info trip route: travel_vacation: queued car on the world lot<br>info vacation cooldown: trips 2+ clear the WentToLocation buff (stress shortcut)<br>info travel saves target:  untouched (travel saves went to the Matrix save) |

1 cases, 1 passed, 0 failed

## 2026-11-19T15:20 UTC NewDowntownWorld, start save null, build e7a8faba5+dirty

| time | case | result | saves | save ms | failed checks / notes |
|---|---|---|---|---|---|
| 15:20:52 | control | PASS | Matrix-NewDowntownWorld-off-4, Matrix-NewDowntownWorld-off-5 | 9549, 7629 | info unstable types: d84e7fc6 (ridgeport_0x09ffe3d7.nhd d84e7fc6:00000000:6c1100337657b720 changed) |
| 15:21:16 | identical | PASS | Matrix-NewDowntownWorld-off-6, Matrix-NewDowntownWorld-on-2 | 7731, 10296 | info routegate: N/A: no runtime switch, installed on both sides; its gates wait only while an async job runs (none with routeasync 0) |
| 15:21:51 | per-fix | PASS | Matrix-NewDowntownWorld-pf-off-2, Matrix-NewDowntownWorld-pf-routeasync-2, Matrix-NewDowntownWorld-pf-discourage-2 | 9763, 7757, 8418 | info routegate: N/A: no runtime switch, installed on both sides; its gates wait only while an async job runs (none with routeasync 0) |
| 15:22:21 | overwrite | PASS | Matrix-NewDowntownWorld-ow-2, Matrix-NewDowntownWorld-ow-2, Matrix-NewDowntownWorld-ow-2 | 7667, 7692, 7601 | all checks pass |
| 15:22:41 | back-to-back | PASS | Matrix-NewDowntownWorld-b2b-3, Matrix-NewDowntownWorld-b2b-4 | 7698, 7660 | info flush waits: +0 (0 means the worker had finished before the second save) |
| 15:22:58 | unpaused | PASS | Matrix-NewDowntownWorld-run-2 | 9388 | all checks pass |
| 15:23:31 | build-mode | PASS | Matrix-NewDowntownWorld-build-1 | - | skip save in build mode: game refuses: the game cannot save right now |
| 15:23:41 | verify-counters | PASS | Matrix-NewDowntownWorld-verify-2 | 8013 | skip compress verify ran: save compress not loaded<br>skip footprint verify ran: verify off: set [FootprintIndex] Verify=1 in ts3native.ini (read at game start only) |
| 15:24:03 | reload | pending | Matrix-NewDowntownWorld-reload-off-2, Matrix-NewDowntownWorld-reload-on-2 | 8186, 9498 | info routegate: N/A: no runtime switch, installed on both sides; its gates wait only while an async job runs (none with routeasync 0) |

8 cases, 8 passed, 0 failed, pending: reload
