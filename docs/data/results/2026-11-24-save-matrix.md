# Save matrix 2026-11-24

Tool: `tools/harness/save-matrix.ts` (docs/TESTING.md). Times UTC. Save ms = ts3native `save:` total per save.

## 2026-11-24T14:38 UTC NewDowntownWorld, start save null, build 72c23a034+dirty

| time | case | result | saves | save ms | failed checks / notes |
|---|---|---|---|---|---|
| 15:00:05 | travel | PASS | Matrix-NewDowntownWorld-travel-start-1, Matrix-NewDowntownWorld-travel-away-1, Matrix-NewDowntownWorld-travel-home-1, Matrix-NewDowntownWorld-travel-away-2, Matrix-NewDowntownWorld-travel-home-2, Matrix-NewDowntownWorld-travel-away-3, Matrix-NewDowntownWorld-travel-home-3, Matrix-NewDowntownWorld-travel-away-4, Matrix-NewDowntownWorld-travel-home-4, Matrix-NewDowntownWorld-travel-away-5, Matrix-NewDowntownWorld-travel-home-5, Matrix-NewDowntownWorld-travel-away-6, Matrix-NewDowntownWorld-travel-home-6, Matrix-NewDowntownWorld-travel-away-7, Matrix-NewDowntownWorld-travel-home-7, Matrix-NewDowntownWorld-travel-away-8, Matrix-NewDowntownWorld-travel-home-8 | 9323, 16853, 10783, 7759, 11887, 9262, 19529, 10340, 14527, 11505, 12839, 10097, 18585, 9879, 14229, 11824, 31717 | skip fixes skipped (not in this build/ini): cachedreflection (PersistedClass.Init: already compiled; PersistedClassDB.GetPersistedClass: already compiled; Persist.GetPersistedTypeCode: already compiled; CachedReflection: not patched, off), footprint (footprint index disabled (Enabled=0)), compress (save compress off (Enabled=0)), flush (save flush off (Enabled=0))<br>info trip route: travel_vacation: queued car on the world lot<br>info vacation cooldown: trips 2+ clear the WentToLocation buff (stress shortcut)<br>info travel saves target:  untouched (travel saves went to the Matrix save) |

1 cases, 1 passed, 0 failed

## 2026-11-24T15:02 UTC NewDowntownWorld, start save null, build 72c23a034+dirty

| time | case | result | saves | save ms | failed checks / notes |
|---|---|---|---|---|---|
| 15:02:34 | control | PASS | Matrix-NewDowntownWorld-off-1, Matrix-NewDowntownWorld-off-2 | 10211, 7806 | info unstable types: d84e7fc6 (ridgeport_0x09ffe3d7.nhd d84e7fc6:00000000:6c1100337657b720 changed) |
| 15:02:55 | identical | PASS | Matrix-NewDowntownWorld-off-3, Matrix-NewDowntownWorld-on-1 | 7438, 7330 | info routegate: N/A: no runtime switch, installed on both sides; its gates wait only while an async job runs (none with routeasync 0) |
| 15:03:28 | per-fix | PASS | Matrix-NewDowntownWorld-pf-off-1, Matrix-NewDowntownWorld-pf-routeasync-1, Matrix-NewDowntownWorld-pf-discourage-1 | 7496, 7326, 8044 | info routegate: N/A: no runtime switch, installed on both sides; its gates wait only while an async job runs (none with routeasync 0) |
| 15:04:00 | overwrite | PASS | Matrix-NewDowntownWorld-ow-1, Matrix-NewDowntownWorld-ow-1, Matrix-NewDowntownWorld-ow-1 | 7151, 9434, 8200 | all checks pass |
| 15:04:19 | back-to-back | PASS | Matrix-NewDowntownWorld-b2b-1, Matrix-NewDowntownWorld-b2b-2 | 7190, 7279 | info flush waits: +0 (0 means the worker had finished before the second save) |
| 15:04:37 | unpaused | PASS | Matrix-NewDowntownWorld-run-1 | 9092 | all checks pass |
| 15:05:08 | build-mode | PASS | Matrix-NewDowntownWorld-build-1 | - | skip save in build mode: game refuses: the game cannot save right now |
| 15:05:19 | verify-counters | PASS | Matrix-NewDowntownWorld-verify-1 | 7642 | skip compress verify ran: save compress not loaded<br>skip footprint verify ran: verify off: set [FootprintIndex] Verify=1 in ts3native.ini (read at game start only) |
| 15:05:43 | reload | pending | Matrix-NewDowntownWorld-reload-off-1, Matrix-NewDowntownWorld-reload-on-1 | 8221, 11714 | info routegate: N/A: no runtime switch, installed on both sides; its gates wait only while an async job runs (none with routeasync 0) |

8 cases, 8 passed, 0 failed, pending: reload

## 2026-11-24T16:31 UTC NewDowntownWorld, start save null, build 72c23a034+dirty

| time | case | result | saves | save ms | failed checks / notes |
|---|---|---|---|---|---|
| 16:38:59 | travel | PASS | Matrix-NewDowntownWorld-travel-start-2, Matrix-NewDowntownWorld-travel-away-9, Matrix-NewDowntownWorld-travel-home-9, Matrix-NewDowntownWorld-travel-away-10, Matrix-NewDowntownWorld-travel-home-10, Matrix-NewDowntownWorld-travel-away-11, Matrix-NewDowntownWorld-travel-home-11 | 11925, 17086, 10927, 7851, 12157, 9537, 13070 | skip fixes skipped (not in this build/ini): cachedreflection (PersistedClass.Init: already compiled; PersistedClassDB.GetPersistedClass: already compiled; Persist.GetPersistedTypeCode: already compiled; CachedReflection: not patched, off), footprint (footprint index disabled (Enabled=0)), compress (save compress off (Enabled=0)), flush (save flush off (Enabled=0))<br>info trip route: travel_vacation: queued car on the world lot<br>info vacation cooldown: trips 2+ clear the WentToLocation buff (stress shortcut)<br>info travel saves target:  untouched (travel saves went to the Matrix save) |

1 cases, 1 passed, 0 failed
