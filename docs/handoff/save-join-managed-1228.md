# save-join-managed-1228 handoff (2026-12-28)

Branch bugfix/save-join-managed-1228 from 2339eb6af. Managed side only; native/ untouched. Not pushed, no gate-check, no selftest-all, no game.

## Results
- build-fixes.ts compile, 1.67 (game-copy/assemblies) and 1.69 (assemblies-ea169): PASS. No source change.
- savebarrier: PASS (mutations 8/8, save overlap 39/39). No change.
- saveguard: PASS 527/527 plus SepSaveTest (exit 0). All fixes are test-side; no product protection missing:
  - aside stub answered op 19 lo=1, the join uses op 25.
  - op 28 (backstop result, lot-list 4cd0127b5 WIP, never stubbed) polluted the call order; now stubbed, plus two cases (-2 told, 3 told).
  - run.ts: save-keep-old's `files.slice(2, -1)` for SepSaveTest was lost in the join (CloudedSaveAll.cs).
- directsave, cloudedindex, clearnpc: passed before, not rerun.
- saveaudit: NOT done.
- Mutation runs: none (fold).

## Open: saveaudit, 4 surviving savewrite mutants
None of the four markers exists in bffbb7326 or 4cd0127b5 (git grep): they are new in the join, so no source assertion was dropped for them.
Add ordered rules in tools/selftest/saveaudit/run.ts (`rules`, about line 674), one per marker in native/ts3native/savewrite.cpp:
1. SwKeepCopy: `if (moved) ClSrcMoved(src, dst);` after `const bool moved = SwRename(src, dst);`.
2. SaveInfoHook: `if (GetFileAttributesW(g_swNhd) != INVALID_FILE_ATTRIBUTES) g_swAsidePending = true, g_swAsideOwn = own;` (the rule now starts at the assignment).
3. SaveInfoHook: `if (r == 0 && !(travelSave & 0xFF) && g_swNhd[0] && GetFileAttributesW(g_swNhd) == INVALID_FILE_ATTRIBUTES) {` then `if (!SwAsideNow(true)) return SW_KEEP_REFUSED;`.
4. SaveBackupHook (new rule): `if (g_swAsidePending) {`, `SwAsideNow(g_swAsideOwn)`, `return kept ? 1 : 0;`.
The native fix agent may change these lines; take the source after its merge.

## Also
- lot-list's marker "a set aside only copies" (old SwKeepNow `!aside`) is the one marker lost in the join (savewrite.cpp). The code protection is there
  (`!move` branch, covered by the saveaudit "a copy never moves the source" rule); check keep-old's markers flip it, else add one natively.
- docs/handoff/save-join-1228.md open points 4 (new free name) and 5 untouched.
