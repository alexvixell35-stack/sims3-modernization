# Handoff: bugfix/quit-cancel-stone-pair-1210 (WIP 3, context cap)

Base 9c37a9972. See WIP 2 commit (514b5afbd) for the earlier work. Do not run the game.

## Done (this commit)
- Fix 1 no-leak: `ClSlCore.dropped` is a growable list (`nDropped`/`capDropped`, process heap, doubles from 4); `ClSlStart`
  reserves room first (`ClSlDropReserve`, refuses "no memory for the drop list"), so `ClSlEnd(true)` never allocates. Selftest:
  7 drops inside one collection, all kept while marking (and while mark stack non-empty with state 0), all 7 freed after.
- Fix 2 [verified static]: state 0 => empty mark stack (only store of 0 at 0xE4D38F after top<base). Gate now also checks
  top [0x1234340] < base [0x1234338]; `MemoryBarrier()` in ClSlEnd. docs/51 §790.
- Fix 3: save order verified static except a GAP: `SaveTravel` skipped `RecloudSavePageIn`. Fixed in `SaveTravelHook`
  (`RcSliceFlushAny("travel")`, `sRcSaving` held until the write). recloud selftest check + mutant added. docs/51 §790.
- docs/370 §197 was taken (station check): this lane's quit cancel is docs/370 §205 (code refs renumbered); §202.1 pairing.
- TS3NATIVE_VERSION 0.36.336-qc1210. Native rebuilt (out-qc1210, selftest ok), ts3fixes rebuilt; both registered in builds.json
  (`ts3native.asi.quit-cancel-1210` 7b1ecd144d08..., `ts3fixes.package.quit-cancel-1210` a4efeff579ab...), `builds.ts check` OK.
- Harness ops (test only, ts3fixes): `SlicedPageInCheck("quitwant"|"quitstate")` keeps the biggest venue's sliced page-in mid
  flight after slice 1 until quit; `CloudedBornCheck("recloud-quithold"|"recloud-quitstate")` same for a re-cloud drop.
- Docs: 384 §16, 370 §205 + §202.1, 67 §44.2, 51 §790, index line, registry v235 row.

## To do
1. `node tools/selftest-all.ts --changed --base 9c37a9972`, then one full locked run (not run yet this WIP).
2. Repros + queue `tools/harness/queues/quit-cancel-1210.json` (dry-run, regexCases): (a) clouded-sliced-paused-sv steps 0-11,
   then `quitwant`, until `quitstate` ticks>=1, `main_menu`, reload SV; logRequire `sliced-pagein: cancelled lot=0x[0-9A-F]{16}
   why=quit`, no crash, `[EaCrashFixes] VbFreeDelayMs=2000`; (b) recloud SV: `recloud-quithold`, `recloud:<id>`, until
   `recloud-quitstate` at>=1, `main_menu`; logRequire `recloud: quit-cancel lot=`; (c) China round trip STONEMADE if available.
   Stage with `node tools/stage-build.ts`; asi/fixes names above; BP 10 min, scriptErrorsMax 0, switch read-back.
3. PLAN.md line, ledger via tools/agent-merge.cjs, commit, push dev.
