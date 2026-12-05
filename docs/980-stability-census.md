# 980. Stability census 2026-11-10 to 12-04: every harness crash and hang bucketed, and the S3SS `+0x4E313` line explained

Written 2026-12-04. Static: crash lines of every harness game log, EA `xcpt` reports, `objdump` of TS3W.exe (Steam 1.67) and of
Sims3SettingsSetter.asi 1.6.3 (the official release asset; S3SS source read for behaviour only, nothing copied). In game: forced crash run s1470 (§4.1). Tags: **[verified]** read in a log, the disassembly or our source; **[inferred]** reasoning.

## 1. Summary

- **1,231 harness games** (one `auto-*` dir each, 2026-11-10 to 12-04). The autotest verdict: 188 QUIT, 10 OK, **60 CRASH, 14 HANG,
  7 LOAD FAIL**, 952 without a verdict (phase runs that the harness ended with `wineserver -k`, the normal end of a phase session).
  Of the 81 dead games, 80 ran with fixes on, 1 on upstream defaults (s730 `def`), 0 on the `off` arm (only 24 off games, and the
  off arm has no ts3native log). Session logs (`ts3-runs/userlogs`, 259 sessions copied from the harness Bin, not player machines):
  9 end in the S3SS line, the rest are clean exits or teardown lines.
- **`Sims3SettingsSetter.asi+0x4E313` causes no crash.** It is a second fault inside EA's unhandled-exception filter, after the
  real crash (§3): S3SS 1.6.3 ExpandedCrashLogs calls EA's crash-log `writeLine` with one argument instead of two, so its own
  epilogue restores `esi` from the wrong stack slot. Same bug as S3SS's open PR #77 (not ours; nothing for #84 / #85). It hides
  the real fault behind an S3SS line in 33 of 81 dead harness games and kills EA's handler before the minidump. Compatibility
  switch on our side: `[S3SSCrashLog] Enabled` (default 0, §4).
- **`0x????804F (info 00000000 FFFFFFFF)` is not a crash**: libgcc_s forced unwind at Wine thread exit (docs/67 §48.2). The
  Bridgeport games that died 12-15 min in under that line are §40 (LotLevelPastEnd) or the DirWatch overrun (§2, B2).
- **Most dead games are on old builds and already fixed.** Open on current builds (0.36.308): the SACS / EA-heap early-live
  crashes (B5, 3 games since 11-26, EA), silent deaths with no fault logged (B9), and the WoW64-only `msvcr80+0xC6E3` (B8,
  experiment only).

## 2. Buckets (each dead game once, by its first real fault; the S3SS line and the teardown line are never the bucket)

Method: `ts3native` crash lines (`exception <code> at <eip> (<module>+<off>)`, thread, stack code refs) of the game's log
(phase dir `ts3native-full.log`, else `auto-*/cycle-*.log`), the autotest verdict, the arm from the run script log (`arm X
phase dir`). The bucket is the last real fault before the S3SS / teardown lines. EA function starts from
`game-copy/analysis/functions.csv` (Ghidra). Script: a one-off Python pass in the session scratchpad (not committed; the steps
are this paragraph).

| # | bucket (faulting module+offset, top frames) | dead games | whose | builds / dates | status |
|---|---|---|---|---|---|
| B1 | **ours**: interpreter AV `0x00E6463F` in the mint transform (`FUN_00E643B0`), Bridgeport 1-4 min | 5 | ours (ts3fixes `unseenservice` delegate on an abstract method) | 11-20, s177-s182 | fixed 7a3d4bbf (docs/680: 0 of 5 after) |
| B2 | **EA, fix of ours exists**: `msvcr80+0xC776` on the directory-watch thread (ids 600/604, return `0x4DAF37`), then a cascade of calls to NULL on that thread (stack refs = ts3native `heapcall` handler frames, not the cause) | 7 | EA | 11-26 to 11-29, Bridgeport + Sunset 6-80 min | `[DirWatchGuard]` (docs/890, default off, proven off/on in game) |
| B3 | **ours (build-specific)**: sim thread calls NULL from the Mono native-IC path (`callint 0xE52630` <- `0xE51FC0` <- `0xE459F0` <- `ves_exec 0xE53EB0`), 0-1 min after live mode, Sunset | 6 | ours or a mod's icall, inferred | only 0.36.305-m1124d: 6 of 68 Sunset loads; 0 of 124 Sunset loads on 0.36.308 | gone with the build change; not reproduced |
| B4 | wild execution at heap addresses (`C0000096` / `C000001D` at `0x06xxxxxx`), 0-1 min | 6 | unknown (heap corruption) | 11-14 to 11-25, 0.36.2xx | not seen since 11-25 |
| B5 | **EA**: SACS / EA heap early in live mode: `0x004E5200` / `0x004E521D` (`GeneralAllocator` free core `0x4E51B0` via EA Free `0x4E5920`), `0x007F56A2` (`FUN_007F5400`, frames `0x802964`, `0x8027A0`), `0x00800AD0`, `0x0081C944`, `0x004E6378` | 6 (+1 session log 11-26) | EA (SACS walker / state machine teardown family, docs/539 §19) | 11-13 to 12-04; 3 since 11-26 | open; `[Float5Free] Guard` covers only the free side, default off |
| B6 | §40 Bridgeport lot-level Group past the table (`0x6824EC`, memcpy `msvcr80+0xC868` <- `0x68250D`) | 2 | EA | 11-15, 11-26 | `[EaCrashFixes] LotLevelPastEnd` (docs/67 §48.1, default off) |
| B7 | old ts3native-range faults `0x78251C8F` (x3), `0x78251A4F`, `0x784F3D5D`, Isla Paradiso / Appaloosa 7-65 min | 5 | ours (address in the ts3native image of those builds, inferred) | 11-10 to 11-14 only | not seen since 11-14 |
| B8 | `msvcr80+0xC6E3` from `0x4DAF37` / `0x4DB271` (directory watch) under WoW64 Wine | 3 | EA under the WoW64 experiment | s1225-s1227 only (docs/902) | experiment, not the shipped setup |
| B9 | no fault logged: silent crash (18), hang with no stack (12), load fail (5) | 35 | unknown | mostly 11-10 to 11-20 (crash-log slots spent on first-chance lines; docs/67 §39) | 3 since 11-26 (Bridgeport 1-20 min); HANG verdicts are the autotest's 60 s no-answer rule |
| B10 | single faults: `0x07003C0F`, `0x0790568B` (main thread, `0x59386B` / `0x69393A` FrameDb), `ucrtbase+0x61A2B` (load), `0x000015F0` | 4 | EA | one each | open, n = 1 |
| - | `Sims3SettingsSetter.asi+0x4E313` | (33 of the above) | S3SS, secondary | every build | §3, §4 |
| - | `0x????804F` teardown line | (0) | host libgcc_s / Wine | every build | docs/67 §48.2 |

Ours first: B1 fixed, B3 gone with the build (no repro), B7 old builds only. No dead game on 0.36.308 has a fault in a ts3native or
ts3fixes frame.

## 3. `Sims3SettingsSetter.asi+0x4E313` (S3SS 1.6.3)

**What the lines show** [verified, 35 harness logs, all identical]: `exception C0000005 at S3SS+0x4E313 (info 00000000 8BF18B6A)`,
registers `eax 8BF18B56 ebx 004D7500 esi 004D7550 edi 00000001`, stack refs `004D7001 004D7140 ... 0058D945 004D0D0E 0058DE44`,
always on the thread of an earlier fault, never alone. `0x4D7001` is the return address of the call at `0x4D6FFC` in EA's crash
report writer (the end of the report sections, `[esi+0x510]` = the writer object, `mov edx,[eax+0x14]; call edx`), which S3SS's
ExpandedCrashLogs replaces with a call to its hook.

**Why** [verified: disassembly of both binaries]:

- EA's writer `writeLine` (vtable `+0x20`, Steam `0x4D7550`) is `thiscall (text, bool newline)` ending in `ret 8`; EA's own sites
  push `1` and the text. `openSection` / `closeSection` (`+0x18` / `+0x1C`, `0x4D7500`) take one argument (`ret 4`).
- S3SS's section writer (`+0x4E320`) calls `writeLine` with only the text at three sites (return addresses `+0x4E37A`, `+0x4E3C5`,
  `+0x4E401`). Each call leaves `esp` 4 bytes high. After the two calls of a normal pass the function's `pop edi / pop esi / pop
  ebx` read 8 bytes too high: `esi` = the saved `writeLine` pointer `0x4D7550`, `ebx` = the saved `openSection` pointer `0x4D7500`.
- The caller (`+0x4E300`) kept `this` in `esi`, reads `[esi]` = the code bytes at `0x4D7550` (`0x8BF18B56`), and faults on
  `[eax+0x14]` at `+0x4E313`. The S3SS section itself is complete in every EA report (it was written before the fault).

**Effect.** The game was already crashing; the second fault ends EA's filter before its minidump (S3SS PR #77 reports the missing
`.mdmp`) and makes every crash look like an S3SS crash in our logs. It does not depend on game state, a world, our harness or
any of our switches: any fault that reaches EA's filter with ExpandedCrashLogs installed ends this way. In our harness S3SS
installed ExpandedCrashLogs although its TOML says `enabled = false` (S3SS_LOG "[ExpandedCrashLogs] Successfully installed").

**Not #84 / #85.** S3SS issue #84 (the stale "Camera speed threshold" write, PR #85) is a real heap corruption, but our
`[S3SSCompat] StaleWriteGuard` (docs/539 §22, on in release) already redirects that write, and the S3SS-line games had the guard
on and one world load (no stale write possible). #83 / #57 are player reports without a stack.

**Player note.** "A crash log that names Sims3SettingsSetter.asi+0x4E313 is not an S3SS crash: S3SS 1.6.3's Expanded Crash Logs
trips over itself while EA writes the report of an earlier crash. Look at the `[Exception info]` / first exception line above it.
Turning Expanded Crash Logs off in S3SS (or S3SS PR #77, or our `[S3SSCrashLog] Enabled=1`) brings back EA's minidump."

## 4. `[S3SSCrashLog] Enabled` (s3sscrashlog.cpp, default 0)

- Active only when `Sims3SettingsSetter.asi` is loaded at our start, its file sha256 is one of the two known 1.6.3 builds
  (`kS3cBuggy`, shared with `[S3SSCompat]`), each of the three S3SS sites has `call eax` (`FF D0`) before its return address, and
  EA's `writeLine` starts with `56 8B F1 8B 4C 24 08`. Anything else: one "stands aside" line, nothing written. S3SS memory is
  never written.
- Fix: a 7-byte jump at EA's `writeLine` (`0x4D7550`, Steam 1.67; EA 1.69 / retail rows are 0 = SKIP) to `S3cWlThunk`. If the
  return address is one of the three S3SS sites, the thunk inserts `newline = 1` under the text (what EA's own section lines
  pass), so `ret 8` balances; every other caller runs EA's original bytes. Log line at start: `s3ss crash log on ...`.
- Separate ini section so `[S3SSCompat]` (StaleWriteGuard) stays on for EA 1.69 (tools/ea-ini.ts zeroes a section by file).
- Selftest `TestS3ssCrashLogArgs` (in `s3sscompat-test.h`): unknown sha, missing `call eax`, changed prologue stand aside; before
  the fix the fake S3SS site leaves `esp` 4 bytes high; after it all three sites are balanced and pass `newline = 1`, EA-style
  two-argument calls are unchanged.

### 4.1 Forced repro s1470

Test-only `ts3cla.asi` (clang-cl; the exact `s3sscompat.cpp` + `s3sscrashlog.cpp` with shims, no `__try` in this code) beside the
CI ts3native (ci-46415907803 + shipped ini) and ts3fixes harness-1130; new Sunset Valley game, 60 s in live mode, then a write
to NULL on a fresh thread so EA's filter runs. Arms off/on/on/off x2.

Run 2026-12-04 12:49-13:30 (asi `afc4b5eb` = ci-46415907803, `ts3cla` `79ccb192`; Bin pair restored = s612 baseline):

| arm | games | `S3SS+0x4E313` line | new EA report | new `.mdmp` | process after the forced crash |
|---|---|---|---|---|---|
| off (`Enabled=0`) | 4 (arms 1, 4, 5, 8) | 4 of 4 | 4 `xcpt*.txt` | **0** | gone within 5 s (killed by the second fault) |
| on (`Enabled=1`) | 4 (arms 2, 3, 6, 7) | **0 of 4** | 4 `xcpt*.txt` | **4** (1.1 MB each) | still up 180 s later; harness `wineserver -k` |

Install line in every on game: `s3ss crash log on (S3SS 1.6.3 sha 69ce87ee): EA writeLine 0x004D7550 detoured ...` [verified].
Proof status: **forced repro passed 4/4 off, 4/4 on.** Caveat: with the fix EA's handler runs to its end, and under Wine the
crashed process then stays up (not traced which call holds it; on Windows EA's filter ends in `TerminateProcess` 0x4D7122 or
the system crash dialog, inferred). Players see a frozen window instead of the game closing, so it stays default off (crash
reports only). The selftest exe could not run here (Wine segfaults on our clang-built test exe in both prefixes); CI's
selftest.exe runs `TestS3ssCrashLogArgs`.

## 5. Siblings of the arity bug

Rule `tools/native-arity-check.py` (capstone): every ts3native cast `(FnType)(uintptr_t)TS3A(0x...)` whose `FnType` is a
`__thiscall` / `__fastcall` / `__stdcall` / `__cdecl` typedef is checked against the callee's `ret N` in TS3W.exe (stack bytes the
type pushes vs bytes the callee pops). Run 2026-12-04 on the Steam 1.67 image: **187 typed EA calls checked, 0 mismatches**.
Limits: the first `ret` of a linear disassembly (a function with an early `ret` of another size would be missed; none seen),
naked `__asm` calls are not covered. In S3SS 1.6.3 itself the other crash-log calls (`openSection` / `closeSection`, one
argument, `ret 4`) are right; only the three `writeLine` sites are wrong (§3).

## 5b. B5 code pass (2026-12-04, Ghidra headless + objdump, no fix built)

The six B5 faults are six different sites, each seen once [verified: grep of every log, each address in 1 game]:
- `0x007F56A2` (12-04, Bridgeport storm 1 min): `FUN_007F5400` pops a node from a worklist deque and walks nested hash maps
  (node -> type key `0x011D8C70` -> id); the inner map's bucket entry points into a decommitted page (`0x93ABEC64`, MEM_RESERVE):
  a map node freed while still linked. Caller `0x80295F`.
- `0x00800AD0` (11-28): `0x800AC0` walks the SACS Walker message list (`Walker+0x58`, `SACS/Walker/mMessageQueue`); it calls each
  message's handler, then reads `node->next` (`0x800AF4` / `0x800B13`). `edi = 0` there: the node was gone after the handler.
  A handler that changes the queue during the walk fits [inferred]; callers `0x801573`, `0x8030B5`, `0x803ABD`.
- `0x004E5200` / `0x004E521D` (11-26, 12-03): EA Free on a chunk with a bad header, from SACS teardown (`0x801645` Walker deleting
  dtor in the 11-26 stack) and from `0x53B170`.
- `0x0081C944`, `0x004E6378`: one each, older builds.

So B5 is a family of SACS / heap use-after-free sites, not one bug. No source guard is built: none of the sites shows who frees
the block, and a guard on a guess would change animation behaviour. Confirmation run s1471 (`ts3-runs/s1471-go.sh`: Bridgeport
storm seed 156 as the two 0.36.308 hits, shipped ini + `[UafCheck] Enabled=1` + `[Float5Free] Enabled=1 Guard=0`, 8 loads) is
queued; a `uaf: write after free` line or a fault reading `0xFEEEFEEE` names the block and its free stack.

## 6. Next

- B5 (SACS / EA heap, early live mode, Bridgeport): the remaining EA crash on current builds. Next step: run Bridgeport loads
  with `[Float5Free] Enabled=1 Guard=0` (log only) and `[UafCheck]` to catch the first bad free before the fault.
- B9: raise the crash log's first-chance budget in long storms (docs/67 §39) so silent deaths name a fault.
- B3: if `0x00E526C4 0x00E5265D` with eip 0 shows up again, log the icall's MonoMethod in the heapcall handler.
