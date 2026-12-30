# eip0-stub-1218 handoff (the doc the RE agent could not write)

Branch `feature/eip0-stub-1218` (from fold `4ab7930a8c` + the two docs/67 commits, renumbered §49 -> §51 because the fold already has §49 France and §50 China). Detail: docs/67 §51, §51.1 (RE), §51.2 (fix), §51.3 (detector); ledger docs/51 I-1040-4..3.

- Cause: Mono stores an unresolved icall as 0 and jumps there on the first call. `[AutShadow] Enabled=0` never ran `AsRegisterIcs`, so the 39 `AutShadowNative` icalls were unregistered. Parameterless callers: `Aborted`, `ResetAbort`, `Version`, `Note`, `Begin`, `ListTypeCount` (candidates, `AutOffload.cs:454/794` first).
- Fix: `native/ts3native/icguard.inl` (included after `clouded.cpp`). Build `native.eip0-stub-1218` (asi sha256 `89d0fcb264b7...`, version string `0.36.369-rc1219m` unchanged, staged `game-copy/eip0stub-1218/`).
- Queue: `tools/harness/queues/eip0-stub-1218.json`, job `sv-mbx-guid-aoff-stub` (dry-run green), NOT RUN, needs a free game slot.
- Open: the exact managed call site is not named; ts3fixes under the rc1219 fold needs no change. Master has no clouded-stubs.inl yet: this lane stacks on the fold (`fold/rc1219-1217`).
- fix reaches: needs fold (merge into the rc1219 integration line; queued rc1219 queues keep the old asi pin until repinned: `rc1219-C-mbxguid-rcfold`).
