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
  it checks and copies `IdLive` (EA's block with the patched field).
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
