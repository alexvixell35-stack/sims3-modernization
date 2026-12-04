# 971. Native crash buckets without a fix (2026-12-04): what each named signature is, and the SACS driver reset shared by three B5 sites

Written 2026-12-04. Follows docs/980 (stability census, branch `post/stab-1204`, PR #900), which bucketed every harness game from
11-10 to 12-04 14:30; this pass does not redo it. Static only: crash lines of the harness logs (`ts3native-full.log`, else
`auto-*/cycle-*.log`), autotest verdicts (`auto-*/summary.txt` `RESULT:`), `objdump` of TS3W.exe (Steam 1.67) and Ghidra 12.1
headless (`tools/ghidra/DecompileTo.java`, `CallerTree.java`). No game run. Tags: **[verified]** read in a log, the disassembly or
our source; **[inferred]** reasoning.

## 1. Summary

- **No new fix is built.** Every signature in the brief is either already fixed or is a one-off whose freeing side is not in any
  log, so a guard would be a guess (docs/980 §5b says the same for B5).
- `msvcr80+0xC776` (thread 600 and others) **and** `msvcr80+0xC6E3` are one bug: EA's directory-watch overrun (docs/890). Both
  are raised by the `memcpy` at `0x4DAF32` (return `0x4DAF37`, caller `0x4DB271`); `+0xC6E3` is the same `memcpy` on another CRT
  copy path (WoW64 runs s1225-s1227, docs/980 B8). `[DirWatchGuard]` is now `Enabled=1` in the shipped ini (#833, docs/890 §5) and
  patches the walk before the copy whatever CRT path runs, so B8 is covered too. In the 3 harness games that ran with the guard:
  0 overrun faults [verified].
- `0xF6B?804F (info 00000000 FFFFFFFF)` is not a crash (docs/67 §48.2, docs/980 §1). The Bridgeport games with that line on the main
  thread 12-15 min in (`phase-20261125-1448`, `-1521`, `-0308`, `-0507`, `20261126-0231`, `-0336`, 0.36.267) have no autotest
  `RESULT:` line: they are phase sessions ended by the harness's `wineserver -k`, and the `804F` line is that teardown [verified].
- `0x004E5200` / `0x004E521D` (early live mode), `0x007F56A2` and `0x00800AD0` (B5): three of them are in or next to one SACS
  routine, the driver reset `0x8047E0`, which is reachable from script through `SACS_AcquireDriverImpl` /
  `SACS_AcquireDriverNoYieldImpl` (§3). That narrows B5 but does not show who frees first; §4 gives the probe that would.

## 2. Buckets since 11-26 (dead games, first real fault)

Dead = autotest `RESULT: CRASH` or `HANG` (23 games 11-26 to 12-04 11:00, before the s1470 forced-crash games; plus 1 LOAD FAIL). Real fault = the last
fault before the S3SS `+0x4E313` and `804F` teardown lines (docs/980 §2 method). Death rate: 14 of 56 games with a directory-watch
overrun died, 9 of 23 without one (the 9 are mostly B3 on 0.36.305), so the overrun does not raise other buckets [verified, counts].

| bucket | first real fault (module+offset) | dead games 11-26..12-04 | runs / builds / world | status |
|---|---|---|---|---|
| B2 | `msvcr80+0xC776` from `0x4DAF37`, then eip-0 AVs on the watch thread | 7 (`20261126-1317`, `-1351`, `20261127-0136`, `20261128-0839`, `-1223`, `-1430`, `20261129-1250`) | 0.36.305-m1124d, 0.36.307-exithooks1; Bridgeport + Sunset, 6-80 min | fixed: `[DirWatchGuard]`, default ON (docs/890) |
| B8 = B2 | `msvcr80+0xC6E3` from `0x4DAF37` / `0x4DB271` | 3 (`20261204-0207`, `-0331`, `-0516`; 2 HANG, 1 CRASH) | 0.36.308-m1201, Sunset, WoW64 experiment | same overrun (`ecx` = 0x45B1B1 bytes left), covered by the same guard |
| B3 | call to NULL on the sim thread from the Mono native-IC path | 5 + 1 LOAD FAIL (`20261127-2217`, `-2221`, `20261128-0153`, `20261201-1202`, `-1215`; LOAD FAIL `20261127-2143`) | 0.36.305-m1124d only, Sunset 0 min | gone with the build (docs/980) |
| B5 | `0x004E521D`, `0x007F56A2`, `0x00800AD0` (+ `0x004E5200` in session log 11-26) | 3 (+1) | 0.36.307 / 0.36.308, Bridgeport 1 min (2), Sunset 1 min | open, §3 |
| B6 | `0x6824EC` (§40 LotLevelPastEnd) after an overrun | 1 (`20261126-1206`) | 0.36.305, Bridgeport 17 min | `[EaCrashFixes] LotLevelPastEnd` (docs/67 §48.1) |
| B10 | `0x0790568B` main thread (FrameDb `0x59386B` / `0x69393A`) | 1 (`20261130-1146`) | 0.36.307, Bridgeport 1 min | n = 1 |
| B9 | no fault logged | 3 (`20261126-0046`, `-0122`, `-0125`) | 0.36.267, Bridgeport | old build |

Not crashes (first-chance faults handled; the game reached `RESULT: QUIT`): `0x006E75D2` (13 logs, 11-11 to 11-13),
`0x00EBAB5B` (4), Apex Radiance `+0x12D484` / `+0x12DDEA` / `+0x1373C7` (11 logs 12-01 / 12-02, Apex's own handler; third-party, not
ours to change). The `.mdmp` files since 11-10 are the s1470 forced crashes (docs/980 §4.1) and one 11-10 game.

## 3. B5: the SACS driver reset `0x8047E0`

Facts [verified: disassembly + Ghidra]:

- **Driver update `0x804580`** walks the driver's walker vector (`driver+0x10` .. `+0x14`, 8-byte entries, walker at `+4`). It reads
  the end pointer **once** before the loop (`iVar1 = [driver+0x14]`) and calls the walker update `0x8039B0` for each entry.
  `0x8039B0` runs message handlers (`0x800AC0`), virtual calls on the driver, and `0x801530` (another walk of the same vector,
  which re-reads the end each step).
- **Driver reset `0x8047E0`** (driver vtable slots `+0x14` `0x804A70` and, through `0x8051D0` / `0x805120` / `0x8050B0`, slot
  `+0x1C`; and from `0x804FB0` <- `0x7672E0` <- the script internal calls `ScriptCore.SACS::SACS_AcquireDriverImpl` (`0x768410`)
  and `SACS_AcquireDriverNoYieldImpl` (`0x767780`), icall table `0x1160DE0`) deletes every walker (`(*walker->vtbl)(1)`, the walker
  deleting dtor `0x801630`), sets the vector end back to its start, then clears two maps of the sub-object at `driver+0x44`
  (`0x7F38A0`, and `0x7F5B00` -> `0xC507D0` -> `0x7D3AF0` -> EA free).
- **`0x004E5200` (11-26)**: the stack is `0x4E3F84` (free) <- `0x7D3B1B` <- `0xC50807` <- `0x7F5B13` <- `0x80498A`: the bad free is
  the map clear at the end of the reset `0x8047E0`. A node of `driver+0x44`'s map already freed (or its chunk header overwritten).
- **`0x007F56A2` (12-04)**: `0x7F5400` (called from `0x80295F` with `driver+0x44` as the map owner) reads a W2IDM map
  (`SACS/W2IDMap`, `0x20` bytes) of that same sub-object; the bucket entry points into a decommitted page (`0x93ABEC64`).
- **`0x00800AD0` (11-28)**: the fault is on the **first** read of the walk: `edi = [walker+0x58]` (the message list head) is 0 and
  `esi = ebp = ecx` = the walker passed in by `0x8039B0` (return `0x803AC2`, then `0x8046BC` = the driver update loop). An EASTL
  list head is never 0 in a live object, so the walker itself is gone or overwritten, not one message (correction of docs/980 §5b,
  which read it as a handler changing the queue).

So B5's three readable sites are the reset's own free, a read of state the reset tears down, and a walker the update loop still
holds. A reset of a driver while its update loop `0x804580` is on the stack would give all three (the loop's cached end and
entries outlive the walkers) [inferred]. The static walk found no direct path from `0x8039B0` to the reset: the path, if any, runs
through virtual calls or script (the reset's only external entries are the two `SACS_AcquireDriver*` icalls and two driver vtable
slots). All crashes are on the sim thread [verified: `sim thread N` = crash thread in every 0.36.30x game], so it is not our worker
threads running SACS. No guard is built: skipping the reset or the free changes which animation a Sim plays and would hide the
first free.

Smaller finding in the same code [verified]: in `0x800AC0` a list node whose message pointer is 0 never advances (`je 0x800B15`
re-tests the same node): a no-exit loop. `0x8015D0`, the only adder found, never adds a 0 message, so it cannot happen today.

## 4. Next

- **Probe: built, §5.** Pair it with s1471 (`[UafCheck] Enabled=1`, Bridgeport, the B5 worlds). If a B5 fault follows a
  reset-inside-update line, the guard is clear: defer the reset until the loop ends. If B5 games show no such line, this shape is
  ruled out.
- Directory-watch overrun: nothing left; any new `+0xC776` / `+0xC6E3` line with `[DirWatchGuard] Enabled=1` would be a guard bug.

## 5. `[SacsReentry]` (sacsre.cpp, sacsre-core.h; default off, log only)

**Proof status:** built from code. Native is built by CI and has not run in game. Host selftest passes.

- **Install:** two 5-byte jmp detours, installed only when both prologues match the Steam 1.67 bytes:
  - the driver update `0x804580`: 11 bytes, `push ecx; push esi; mov esi,ecx; cmp byte [esi+147h],0`;
  - the driver reset `0x8047E0`: 5 bytes, `sub esp,24h; push ebx; push esi`.
  An objdump scan of .text finds no branch into either prologue. Both addresses are 0 (SKIP) in the EA 1.69 and retail tables.
  The update detour goes live first, so no reset counts as plain while the update side is still missing.
- **Counting:** the update hook pushes its driver onto a per-thread stack (`__declspec(thread)`, 8 levels kept; deeper levels
  are counted), runs the game's update and pops it. The reset hook sorts each reset into one of three kinds:
  - plain: no update on the stack;
  - inside another driver's update;
  - **inside its own update**: the B5 shape.
  It then runs the game's reset unchanged.
- **Lines:**
  - `sacs reentry: driver ... reset (graph old -> new, N walkers) INSIDE ITS OWN UPDATE (thread, own depth, update depth);
    stack: ...`: the first 32. The stack is up to 12 TS3W.exe addresses from the stack scan.
  - Resets inside another driver's update, and nested updates of the same driver: the first 8 of each.
  - The counter line `sacs reentry: updates ... resets P plain, O inside another driver's update, S INSIDE ITS OWN UPDATE` at exit.
- **Cost:** two hooked calls per SACS driver update and reset, and a TLS read. No allocation, no lock.
- **Checks:**
  - `sacsre-test.h` (`TestSacsReentry`, in selftest.exe) and `sacsre-host-test.cpp` (Linux, no libc): pass. They cover enter and
    leave, per-driver and per-thread depth, the three reset kinds, an unmatched leave, levels past 8, and the stack-reference filter.
  - clang-cl `/Zs /W4` with the xwin headers on `ts3native.cpp` (Steam, `/DTS3A_TABLE`, `/DTS3A_TABLE /DTS3A_RETAIL`) and
    `selftest.cpp`: 0 errors and no warnings in `sacsre*`.
  - `ts3addr-check`, `hook-sites --check`, `fix-repro-check` and `swap-stack-audit`: ok.
- **Game check (later, CI MSVC asi only):** spool job `ncrash-sacsre`. It runs a Bridgeport world load with `[UafCheck]
  Enabled=1`, `[Float5Free] Enabled=1 Guard=0` (the s1471 set) and `[SacsReentry] Enabled=1`, and reads the `sacs reentry` lines.
