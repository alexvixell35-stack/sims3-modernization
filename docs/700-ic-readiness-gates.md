# 700. Script internal calls gated on native readiness (the `eip 0` crash of docs/540 §2)

2026-12-07. Sources: git history of ts3native / ts3fixes, the test rig's run logs of 11-27 to 12-01, the Roslyn scan
`tools/static/ic-guard-scan` (new). Marks as in docs/540: **[verified]** = read in code, a log or the scan; **[inferred]** = not
yet seen in a run.

## 1. Root cause

**Which IC [inferred, strong].** `AutShadowNative::IsSimThread`, called by `Fixes.OnSimThread()` from the simdescindex writer
hooks (`SdiOpen`: `Household.Members.Add` / `PostLoadFixup`, `Bin.PlaceHousehold`, ...).

- ts3native registers `IsSimThread` (and `MainHeap`) only from 0.36.306-simhc1 on (docs/362); 0.36.305 registers the first 36
  AutShadowNative ICs [verified, `AsRegisterIcs` history].
- ts3fixes got simdescindex on 11-27 (docs/359). Its writer hooks are installed whatever the switch says (the switch is read at
  the lookup), and each one calls `OnSimThread()` first [verified, SimDescIndex.cs]. `OnSimThread` relied on a `catch` for a
  missing IC; mint does not throw, it calls address 0 (docs/540 §2).
- All 5 `eip 0` crashes with `[esp]` = `0xE526C4` are on 0.36.305 between 11-27 and 12-01 and come 8-13 log lines after
  `played: added hh=...` (the household placed from the bin, `Bin.PlaceHousehold` -> `SdiOpen`) [verified, logs]. 0.36.305
  cycles with an older package (e.g. build `07f0b25b`, 707 settings) placed households and did not crash.
- H2Ic is a bystander: every 0.36.305 A/B "on" arm of that week had it, together with the package of the day. H2Ic itself
  (`locowin.cpp`) is the same code in 0.36.305 and 0.36.308 [verified, `git diff`] and swaps EA's own IC table slots, which
  stay non-zero.

**308 fixed or hid it.** Fixed only for the shipped set: 0.36.306+ registers `IsSimThread`, so a matched pair does not crash.
It is still reachable [verified, code] whenever the AutShadowNative ICs are not registered at all: `AsRegisterIcs` runs only
from `AsSimEnter`, which exists only when `[MonoThread]`'s Simulate slot stub is installed (`Enabled=0`, or a SKIP on other
bytes). Then any household placement crashes, simdescindex on or off. A newer package with an older asi does the same.

## 2. Every mod IC call and its gate (`tools/static/ic-guard-scan`)

Rule: a call of an `[InternalCall]` extern that a mod declares (class `*Native`) must sit behind a readiness gate: a gate
predicate in an enclosing condition or an early return before it, or every caller chain gated. A `try`/`catch` is not a gate.
Gate predicates: `UtbIcReady` (viewer code 25), `AsIcReady` (code 38, new), `Ready` (AutShadow's per-load probe), plus bool
methods whose every return is false or gated. Gate fields `sProbe`, `sInWork`, `sLiveMode`, `sUtbN` (set only after a gate
said yes; reads inside the method that writes the field do not count). 17 methods carry `// ic-gate: <why>` where the gate
sits behind state the syntax cannot follow (a go-live `LiveSearch` exists only after `Ready()`; offload batches; worker-only
hooks); each was checked by hand.

Run over mods/ and the 9,778 decompiled files (10,642 files, 0 parse errors): 42 mod ICs in 3 classes, 213 call sites.
EA's own ICs are registered by the exe at start and are not in scope.

Not gated: upstream/main 130 rows (90 with the hand notes applied, nearly all downstream of `Ready()`'s catch-only probe);
this branch 0 (exit 0). The roots before the fix [verified, scan on upstream/main]:

| Site | IC | Guard before | Reached when |
|---|---|---|---|
| `Fixes.OnSimThread` | `IsSimThread` | catch | always (simdescindex writer hooks): the crash |
| `Fixes.Ready` | `Version` | catch | `autshadow` / `autlive` / local / offload on |
| `Fixes.LedgerOpen` / `LedgerClose` | `Config` | catch | `autledger` on |
| `Fixes.ModuleSha` | `ImageSha` | none | `autshadow` on, at world load (`GuardSweep`) |
| `Fixes.ExWorkerBusy` (`ExShadowCfg`) | `Config` | catch | `envlistmemoexact` on |
| `Fixes.ExPrint` (`ExPrintIc`) | `EnvOrderNative.LotPrint` | catch | `envlistmemoexact` on without `[UnseenTable]` |
| `Fixes.UtbFetch` / `UtbLookup` | `UnseenTableNative.*` | code 25 (already) | (gated; the scan needed one `ic-gate` note) |

## 3. Fix (no switch)

- ts3native `unseen.cpp` `UtViewerMsg`: viewer code 38 answers 1 when more than `lo` AutShadowNative ICs are registered
  (`ts3native_autshadow.icRegistered`, `kIcs` order: index 36 = `IsSimThread`). Answers without `[UnseenThrottle]`, as 25/26.
  Self-test in `unseen-test.h` (0, 36 and 38 registered).
- ts3fixes `Fixes.AsIcReady(n)` (AutShadow.cs): asks code 38 until the first yes, then reads the count once (the set is
  registered whole for the life of the process) and answers from it after that, the worker included. `Ready()`,
  `OnSimThread()`, `LedgerOpen()`, `ModuleSha()`, `ExWorkerBusy()` ask it before their first IC; `ExPrint()` asks `UtbIcReady()`.
  The useless catches around `Version`, `IsSimThread`, `LotPrint` and `LedgerClose`'s `Config` are gone.
- Why unconditional: with the ICs registered every gate says yes and the paths run as before (same calls, same order); without
  them the old code crashed the game. No player-visible behaviour changes, so no switch. A ts3native without code 38 (0.36.311
  and older) answers no: AutShadow, autledger, envlistmemoexact's worker check and simdescindex's sim-thread test stay off (the
  shipped pair always matches).
- Counters 8180-8183 (`kCounterSlots` 8190): [8180] code-38 asks answered no, [8181] yes (once per process), [8182] the
  registered count (38 on 0.36.306+), [8183] EnvListExact prints refused without the [UnseenTable] ICs, [8184] errors caught
  on the gated paths (`LedgerOpen`, `ExWorkerBusy`; ResetException passes through). `IcReadyCheck("result")` writes one
  `icready result (no switch): refused 8180=.., ready 8181=.., count 8182=.., exprint refused 8183=.., errors 8184=..` log line.

## 4. Proof status

No forced repro (2026-12-21): the refused case needs a ts3native without code 38 or an IC set not yet registered, so each arm
needs its own CI-built asi (stallwatch-1205 for no, the PR's asi for yes), and the bug itself (an unregistered IC) crashes the
game. There is no switch to flip in one load. In normal play on a matched pair: `icready_yes` 1, `icready_count` 38,
`icready_no` only before the first Simulate tick, `icready_errors` 0. Counter 8184 and the result line are built from code,
not yet run in game.

Built from code; ts3fixes and ts3agent build; the scan reports 0 not gated. Native built by CI (PR #1009, run 47732311560).

- s2496 (Sunset Valley, CI asi stallwatch-1205 without code 38): the no path. `icready_no` >= 1, `icready_yes` 0, two
  households placed (`played: added hh=81`, `hh=384`), no access violation, 0 script errors. AutShadow stayed off (expected
  with that asi).
- s2497 (same job, PR #1009 CI asi with code 38): the yes path, PASS. Step answers `icready_yes` >= 1, `icready_count` 38,
  `icready_no` 0. ts3native log: two households placed, AutShadow working as before (8 caps lines with `autshadow objs` > 0,
  e.g. 53 objects / 78 pairs; 112 worker abort/miss rows), 0 access violations, 0 script errors.
