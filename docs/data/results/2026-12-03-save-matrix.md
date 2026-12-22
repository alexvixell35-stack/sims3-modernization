# Save matrix 2026-12-03

Tool: `tools/harness/save-matrix.ts` (docs/TESTING.md). Times UTC. Save ms = ts3native `save:` total per save.

## 2026-12-03T04:23 UTC NewDowntownWorld, start save null, build b00e49a2d+dirty

| time | case | result | saves | save ms | failed checks / notes |
|---|---|---|---|---|---|
| 04:43:54 | travel | PASS | Matrix-NewDowntownWorld-travel-start-1, Matrix-NewDowntownWorld-travel-away-1, Matrix-NewDowntownWorld-travel-home-1, Matrix-NewDowntownWorld-travel-away-2, Matrix-NewDowntownWorld-travel-home-2, Matrix-NewDowntownWorld-travel-away-3, Matrix-NewDowntownWorld-travel-home-3, Matrix-NewDowntownWorld-travel-away-4, Matrix-NewDowntownWorld-travel-home-4, Matrix-NewDowntownWorld-travel-away-5, Matrix-NewDowntownWorld-travel-home-5, Matrix-NewDowntownWorld-travel-away-6, Matrix-NewDowntownWorld-travel-home-6, Matrix-NewDowntownWorld-travel-away-7, Matrix-NewDowntownWorld-travel-home-7, Matrix-NewDowntownWorld-travel-away-8, Matrix-NewDowntownWorld-travel-home-8 | 9533, 17671, 10473, 7795, 12657, 9164, 13269, 14816, 16204, 9440, 12993, 9208, 11968, 9526, 12162, 9564, 11985 | skip fixes skipped (not in this build/ini): cachedreflection (PersistedClass.Init: already compiled; PersistedClassDB.GetPersistedClass: already compiled; Persist.GetPersistedTypeCode: already compiled; CachedReflection: not patched, off), footprint (footprint index disabled (Enabled=0)), compress (save compress off (Enabled=0)), flush (save flush off (Enabled=0))<br>info trip route: travel_vacation: queued car on the world lot<br>info vacation cooldown: trips 2+ clear the WentToLocation buff (stress shortcut)<br>info travel saves target:  untouched (travel saves went to the Matrix save) |

1 cases, 1 passed, 0 failed

## 2026-12-03T06:27 UTC NewDowntownWorld, start save null, build 44158dace+dirty

| time | case | result | saves | save ms | failed checks / notes |
|---|---|---|---|---|---|
| 06:28:03 | control | PASS | Matrix-NewDowntownWorld-off-1, Matrix-NewDowntownWorld-off-2 | 9215, 7309 | info unstable types: d84e7fc6 (ridgeport_0x09ffe3d7.nhd d84e7fc6:00000000:6c1100337657b720 changed) |
| 06:28:25 | identical | PASS | Matrix-NewDowntownWorld-off-3, Matrix-NewDowntownWorld-on-1 | 7816, 7359 | info routegate: N/A: no runtime switch, installed on both sides; its gates wait only while an async job runs (none with routeasync 0) |
| 06:28:57 | per-fix | **FAIL** | Matrix-NewDowntownWorld-pf-off-1, Matrix-NewDowntownWorld-pf-routeasync-1, Matrix-NewDowntownWorld-pf-discourage-1 | 8240, 7296, 8074 | routeasync alone vs off identical: differs: 00b2d882 (ridgeport_0x09ffe3d7.nhd 00b2d882:00000001:0007000000000000 only in B); ignored (unstable in control): d84e7fc6<br>discourage alone vs off identical: differs: 00b2d882 (ridgeport_0x09ffe3d7.nhd 00b2d882:00000001:0007000000000000 only in B); ignored (unstable in control): d84e7fc6 |
| 06:29:27 | overwrite | PASS | Matrix-NewDowntownWorld-ow-2, Matrix-NewDowntownWorld-ow-2, Matrix-NewDowntownWorld-ow-2 | 7274, 7552, 7464 | all checks pass |
| 06:29:46 | back-to-back | PASS | Matrix-NewDowntownWorld-b2b-1, Matrix-NewDowntownWorld-b2b-2 | 7411, 7384 | info flush waits: +0 (0 means the worker had finished before the second save) |
| 06:30:04 | unpaused | PASS | Matrix-NewDowntownWorld-run-1 | 9006 | all checks pass |
| 06:30:35 | build-mode | PASS | Matrix-NewDowntownWorld-build-1 | - | skip save in build mode: game refuses: the game cannot save right now |
| 06:30:46 | verify-counters | PASS | Matrix-NewDowntownWorld-verify-1 | 7812 | skip compress verify ran: save compress not loaded<br>skip footprint verify ran: verify off: set [FootprintIndex] Verify=1 in ts3native.ini (read at game start only) |
| 06:31:07 | reload | pending | Matrix-NewDowntownWorld-reload-off-1, Matrix-NewDowntownWorld-reload-on-1 | 7728, 8861 | info routegate: N/A: no runtime switch, installed on both sides; its gates wait only while an async job runs (none with routeasync 0) |

8 cases, 7 passed, 1 failed (per-fix), pending: reload

## 2026-12-03T07:59 UTC NewDowntownWorld, start save null, build 44158dace+dirty

| time | case | result | saves | save ms | failed checks / notes |
|---|---|---|---|---|---|
| 08:08:46 | travel | PASS | Matrix-NewDowntownWorld-travel-start-1, Matrix-NewDowntownWorld-travel-away-1, Matrix-NewDowntownWorld-travel-home-1, Matrix-NewDowntownWorld-travel-away-2, Matrix-NewDowntownWorld-travel-home-2, Matrix-NewDowntownWorld-travel-away-3, Matrix-NewDowntownWorld-travel-home-3 | 11926, 38166, 16469, 9908, 11935, 9313, 13577 | skip fixes skipped (not in this build/ini): cachedreflection (PersistedClass.Init: already compiled; PersistedClassDB.GetPersistedClass: already compiled; Persist.GetPersistedTypeCode: already compiled; CachedReflection: not patched, off), footprint (footprint index disabled (Enabled=0)), compress (save compress off (Enabled=0)), flush (save flush off (Enabled=0))<br>info trip route: travel_vacation: queued car on the world lot<br>info vacation cooldown: trips 2+ clear the WentToLocation buff (stress shortcut)<br>info travel saves target:  untouched (travel saves went to the Matrix save) |

1 cases, 1 passed, 0 failed

## 2026-12-03T17:27 UTC NewDowntownWorld, start save null, build de218d259+dirty

| time | case | result | saves | save ms | failed checks / notes |
|---|---|---|---|---|---|
| 17:34:05 | travel | PASS | Matrix-NewDowntownWorld-travel-start-1, Matrix-NewDowntownWorld-travel-away-1, Matrix-NewDowntownWorld-travel-home-1, Matrix-NewDowntownWorld-travel-away-2, Matrix-NewDowntownWorld-travel-home-2, Matrix-NewDowntownWorld-travel-away-3, Matrix-NewDowntownWorld-travel-home-3 | 9024, 16797, 10514, 7377, 11711, 9121, 11965 | skip fixes skipped (not in this build/ini): cachedreflection (PersistedClass.Init: already compiled; PersistedClassDB.GetPersistedClass: already compiled; Persist.GetPersistedTypeCode: already compiled; CachedReflection: not patched, off), footprint (footprint index disabled (Enabled=0)), compress (save compress off (Enabled=0)), flush (save flush off (Enabled=0))<br>info trip route: travel_vacation: queued car on the world lot<br>info vacation cooldown: trips 2+ clear the WentToLocation buff (stress shortcut)<br>info travel saves target:  untouched (travel saves went to the Matrix save) |

1 cases, 1 passed, 0 failed
