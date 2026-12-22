# 873: 128 script frames per interpreter activation (`[Interp] Depth128`)

2026-12-02, static (capstone over the Steam 1.67 exe, local only) + built + offline selftest, default off, game test
queued (`depth128-1202d-local`, §6). Issue #92. `native/ts3native/interpdepth.h`, `interpdepth.cpp`, selftest
`interpdepth-test.h`.

## 1. The limit

#92: EA's script interpreter throws `StackOverflowException` ("The maximum stack depth for the interpreter has been
exceeded.") at 64 nested frames. 17 of 18 natural-run hits on the far1129 build ran out in one place: an idle run from
deep inside a route (car get-out after Go Home, a visit or the work carpool; a push wait at a door) picks a chat balloon,
and the topic list build (`RemoveInvalidTopics` -> `HasActiveRomance`, or the topic sort) needs the last frames. Our
hooks add about 11 of the 64 frames on those stacks (docs/130 §11 lists the ones folded so far).

The limit is a size, not a setting [verified, disassembly; docs/130 §1]:

- `ves_exec_method_with_context` `0xE53EB0` keeps every interpreted frame of one activation in a record array on its own
  C frame: `ebp-0x4C74`, 63 records of `0x130` bytes, up to `ebp-0x1A4`. The function's other locals sit above it
  (`ebp-0x1A4` .. `ebp`); no ebp-relative operand in the function falls in `[-0x1A4, -0x100)`.
- `_chkstk(0x4C74)` at `0xE53EB3` makes the frame; three pushes follow, so both exits restore `esp` with
  `lea esp, [ebp-0x4C80]` (`0xE597C5`, `0xE59872`).
- The common push `0xE56287` compares the depth with `0x3F` (`0xE56290`) and jumps to the throw at `0xE59414`.
- 20 instructions name the array, all with a 32-bit displacement (`-0x4C74`, `-0x4C70`, `-0x4C6C`).

## 2. The change

All in place, same instruction lengths (table `kIdSites` in `interpdepth.h`, 22 fields):

| What | EA | Depth128 |
|---|---|---|
| C frame (`_chkstk` size) | `0x4C74` | `0x99A4` (= `0x1A4` + 128 x `0x130`) |
| record array start | `ebp-0x4C74` | `ebp-0x99A4` (20 operands: `-0x4C74/-0x4C70/-0x4C6C` -> `-0x99A4/-0x99A0/-0x999C`) |
| exit stack restore | `ebp-0x4C80` | `ebp-0x99B0` |
| depth limit | `cmp edx, 0x3F` | `cmp edx, 0x7F` |

The locals above the array keep their offsets. The patch is written at DLL load, before the GC is up (it refuses
otherwise: a live activation would return through the new frame size), all fields under one protection change.

## 3. Pauses stay at 64

A task that pauses (Simulator.Sleep, a SACS wait) saves its frames into a 64-slot table in its task state
(`state+0x3C`, 4 bytes per frame up to `state+0x13C`; the state is `0x150` bytes and comes from three allocators:
`GC_malloc` `0xE52D70`, runtime invoke's own stack `0xE5A600`, the native-to-managed pool `0xD8A8E0`). 13 code sites read
or write that table, and EA's save loader `TaskControl_SetTaskContext` sets the depth from the saved frame count with no
upper bound (`0xD84449`-`0xD8445E`) [verified, disassembly].

Instead of moving the table, the patch keeps every pause at depth 64 or less:

- `0xE53550(state, records)` is the only gate before a pause: `sim_sleep` (`0xE593A7`), `sim_chkyld` (`0xE54502`) and
  `sim_chkyld2` (`0xE5453D`) call it, and the frame saves (`0xE544C2`, `0xE597AC`) run only on the return path of a
  pause it allowed [verified: the only callers of each]. The method compiler (docs/527) exits to these handlers for the
  three opcodes. It answers 0 when the task cannot pause (not yieldable, a frame inside a `finally`, a `.ctor` or `.cctor` frame).
- The detour `IdPauseOk` answers 0 too when the depth is past 63. The caller then gets EA's own answer for a non-pausing
  context: `sim_sleep` throws `NotSupportedException` "Attempting to yield in a non-yielding context!", `sim_chkyld2`
  returns false (code that asks first takes its non-pausing branch).

So the table, the frame save, the resume and the save files never see more than 64 frames, and a save written with the
switch on loads in a game without it. The new frames 64-127 serve calls that run to the end without pausing, which is
what the #92 chains are (the balloon pick and topic build call no pause). A pause asked past depth 64 fails with an
exception where, without the patch, the depth error came earlier on the same chain.

## 4. Our own code that names the array

- `mintcall.cpp` (`[MonoFast] CallPath`, on by default): three asm sites and two C++ sites read the record array; they
  now add `g_idRecBase`. Its install check hashes EA's call path, two spans of which hold patched fields: it hashes
  `IdOrig` (the live bytes with EA's fields put back).
- `monojit.cpp` / `monojit-ret.h` (`[MonoJit]`, on): two emitted displacements and four C++ reads use `g_idRecBase`;
  the same install hash as mintcall.
- `monothread-m5.cpp` (`[MonoThread]` P4, on): its entry block `0xE53EBD` (37 bytes) contains `lea eax, [ebp-0x4C74]`;
  it checks and copies `IdLive` (EA's block with the patched field). Steam compares the live block with `IdLive`; EA
  (`TS3A_TABLE`, not retail) compares `IdOrig` (live, fields put back) with the EA table row `0xE53F0D`, because
  `ExpectedAt` swaps the caller's literal (and so the overlay) for the table bytes (the first EA Depth128 run SKIPped P4).
- Not patched with it: `native/monohost` (it never patches the exe; its own JIT copy keeps EA's offset) and the
  selftests' synthetic frames (the switch is off there).

## 5. Costs and risks

- C stack: 19.5 KB more per nested interpreter activation. Script runs on the simulator thread (docs/36), whose stack
  `[ThreadStack]` leaves alone. The pause detour logs that thread's committed stack (`TEB StackBase - StackLimit`, it never
  shrinks) each time it grows by another 64 KB: `interp depth: thread N stack committed X KB of Y KB reserved`.
- Memory: nothing on the heap; a frame record exists only on the C stack.
- A pause request past depth 64 now throws in a script that used to throw the depth error a few frames earlier. Counted
  and logged: `interp depth: pause refused at depth N`.
- Steam 1.67 only: on EA 1.69 and retail the install logs SKIP (the addresses are not ported).

## 6. Evidence

- Static: `kIdSites` checked byte for byte against the exe, each rewritten instruction decoded before and after with
  capstone (same length, intended operand); selftest `TestInterpDepth` (table invariants, `IdLive` field overlay).
- Game: queue `depth128-1202d-local`, 60 min natural play each on the seeds of earlier runs with #92 hits (BP apartment
  save 56789 and 67890: 10 hits in 4.3 h on 11-30; TB-Pro 68024: one push-wait hit on 12-02), `[Interp] Depth128=1`.
  Results: not yet.

## 7. Import and v0.3.3 (2026-12-03)

Rodney 2026-12-03: Depth128 ships ON in v0.3.3 as a hotfix (ts3native 0.36.310-m1203d, set m1203d, branch
`release/v033-depth128`). Why: the v0.3.3 gate job `bp-wdasync-stuck-repro-rc1119` hit the 63-frame limit on an NPC Eat
Out walk (64 frames, 8 of them our hooks; docs/handoff/v033-gate-fails-1203.md); the 1-frame hook trim (19dcf406b) leaves
1 frame of margin.

- Evidence [contributor measurement, PR #816 comments]: 14 natural jobs, 15.7 h with Depth128=1: 0 "maximum stack depth"
  errors, no crash; off arm 9 errors in 40.8 h (same saves minus the BP apartment save). Sim thread stack logged
  `committed 512 KB of 1024 KB reserved` in every run and never grew; no pause-refusal lines. Not logged: the deepest
  frame count reached (no depth high-water counter).
- Static [verified 2026-12-03, docs/51 §657]: the 22 `kIdSites` bytes match the Steam 1.67 exe; the pause-check
  prologue at 0xE53550 matches `kIdPausePro`. Completeness of the 22 (no other user of the record array) rests on the
  contributor's capstone pass [community-verified].
- Cost: 0x99A4 - 0x4C74 = 0x4D30 = 19,760 bytes more C stack per nested interpreter activation; nothing on the heap.
  Not covered by a guard: a native stack overflow on the sim thread (1 MB reserved; `[ThreadStack]` ReserveKB=512 caps
  only exe threads that ask for no reservation, docs/66 §6; S3SS stack settings were not checked here). The stack watch
  line makes growth visible in ts3native.log.
- CI fixes on import: 22 zero rows in ts3addr-ea169.h and ts3addr-retail167.h (C2975, follow-on C2737 for `kIdSites`;
  ts3addr-check), the detour code compiled only on Steam (C4505 `IdPauseOk` unreferenced on table builds),
  `tools/ini-sections.json` Interp -> interpdepth.cpp (ea-ini zeroes [Interp] on EA 1.69).
- EA 1.69: SKIP at import (zero rows); mapped 2026-12-03, see §8.
- Test (Rodney 2026-12-03: one suite, one chain): `tools/harness/queues/v033-final-suite-1203.json` on `bugfix/v033-gate-fails-1203`, chain `v033-final-1203`: bp-rel-matrix-rc1119 + bp-wdasync-stuck-repro-rc1119 on set m1203d, each with Depth128 / DoorFast Mode=1 / version read-backs and 0 script errors.

## 8. EA app 1.69.47 rows (2026-12-03, `bugfix/depth128-ea169-1203`) [verified: static, no game run]

Method as docs/678 §10 and docs/537 §40.1: dumpbin listings of ves_exec on both builds (Steam `game-copy/bin/TS3W.exe`
`0xE53EB0-0xE59880`, EA `probe-out/ts3-ea169-file.exe` `0xE53F00-0xE598D0`), paired instruction by instruction.

- Both listings hold 7025 instructions; every EA instruction sits at its Steam address +0x50 (no exception, so the delta
  is uniform over the whole function, both `ret`s included: `0xE597D1` / `0xE5987E` -> `0xE59821` / `0xE598CE`).
- With 6-8 digit hex operands masked the two listings are identical. 206 instructions differ in raw bytes, all in an
  absolute operand (calls, globals, string / data pointers, 3 jump-table and 2 data-table bases); none touches ebp/esp.
  Every instruction with an ebp or esp operand is identical unmasked.
- Completeness on Steam (I-657-2, until now the contributor's capstone pass): the Steam listing has exactly 20
  instructions with an ebp displacement below -0x1A4 (all 20 rows below, -0x4C74 / -0x4C70 / -0x4C6C / -0x4C80) and one
  `4C74h` immediate (the frame size); with the limit that is the 22. By the identity above the same holds on EA.
- Each row's instruction bytes are identical on both builds (5, 6, 7 or 3 bytes, as `kIdSites` lists them). The pause
  check `0xE53550` -> `0xE535A0` (existing row) starts with the same 11 bytes as `kIdPausePro`; `GC_IS_INITIALIZED`
  has its row (`0x124D160`).

| Steam 1.67 | EA 1.69.47 | Delta | Evidence |
|---|---|---|---|
| `0xE53EB3` | `0xE53F03` | +0x50 | same instruction bytes |
| `0xE53ECF` | `0xE53F1F` | +0x50 | same instruction bytes |
| `0xE53F34` | `0xE53F84` | +0x50 | same instruction bytes |
| `0xE5405E` | `0xE540AE` | +0x50 | same instruction bytes |
| `0xE54068` | `0xE540B8` | +0x50 | same instruction bytes |
| `0xE5406F` | `0xE540BF` | +0x50 | same instruction bytes |
| `0xE543EA` | `0xE5443A` | +0x50 | same instruction bytes |
| `0xE543F1` | `0xE54441` | +0x50 | same instruction bytes |
| `0xE543F8` | `0xE54448` | +0x50 | same instruction bytes |
| `0xE543FF` | `0xE5444F` | +0x50 | same instruction bytes |
| `0xE544BA` | `0xE5450A` | +0x50 | same instruction bytes |
| `0xE544FA` | `0xE5454A` | +0x50 | same instruction bytes |
| `0xE54535` | `0xE54585` | +0x50 | same instruction bytes |
| `0xE56290` | `0xE562E0` | +0x50 | same instruction bytes |
| `0xE562A4` | `0xE562F4` | +0x50 | same instruction bytes |
| `0xE562F2` | `0xE56342` | +0x50 | same instruction bytes |
| `0xE5939F` | `0xE593EF` | +0x50 | same instruction bytes |
| `0xE59796` | `0xE597E6` | +0x50 | same instruction bytes |
| `0xE597C5` | `0xE59815` | +0x50 | same instruction bytes |
| `0xE597F0` | `0xE59840` | +0x50 | same instruction bytes |
| `0xE59841` | `0xE59891` | +0x50 | same instruction bytes |
| `0xE59872` | `0xE598C2` | +0x50 | same instruction bytes |

Code: the 22 rows are filled in `ts3addr-ea169.h` (and `docs/data/ea169-overrides.csv` for a table regen); the SKIP in
`ApplyInterpDepth` and the guard around the detour are retail-only now (`TS3A_RETAIL`; retail 1.67 rows stay 0, out of
scope), so the Steam and retail asi compile as before and `tools/ea-ini.ts` keeps `[Interp]` for EA. EA read-back: the
Steam OK line with EA addresses, `OK   interp depth ([Interp] Depth128): 128 frames per activation (was 63), C frame
0x99A4 bytes (was 0x4C74), 22 fields 0x00E53F03-0x00E598C2; pauses refused above depth 64`. Ledger docs/51 §658.
