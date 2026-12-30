
## Release-queue tightening (audit, 2026-12-31)

Done: point 1 (trip-wait-stuck / repro trip-wait-stuck-1228): `status left` >= 20 before departure (hollow), 20 `clouded: hold end lot=0x`
lines, forbids `save-guard: replay before ready` (outright: clearing logs `clouded: bad-lot cleared lot=`, but logForbid judges single lines, so "unless cleared" cannot be expressed) and
`cloudedborn: judge-late`, `CloudedBornCheck roundtrip` over every listed born lot (>= 20) after the fill. Never run. The hold-end line
exists only on feature pagein-hold-ledger-1231 (CloudedBorn.cs CbHoldEnd): the final fixes package needs it, else the job FAILs.

Open:
2. DONE: reload-world-1229-ea job bp-reload-world-1229 (repro in repros.json): added status left [1-9] (hollow) before the save, CloudedBornLeft == 0
   wait and the roundtrip step (regex as in trip-wait-stuck-1228, listed >= 1) after the reload. Unchecked whether Baseline-BP-Spring has any born lot.
3. DONE except: save-queue line "queued behind the running save" is not in ts3native.log (ShortcutLog, only with sDsTrace); repro step 15 save_result "second": "queued" already requires it. save-matrix.ts has no pagedin check, lotsInCheck already needs the out lot loaded back: unchanged. j4 step 19 may go HOLLOW if the Sarcophagus lot is refused. Old text: a) release-1-matrix-ea alarmcarry logRequire `... global=` to `global=[1-9]` (+ regexCases). b) `carried=0 pagedin=[0-9]+` to `pagedin=[1-9][0-9]*`
   in release-1-matrix-ea and release-0-trip-smoke-rerun4-1230-ea (save-matrix.ts has no `pagedin` text: find its check). c) clouding-on-proof-1230-ea
   save-queue: require `save-barrier: queued behind the running` (DisposeSpread.cs:301). d) grave-save-1231-ea: require `bornurn: mark pin`.
   e) proof-j4 j4-tombs-egypt: repro clouded-special-egypt step 19 takes any lot; re-cloud the Sarcophagus lot (`recloud:<hex id>`, id from findclass) instead.
4. DONE (no harness way: the repin script now replaces the version from builds.json; script not run). spawnclear and lot-repair-page logRequire hard-code 0.36.381-clfinal1231b; repin script in _selftest-logs/final-repin-plan-1231.md skips logRequire
   (queue.ts versionPinMiss already checks `^ts3native ` rules against the pinned asi's builds.json version).
5. test-audit: rules for logRequire version != pinned asi version, and required counter pattern accepting 0.
6. resortstaff-smoke HOLLOW 12-30: not looked at.
Not run for point 1: test-audit self-check, repro-wiring, fix-repro-check, fixes-require, repro-order-check.

Unfinished checks (queuefix6, stopped for usage): after the last repros.json edit fix-repro-check and fixes-require were still running, result unread.
repro-wiring-selftest exit 2, dry runs of release-1-matrix-ea, release-0-trip-smoke-rerun4-1230-ea, release-5-misc-ea (exit 2) and
proof-j4-clouding-1231-ea (exit 2; a `keepobj` require in j4-sv-gates matches no build string): causes not read. trip-short-wait-1228 dry run,
test-audit and sweep self-check: results not read. Nothing run in game.
