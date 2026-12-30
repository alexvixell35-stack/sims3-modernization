# release-matrix-1231 (branch test/release-matrix-1231, from f79e9cf892). NOT RUN, not pushed, NOT READY

## Done
- 25c9392317: queue release-1-matrix-ea.json and harness taken from bugfix/trip-pagein-1230 (593b3e6c35): save-matrix.ts (hand-merged, 5 conflicts), queue.ts (clean merge), ea-ini.ts, page-files.ts. Self-checks of those four passed, repro-wiring-selftest 34 cases ok.
- Queue: both jobs require SaveLoad=1, the carry line, `cloudedsaveload: hold lots N`, ids-walk and `recloud in ... state=`; forbid SaveLoad=0. Marked DO NOT RUN.

## Ini differences
Pinned `ts3native.ini.release-queues-1230-ea169` against eaRcIni() of this base: only `[Clouded] StaleRestore` and `OlderPage` (pinned none, shipped 1). Dry-run therefore refuses both jobs until the repin to an ini with them (newest seen in game-copy: ts3native.ini.clfinal1231d-ea169, not compared).

## Open (next agent)
1. No case saves while lots are clouded since a save load. Smallest addition: flag (e.g. `--save-held`, in both jobs' `run.matrix`) in save-matrix.ts `if (values['reload-check'])`, side on, right after the load and before the object compare and 60 s play: check log `cloudedsaveload: hold lots [1-9]`; read `deferred N` (N >= 1) from `reflect_call Ts3Fixes.Fixes.CloudedBornCheck` status op (CloudedBorn.cs:3259-3267); `save('held')` (new name); FAIL HOLLOW if deferred 0 before the save, FAIL if result != 0 or deferred stays > 0 after. Defer list is written at every save (CloudedSaveLoad.cs:586-633), so the ON save should hold lots at its load [inferred].
2. Check that job logRequire sees the reload loads' ts3native.log; the `hold lots` line appears only there (not on the baseline load).
3. J1: SaveQueue (`save-barrier: queued behind the running save` is ShortcutLog only, needs the ds trace; `waited for another save ms=`), SavePageInFirst (`cloudedsaveload: save retry tries=\d+ .* pagein-first paged=[1-9]`, only in builds with feature/proof-lines-1231, ds trace), AlarmCarryAll (`clouded-alarmcarry: out .*global=[1-9]`), RetryRefs (page_files op damage exists, part "copy" now in page-files.ts). None added. Check the ds trace does not change timing and add its read-back.
4. identical-case fix: 7208077b61 is not an ancestor of the base; trip-pagein carries port 74b5f55de6, expected inside the merged save-matrix.ts (not checked by reading).
5. Not run: test-audit.ts, repro-order-check, fixes-require --self-check, queue lint, dry-run after the queue edit.

## Second agent (context cap: step 1 only; cases NOT built)
Done: logRequire saw the matrix load (phaseLogs) and the LAST load (final copy) only; the ON reload log was lost at the OFF restart, so `hold lots` could only pass or fail on another load, and logForbid never saw the ON load. queue.ts now keeps it (`-reload-on-ts3native.log` in phaseLogs); `hold lots` moved out of logRequire into save-matrix.ts `heldAtLoad` (ON reload check, HOLLOW). queue.ts has no self-check case for the copy.
Confirmed by reading: movingType/FIXED_FURNITURE compare is there; the identical-case fix (74b5f55de6) was NOT checked. ON-load FAIL lines are not hidden by reloadFinal (it keeps every side's verdict, drops only ON PENDING lines).

## Third agent: both cases built, NOT RUN
- Held: save-matrix.ts `heldSaveChecks` / `heldCompare` and the `values.extra` branch of the reload check. queue.ts `reloadLoad` runs extra loads `held`, `held-check` after ON and OFF, in both jobs (`--save-held`). Save name is `Matrix-<world>-held-N` (assertSafeName needs Matrix-).
- Double save: smoke job only (`--double-save`): the held save asks for a second one (`save_result.second`), `secondSaveCheck`, then load `second-check`.
- Fixed: the reload check used `loadIo` without declaring it (lost in the merge).
- identical-case fix 74b5f55de6: every added line of 12+ characters is in save-matrix.ts.
- Open: ini pins (dry run refuses on StaleRestore and OlderPage), DO NOT RUN note. Cost [estimate]: about 25 extra game minutes; timeoutMin 40 to 70 and 160 to 190.
- Not verified, needs a run: the native `born pagein-native` line appears in the held save's log slice; a queued second save writes its own `save:` line; the trip job's home save can be loaded three times.

## Fourth agent: (a) AlarmCarryAll case, NOT RUN
- repros.json `clouded-alarmcarry-reload-sv` (the existing `clouded-alarmcarry-sv` steps, then a save while re-clouded, quit, load, re-cloud, page-in); job `release-matrix-alarmcarry-ea` in release-1-matrix-ea.json.
- HOLLOW also when the picked lot has no alarm that only kCloudedAlarmCarryAll carries (first check right after the first page-in).
- Not verified: that the reloaded lot accepts a second re-cloud; alarm counts before and after are not compared (only growth and CarryAll alarms present).

## Fifth agent: (b) damaged page case, NOT RUN
- repros.json `clouded-lot-damaged-matrix-sv` (copy of `clouded-lot-repair-older-sv`, docs/1074): page AND second copy damaged in the scratch save sidecar (PageCopy stays ON), then a log_match that the page was asked for after the last re-cloud. Job `release-matrix-damaged-ea`.
- PASS: save and reload succeed, page-refused line, full copy, notice, repaired from older page, object count equal, other two lots byte-equal, damaged page kept. FAIL: any step or log rule misses (a damaged page read but not noticed misses page-refused). HOLLOW: a damage step fails, or no page-in or refusal line after the last re-cloud.
- No agent change, no package rebuild (page_files is harness-side). Cost [estimate]: up to about 25 game minutes, from alarmcarry timeoutMin 45 and older-page timeoutMin 60.
- Not checked: damaged lot content is compared by object count only (its `ref` save_lot has no later compare); the pinned clouding-final-1229 builds were not checked for the older-page log lines; the StaleRestore and OlderPage repin is still needed.

## Sixth agent (2026-12-31): J1 facts, no case built
- SaveQueue: covered by `--double-save` (smoke job only). Switch read: DisposeSpread.cs:291 (`kCloudedSaveQueue`); proof `save-barrier: queued behind the running save`, read by the agent (ControlHandlers.cs:970), HOLLOW when "not queued" (`secondSaveCheck`). Not run.
- SavePageInFirst: NOT covered. Switch read: CloudedSaveGuard.cs:987 and 1015; proof `cloudedsaveload: save retry tries=N ... pagein-first paged=N`. double-save has no lot-out condition; damaged-page damages a page, so a retry pages nothing in [inferred]. No case forces a page-in that succeeds only on the retry.
- RetryRefs: the matrix does NOT cover it. Switch read: CloudedRetryRefs.cs:36; proof `retry-refs: lot=0x... seeded objects=N of M`. Repro `clouded-retry-refs-sv` (recloud-race) exists and is in no queue: open step is a job for it that fails without the seeded line.
- Still DO NOT RUN: asi, iniBase, fixesPackage, agentPackage not pinned to the final set (the pinned ini lacks StaleRestore and OlderPage), and SavePageInFirst and RetryRefs are open.

## Seventh agent (2026-12-31): facts and agent hook; no repro or job yet
- RetryRefs does NOT run on EA 1.69 as shipped: a short lot is held (CloudedSaveGuard.cs:935 SgHold, `CloudedIc.Reserve(15)`), because BesideSkip defaults to 0 on EA (clouded.cpp:5149, 5190; ts3native.ini:3267). CloudedRetryRefs.cs `LrAfter` then frees the table (`held, table freed`). It runs on Steam 1.67 (default 1). So it does not belong in an EA queue; there is no Steam release queue yet.
- RetryRefs open: new Steam queue with `clouded-retry-refs-sv`. Template: queues/archive/lot-retry-refs-1224.json (logRequire, neverLogControl, clearUserDirs). Current line is `partial, table kept objects=N` (the archive says `short, table kept`, which would now never match). The required line that fails a job without the path: `retry-refs: lot=0x6C11001CBF267060 seeded objects=[1-9]`; forbid `not repaired`. Est. 10 min.
- SavePageInFirst: shipped ON (Instantiator.cs:1370); widens the retry wait of a non-travel save from 10 s to 30 s (CloudedSaveGuard.cs:987). Lane 39127bf1a9 predates it and its no-page-in is test-only (`saveguard-nopagein`), so the path runs with or without that lane.
- Hook added (ts3agent only): `save_game` arg `unfail`. After `saveguard-fail`, it sends `saveguard-on` once SgRetry has started (`sSgT0 != 0`), so only the first try is refused. `save_result.unfail`: `cleared` | `never retried` | `error: ...`. Built with build-agent.ts (exit 0), NOT RUN, not registered in builds.json.
- SavePageInFirst open: repro `clouded-save-pagein-first-sv` above the `sweep-*` block (copy a `saveguard-fail` repro's re-cloud steps; `save_game` with `unfail`; `save_result` mustMatch `"unfail":"cleared"`; `lot_census`/`save_lot` `same: ref` after save and reload), then job in release-1-matrix-ea.json with logRequire `save-guard: page-in refused by the harness lot=` and `cloudedsaveload: save retry tries=[1-9]\d* left=0 ms=\d+ pagein-first paged=[1-9]`. Unverified until run: that SgRetry's first yield comes before its second try. Est. 12 min.
- Not run this session: sweep self-check, repro-wiring, fix-repro-check, fixes-require, repro-order-check, test-audit (no queue or repro was changed).

## Eighth agent (2026-12-31)
- SavePageInFirst: job `release-matrix-pageinfirst-ea` (repro `clouded-save-pagein-first-sv`, est. 12 min) present, NOT RUN. Fails without the refused line or the `pagein-first paged=` retry line.
- RetryRefs: Steam queue `tools/harness/queues/retry-refs-1231-steam167.json` present, NOT RUN, pins OPEN, runs on the Alienware after the final set.
- Hook fix: `sSgT0` is a property, not a field; it is zeroed before the save. Agent package built, not registered.
- DO NOT RUN stays until the ini pins are set.
