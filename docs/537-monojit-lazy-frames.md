# docs/537: `[MonoJit] Direct`, lazy frames in the game, and the frame-reader gate (Mono compiler C6, C7)

Built 2026-11-06 on `feature/monojit-c6-c7` (base PR #291). ts3native 0.36.170, counters v909. Default off, not in a release, **never run in the game**. Everything below marked verified is source, disassembly or selftest; the dynamic half of the gate (§3) needs an in-game run.

## Summary

- **What it is:** the port of the host's lazy frames v2 (docs/207 §12.7) into `monojit.cpp`. A compiled call of a compiled method runs as a native call and skips EA's 209-233 instruction call path (docs/139 §8.2). No frame exists until the callee's first exit to an EA handler; a `ret` that never exited returns natively.
- **C6 census result:** 64 frame-handle sites in 31 places, **0 unknown readers**, and no EA reader is reachable from a lazy body [verified for the handle sites; inferred for indirect calls, §2]. Nothing shows C7 unsafe, so the port went ahead. C7 still cannot ship before `jit-reader-trap.json` passes.
- **Static coverage:** with the 11-name list only 2 call edges of the 96 in `docs/data/jit-call-edges.csv` became lazy, 0.54% of the calls of that table, and none with `DirectLeaf=1` (§5). §8 grows the list: 9 edges, 95.56%, and 1 edge, 69.61%, with `DirectLeaf=1`.

## 1. What was ported, what differs from the host

`native/monohost/monohost-jit.cpp` is the source and stays unchanged. Same block (`B_*`, 44 bytes), `EmitLazyCall`, `EmitLazyRet`, `JitLazyMat`, guard sites, two-pass emit, 768-byte position bound.

| Differs | Why |
|---|---|
| `DirectLeaf=1` is the default of `Direct=1`: leaf lazy bodies, no chains, no guarded callvirt | docs/223 §8 "narrow scope first". `DirectLeaf=0` is the host's v2 |
| `JitPreTransform` transforms only **listed** callees | nothing else gets a lazy body; the host's list is a test corpus |
| A killed method (a verify mismatch) clears its lazy cell and guard entries (`JitLazyOff`) | the host has no kill |
| Cells and guards are carved from the region's data part, 2048 + 1024 | no CRT heap on this path |
| `jitTrap*` stubs at the outermost call | §3 |

Not built: docs/223 §8 "Recovery" SEH around compiled code. Compiled code runs inside EA's frame and a fault there is EA's crash path, as with `Direct=0`. The per-method kill exists. "Valid chain head as fallback" holds differently from the text: a lazy call writes nothing, so the chain head stays the caller's valid frame and a reader sees a shorter, correct chain.

`Mode=2` works with `Direct=1`: pass 1 takes the lazy calls, pass 2 is EA's interpreter for the whole call tree (`outer` in `JitVerify`), so a mismatch names a lazy-frame bug [source read, selftest covers the two modes apart, not together].

## 2. Census (C6, static) [verified on Steam 1.67 unless marked]

`tools/ghidra/FrameReaders.java` (read-only, project `game-copy/ghidra`) lists every access to the handles, then `node tools/frame-readers.ts --census <prefix>` classifies them into `docs/data/frame-readers.csv`; a site with no class exits 1.

- **Handles:** TLS key `0x11F4160` (ThreadContext; +8 chain head), globals `0x11F4170` (current state), `0x11F416C` (records), the record array `ebp-0x4C74`, host fields `+0xBC8`, `+0xB84`.
- **Reach:** TLS gives a thread only its own context, so another thread can reach the sim thread's frames only through the two globals or the host. Those are read in `0xE534E0` and `ves_exec` only, plus the script host on the sim thread. Of 9 thread and callback entries (`0xF6F070`, `0xF49730`, `0x4DB220`, `0x9F0DE0`, `0x4E2E30`, `0x4E30A0`, `0xEBB500` APC, `0x5BFB90`, `0xB9C560`), none is a direct-call ancestor of a handle function.
- **Sim thread:** a lazy body reaches only `JitLazyMat`, EA's memcpy thunk, `_CIfmod`, memmove, `JitSatbStore`, `JitGuardFill`. None reads a frame. Every other EA code runs after an exit, and an exit writes the frames first. So no EA reader runs inside a window.
- **Inferred:** indirect calls are not followed by the ancestor walk. The 2613 sites that only match `[reg+0x13C/0x140/0x144]` are taken as other structs' fields unless a handle reaches them. A mod's icall is EA-side code after an exit, so the same rule covers it; a mod's native thread is what the trap's other-thread watch is for.
- **Our own tools:** `autledger.cpp` AsLgFrames, gcroots, the crash report, probe `/managedstack`, the sampler walk `ThreadContext+8`: they see a shorter valid chain across a lazy call, and callee time counts for the caller. `satb.cpp` reads the arena chunks, not the frames: the lazy bump is in `[chunk+8, top)`, so GC marking (`0xE69520`) sees the same words.
- **Host readers:** `0xD71CC0` (vtable data `0x108B7E4`) reads `rec[depth-k]` through `0xE534E0`; depth and records are EA's between calls, unchanged by a lazy call that returned.

## 3. Reader trap (C6, dynamic) [selftest; not run in game]

`[MonoJit] Trap=1` (needs `Direct=1`, `TrapEvery=1024`). One lazy call in N opens a window, from the outermost lazy call to its return or first frame write:

- **Poison:** `0xBADF0000 | slot` in the words of the dead record slots above the depth and their MonoInvocations, up to 8 slots. Live frames are not touched. Every poisoned word is written by `JitLazyMatC` or EA's push before a read, so a reader of an unwritten slot gets a pointer that faults. Selftest: after a materialize, no poison is left in the frame it wrote.
- **Debug registers** (no guard pages: the frames are on the sim stack): on the sim thread, the chain head, the depth, the next slot's `+4` and `0x11F4170`, read or write. On the other threads, every 5 s from `JitTick`: both globals, the last chain head and depth.
- **Counts:** a hit from compiled code (the site's own depth test) does not count. `jitTrapHits` = the rest. `jitTrapUnknown` = any hit in a window, or off the sim thread outside `kJitReaders` and ts3native. Log `jit trap: UNKNOWN|known hit ...` with module, thread and the stack's return addresses, first 64.
- **Gate:** `jitTrapUnknown` 0 and no `jit trap: UNKNOWN` line over `jit-reader-trap.json`, with `jitTrapWindows` > 100. A window hit needs `node tools/frame-readers.ts --log <ts3native.log>`, then a census row or a fix. The sampler job reads with `--allow-frida` (never for the sim thread).

`XcptLog` skips both the arm exception and the single steps (`JitOwnsXcpt`), as with `[GcRootCheck]` TailWatch.

## 4. Counters v909 (0x5C6C-0x5C97)

`jitDirect` (0, 1 leaf, 2 chains), `jitLazyBodies`, `jitLazySites`, `jitGuardSites` (both count a site per body, lazy and normal), `jitLazyCalls`, `jitLazyMats`, `jitLazyFrames`, `jitTrapOn`, `jitTrapWindows`, `jitTrapHits`, `jitTrapUnknown`.

## 5. Static coverage [measured on the host corpus's edge table, no game data]

`docs/data/jit-call-edges.csv`: 96 edges, 22.69 M calls, of which 21.8 M direct or class guard. Both ends in the 11-name list of `monojit-list.h`:

| Edge | Calls | Lazy? |
|---|---|---|
| `Dictionary.GetSlot` -> `GetPrev` | 98,173 | `DirectLeaf=0`; GetPrev's inner callvirt is not listed, so the frame is written at that call (1.50 per call) |
| `List.Add` -> `GrowIfNeeded` | 24,801 | `DirectLeaf=0`, same at its first inner call (0.11 per call) |
| `Array.Copy` -> `Array.Copy` | 24,942 | no: the callee has clauses |
| `Slots.GetParentId` (polymorphic) | 1 | no |

So `DirectLeaf=1` has 0 listed edges and `DirectLeaf=0` has 122,974 calls, 0.54% of the table, and those calls save the call path only up to the first inner call, where the frame is written anyway. The large edges (`Math.Min` -> `Single.IsNaN` 15.8 M, `GetPrev` -> `Equals` 4.7 M) have callers or callees off the list. Next step for gain: rows in `jit-hot` for those, with C5's templates. The body compiler's coverage itself did not change.

## 6. Queues and what a run must show

- `tools/harness/queues/jit-reader-trap.json`: `bp-jit-trap-chain`, `ip-jit-trap-chain` (repro `jit-reader-trap`, samplers off, the gate), `ip-jit-trap-samplers` (own off-thread readers).
- `tools/harness/queues/jit-verify.json`: `bp-jit-lazy-chain`, `ip-jit-lazy-chain` (`Mode=2 Direct=1 DirectLeaf=0`).
- All need `game-copy/ts3native.asi.jitall` (minCounters 911, updated from `.jit2` 2026-11-06). Order: trap, then verify, then a clean night (docs/527 §6). `jit-ab` is parked (2026-11-06, Rodney): no timing job, the compiler is measured statically, and no `Direct=1` gate reads it.

## 7. Open

- No game run, so `JitPreTransform` (`IlpXform` on a listed callee) and every real opcode path of the lazy sites are host-proven only.
- `kJitReaders` ranges are wide (the script host, all of `ves_exec`): a new reader inside them counts as known off the sim thread.
- `DirectLeaf=0`'s `jitLazyMats` per call is the number to read first: a body that always materializes pays the block and the frame.

## 8. The list for lazy frames (2026-11-06, feature/monojit-all)

Both gates below hold for host and game; the code is a copy, as with the rest of the port.

**The `lazyOk` gate.** It was a speed rule: a `K_EXIT` position anywhere meant no lazy body, because a hot exit costs the block plus the frame. A position whose straight run ends in `throw` (`JitMarkCold`: walk back from `throw`, stop at `ret*`, a branch, `switch`, `leave`, `end*`) no longer counts [verified: source; host corpus]. Such an exit is the same exit as a null or bound exit: `EmitExit` in a lazy pass writes the frame first, then EA's handler runs and the native call is abandoned. A hot path can branch into the run, but the run still ends in the throw, and a compiled method has no clauses, so nothing resumes in the lazy body. New corpus case `JitKI.Cold`: a list and a dictionary change under the enumerator, `VerifyState`'s throw block runs from a lazy `MoveNext`.

**The float compares (group bit 256).** The 25 forms of docs/221, `ceq/cgt/clt(.un).r8` and `b*.r8(.s)`: `fucomip` without EA's two `_isnan` calls, the spec's `fcmp` and `REL` as they are [emu: 49,152 cases, docs/221, the spec's bytes, not our emitter's; host: corpus `CmpR8`, new `CmpR8V` over the R8 patterns incl. NaN, ±0, inf; selftest: `ceq.r8`, `blt.r8.s` on NaN]. The reason for §16.3's drop of `Math.Min` and `Single.IsNaN` is gone: `IsNaN` ran 15.1 M `ceq.r8` exits, now 0.

**The rows.** `tools/jit-hot.ts`: `DROPPED` is gone; `LAZY_ROWS` lists 11 callees that are below the 1.0 ms/s cut or not sampled, with the exit rule kept and the threshold waived; `--emit-native` walks every assembly of a merged `Enumerator` frame and every nested type of that name. `--coverage <count log>` prints the table below. The host logs `jitlazy leaf|chain <name>` per lazy body.

| Static coverage, `docs/data/jit-call-edges.csv` (96 edges, 22.69 M calls) | Before | After |
|---|---:|---:|
| Listed methods / bodies | 14 / 17 | 27 / 58 |
| IL bytes | 1,505 | 3,729 |
| Sampled self time on the list, of 177.3 ms/s | 55.3 | 66.0 |
| Held back at 1.0 ms/s | 48.7 | 41.7 |
| `DirectLeaf=0` edges, calls, share | 2, 122,974, 0.54% | 9, 21,683,082, 95.56% |
| `DirectLeaf=1` edges, calls, share | 0 | 1, 15,793,600, 69.61% |

[measured, host only] The table is the host's bench: `Math.Min` -> `Single.IsNaN` is 69.6% of it and only 1.1 ms/s of sampled game time. Read the sampled row for the game, the edge rows for the mechanism.

**`DirectLeaf=1`.** Fixed, 1 edge. Other edges stay chains: `IEquatableOfT.Equals` and `GetSlot` make an inner call, so `DirectLeaf=1` gives them no lazy body by rule (`--coverage` prints each row). `GetPrev` -> `IEquatable.Equals` (4.74 M) needs `DirectLeaf=0`.

**Not moved.** `Enumerator.get_Current` 5.5 ms/s: `newobj` of `KeyValuePair`, a value type, 0.6 per execution, plus `ret.vt`, which never gets a lazy ret. `Array.Resize`, `Array.Copy`: `Array.FastCopy` and `GetLowerBound` can raise. `GetComponent`, `get_Parent`, `GetObject`, `get_LotCurrent`, `ElapsedTimeInMinutes`: `castclass`, `ldtoken`, `ldind.r4`, `sub.r8`, native calls. `Math.Max`: the `long` overload's `bgt.i8.s`.

**Check** [host, feature/monojit-all]: corpus 206 cases, 0 differ, 0 unstable, lazy frames on and off; per-call verify ok 33,593 and 33,528, mismatch 0, abandoned 1,562 and 1,553. ts3native selftest ok. `M5-concurrent-noalloc` and `M5-n2m-private` fell to 26-29 main passes under `MONOHOST_JIT=verify MONOHOST_JITLAZY=1` from 421 (`jit=on`: 404, wrong results 0 every time): verify snapshots each call of a method the workload now calls a lot, so their bar is 4 per round under verify. `GM4-sweep` fails in every run of this tree, base included, with 3 overriding types, before any change of this lane (game-copy sweep, not the compiler; not checked on plain master). Ledger §436.

## 9. S4: inlining (2026-11-06, ts3native 0.36.172, off by default)

`[MonoJit] Inline=0|1|2`, host `MONOHOST_JITINLINE`. The host's inliner of docs/207 §8 is ported, the game's copy is the same text. Off with `Inline=0`; no opcode, table or list change.

**Tier 1 was dead code.** The host tested `cmp [transparent_proxy_class], 0; jne slow`: that class is always set, so every inlined site took its slow path, and all earlier "corpus clean with the inliner" results said nothing about the inline body [verified: 0x01220EC0 holds the class, `EmitLazyCall` compares it with the receiver's class]. The test is now the receiver's class against it, as EA's call path does. A count run shows the fast paths run: 158,368 on the corpus.

**Also fixed.** `ldfld.r4` has width 7, added after the inliner, and only 6 was refused: such a getter would have returned raw float bits. Refused now. Mint inlines plain `ldthis; ldfld; ret` getters itself at transform, so these never reach the inliner [inferred: `JitIN.V` and `F` appear in neither log row].

**The site.** All tests run before any write, so each leaves EA's call path from the same state: `this` null, remoting class, ForceJIT (`0xE5637D`, as lazy sites), frame does not fit the arena chunk, and at tier 2 a null base. The high dword of EA's return copy is read after the body now. The callee must be compiled: its IL passed the hash gate, so a game update or a mod's replacement cannot be inlined. `JitPreTransform` runs for `Inline` too, so a listed callee compiles before its caller.

**Tier 2.** `ldfld` on any base, `ldind`, `ldlen`, a value-type `this` (`call`, `con.call`). No store, no branch, no call, nothing 8 bytes wide, up to 12 instructions. A body with a store stays a call: `Dictionary.set_Count`.

| Host corpus, 207 cases | Sites inlined | Refused | Corpus differ | Per-call mismatch |
|---|---:|---:|---:|---:|
| `Inline=0`, lazy off | 0 | 0 | 0 | 0 |
| `Inline=1`, lazy off | 3 | 241 | 0 | 0 |
| `Inline=2`, lazy off | 51 | 245 | 0 | 0 |
| `Inline=1`, lazy on | 3 | 384 | 0 | 0 (corpus), 1 `kept -1` in the bench, §11 |
| `Inline=2`, lazy on | 87 | 384 | 0 | 0 |

[measured, host] A lazy pass counts a site twice. New corpus case `JitKIN.Run`: tiny getters, a null at each base, value-type `this`, a hiding method. Selftest `TestMonoJitInline`: value and high dword, null, remoting class, ForceJIT, no room, null inner base, tier 1 refusals, `ldind`, `ldlen`, `con.call`.

**Coverage in the game:** `List.get_Capacity`, `Int32.Equals`, `Int32.GetHashCode` are listed and inline; the 19 accessors of docs/207 §9 mostly call out, branch or store, and their corpus rows stay as they are. Most refusals are size: `GetPrev`, `GetSlot`, `DoHash`, `GrowIfNeeded`. The gain is small unless the list gets more tiny callees. No game run yet. Counters v911: `jitInlined`, `jitInlineNo`.

## 10. S5: frame-free exits and clauses (2026-11-06, off by default)

`[MonoJit] Wide=1`, host `MONOHOST_JITWIDE=1`. Group bit 512, added to `Groups` only by `Wide`: with `Wide=0` no table row and no refusal changes.

| Template | Source | Check |
|---|---|---|
| `add/sub/mul/div.r8`, `neg.r8`, `conv.r4.r8`, `conv.r4/r8.i4/i8` | docs/221 table, x87 as EA | emu 49,152 cases on the spec bytes; corpus `Add/Sub/Mul/Div`, `NegR8`, `ConvR4R8`; selftest |
| `conv.i1/i2/i4.r8`, `conv.u1/u2.r8` | docs/221, `cvttsd2si`; signed forms only when `[0x1234374]` is set at compile time | corpus. The flag read 0 in the host: `conv.i4.r8` stays an exit there, so the template has **not run** |
| `conv.u4/i8/u8.r8` | `fisttp` for the chop and `_ftol2`, needs SSE3 | C10 below; corpus `ConvU4R8`, `ConvI8R8`, `ConvU8R8`; selftest incl. NaN |
| `ldind.r4/r8`, `stind.r4/r8` | x87, Satb barrier; a null exits, the fault stays EA's | selftest, new corpus `JitKI.Wide` |
| `ldstr` | `0xE56135`: slot = `items[w1]` | selftest, corpus |
| `ldtoken` | `0xE57A11`: slot = cursor, `[cursor] = items[w1]`, cursor += 8 | selftest, corpus |
| `castclass` | `0xE56449`, `EmitIsinst`'s tests; null passes, a failed test exits and EA throws; remoting and array classes stay exits | selftest, new corpus `JitKI.CastS`, `CastI` |
| Methods with clauses | the host's way: normal body, no lazy body, `verifyOk` false, so not verified per call | corpus only |

**`box` not built.** It allocates: a collection under an unwritten lazy frame is outside the census of §3, and the exit cost in a normal body is small. **No list rows for clause methods:** the switch lets a listed one compile, none is listed.

**C10** [measured: i7-11800H, `tools/emu/fisttp-check.cpp`]: `fisttp q` against `fnstcw; or 0xC00; fldcw; fistp q`: 600,465,607 inputs (specials, 8,193 neighbours each of ±2^31, 2^32, 2^63, 2^64, 300 M random bit patterns, 300 M in the integer range), 154,569,941 integer-indefinite results, 0 differ in value, exception flags or stack top. One CPU. Not compared with EA's `_ftol2` itself; the corpus covers `conv.i8.r8` and `conv.u8.r8` through the real handlers.

| Host, `--count`, lazy on | `Wide=0` | `Wide=1` |
|---|---:|---:|
| Native ops, static | 14,667 | 14,839 |
| Exit sites, static | 2,002 | 1,830 |
| Lazy bodies | 594 | 633 |
| `mul.r8` + `add.r8` + `sub.r8` exits taken | 58,226 | 0 |

[measured, host] Exits taken do not fall overall (13.30 M, 13.44 M): more lazy bodies mean more lazy `ret` exits counted, the bench is not the game. Accessors of docs/207 §9: `GetComponent` keeps `callvirt`, `ret`, `call` and loses `ldtoken`, `castclass`; `get_LotCurrent` loses `castclass`; `SimClock.ElapsedTimeInMinutes` loses `ldind.r4`, `sub.r8`, `stind.r4`.

Corpus, 209 cases: 0 differ, 0 unstable, per-call mismatch 0: `Wide=1` lazy off and on, `Wide=1 Inline=2` lazy on. Not run: `Wide=1 Inline=2` lazy off. The list is unchanged: `tools/jit-hot.ts` judges rows with `Wide=0` exits. No game run. Counters v911: `jitWide` sites compiled (a lazy pass counts again), `jitWideNo` left as exits for a missing flag or class.

## 11. The verifier's `kept -1` mismatches (2026-11-06)

F4's host loop (`tools/monohost-stress.ts --arms jit,subjit --bench 300`, docs/139 §4.4, I-430-7) found rare `jit verify MISMATCH` lines with `kept -1`: 11 lines in 8 runs, 10 of them this shape, stock included. The corpus runs of this lane showed none, then one run of §9 did.

**Cause [verified: logged, host].** A free GC cell sits in the entry snapshot. A stale word in the graph reaches a cell, and the cell's word 0, the free-list link, reaches the next one. `JitKeepNew` skips any address the entry snapshot holds, so what pass 1 allocates in that cell gets no kept copy, and pass 2 allocates the next cell of the list. The two words differ and `JitAllocEqual` has nothing to compare. Each logged line, with the mismatch now printing the compiled word's region: `region-of-compiled 1308 word0 0D9892A0 now 0D9892A0`, interpreted `0D9892A0`, `gc 1093->1093`. So the compiled pass's object is a region of the entry snapshot, its entry word 0 is the very address the interpreted pass got, and no collection ran in the call. 12 of the 13 lines of the loop below have that shape.

It is the verifier, not compiled code: the bench checksum and the corpus stay right in every run. It matters in the game: under `Mode=2` a mismatch switches the method off and fails the `jit-verify` gate.

**Fix.** `JitFreeCell` (word 0 is 0 or a GC address, a vtable never is): `JitSnapRef` leaves such a cell out, in host and game. A raw GC block with a pointer in word 0 goes with it: managed code does not see one as an object, and a byref into a block is not touched by the test. The restore no longer writes old links into cells either.

| Host loop, `selftest`, 3 workers, bench 1, `kept -1` fix as the only difference | Runs | Runs with a mismatch | Lines |
|---|---:|---:|---:|
| Before the fix | 20 | 7 | 13 |
| With the fix (1.0-1.2 M cells left out per run) | 20 | 0 | 0 |
| Final build, plain verify | 12 | 0 | 0 |
| Final build, lazy, `Inline=2`, `Wide=1` | 12 | 0 | 0 |

[measured, host] No other check failed in these 64 runs (`GM4-sweep` ignored, it fails in every run).

**Not explained** (later: the game's `List.GrowIfNeeded` line and a sweep fix, §15). 1 of the 13 lines is `kept -1` on `List.GrowIfNeeded` with a compiled word that is not in the snapshot: a new 512-byte array got no kept copy for another reason, 1 run in 20 before the fix, 0 in 44 after. 1 host run without the fix faulted in the `M1.3` `.cctor` sweep (21 faults, `strnlen` on a bad name, then a jump into data); not seen again in 64 runs, of which 20 without the fix. A restore writing an old link into a cell allocated since could do it [inferred]. The `Single[]` word of I-430-8 did not repeat: 0 of 64 here, no fusion arm run with the fix. F4's `tools/monohost-stress.ts` reads the log when monohost's launcher exits, while its child still runs, so a run's count can come from a partial log or the file can be busy; these loops waited for the child.

`C5`'s `JitLiveBytes` does not fix this shape: it limits the bytes compared in a region that holds the arena, and the `kept -1` regions are `Slot[]` objects. It can only explain the `Array.Resize` line, region 3 of 2048 bytes with no class: F4's branch has no `JitLiveBytes`.


## 12. First game run: the trap hid the agent mailbox (2026-11-06, ts3native 0.36.174, pair `mono1106c` with §13)

`bp-jit-trap-chain` on `mono1106` failed with `agent answering: not reached within 300 s`. The game was fine; the harness could not reach it.

**Cause [verified: logged].** `JitTrapArmOthers` armed every other thread, Frida's script thread too (thread 50552, start `frida-agent.dll+0xc1e00c`, thread start addresses read in the running job). The chain head and the depth lie in the 369 MB GC-heap range that also holds the 1 MB mailbox array (`0x7FFF64C8` and `0x8003A840` in the next run; range `0x7FFF0000`, mailbox `0x86BC0010`). The mailbox scan (`findMailbox`, `tools/probe/agent.js`) reads through that range. On a failing start `Memory.scanSync` threw, the old bare `catch` skipped the range, and the mailbox was never found: with scan logging added, `/agentstatus` showed `0x7fff0000 +369098752: single-step triggered` and no address. In the other run of the same build the scan got through, and the same reads landed in `JitTrapVeh` instead: 8 `jit trap: UNKNOWN hit ... frida-agent.dll`, which fails the gate on its own. Which handler takes the single step is not read from Gum's source [inferred].

**Suspects ruled out [measured, one load each].**

| Arm, same `mono1106` pair, BP Spring | Agent answers | World load |
|---|---:|---:|
| `MonoJit.Enabled=0` | 46 s | ok |
| `Direct=1 DirectLeaf=0`, `Trap=0` | 45 s | ok |
| `Trap=1 TrapEvery=64`, scan got through | 45 s | 27 s |
| `Trap=1 TrapEvery=64`, scan failed | never | not started |

So no startup regression in master, no slowdown from the windows or `TrapEvery` at load (374,361 windows 5 min after launch, 0 faults), no hang at agent startup. The first run's main menu and its 81,646 windows were normal: only the first agent command was missing. The 8 `crash|exception` lines of the failing log are 5 first-chance exceptions (`spfileq.dll`, `setupapi.dll`, two C++ throws) found in every baseline log, plus 3 header lines.

**Fix [verified: 0 frida-agent hits and the agent at 45-46 s in 2 runs].** `JitTrapArmOthers` leaves out threads whose start address is in `frida-agent` (`JitTrapProbeThread`) and logs how many. Game, mod and ts3native threads are armed as before, and the count rules are unchanged: `jitTrapUnknown` and the `UNKNOWN` log rule still gate. Frida hook code on a game thread still counts. `tools/probe/agent.js` keeps the failed range in `lastScan` (`/agentstatus`, also once the mailbox is found).

**Limit.** A read by Frida's own thread is no longer seen, so `ip-jit-trap-samplers` cannot show the probe's stack walks as hits. A sampled stack is the probe's own view; the gate is about game code.

`jit-reader-trap.json` now has `stopQueueOnFail`.

## 13. Second round: dead slots counted as readers (2026-11-06, ts3native 0.36.175)

With Frida out, `bp-jit-trap-chain` on the 0.36.174 build failed with `jitTrapUnknown` 71, 0 window hits. Only 9 of the 71 were logged, because the 5 s arm line shared the 64-line log budget. All 9 are one watched address, `4391AA48`, in `ntdll`, on two game threads, with `RtlLeaveCriticalSection+0xB0` or `RtlEnterCriticalSection+0x63` on the stack, called from TS3W `0x4E3FA5`.

**Reading.** The other threads' last-window chain head and depth belong to one interpreter run, and they stay armed up to 5 s after it. A task state is `GC_malloc(0x150)` and is freed with the task; `runtime_invoke`'s state is on the sim stack, and `0xE59FD0` can alloca a temporary ThreadContext [verified: disassembly, docs/119 §11, `CanYield` note in ts3native.cpp]. After the run that address is other memory. The nine hits are contended critical-section paths, so `4391AA48` was a lock or a wait block by then [inferred: the address was not dumped, and the same pattern did not come back].

**Rule.** A lazy call runs in the innermost ves_exec state, the one in `0x11F4170`. So a hit off the sim thread on a per-run address, while the armed state is not current, is logged as `known ... state not running` and counts in `jitTrapHits` only. Hits on the two globals, hits while the state is current, and every sim-thread hit are judged as before. **This is a narrower count than §3:** a thread reading a task's frames while that task is parked is no longer unknown; those frames were written by EA, no lazy call is out.

The premise holds in the log: every arm line prints windows whose state was not current, 0 of 106,597 in the 8 lines of the passing run. The arm line has its own log budget now, and a hit line prints the armed state.

| `bp-jit-trap-chain`, BP Spring, 10 min | Windows | Hits | Unknown | Faults | Result |
|---|---:|---:|---:|---:|---|
| 0.36.174 | not read | 71 | 71 | 0 | FAIL |
| 0.36.175 | 1,064,230 | 0 | 0 | 0 | PASS |

[measured] The dead-slot rule did not fire in this PASS run (hits 0), so it cannot be what passed it. It fired in the later runs below.

**Later runs (§14):** the rule fired in every job with hits: 14, 1, 8, 24 and 32 hits, each with the watched address at exactly armed state `+0x140`, in `ntdll`, called from the same TS3W `0x4E3FA5` path, off the sim thread. Each one is paired with a known hit in ts3native on `011F4170`: the rule's own read of `*g_curState` on a thread that watches that global [inferred from the pairing: same count, same thread, the eip was not mapped]. Harmless, counted in `jitTrapHits` only. The states sit in the 0x43xxxxxx range, the sim stack in the hang dump (`esp` 0x43969E68), so the reused memory is the sim stack [inferred: stack bounds of those runs were not read].

**Decision (Rodney, 2026-11-07):** the dead-slot rule is kept as written.

## 14. Third round: hang in the samplers job, Frida's exception lock (2026-11-06, ts3native 0.36.175)

`jit-reader-trap` on mono1106c: `bp-jit-trap-chain` and `ip-jit-trap-chain` PASS. `ip-jit-trap-samplers` hung 20 s into the managed sampler: `agent not answering for 61 s`, kill dump, queue row CRASH. No crash report, no game exception: a deadlock. The queue reran the job as `noisy machine` and the rerun passed; that says nothing about the hang.

**Evidence** [verified: `probe-out/dumps/ts3w-47076-20261106T092706.dmp`, read with a throwaway minidump parser]:

- Sim thread 50560 sits inside Frida's `KiUserExceptionDispatcher` path (`frida-agent.dll+0x66794`), two instructions after the return of a lock call, on the trap's own `RaiseException(0xE0503909)`, record at `0x4396AAE0`.
- The lock is `0x04BAA76C`, an SRW lock: the sim frame holds that pointer at `esp+0x18`, the word is `0x01E3EE43` (locked, waiters queued, first wait block on thread 48760's stack).
- Thread 48760 (a game thread in its own exception dispatch) and thread 44560 (Frida's JS thread, `frida-agent.dll+0x8843A` to `+0x66668`) both wait on it, `edi` `0x04BAA76C` on both.

**Cause.** `interpFrames` (the managed sampler) suspends the sim thread and reads its frames with Gum memory reads. Gum takes its exceptor lock for a read's fault scope, and the sim thread takes the same lock on every raised exception. Suspended while holding it, the sim thread never lets go, and the JS thread that would resume it waits for it. That Gum's reads and default `NativeFunction` calls are what take the lock, and that the sim thread was suspended (the dump lists suspend count 0 for all 156 threads), are [inferred]: the JS stack was not mapped to Gum symbols. Trap=1 is what opens the window, about 2,000 raised exceptions per second on the sim thread, so normal runs do not see it [inferred]. `threadStack` (`/simstack`) had the same risk through `CTX.writeU32` and its `NativeFunction` calls.

**Fix** (`tools/probe/agent.js`, probe only, the pair stays mono1106c). Between `SuspendThread` and `ResumeThread` nothing uses Gum: `SuspendThread`, `ResumeThread`, `GetThreadContext` and a new `ReadProcessMemory` run with `exceptions: 'propagate', scheduling: 'exclusive'`, results land in a buffer read through `ArrayBuffer.wrap`. `threadStack` writes the context flags before the suspend and reads the registers after the resume.

| `ip-jit-trap-samplers`, IP Spring, 10 min | Windows | Hits | Unknown | Faults | Managed samples, non-empty | Result |
|---|---:|---:|---:|---:|---:|---|
| old agent, first try | 107,083 | 0 | 0 | 0 | none | HANG 20 s into the sampler |
| old agent, queue rerun | 1,230,163 | 16 | 0 | 0 | 887, 640 | PASS |
| new agent, run 1 | 1,270,788 | 48 | 0 | 0 | 885, 637 | PASS |
| new agent, run 2 | 1,338,250 | 64 | 0 | 0 | 887, 608 | PASS |

[measured] The new agent's samples match the old ones: depth 14.0 against 14.8, the same top methods, 876 against 872 sim stacks, 0 sim samples lost. The hang came once in 2 Trap=1 sampler jobs on the old agent, too rare for 2 clean runs to prove the fix on their own: the dump shows the mechanism, the runs show the new windows work.

## 15. `List.GrowIfNeeded` `kept -1` in the game: dead cells in the snapshot (2026-11-06, ts3native 0.36.178, asi `mono1106d`)

`jit-verify` on mono1106c: `bp`, both `ip` and `sv` jobs each log one `jit verify MISMATCH List`1.GrowIfNeeded: region 3 (24 bytes, class List`1) at +4 ... kept -1 size 0/48`, at the same log line during the load. Region 3 is `this`, +4 is `_items`. The interpreted word is a fresh length-4 array (capacity 0 to 4), the compiled word 48 bytes above it, so both passes allocated. The method then runs interpreted for the session. `bp-jit-verify` still read PASS: the load falls before the job's `/native` before snapshot, and no job had a rule on the log.

**Verdict: the verifier, not the compiled code.**

- **Compiled growth is right [verified: host].** New corpus case `List growth: size, version, capacity, elements` (`int`, `ulong`, `ObjectGuid`, `string`, `object`; new list, doubling, capacity argument, `AddRange`, `Insert`, `Capacity =`; `_version` read by reflection): 211 cases, 0 differ, per-call mismatch 0. The hash leaves the array's identity out.
- **Cause [verified: host, logged, then reproduced to a fault].** `JitFreeCell` (§11) sees only swept cells. A dead cell of a block not yet swept still holds its vtable, so a stale word brings it into the entry snapshot as an object. The pass's first allocation sweeps the block: the new array lands in a cell `s0` holds, `JitKeepNew` takes it for an old object and keeps no copy, which is `kept -1`. Other cells of that block are now on the free list, and `Restore` writes their old vtables over the links. The next allocation from that list pops the vtable's address.
- **Repro.** Case `List growth into dead cells`: a stale word names dead 512-byte arrays of mixed blocks (an all-dead block is freed at once and never reaches this), and the case drains the swept cells so that the growth is the allocation that sweeps. Run it alone (`MONOHOST_JITCORPUS_FROM=139 MONOHOST_JITCORPUS_TO=139`): the corpus's per-method verify cap (2048) is used up before case 139 in a full run.
- **The game's own line was not this: §16.** It was [inferred] to be this; `mono1106d` refuted it. The host logged the new array in a snapshot cell 11 times and the vtable-over-link state, then faulted at `0xE4C223` (`GC_ea_alloc_unmark`) with a null block header, so it never reached a `kept -1` line. The game's line does not say whether the word was in the snapshot; `mono1106d` prints `compiled word in entry snapshot`. The game is more exposed than the host: its sweep is spread over frames (docs/13 Q3), and the load allocates hard between them.

Ruled out in the host only: the kept set filling (host peak 149 KB of 1 MB, 0 dropped; wrong for the game, §16). Also a free cell (§11), a method that did not grow (the two addresses are one size class apart, as two allocations are).

**Fix.** `JitSweep` before each snapshot, host and game. It does what EA's per-frame step does at `0xE49F60`, disassembled: if a sweep is pending (`[0x11F2F94]`), run the owed finish `0xE49A50` when `[0x11947E4]` != -1, `GC_reclaim_all(NULL, 0)` `0xE50380`, clear the flag. It stands off while a mark runs or GC is disabled (`[0x11F30A8]`), and takes the `[MonoThread]` lock when one exists: the first try, without the lock, crashed in the host's M5 test with the worker allocating. `[MonoJit] Mode=2` only; a stall at the first verified call after a collection, nothing in a shipped mode. No allow entry: an allow rule would have hidden the free-list damage. The sweep stays for that fault; it did not end the game's line.

| Host, `MONOHOST_JIT=verify` | Repro case alone | Stress `--arms jit --bench 1`, 3 workers |
|---|---|---|
| Before the fix | fault at `0xE4C223` in the compiled arm | 6 runs, 0 mismatches, 2 with the `M1.3` `.cctor` faults |
| With the fix | 2 runs: 2640 verified, 0 differ, 0 mismatches | 12 runs, 0 mismatches, 0 `M1.3` faults |

[measured] One stress run with the fix failed `AS-G-A2` (main passes 198), the timing bound of docs/139 under 3 workers. `GM4-sweep` fails in every run, as in §11. **Not solved:** the `M1.3` faults of §11. They came in 2 of 6 runs before the fix and in 1 of 15 with it (the 12 stress runs, 3 single runs), so the free-list damage is not their whole cause. Both logs show the same stack: `strnlen` on a bad name under `0xE6F8C1`.

**Queue.** All 8 `jit-verify.json` jobs get `logForbid {"jit verify MISMATCH": 0}`, with no allow entry. A `jitMismatch` delta rule misses a load-time mismatch, the four lazy rows' rule included. Running the queue on mono1106c fails at the first job until it is repointed. `mono1106d` is registered, in no queue yet; fixes package stays `mono1106c`.

## 16. The game's `GrowIfNeeded` line: a full kept set (2026-11-07, ts3native 0.36.179, asi `mono1106e`)

`bp-jit-verify` on `mono1106d` failed on the same line, and the field §15 added names the cause [verified: logged, `...-bp-jit-verify-1550-ts3native.log:649`]: `compiled 81FD0660 interpreted 81FD0630; kept -1 ... compiled word in entry snapshot 0, kept n 2048 used 156316`. Not a dead cell: the set of kept copies was full at `JIT_NEW_N` = 2048 objects. The zero words in the line are the missing copy, not memory.

**Deep compare already existed.** `JitAllocEqual` compares two objects allocated in the passes by class, length and elements, bounded at 3 levels. It never ran here: the compiled word had no copy, and a word with no copy fails closed.

**Cause.** `JitKeepNew` went through the regions in order and walked each changed word depth first. It cannot tell a new object from an old one the entry graph did not reach, and the callee area comes before `this`. Which word filled the game's set is [inferred], not logged: an old object's graph left in a callee frame, or a local.

**Fix.** `JitKeepPass`, host and game. The first round takes every compared word that changed, heap regions and the return value before the frame. The second follows those copies breadth first, to the same 3 levels. The callee area is skipped: it is never compared. `over` counts words lost to a full set and goes on the mismatch line. A lost word still fails: no compare was relaxed.

Limit: a new object nested inside a kept one can still lose its place to a flood in the same call. That reads as a mismatch with `over` > 0, a false failure, never a false pass.

| Host, case `Kept set flood` alone, 64 calls | Verified | Mismatch |
|---|---:|---:|
| Before (a local names 3000 old arrays, the heap gets a new array) | 0 | 64, `kept -1`, the game's shape |
| After | 64 | 0 |
| After, negative control: one element flipped in the kept copy (one-off build) | 0 | 64, `first differing word 5` |

**Second fix, same compare.** The full corpus with these cases gave 13 `List.Add` mismatches, `over` 0, kept copy present, first difference past the elements: an `int[4]` in a 48-byte cell, and the compare assumed 8-byte elements because they fit. The corpus runs with `GC_malloc_atomic` as it is, so that slack is stale. `JitAllocEqual` now reads the element size at `MonoClass +0x5C` [measured: `Int32[]` 4, byte enum 1, `ulong` enum 8, references 4] and stops at the last element. A different length still fails. The `GcLock` row needs no slack note any more.

[measured] The host's flood mismatch is on the frame word, the game's on `this`. Full corpus: 212 cases, 0 differ, per-call mismatch 0 (13 before the second fix).

## 17. Real inputs for the host: capture in game, replay in the host (2026-11-07, ts3native 0.36.182, asi `jitcap1107`, no game run)

The host corpus calls listed methods with arguments we wrote. The game calls them with Sims, lots and half-built lists. Rodney's decision 11-07: close that gap by sampling real calls and running them in the host, interpreter against compiled, the way `JitCorpus` does.

**Capture, `[MonoJit] Capture=1` (`native/ts3native/monojit-capture.h`, off by default, not for players).** Keys: `CaptureFile` (required), `CaptureFirst=8`, `CaptureReservoir=8`, `CaptureDepth=4`, `CaptureObjs=256`, `CaptureBytes=65536`, `CaptureObjMax=16384`, `CaptureBudgetUs=2000` per second, `CaptureMaxMb=64`. At word 0 of a compiled method (`JitEnter`, a cold branch behind `g_jcOn`) it samples the first N calls per method, then a reservoir of R slots. A sample is `this`, the raw argument slots, a breadth-first walk of the objects those words name, and the static fields the method's mint code loads. Objects are raw bytes plus a class name; as in `JitSnapGraph`, a word that is the start of a GC object counts as a reference, so strings, arrays, boxed values and cycles need no typed code.

Sim-thread rules: memory comes from one `VirtualAlloc`, no GC allocation, no suspend, no call into EA's runtime, no save data. Every walk is bounded and SEH drops a sample that faults. Each skip is counted by kind in the `jit capture:` line (budget, buffer room, file full, faults, cuts, no class, free cell, outside the frames, static skipped). The file is written from `JitTick`, and every write ends on a record, so a killed game leaves a readable file. A word naming an object past a bound is zeroed in the copy, so no game address reaches the replay; `cuts ... (n not listed)` counts those past the 512-row cut list. No counter was added, so `docs/registry.md` has no new slot.

Only calls through `JitEnter` are sampled: the queue runs `Mode=1 Direct=0 Inline=0`, and with Direct or Inline on the startup line says their calls are not sampled.

**Replay, `MONOHOST_JITREPLAY=<file>` (`native/monohost/monohost-jitreplay.cpp`, `JitReplay.cs`, `tools/jit-replay.ts`).** `tools/jit-replay.ts --capture <file> --out <text>` applies the reservoir rule and writes one text input per kept sample. `JitReplay.cs` resolves each type and method against the `game-copy` DLLs, allocates objects without constructors, and the host writes the captured bytes into them with pointers remapped. Each input runs warm once, then twice interpreted and once compiled, on restored bytes; the arms compare result, heap hash over the rebuilt objects and exception type. Two interpreted arms that disagree are `unstable`, not a difference. Captured statics are set for the call and restored after it. Inputs that cannot be rebuilt are skipped and counted per method with a reason (`jit replay reason ...`): delegate, reflection object, thread, native pointer field, multi-dimensional array, type not in `game-copy`, value parameter refused or null, generic method whose argument type is unknown.

Capture data is game state: `*.jitcap` and `probe-out/` are git-ignored, and only the tool and `native/monohost/jit-replay-fixture.json` (hand-made, no game data) are committed. Queue validation refuses a `MonoJit.CaptureFile` outside `probe-out/`.

**Dummy before the game (probe safety).** The same capture code runs in the host over the corpus (`--capture-corpus`), so the walk has met a real GC heap, real metadata and the real entry path. `TestMonoJitCapture` in the selftest covers fake metadata, the vtable identity check, the sampling arithmetic, a faulting sample and the file header.

Layout facts found on the way [verified in host dumps]: MonoGenericClass +0 class inst, +4 container; MonoGenericInst +4 argc, +8 pointer to the arguments; MonoClassField +0 type, +8 offset, +0xC name, +0x14 parent. The first guess (+4 name) gave `statics 0, skipped 32`.

| Host run (`node tools/jit-replay.ts`) | Inputs | Ran | Differ | Unstable | Skipped | Per-call verify |
|---|---:|---:|---:|---:|---:|---|
| Fixture: cycle, string, array, null, static, exception, delegate, missing type | 7 | 6 | 0 | 0 | 1 | ok 5, abandoned 1, MISMATCH 0 |
| Corpus capture, `--mode verify` | 4144 | 4005 | 0 | 0 | 139 | ok 187711, abandoned 518, MISMATCH 0 |
| Same, `--mode on` | 4144 | 4005 | 0 | 0 | 139 | off |
| Same, `--mode verify --lazy` | 4144 | 4005 | 0 | 0 | 139 | ok 187445, abandoned 262, MISMATCH 0 |
| Negative control: one bit flipped in a rebuilt object before the compiled arm (one-off build) | 3597, stopped on a fault | 3486 | 1467 | 0 | 110 | MISMATCH 0 |

[measured, host] Corpus capture: 212 cases, 0 differ with capture on; 7822 samples, 25105 objects, 2718 KB, 0 faults, 0 no-class, statics 579 (2 skipped); cost 19-25 ms in total, worst sample 1.1-1.3 ms. The game's heap is larger, so `CaptureBudgetUs` is what bounds it there.

Run: `node tools/harness/queue.ts tools/harness/queues/jit-capture.json --no-smoke` (BP, IP, SV, 10 min each), then for each file `node tools/jit-replay.ts --capture probe-out/jit-capture-bp.jitcap --out probe-out/jit-capture-bp.txt --summary` and `--run probe-out/jit-capture-bp.txt --mode verify`.

Skips by reason, rows of methods: reflection object 17, delegate 10, generic method with an unknown argument 9, native pointer field 9, type not in `game-copy` 9, argument not rebuilt 7, value blob shorter than the type 3 (a warning, the input still runs), static not rebuilt 1. Two harness bugs came out of this run and are fixed: a refused value type passed its native word as an object, and so did a `T` of an open generic method; both are skips now.

**Game capture replayed (2026-11-07, master e1ef04b3, ts3native 0.36.189, host only).** The three files of queue `jit-capture` (`docs/data/results/2026-11-07-queue-jit-capture.md`, BP, IP, SV, `Mode=1 Direct=0 Inline=0`), `--mode verify`:

| Capture | Inputs | Ran | Differ | Unstable | Skipped | Faulted | Per-call verify |
|---|---:|---:|---:|---:|---:|---:|---|
| BP | 4410 | 3799 | 0 | 0 | 611 | 0 | ok 1137668, abandoned 41, MISMATCH 0 |
| IP | 4409 | 3843 | 0 | 0 | 566 | 0 | ok 1164053, abandoned 40, MISMATCH 0 |
| SV | 4451 | 3849 | 0 | 0 | 602 | 0 | ok 1198866, abandoned 46, MISMATCH 0 |
| Merged, 23 method names, 455 rows | 5468 | 4789 | 0 | 0 | 679 | 0 | ok 1413277, abandoned 51, MISMATCH 0 |

[measured, host] No divergence between interpreter and compiled on real game inputs. Coverage has holes: of the 679 skipped, 511 are `Dictionary.TryGetValue` (32 of 543 ran: reflection objects, byrefs to reference types), and `Array.IndexOf` (16) and `RuntimeTypeHandle.get_Value` (15, null `this`) never ran. The merged capture cut 603423 references past the bounds, so many inputs are shallow. `Direct` and `Inline` calls are not in these samples. `--lazy` and `--mode on` were not repeated on game captures.

Limits: [inferred] a sample is the state at entry, so an object the method reaches past Depth arrives as null and may send the replay down a path the game did not take. It can make a false difference, never a false pass of that path; read cuts next to the result. Sampling at entry does not see Direct or Inline calls. A static the method writes is not compared unless an object it reaches is rebuilt. The game-side cost and the fault count are unproven until the queue runs.
## 18. Host gates: per-method proof offline, one game batch (2026-11-07, Rodney's decision)

**The rule.** Per-method correctness and gain are judged in the host: coverage bar, differential corpus (docs/207 §10), bench. The game gets one `tools/harness/queues/jit-batch.json` before each release: BP, IP, SV, ~15 min each, `Mode=2` with the full mode set (`Direct=1 DirectLeaf=0 Inline=2 Wide=1`), the same `logForbid` as `jit-verify`. No per-method game runs. Before a run, point its `asi` and `minCounters` at the batch build. Also in docs/TESTING.md §3.

**What the host cannot show.** Real GC (pauses, moving blocks of a real heap, the game's atomic allocations), game objects and their shapes, real threads (the Mono worker, sim yields, tasks), load order (which class is initialised when a method compiles, EA's call-site caches). That is why the batch stays.

**Coverage** (`MONOHOST_JITCOVER=1`, `tools/jit-coverage.ts`, `native/monohost/monohost-jitgate.cpp`).
- Each position calls `JitCoverHit` first. A branch has no call or throw in it, so the next position hit on the thread is its successor, also when the branch runs as an exit to EA's handler. With the switch off nothing is emitted [verified: source, every emit is behind the switch; not compared byte for byte].
- Hits count only inside `JitCorpusRun`, in the compiled arm, and add up over a lazy-off and a lazy-on run. Edges come from the IL of each row of `monojit-list.h` (SHA-256 as in the game), so a body the corpus never reached counts in the total. The k-th mint branch maps to the k-th IL branch; branch count and target order are checked per runtime method. A `box !T; brtrue` folds in a value-type instance, so those branches may drop out of the match [verified: 0 instances unmapped].
- Bar: 100% of edges, or a line with reason text in `docs/data/jit-coverage-reasons.csv`. An unlisted miss, a blank reason or a stale reason FAILs `--self-check`, which `selftest-all` runs on the checked-in csv.

| Coverage | Before | After 21 new cases (`JitCorpusGates.cs`) |
|---|---:|---:|
| Corpus cases, differ, unstable | 212, 0, 0 | 233, 0, 0 |
| Per-call verify in the corpus, lazy off | 33,715 ok, 0 mismatch | 42,783 ok, 0 mismatch |
| Edges of 58 bodies, hit | 137 of 315, 43.5% | **308 of 315, 97.8%** |
| Bodies not entered | 26 | 0 |
| Listed reasons | | 7 |

The 7 listed edges are dead code [verified: IL]: `SortedList(`2)+Enumerator.invalid` is never true (2), and 5 sides of a binary search over `flags & 0xCF00` that no value can take.

No listed body has clauses, so the clause-entry edge exists in the tool but was never exercised, and monohost does not report handler hits: a clause row would show as a miss until rm's clause table is mapped (`shortcut:` comment in the tool). Clause-bearing methods reach the game only under `Wide=1`.

Limits of the number:
- An edge counts as hit if **any** generic instance took it: only 52 of 189 branching runtime methods hit all their own edges. A hit is proof for that instance's code, not for every instantiation.
- These are IL branches. Slow paths inside a template (null, bounds, class-init exits) are not edges; `MONOHOST_JITCOUNT` sees those.
- A hit means the compiled path ran and the case hash matched. Inputs are the corpus's, not the game's (`feature/jit-arg-replay` adds real arguments).

**`RuntimeTypeHandle.get_Value`, open.** The transform folds a direct call into a field load [verified: mint of `Type.GetTypeFromHandle`, `ldarga` + `ldfld.i4`], so the host enters this body only by reflection, once per pass. The game's sampler books 7.4 ms/s to the name in all three worlds. Those two do not fit, and the sampler's cause is not known. This row gets no modelled gain.

**Bench** (`MONOHOST_JITBENCH=1`, `tools/jit-bench.ts`, `docs/data/jit-bench.csv`). Self ns per call over whole corpus passes, interpreter vs compiled, pinned, 21 passes per arm with the order swapped each pass; median and interquartile spread. Stamps sit at word 0 and each `ret*`, in the body for the compiled arm and in a stamp + EA exit stub for the interpreter arm. A stamp pair subtracts listed callees; an unlisted callee counts as self in both arms, and a frame an exception unwinds is dropped. The C-loop floor of a stamp pair (7.9 ns) comes off both arms; `JitEnter` and the stub's few instructions do not, so ratios of bodies under ~10 ns mean little.

**The ms/s are modelled, not measured.** No game run has calls per method. Source for game weight: `docs/data/jit-hot.csv` `ms_s_mean`, sampled self time of `sim-budget-v024` and `release-validate-2026-10-28` (docs/207 §1), 10 days old, before the compiler existed. Gain = self ms/s x (1 - new / old), weighted by host self time inside a shared key; implied calls/s = self ms/s / old ns. Direct=0, EA's call path, corpus inputs.

| | Modelled [not measured] |
|---|---:|
| Total | **20.3 ms/s of 58.6 sampled** in the committed csv |
| Same method, other runs | ~16 to ~21 ms/s: a game chain ran on the same machine, ~44% CPU |
| Top rows | `Enumerator.MoveNext` 3.2, `CASUtils` 2.4, `Enum.Equals` 1.7, `TryGetValue` 1.7, `List.get_Item` 1.6 |
| Bodies under 16 host calls a pass | row kept, ns are thin; a key below 16 gets no gain (`get_Value`) |

Read this as an upper-side estimate of the shape. 38 of 58 bodies see under 100 calls a pass, and game inputs differ. Rerun on a quiet machine before quoting a number anywhere.

**Direct calls** (`call` rows, the fixed bench cases, lazy frames off vs on, ns per iteration; best of 7, one run each, same load): `JitLz` 48.5 -> 26.3, `JitLzChain` 69.7 -> 36.7, `JitLzVirt` 26.1 -> 14.4. Interpreted twins 65.0, 87.4, 34.5. `JitLzChain` read 119.6 in one earlier run, so these are loud. The cost of a materialised frame (`JitLazyMat`) has no bench case and is not shown.
## 19. Capture holes closed: Direct and Inline sampled, three replay root causes (2026-11-08, ts3native 0.36.192, asi `jitcap1108`, host only)

The §17 replay ran 4789 of 5468 game inputs. `Dictionary.TryGetValue` ran 32 of 543, `Array.IndexOf` and `RuntimeTypeHandle.get_Value` never ran, and calls through `Direct=1` and `Inline=2` were never sampled. Each hole has its own cause.

**`TryGetValue`: EA's reflection invoke drops the byref of a generic-instance class [verified: host fixture].** `JitReplay.Ready` refused every byref to a reference type ("byref to a reference type") after 50 interpreter faults (a write to 0) in the first run. The fixture shows the real limit. Through `MethodBase.Invoke`, `JitReplayBag.TryGet(int, out List<int>)` faults the interpreted arm, while `TryNode(int, out JitReplayNode)` runs. Old Mono's invoke passes a byref to a generic-instance class as its value (null) and not the slot's address, so the callee's store to the out slot writes to 0. 427 of the captured `TryGetValue` slots have a generic-instance value type. The fix: such inputs run through a closed delegate (`JrOut1`/`JrOut2`, called by `Out1`/`Out2` through reflection with no byref parameter). That is a normal call, so the out slot is a real local, and the out value goes back into the argument array, which the arm hash covers. The shape is limited to an instance method whose last of at most two parameters is the byref (`shortcut:` comment in `OutVia`).

A second fault came out of the first full run with this fix (merged input 1703, `Dictionary.GetPrev`, a host fault while rebuilding). A byref-to-reference slot whose old word named no rebuilt object passed that game address as an object. `JrValue` now returns null for any slot word that is not a rebuilt object.

**`Array.IndexOf`: arguments decoded against the open generic method [verified: source + fixture].** `JitReplay.Arg` decoded each word by the parameter type of the method as resolved by token, which is `IndexOf<T>` with an open `T`. An open `T` is no value type, so the `int` value word was kept as an object (null), and `Ready` then refused it ("value argument not in the capture", 16 of 16). `Arg` now keeps the raw words, and `Ready` decodes them after it has closed the method from the array argument. Fixture case `JitReplayFix.Find<T>(T[], T)`.

**`get_Value`: a value-type `this` in no frame and no GC block [verified: capture data, `this` = 0x4423xxxx in all 15 samples].** EA calls this getter with `this` pointing at C-stack memory (a native invoke's copy of the handle). The capture only knew frames and GC blocks, so it counted `outside` and the replay saw "null this". `JcRoot` now takes the value size of a value-type `this` (rm flag 0x400, class instance size less the 4-byte header) and stores those bytes as a blob. The replay builds the handle box itself (`ArgBlob`), because `Refuse` says "native pointer field" for the handle's IntPtr. The getter only reads that word, so the game's MonoType* rides along unchanged (`shortcut:` for this one getter). Fixture case `JitReplayPt.Dot` (a value-type `this` blob). The existing game captures have no bytes for this `this`, so `get_Value` stays at 0 of 15 until the queue runs again.

**Direct and Inline sampled (`monojit-capture.h`).** While `Capture=1` is on at compile time, the compiler emits two calls. The first instruction of each lazy body is `call JcLazyStub`, which reads `B_RM`, `B_THIS` and `B_ARGS` from the call site's block. An inlined site, after its tests and before the body, emits `push rm; call [g_jcInlineStubP]`; the stub reads this and the arguments from the caller's eval stack. Both stubs keep every register (pushad/popad). With capture off nothing is emitted [verified: selftest, the first byte of a lazy body compiled with capture off is not `E8`]. The per-method first-N and reservoir counts cover all three paths. File version 2 adds a path word after the slot: 0 JitEnter, 1 lazy body, 2 inlined. `tools/jit-replay.ts` reads versions 1 and 2, and `--summary` splits samples by path. The `jit capture:` line counts "in lazy bodies" and "inlined". The startup line names the sampled paths.

Tests: `TestMonoJitCaptureVia` in the native selftest covers a real lazy call and a real inlined getter compiled with capture on (result correct, so registers kept; one sample per path, tagged in the file), a null `this` that takes EA's call before the inline sample, and the value-type `this` blob. The `jit-replay.ts` self-check covers the path word round trip, the summary split, a version 1 file, and that the path does not change the replay input. The fixture has 4 new cases (11 inputs, 10 ran, every expected value matched; `Missing` is skipped by design).

| Host run | Inputs | Ran | Differ | Unstable | Skipped | Faulted | Per-call verify |
|---|---:|---:|---:|---:|---:|---:|---|
| Merged BP+IP+SV game capture, master 0.36.189 (§17) | 5468 | 4789 | 0 | 0 | 679 | 0 | ok 1413277, MISMATCH 0 |
| Same capture, this branch | 5468 | **5282** | 0 | 0 | 186 | 0 | ok 1413770, abandoned 51, MISMATCH 0 |
| of which `TryGetValue` / `IndexOf` / `get_Value` | 543 / 16 / 15 | 509 / 16 / 0 | 0 | 0 | 34 / 0 / 15 | 0 | |
| Corpus capture with `--lazy --inline 2` (dummy for the new paths): 8886 samples, 2120 lazy, 253 inlined, 0 faults; replay `--list corpus` | 4887 | 4732 | 0 | 0 | 155 | 0 | ok 264388, MISMATCH 0 |
| Same, replay `--lazy` | 4887 | 4732 | 0 | 0 | 155 | 0 | ok 263070, MISMATCH 0 |

[measured, host] Corpus under capture with lazy and inline: 233 cases, 0 differ; capture cost 21.8 ms in total, worst sample 1.0 ms. The 34 `TryGetValue` inputs still skipped hold reflection objects (`Type` keys), delegates, or an argument that cannot be rebuilt. The game-side cost of sampling lazy and inlined calls is unproven until the queue runs.

Next: queue `jit-capture` on `jitcap1108` with `Mode=1 Direct=1 DirectLeaf=0 Inline=2 Wide=1` (BP, IP, SV, 10 min each, ts3fixes `g2pair1108`, same pass rules), then `--summary` (the lazy and inline columns must be > 0) and `--run --mode verify` on the merged files.

## 20. Four verdicts: ClauseLazy vs #362, C2b, `get_Value`, A3 (2026-11-12, branch `analysis/monojit-1112`, static and existing game data only, no build or run)

Data: the three C0 count runs on master1108 (ts3native 0.36.211, `Count=1 VtOps=1 CallExit=1 NewVt=1 Direct=1 Inline=2 Wide=1`, `FastCopy=0 Ldsflda=0`, 127 list rows), logs `probe-out/queue/correctness-1109-2026-11-08-<w>-jit-exits-count-*-ts3native.log` and their `-native.json`. The counters are cumulative, so rates below are interval #3 minus interval #2 over 300 s. Sampler: the six `managed.jsonl` files behind `docs/data/jit-hot.csv` (docs/207 §1). Ledger §475.

### 20.0 Two facts the four answers rest on

**The 2 MB code region is full in every game run since 11-08 [verified: counters; effect inferred, I-475-1].** `jitCodeKB` reads 2033-2045 of 2048 in every count, batch, capture and bundle job since the lazy bodies went in, and `jitMethods` is the same number in all three worlds of each arm: 841 (count), 1034 (c3g capture), 1050 (c3g bundle on), 1142 (c3g bundle off), 1118 (jit-batch). On 11-06/07 it was 734-752 KB for ~1082 methods. A world-independent method count is a capacity stop, not traffic. `JitCompile` refuses when the space left is under `need = ((lazy ? 768 : 256) + (Count ? 256 : 0)) * positions + 2 * words + 512` (`native/ts3native/monojit.cpp` ~1157), so near the end even a 3-position body (~3.6 KB with Count) is refused with "code region full". The log cannot show which methods: `jit: ... refused` shares the 256-line cap with `jit: compiled`, and all 256 lines are compile lines. So the C0 census covers the first 841 bodies EA transformed, not the list. Sampled self time of list keys with no `jitcalls` row: 14.0 ms/s, of which 12.6 are the binder-bound `Enum.Equals` and `Type.GetTypeFromHandle` (next paragraph); the rest (~1.4, mostly `ObjectGuid.op_Inequality`) is never run, inlined or refused. **Fix (small, ready):** log refusals under their own cap with the reason, and a larger region or a tighter `need` bound. Each MB of region is 1 MB of address space, so size it from the refusal log, not by guess.

**Six game-list keys are EA native bodies (binder), so their compiled mint never runs [verified: data; mechanism from docs/130 D17].** `docs/data/binder-bodies.csv` binds `Enum.Equals` (row 194), `Type.GetTypeFromHandle` (338), `SimClock.get_CurrentTicks` (359), the three `SimClock.ElapsedTime` overloads (92, 966, 978), `SimClock.ConvertFromTicks` and one `Math.Min` overload (match by class + method; overloads not checked). The interpreter calls a bound body at `RuntimeMethod+0x24` (`0xE5925F` -> `0xE525C0`, docs/130 line 74) instead of the mint. In all three count runs `GetTypeFromHandle` and `Enum.Equals` compile (compile lines 1 and 176, both with a lazy body) and still have **no** `jitcalls` row, and no `SimClock` name appears anywhere in any count, batch or c3g log.

### 20.1 Q1: #362 vs ClauseLazy (`feature/monojit-arraycopy5`)

**Verdict: #362's no-go stands for ClauseLazy. Keep `ClauseLazy=0`, do not merge the emitter part; part of #362's evidence is wrong and is corrected here.**
- Same mechanism, different method set. #362's ceiling (0.75-0.80 ms/s, all call exits in the C0 census) counts calls from bodies compiled in the C0 build. ClauseLazy gives a lazy body to the clause methods themselves (host: 30 methods, the 5-arg `Array.Copy` and `DesireCurve.GetYFromX` among them), so its gain is the frame write saved on calls **into** them from compiled callers. That set is not in the C0 build at all.
- #362's "`Array.Copy` has no row in the game census, so 0.0 ms/s in game" is not supported. `Array.Copy` is not on master's game list (`monojit-list.h` has no row; arraycopy5 adds four), so it cannot have a row, and the region was full anyway (§20.0). It is hot: 3.07 ms/s sampled self time in all three worlds (`jit-hot.csv` row 13) [verified]. It is not a binder method [verified: no binder-bodies row].
- Most of that time is not what a lazy body touches [inferred, I-475-6]. The sampler books the copy itself (the `FastCopy` icall) to `Array.Copy`'s frame (docs/207 §5). In game its hot callers are interpreted (`Array.Resize` 4.8 ms/s and `List.set_Capacity` are not on the game list), and those calls pay EA's frame with or without ClauseLazy. Only calls from compiled callers (mainly the 3-arg overload into the 5-arg one, once the list rows are in) gain the lazy-call difference, 22-33 ns per call (host bench `JitLz` 48.5 -> 26.3, `JitLzChain` 69.7 -> 36.7, §18). Under 1 ms/s needs fewer than ~30k such calls/s. The host's whole `Array.Copy` modelled gain was 0.14 ms/s (C3 table).
- Worth a build: **no** (est. <= 0.3 ms/s, at most ~0.75; the bar is 1 ms/s to reopen and 3-5 for ON). Keep the branch's host-side pieces that stand alone (KCL corpus cases, the verifier label fix 61b4d679, `MONOHOST_JITDIRECTLEAF`) for a later merge. Add the `Array.Copy` list rows only after the code region fix, because today every new row pushes out another body. **Reopen:** a count run with the region fixed and `Array.Copy` on the list shows calls into the 5-arg `Copy` from compiled bodies at >= 30k/s on some world.

### 20.2 Q2: C2b, `SimClock.get_CurrentTicks` without an ldsflda template

**Verdict: neither loss nor gain in game; take it off the game list (with the other binder-bound rows). No ldsflda work for it.**
- Game: `get_CurrentTicks` is an EA native body (binder row 359, `0xE057C0`, reader, no managed re-entry), and so are its callers `ElapsedTime` (3) and `ElapsedTimeInMinutes` (row 598). The C0 runs had it on the list (127 rows, `Ldsflda=0`), and no `SimClock` method has a `jitcalls`, `jitexit` or `jitbail` row in BP, IP or SV [verified]. `jit-hot.csv` rows 162, 173 and 174 have 0 samples. The "1.22 ldsflda exits per call" exists only in the host, where the mint runs.
- Host: the exit was the width-0 `K_LDSFLDA` row, already fixed by `[MonoJit] Ldsflda` (handoff C-int: 74 exits in 71 calls -> none). So with `Ldsflda=1` it is not a loss in the host either.
- Action (~30 min, ready): `tools/jit-hot.ts --emit-native` skips rows whose full signature is in `docs/data/binder-bodies.csv`, plus a self-check. That drops `get_CurrentTicks`, `ConvertFromTicks`, `ElapsedTime` x3, `GetTypeFromHandle` and `Enum.Equals` from `monojit-list.h`; check `Math.Min` per overload. The host list keeps them for the corpus. Gain 0 ms/s direct, plus region space for bodies that do run. The jit-hot verdicts for those rows become `binder: native body`.

### 20.3 Q3: `RuntimeTypeHandle.get_Value`, 7.4 ms/s the host cannot reproduce

**Verdict: different call shape. Every game call is a native-to-managed call (`ScriptHost_NativeToManaged 0xD8A8E0`) from EA's native body of `Type.GetTypeFromHandle`, and the sampler books that round trip to `get_Value`. Compiling the body cannot recover it; a binder patch can (est. 5-7 ms/s per world). Worth a build.**
- The caller [verified: disassembly of the Steam 1.67 exe, `game-copy/bin/TS3W.exe`]. EA's body for `Type.GetTypeFromHandle` at `0xDB0940` (adapter `0xDB0A00`) memsets its locals and calls `0xD8A8E0(method = [0x11EF06C], this = &handle on the C stack ([ebp+0x18]), 0, &result [ebp-0x44], exc [ebp+0xC], ...)` at `0xDB0976`. Then it passes the result to `[0x11EF074]`, a native function taken from init reference 8. The binder init at `0xDB08E1` fills `[0x11EF06C]` from init reference 3. `0xDB0970` is the only reader of that global. The IL of `GetTypeFromHandle` is `ldarga handle; call get_Value; call internal_from_handle; ret`, so reference 3 is `get_Value` and reference 8 is `internal_from_handle` [inferred from that shape, I-475-3]. It matches §19's capture: `this` = 0x4423xxxx, C-stack memory, in 15 of 15 samples.
- The sampler [verified: the 6 pooled files]: all 44 `get_Value` samples have a stack depth of exactly 1, with no managed caller. `0xD8A8E0` runs the callee on a fresh interpreter state (docs/re/native-symbols.md), so the probe's frame walk (`ThreadContext+8` chain, `tools/probe/agent.js`) sees only `get_Value`. The other depth-1 leaves are also reflection (`MonoType.get_Assembly` 9, `Object.GetType` 3, `Type.IsAssignableFrom` 2).
- The rate [verified: count]: `get_Value` runs 11,203 (BP), 10,888 (IP) and 15,215 (SV) calls/s, each through its compiled normal body: 3 positions, exactly one exit per call (`ret`), 0 bails, 0 slow paths. 7.4 ms/s / 11.2k = **~660 ns per call** [inferred, I-475-2]. The body is 3 mint words (under ~20 ns compiled), so over 95% of the booked time is the n2m entry and exit around it.
- Why the host shows none of it: the host runs `GetTypeFromHandle` as mint, where the transform folds the call into `ldarga` + `ldfld.i4` (§18), so it never makes this n2m call.
- Ruled out: inlined icall (the body has no call); GC or lock wait as the main cause (the count shows no slow path; a wait inside the n2m window cannot be split from the entry cost with this data, and it is removed with it either way).
- **Recovery: `[Binder] TypeHandleDirect` (name open, default 0).** At `0xDB095E`-`0xDB097D` (32 bytes, today `56 57 8d 55 bc 52 8d 4d 18 8b c1 6a 00 89 4d b4 8b 0d 6c f0 1e 01 50 51 e8 65 9f fd ff 83 c4 24`), check the bytes and write `mov eax,[ebp+0x18]; mov [ebp-0x44],eax` + nops. The high result word is already 0 from the memset, `[edi]` (exception out) is zeroed by the adapter (`0xDB0A0A`), and `esi`/`edi` are loaded before the window. `get_Value` is `return value;` (IL 7 bytes, no side effects, `this` is never null here), so the result is identical. A bonus: the body is worker-reachable (`v0` in binder-bodies.csv) and the worker must never enter through `0xD8A8E0` (docs/56), so the patch also takes one n2m entry out of the worker closure [inferred].
- Estimate: `get_Value`'s 7.4 ms/s (44 samples, about +-15%) goes away. Part of `GetTypeFromHandle`'s own 2.77 may go too, if `0xD8A8E0`'s prologue runs before the new frame is visible. **~5-7 ms/s per world [inferred]**, above the 3-5 ms/s ON bar if a timing run confirms it. Effort ~1-2 h (patch with a byte check, ini read-back on the OK line, native selftest on the window bytes), then one sampler A/B per world (10 min arms) before it can be ON. Check S3SS / Apex sources for a patch of `0xDB0940` before building (the check-existing-fixes rule; nothing in this repo touches it).
- It belongs to us, not Apex (script binding / Mono lane). It is not a compiler piece, so it does not touch the call-exit work.

### 20.4 Q4: A3, the depth-slot bail

**What it is [verified: host A3 + EA disassembly in the handoff].** A lazy call site needs a free `MonoInvocation` slot at `depth + level + 1` in the current `ves_exec`'s frame-record array (`depth + 1 (+ pending) >= [ebp-0x30]` = bail). EA makes those slots with an `alloca(0x28)` on `ves_exec`'s C stack the first time a call reaches that depth (`0xE562E1`-`0xE5631F`). A compiled body cannot alloca in `ves_exec`'s frame, so the site takes EA's normal call, which makes the slot. Every later call at that depth in the same `ves_exec` is lazy.

**How often in game [verified: count, interval #2 -> #3].**

| | BP | IP | SV |
|---|---|---|---|
| depth-slot bails/s | 3,227 | 4,922 | 3,936 |
| all bails/s (no lazy body / depth / arena) | 23,695 | 28,309 | 22,154 |
| compiled calls/s | 137,300 | 153,575 | 146,359 |
| sites | 12 | 12 | 12 |
| top sites (share of depth bails) | GetSlot w9 25%, GetPrev w24 23%, TryGetValue w9 23%, IEquatable GetHashCode w4 14% | 29%, 27%, 27%, 8% | 27%, 24%, 24%, 11% |
| depth bails per call of the method | GetPrev 0.08, GetSlot 0.07, TryGetValue 0.11 | 0.11, 0.11, 0.16 | 0.10, 0.09, 0.16 |

All the volume is in Dictionary lookups whose `ves_exec` is fresh. Each runtime invoke or n2m entry (2,844 call sites of `0xD8A8E0` in the exe, rough byte scan) starts with no slots, so the first lazy call at each depth bails [inferred, the host A3 reason, now in game].

**Cost [inferred, I-475-5].** A bail costs EA's call minus a lazy call: 22-33 ns (host bench, loud), so 3.2-4.9k/s x 22-33 ns = **0.07-0.16 ms/s**.

**Options.**
1. Leave it (the host A3 decision).
2. Fill on the normal path, EA's alloca clone in every normal-body site (built and measured in the host: depth bails 1559 -> 21, census unchanged, +5 instructions on each normal-body site). In game that is 5 instructions on ~140k compiled calls/s, ~0.1-0.3 ms/s spent to save <= 0.16.
3. Fill on the bail path from a side pool of `MonoInvocation` cells. `[rec]` may point anywhere, but the cell has to live as long as the `ves_exec` frame and survive yield save / resume (docs/130 frame save copies these records), which is a lifetime problem in the riskiest code.
4. Pre-fill slots in `JitEnter` at a fresh `ves_exec`: the same alloca problem as 3, since `JitEnter` runs above `ves_exec`'s frame.

**Recommended: option 1. No build.** A docs/51 entry for the cost model is in §475; the counts are measured. **Reopen** if a count run shows depth-slot bails above ~30k/s on some world (~1 ms/s at 33 ns).

### 20.5 Summary

| # | Decision | Est. ms/s | Effort | Build? |
|---|---|---|---|---|
| Q1 ClauseLazy | #362 stands: ClauseLazy stays 0, emitter not merged; "Array.Copy 0.0 in game" corrected (not on the list, region full; 3.07 ms/s sampled) | <= 0.3 (cap ~0.75) | - | no; reopen on a count after the region fix |
| Q2 C2b | binder-bound in game (never runs); drop binder rows from the game list, no ldsflda work for it | 0 (frees region) | ~30 min | yes, small (list filter) |
| Q3 get_Value | n2m round trip from `GetTypeFromHandle`'s EA body (0xDB0976); patch the call to a direct read | ~5-7 per world | ~1-2 h + sampler A/B | **yes** |
| Q4 A3 | keep "no slot fill"; game rate 3.2-4.9k/s | 0.07-0.16 | - | no |
| 20.0 region | the 2 MB code region is full in every run since 11-08; log refusals, then size | enables the rest | ~30-60 min | yes, before any new list rows |

### 20.6 Built 2026-11-12: R1, C2c, E1 (branch `feature/monojit-r1-c2c-e1`, ts3native 0.36.245, counters v188) — built; run since: jit-region 2026-11-13 2/2 PASS, binder-typehandle 7 PASS / 3 FAIL, jit-bundle-ab2-1114 ON arms; default ON since b0507f79 [verified 2026-11-15: results]

Host and native self-tests only (Rodney: no game runs for this build). Nothing below is measured in game yet.

**R1, code region [built, NOT RUN].**
- Sizing [measured, host + existing game data]. Host replay of the three c3g captures (`probe-out/jit-capture-<w>-c3g.txt`, game list keys, `--lazy` + `VtOps=1,CallExit=1,NewVt=1,Inline=2,Wide=1`, Count off): 401-419 bodies compiled, 815-840 KB, **2.00-2.03 KB a body, 23 positions a body**; the 11-06 58-row list on the same inputs: 378-393 bodies, 2.08-2.10 KB. The replay only reaches captured methods, so the host body count is a floor. Game: the same 58-row list compiled 1081-1085 bodies in 734-751 KB with `Direct=0` (11-06, not full) and filled 2045 KB at 1092-1118 bodies with `Direct=2`; the 127-row list stops at 841 (Count=1, 2.49 KB a body in its first 256 compile lines, 20.8 positions) to 1142 bodies (Count=0, 1.79 KB). Estimate for the whole list in game [inferred]: ~1150-1250 bodies x 2.0 KB = **~2.3-2.5 MB, ~3.1 MB with Count=1**.
- `[MonoJit] CodeKB` (1024-16384, **default 4096**). Cost: **+2 MB of address space** over the old fixed 2 MB, plus +0.6 MB of tables (ip table 2^15 -> 2^16 entries, +512 KB; position arrays 24576 -> 49152, +96 KB), only with `[MonoJit] Enabled=1` (off in the release ini). The table had to grow with it: at ~21 positions a body, 24576 positions hold ~1170 bodies, so a larger region alone would have stopped at "position table full". `JitEnter`'s mask is now `0xFFFF`.
- Refusal log: refusals no longer share the compile lines' 256-line cap. Each reason (string) gets a slot (16 slots) with its own count; the first 32 names of each reason are logged (`jit: <name> refused: <why> (#k of this reason)`), then one "names not logged from here on" line. A summary line `jit: refusals by reason (first tick|save): <reason> <n>, ...; code region <used> of <CodeKB> KB, <methods> methods, <n> refused "code region full" asking <KB> KB` at the first Simulate tick and after each save when the count moved. Counters v188 (0x6008): `jitFullN` (bodies refused with "code region full"), `jitFullBytes` (the `need` bound they asked for, summed), `jitRegionKB`. The OK line prints `code region <KB> KB (CodeKB)`.
- Selftest `TestMonoJit`: every reason has its own slot, 35 "code region full" refusals past the 32-name cap all counted (`jitFullN`, `jitFullBytes`, the slot), room again = compiled, the CodeKB clamp.
- Next: `tools/harness/queues/jit-region.json` (prepared, not run): BP 5 min smoke at `CodeKB=4096`, then the same at 2048 for the contrast. Pass: OK line reads `code region 4096 KB (CodeKB)`, the first-tick summary line, `jitRegionKB` 4096, no MISMATCH, `jitFaults` 0. Read: `jitFullN` 0 and `jitCodeKB` under 4096 at 4096; `jitMethods` world-dependent once the BP/IP/SV count arms rerun (I-475-1 pass rule).

**C2c, binder-bound rows off the game list [built, NOT RUN].** `tools/jit-hot.ts --emit-native` reads `docs/data/binder-bodies.csv` (`managed_signature`) and leaves out every overload whose signature EA binds to a native body; a body shared with an unbound overload stays. Regenerated `monojit-list.h`: 127 -> **115 bodies**, exactly 12 rows gone and no other drift: `Enum.Equals`, `Type.GetTypeFromHandle`, `SimClock.ElapsedTime` x3, `SimClock.get_CurrentTicks`, `SimClock.ConvertFromTicks`, and **all five `Math.Min` bodies**. Correction to §20.0: not one `Math.Min` overload but all 11 (`int`, `long`, `float`, `double`, `byte`, `sbyte`, `short`, `ushort`, `uint`, `ulong`, `Decimal`; binder rows 8, 58, 274, 288, 364, 562, 569, 613, 839, 871, 894) are binder-bound [verified: binder-bodies.csv], which fits the game data (`Math.Min` compiled in all three C0 count runs with a lazy body, no `jitcalls` row). Self-check: signatures parsed from quoted csv rows, a bound-only body dropped, a shared body kept, all bound = no row. The host list (`kJitList`) and the corpus keep them; `jit-hot.csv` verdicts are unchanged (the filter sits in `--emit-native`).

**E1, `[Binder] TypeHandleDirect` [built, NOT RUN].** `native/ts3native/bindertd.cpp`, default 0 (repo ini `[Binder] TypeHandleDirect=0`), applied at DllMain after `[MonoSigGuard]`.
- Patch at `0xDB095E`-`0xDB097D` (32 bytes): `8B 45 18` `mov eax,[ebp+18h]`; `89 45 BC` `mov [ebp-44h],eax`; `83 C4 0C` `add esp,0Ch`; `EB 15` `jmp 0xDB097E`; 21 x `90`. Correction to §20.3: a plain read + nops would unbalance the stack. The window's `add esp,24h` pops nine dwords: its own six pushes **and** the three memset arguments pushed before `0xDB0953` (cdecl, cleaned late) [verified: disassembly]. Without the `add esp,0Ch`, `pop edi` / `pop esi` at `0xDB09F6` would read the memset arguments.
- Check before the write: the 86 bytes `0xDB0940`-`0xDB0995` (frame, memset call, the window, the `cmp [edi],0` / `jne` and the result reads after it) must be EA's; else `SKIP binder type handle direct: bytes at 0x00DB0940 differ`. `OK   binder type handle direct (docs/537 §20.3) ...` and `tdOn` = 1 when installed. Registered in `docs/68` (hook-sites `--check` ok); `tools/patch-bytes-check.ts` reads the expectation (`Matches(kTdBody)` ok on the Steam exe).
- Same result for every handle [verified: selftest `TestBinderTypeHandle`]: EA's 32 bytes (with `[0x11EF06C]` and the `0xD8A8E0` call pointed at a stand-in that does what `get_Value` does, `result = *(IntPtr*)this`) and ours run in a copy of `0xDB0940`'s frame (sub esp,8Ch, push esi / edi, memset of `[ebp-4Ch]` with its arguments left on the stack) for 1024 handles (0, 1, 0x7FFFFFFF, 0x80000000, 0xFFFFFFFF, heap-like and random): equal result words (`[ebp-44h]`, high word 0), esp balanced in both, esi / edi kept, exception cell untouched, no stand-in call from ours. Also: the patch writer refuses other bytes, writes only the window, and refuses a second time. What the stand-in cannot show: that `[0x11EF06C]` is `get_Value` (I-475-3, inferred from the IL shape and the only reader) and that `0xD8A8E0` has no other effect the game needs (its own interpreter state and exception frame; `get_Value` makes no call and cannot throw).
- Other owners: none found. `docs/24`, `docs/148`, `docs/254`, the S3SS source (`game-copy/s3ss-src`) and the Apex 3.0.0 / 3.1.0 sources and binaries have no `0xDB09xx` address, `GetTypeFromHandle`, `RuntimeTypeHandle` or `0x11EF06C` [verified: grep and a byte scan for every address `0xDB0940`-`0xDB09FF`].
- Next: `tools/harness/queues/binder-typehandle.json` (prepared, not run): BP / IP / SV, off and on, 10 min each, release ini, samplers on, order off/on, on/off, off/on. Pass rule from I-475-2: `get_Value` gone from the sampler and the Mono bucket down >= 4 ms/s per world. If it passes at 3-5 ms/s+ with no script errors it is a default-ON candidate (clear-gain rule); until then it stays 0.
- **The 3 FAILs of binder-typehandle (2026-11-13) were the harness, not the patch (J4 of the Dalexlol JIT list, 2026-11-18)** [verified: docs/data/results/2026-11-13-queue-binder-typehandle.md, the job logs, git 2fbb5f6f / 0ed40427]. `bp-td-on`, `ip-td-on`, `sv-td-on` failed only `tdOn=0 (want >=1)`: `nativeRequire` took after - before and `tdOn` is set at DllMain (1 before, 1 after). Each of the three logs has the `OK   binder type handle direct ... reads the handle at 0x00DB095E` line. Fixed the same day: the rule became `@tdOn>=1` (after value), and `queue.ts` now refuses a delta rule on a startup counter (`fixes-require.ts` `STARTUP_COUNTERS`; self-checks in fixes-require.ts and queue.ts replay exactly this tdOn case). `sv-td-on` passed on rerun. Effect, sampler: `RuntimeTypeHandle.get_Value` has 0 samples in all 4 on-arm profiles (bp, ip, sv, sv rerun) against 0.3-0.8 % of samples in every off arm (`probe-out/profile/binder-typehandle-2026-11-13-*-managed.txt`); a ms/s number is not read (every arm ran with heavy samplers, timing invalid). Open: `ip-td-on` also had 1 new script error (`ScriptError_..._16-36-45_82058607.xml`), whose xml was not kept, so its cause is unknown; IP jobs with TypeHandleDirect=1 on master since 11-15 (ip-jb2-verify, ip-jitfault-on rerun) had 0 new script errors. No code change: the host (monohost) cannot run this path (the host transform folds get_Value, §20.3) and the native selftest `TestBinderTypeHandle` already covers the window bytes. Rerun of the two on arms never rerun: `tools/harness/queues/binder-typehandle-rerun-1118.json` (same master1112b pair, `iniBase` the 0.36.248 ini, `@tdOn>=1`, 0 script errors; dry-run clean). TypeHandleDirect=1 has been the repo-ini default since b0507f79.

## 21. Call exits from the C0 game count: scope, and why nothing was built (2026-11-12, branch `feature/monojit-callexits`, static + host, no game run)

C4 (allocation exits: box, newarr, newobj) stays parked since 2026-11-10. This section ranks the call exits the C0 game count still shows (Dalexlol PR #355 census, his PR #362, the three C0 count logs of §20, which comes from branch `analysis/monojit-1112`) and checks which shapes are safe to build. Rodney's compiler rule applies: per-method correctness and the gain proven in the host, no stop rule on small gains. Ledger §476.

**All C0 numbers are a lower bound** (§20.0, I-475-1): the 2 MB code region was full in the count runs, so only the first 841 bodies compiled. Exits in bodies past the cap were never counted, and a method missing from the table below may simply not have compiled.

### 21.1 Scope, ranked by ms/s held back

`est_ms_s_behind` of the game census (BP, non-ret exits) [measured, census model]; the bail split is the last interval of `game-count-bp.log` [measured, game count]. The "12.9 ms/s" for `GetPrev` and "5.7" for `MoveNext` quoted in the task are the whole method's sampled self time (docs/207), not the cost of the exit.

| Rank | Method | Exit | ms/s held back (BP) | What holds it back | Verdict |
|---:|---|---|---:|---|---|
| 1 | `List.get_Item` | ret.vt | 0.162 | frame teardown at ret | not a call exit (B3 piece) |
| 2 | `IEquatableOfTEqualityComparer.GetHashCode` | con.callvirt (ED, ip 4) | 0.156 | "no lazy body": 6.76 M lazy + 3.07 M normal bails/run | callee is an EA native body (21.2): needs a new shape |
| 3 | `Dictionary.GetPrev` | callvirt (EC, ip 59/24/55/20) | 0.154 | "no lazy body": 2.2 + 0.93 + 0.64 + 0.44 M | callee class unknown in the game; a `DefaultComparer` of a value `T` boxes (C4) |
| 4 | `List.GrowIfNeeded` | call | 0.124 | "no lazy body" (ip 27 / 23, 0.39 + 0.37 M) | callee allocates (`Array.Resize`, C4) |
| 5 | `List.Enumerator.MoveNext` | ldelema | 0.104 | value-type element address | not a call exit (vt-ops piece) |
| 6 | `IEquatableOfTEqualityComparer.GetHashCode` | con.call (EB) | 0.085 | struct `T.GetHashCode` | struct callees not identified |
| 7 | `MoveNext` | call | 0.052 | "no lazy body" (ip 1 / 6, 0.52 + 0.48 M) | `VerifyState` throws (exception path) |
| 8 | `Array.IndexOf` | callvirt | 0.052 | `EqualityComparer.Default` per call | class-init path |
| 9 | `Dictionary.GetSlot` | call | 0.028 | "depth slot" (ip 9, 0.9 M) | not a compile shape (§20.4) |
| 10 | `IEquatableOfTEqualityComparer.Equals` | con.callvirt (ED, ip 17) | 0.025 | "no lazy body": 9.32 M lazy + 1.76 M normal | as rank 2 |
| 11 | `Dictionary.TryGetValue` | call | 0.018 | "depth slot" (ip 9, 0.7 M) | as rank 9 |
| - | ret (all) | ret | 4.39, of which `RuntimeTypeHandle.get_Value` 2.47 | frame teardown | B3 piece; `get_Value` see §20.3 |

**Bail split** (BP, last interval): 32.87 M bails; "no lazy body" 28.27 M (86%), "depth slot" 3.27 M, "arena full" 1.32 M, "cache class" ~0. IP and SV look the same.

**C6 ("cache class") is not worth a build** [measured, game count]: ~0 here, 239 of 50 M in Dalexlol's census (max 0.024%, `GetPrev` site 55).

### 21.2 The two biggest "no lazy body" sites call EA native bodies [inferred, ledger I-476-1]

Ranks 2 and 10 are the string-keyed comparer: `T.GetHashCode()` and `IEquatable<T>.Equals(T)` through con.callvirt. Together they are 20.9 M of the 28.27 M "no lazy body" bails per BP run (74%). In the host, listing `String.GetHashCode` and `String.Equals` took those bails to 0 (ip 4: 3047 -> 0, ip 17: 936 -> 0) with corpus, verify and the three c3g game-capture replays clean (4307 / 4235 / 4275 inputs ran, 0 differ, 0 faulted, MISMATCH 0).

That does not carry over to the game. `docs/data/binder-bodies.csv` binds `String::GetHashCode()`, `Equals(string)`, `Equals(object)`, `Equals(string,string)` and `op_Equality` to EA native code (`RuntimeMethod+0x24 != 0`; the interpreter calls them through `0xE5925F` -> `0xE525C0`, docs/130). `JitGuardFill` gives a target with a native body no lazy entry (`monojit.cpp`, "no this, or an EA native body"), so the guarded site bails with "no lazy body" whether or not `String` is on the list. The host has no binder, so it cannot show this. It also explains why the sampler has no `String.GetHashCode` samples (native code is not mint) while `UInt64.GetHashCode` has 9.

So these 20.9 M bails are calls into EA C++ that already run natively, and listing `String` gains nothing (native-body keys get no rows, §20.0). A static `String.Equals(string,string)` direct site would even run our mint instead of EA's body.

**What would remove them (next shape, not built):** a guarded site whose filled target has a native body calls EA's bound body directly (the `0xE525C0` path) instead of exiting. This saves the exit + EA's call dispatch, not the callee's work. It needs `0xE525C0`'s argument convention and a host stand-in for the binder before it can be tested; estimate one agent study (~1 h), then a build. **Built as §22 BoundCall** (default ON since b0507f79); §33 re-checks the convention (2026-11-17).

### 21.3 Built and dropped: `StrKeys`

A first build behind `[MonoJit] StrKeys` (default 0) did three things: the two `String` rows, `RuntimeHelpers.get_OffsetToStringData` inline (EA's icall `0x927420` is `mov eax, 8; ret`, slot `0x10B5E0C`, bytes compared at install), and leave / leave.s natively in a method without clauses. It passed the native selftest, the corpus (261 cases, 0 differ, per-call MISMATCH 0), the fixture replay and the three c3g replays. Without the `String` rows, a host count shows **0** native leave sites and **0** `OffsetToStringData` sites on the compile list (pure icall sites 24 with the key on and off). With the rows gone as native-body keys, the other two shapes have no target, so the build was removed again. Kept for a later piece [verified, disassembly; ledger I-476-2]: EA's leave `0xE59315` + `handle_finally` `0xE54198` with no clause sets `esi` to the stack base, `[inv+0x1C]` = ip, writes the target to the record's finally slot (`rec+0x28 + n*4`, count `rec+0x128`, asserts at n >= 0x40), pops it at `0xE54315` (`[rec+0x12C]` = 0), sets `esi = [inv+0x18]`, then dispatches the target. An exception in flight (`[inv+0x24] != 0`) takes the clause path.

### 21.4 Skipped, and why

- **Allocation exits (C4)**: parked 2026-11-10.
- **C6 cache class**: ~0 share.
- **Depth slot** (`GetSlot` / `TryGetValue` ip 9): EA's `alloca` per depth in `ves_exec` (§20.4), not code we compile.
- **`GetPrev` callvirt**: the comparer class is unknown in the game; a `DefaultComparer` of a value `T` boxes (C4).
- **ret teardown** (4.39 ms/s): a B3 piece.
- **`MoveNext` ldelema**: not a call exit.
- **A2 (why callees materialize frames so often, per method)**: the game count has no per-callee mat column; the host shows the comparer callees materializing only at depth-slot bails. A per-callee count needs a count build that names the callee class per guard bail. The same build would confirm I-476-1 (callee + native-body flag per bail) and name the `GetPrev` comparer. One game count run, no timing.

Truncation (§20.0) affects this ranking as follows. Ranks 2-11 come from bodies that did compile, so they are counted. A hot caller past the 841-body cap is missing entirely. Once the region is sized (R1), the census has to be read again before the next call-exit piece.

## 22. BoundCall: call EA's native String bodies from compiled code (2026-11-13, branch `feature/monojit-boundcall`, ts3native 0.36.250, ledger §484; built + host gates; run since: boundcall, boundcall-abba-1113, jit-bundle-ab2-1114; default ON since b0507f79 [verified 2026-11-15: results])

§21.2 left 74% of the "no lazy body" bails (20.9 M of 28.27 M per BP run) at the string comparer's two guarded sites, whose targets are EA native bodies. `[MonoJit] BoundCall=1` (default 0) lets such a site call the bound body itself, the way EA's interpreter does, and run on compiled instead of exiting. Code: `native/ts3native/monojit-bound.h` (shared with monohost), `monojit.cpp` (`JitGuardFill`, `EmitLazyCall`, `ApplyMonoJit`).

### 22.1 EA's path for a bound body [verified: disassembly, Steam 1.67]

- `ves_exec` call path `0xE56287`-`0xE563ED`: push a frame record, depth + 1, fill the callee's MonoInvocation (+0 parent = the current one `[ebp-8]`, +4 RuntimeMethod, +8 return slot = the caller's eval top, +0xC `this`, +0x14 args = top - 8 x params, +0x1C ip / +0x20 exception / +0x24 clause = 0), ThreadContext+8 = the new frame, transform if needed, arena bump; then `cmp [rm+0x24], 0; jne 0xE5925F`.
- `0xE5925F` calls `0xE525C0(frame, ctx)`. A set `[frame+0x20]` takes the exception path; else `0xE543C7`, the common return: the slot's 8 bytes go to the caller's new top (the receiver's slot), and ret.void copies nothing.
- `0xE525C0` is cdecl `(frame, ctx)`: it saves ctx+0x10 (jmp_buf*) and ctx+0xC (env frame), runs `_setjmp3` (`0xF7EE92`), sets ctx+0x10 = its jmp_buf and ctx+0xC = frame, calls `[[frame+4]+0x24](frame, ctx)`, then puts both back. A native raise longjmps to that setjmp and leaves the exception in frame+0x20, so `0xE525C0` always returns normally.
- The binder (`0xD9A7B0`, run at RuntimeMethod creation `0xE52108` and at transform `0xE645FF`) writes +0x24 invoker, +0x28 body and +0x2C one-shot init from the registration map (key = FNV over name + signature via `mono_method_signature` `0xE85040`).

### 22.2 Calling convention, `this`, exceptions, GC [verified unless marked]

- **Frame.** `JitBoundCall(rm, top, self, ebp)` builds the 0x28-byte MonoInvocation on its own C stack with the words above, sets ctx+8 to it, calls `0xE525C0` (or whatever detour sits on it), and puts the caller's ctx+8 back. It writes no frame record, no depth and no arena: the two listed bodies read none of them (their invokers read frame +4/+8/+0xC/+0x14/+0x20 only).
- **`this`.** For the two rows it is the string reference (`rm+0x44` 0x200 set, 0x400 clear). A bound target with the value-type flag 0x400 is refused at fill (`bcVtThis`): its `this` would be struct data in the caller's vt area, and docs/206 §17 shows EA bodies with such a `this` (DateAndTime) read it through a copy we do not make. The guard's earlier checks (receiver not null, has a vtable, not the remoting proxy, not a boxed value type, class = the cache's class) all run before this path, so a null receiver still exits.
- **Exceptions.** A body that leaves `[frame+0x20]` set (for example `GetHashCode` on a null `this` via `0xE770E0`) makes `JitBoundCall` return 0: the site takes its normal exit at the callvirt with nothing of the caller's written, and EA's interpreter runs the call again and raises as vanilla. That double run is only allowed because both bodies are pure readers (no write, allocation or managed call once `this` is not null, docs/220 class `reader`). The guard rules out null receivers, so in practice this path is for the setjmp-raised case and has run 0 times in the host.
- **SEH / setjmp.** Calling `0xE525C0` itself keeps EA's setjmp around the body, so a raise inside it cannot unwind through our compiled frame [verified: `0xE525C0`]. Compiled code itself has no SEH frame of its own here.
- **GC [inferred].** EA's Mono uses Boehm with conservative stack scanning, so the MonoInvocation on the C stack, the receiver in `ecx` / the eval stack and the arguments stay roots during the call. Neither body allocates, so no collection can start inside them anyway.
- **ForceJIT.** The site rechecks MonoPatcher's ForceJIT byte (`0xE5637D`) and exits when it is set, as the lazy path does.

### 22.3 Satb and the worker rule

`[AutShadow]` detours `0xE525C0` (`SatbBindCall`, `satb.cpp` ~1553-1640). Calling `g_jitBoundEntry` = `0xE525C0` goes through that detour exactly as EA's interpreter would, so a worker-side Satb run and a sim-side run behave as before; the sim side with a body Satb does not know just calls the next hop [verified: source]. Compiled code only runs on the sim thread (`JitEnter`), so the game never reaches this path from a worker; the host's worker corpus pass (below) runs it on another thread anyway and stays at 0 differ.

Household / selected / unknown-scope Sim rules do not apply: these are pure `String` reads with results equal to EA's (the same EA body runs), with no Sim in scope.

### 22.4 Callees: allowed and excluded

| Callee | EA invoker / body | Verdict | Why |
|---|---|---|---|
| `String.GetHashCode()` | `0xDBFBF0` / `0xDBFAE0` | **allowed** (row 0) | hash loop h = h*31 + c over the chars; reads `[0x11EF7BC]` (OffsetToStringData's icall `0x927420` = `mov eax, 8; ret`); 4-byte result; null `this` = NRE in +0x20 without a longjmp [verified] |
| `String.Equals(string)` | `0xDDD900` / `0xDDD880` (+ `0xDA4200`) | **allowed** (row 1) | calls Equals(string,string)'s bound body `0xDA4200` directly when `[[0x11F06E0]+0x28] != 0` (lengths, then chars; reads only its arguments), else the n2m `0xD8A8E0` [verified] |
| `String.Equals(object)` | `0xDAA650` | excluded | calls `mono_runtime_invoke`: a managed call inside, not a pure reader |
| `Equals(string,string)`, `op_Equality` | `0xDA4310` / `0xDA4200` | excluded | static: no guard site (only callvirt / con.callvirt sites have guards) |
| bound bodies with a value-type `this` (DateAndTime, others in `binder-bodies.csv`) | - | excluded | `this` is struct data (22.2) |
| any other bound body | - | excluded until listed | each row needs its own byte check, purity proof and corpus cases; it counts as `bcNotAllowed` |

Each row carries the FNV-1a of its invoker + body (+ the extra callee) bytes: `0x958D9EA6` (0x28 + 0x104 bytes) and `0x8B23206C` (0x2E + 0x78 + 0x10A bytes). A row whose bytes differ stays off, and `[MonoJit] BoundCallMask` (bit per row, default 3) turns rows off for a per-callee A/B. MonoJit as a whole is Steam 1.67 only.

### 22.5 Estimated gain [inferred, I-484-1]

The C0 count runs (§21.1; intervals #3 - #2 over 300 s) give comparer guard bails of ~16.0k/s on BP (Equals 2.67 M + GetHashCode 2.12 M per run), ~18.9k/s on IP and ~13.9k/s on SV, and every one of them also materializes the comparer's lazy frame (jitmat 6.76 M / 9.32 M). BoundCall removes, per call, the exit, the frame write, EA's dispatch and record push, and the return re-entry into compiled code; the body's own work stays. At ~45-125 ns saved per call that is **~0.7-2.0 ms/s per world** (SV low end, IP high end). Upper bound ~2.6 ms/s: the comparer's sampled self time on BP (GetHashCode 2.00 + Equals 0.57 ms/s), which includes the exits but also work that stays. The census is a lower bound while the code region was full (§20.0), so a hot caller past the cap could add more. Measured by the in-load A/B below.

### 22.6 Design

- **Fill.** `JitGuardFill` on an IC miss: a transformed target with `rm+0x24 != 0` and `this` gets `bound = JitBoundOf(rm)` (row + 1, or 0 for value-type `this` / off the list), with `entry` left NULL as before.
- **Site.** With BoundCall installed, the guard's "no lazy body" jump goes to a new block: `bound == 0` -> exit (why 6, as before); `bcOn == 0` (runtime off) -> exit; ForceJIT -> exit (why 7); else `push ebp; push ecx (this); push esi (top); push [site.rm]; call JitBoundCall`; eax 0 (exception) -> exit (why 6); else `esi = eax` and continue after the call. No new count reason: the old exits keep their reasons.
- **Switch.** `[MonoJit] BoundCall=1` (default 0; needs `Direct=1`, `DirectLeaf=0`, since guards only exist then), `BoundCallMask=3`. Installed at `ApplyMonoJit`; `bcOn` (0x6278) is also a runtime switch (`--ab boundcall`, `tools/harness/native-switches.ts`): 0 sends every bound site back to its exit.
- **Counters v194** (0x6278-0x62A7, 12 int32): `bcOn`, `bcFills`, `bcHits`, `bcExc`, `bcNotAllowed`, `bcVtThis`, `bcCallee[4]` (hits per row), `bcSpare[2]`. 0x6258-0x6277 (v193) is held for `[Crash2Diag]` on another branch.
- **Count build folded in (I-476-1, A2).** With `Count=1`, each guard bail with why 6 also records its target (`JcnGuardBail`, 4 targets per site), and the report adds `jitcallee <caller> <ip> <op> <lazy|normal> <target> native=<0|1> bound=<row|0> nolazy=<n>` lines. One count run therefore names the remaining native callees per site, the `GetPrev` comparer, and which callees materialize frames.
- **StrKeys stays out (I-476-2).** BoundCall does not turn `String` methods into compiled keys (they stay native-body keys), so the `StrKeys` shapes (OffsetToStringData inline, native leave) still have no sites. Not re-added.

### 22.7 Host (monohost)

- **Stand-in binder** `MONOHOST_JITBIND=1`: the host runs no registration table (docs/119 §9.4), so `JitBindStandIn` binds `System.String.GetHashCode()` and `System.String.Equals(string)` right after their transform by name + signature (`0xE85040`: param count, type byte 0x0E, not byref) to the same EA invokers and bodies, and does the one-shot inits (`[0x11EF7BC] = 0x927420`; `[0x11F06E0]` = a block whose +0x28 = `0xDA4200`). `MONOHOST_JITBOUNDCALL=<mask>` installs BoundCall. `tools/jit-replay.ts --switches` takes `Bind=1,BoundCall=3`.
- **Corpus case** (`tools/jit-corpus.ts`, 263 cases): `EqualityComparer<string>.Default` GetHashCode / Equals, `string.GetHashCode`, `Equals(string)`, `Equals(object)`, `==` over null, empty, 1-3 chars, equal strings with different references, non-ASCII (`été`, CJK, a surrogate pair), an embedded NUL and a 257-char string, plus a `Dictionary<string,int>` on that comparer.
- **Results (final build)** with `MONOHOST_JIT=verify MONOHOST_JITLAZY=1 VtOps CallExit NewVt Inline=2 Wide`, `JITBIND=1`:

| Arm | Corpus (main) | Worker pass | Per-call verify | Bound calls |
|---|---|---|---|---|
| BoundCall=3 | 263 cases, 0 differ, 0 unstable | 209 cases, 0 differ | ok 61,468, MISMATCH 0 | 27,782 (GetHashCode 18,315, Equals 9,467), exceptions 0, off list 0, vt this 0; 6 guard sites bound |
| BoundCall=3 + Count=1 | 263 / 0 differ | 209 / 0 differ | MISMATCH 0 | same |
| BoundCall=0 | 263 / 0 differ | 209 / 0 differ | MISMATCH 0 | 0 |

SELFTEST 41/41 in every arm. The c3g game-capture replays (`node tools/jit-replay.ts --run probe-out/jit-capture-<w>-c3g.txt --lazy --switches VtOps=1,CallExit=1,NewVt=1,Inline=2,Wide=1,Bind=1,BoundCall=3`):

| World | Inputs ran | Differ / unstable / faulted | Per-call verify | Bound calls |
|---|---|---|---|---|
| BP | 4,307 of 4,466 | 0 / 0 / 0 | ok 1,080,046, MISMATCH 0 | 1,047 (GetHashCode 626, Equals 421), exceptions 0 |
| IP | 4,235 of 4,374 | 0 / 0 / 0 | ok 1,049,936, MISMATCH 0 | 910 (599, 311), exceptions 0 |
| SV | 4,275 of 4,416 | 0 / 0 / 0 | ok 1,084,301, MISMATCH 0 | 1,008 (636, 372), exceptions 0 |

The same three with `BoundCall=0` (stand-in binder only): BP 4,307 / IP 4,235 / SV 4,275 ran, 0 differ, 0 faulted, MISMATCH 0 (identical counts to the BoundCall=3 runs).

- **Native selftest** (`TestMonoJitBoundCall`): frame words, result in the receiver's slot, ctx+8 put back, exception -> exit with the slot unchanged, ForceJIT, runtime off then on, off-list and value-type refusals, a BoundCall=0 compile, counter offsets. It caught a real bug before any run: the first emitter pushed the arguments in the wrong order (ecx, ebp swapped).

### 22.8 Game port and checks

ts3native 0.36.250 (crash2diag took 0.36.249 on master first; the v193 slots 0x6258-0x6277 are its c2* counters). Checks: native selftest ok, `hook-sites --check` ok (no new patch site: BoundCall calls `0xE525C0` and only reads bytes), `patch-bytes-check` 3144 expectations, mismatch 0, `selftest-all` 227 PASS / 0 FAIL, `native-switches --self-check` ok.

Pair `boundcall-1113`: `game-copy/ts3native.asi.boundcall-1113` + the release package `ts3fixes.package.rc1111e`. Queue `tools/harness/queues/boundcall.json` (prepared, NOT RUN): `bp-boundcall-smoke` (5 min, `--ab boundcall` 1-min slices, stops the queue on FAIL), `bp`/`ip-boundcall-correct` (10 min, Mode=2 verify, CodeKB=4096, BoundCall=1, Count=1; gates script errors 0, OK line `BoundCall=0x3`, `bcHits>=1000`, `bcFills>=1`, `jitMismatch` / `jitFaults` 0, a `jitcount: end` line), `bp`/`ip-boundcall-ab` (10 min in-load A/B, 2-min slices, Mode=1, Count=0). Run: `node tools/harness/queue.ts tools/harness/queues/boundcall.json`.

### 22.9 Open

- I-484-1: the gain (A/B above).
- I-484-2: the count run's `jitcallee` lines name the remaining native callees (expected: none of the two rows at the comparer sites) and the `GetPrev` comparer class.
- I-484-3: the host stand-in binder matches the game's binder for these two rows (same invoker, body and inits). The correctness jobs check it in game (bound calls > 0, script errors 0, verify MISMATCH 0).

## 23. Bail census: the count build of the 11-12 plan (2026-11-13, branch `feature/monojit-bailcensus`, ts3native 0.36.251; built + selftest; ran 2026-11-13 as `bp-jit-bailcensus`, read in PLAN.md "MonoJit C4 + C5 ClauseLazy after the region fix"; native source merged 2026-11-17, the next native build carries it)

The 11-12 plan's "count build" (callee class and native-body flag per guard bail, §21.4 A2, I-476-1) was already folded into BoundCall's `Count=1` (§22.6, master 0.36.250): every guard "no lazy body" bail calls `JcnGuardBail`, and the count report prints one `jitcallee` row per guard site and target. This build only closes the hole that would have spoiled the census, and adds the ranked table.

- **The hole [verified: source]:** a site kept 4 targets; a fifth and every later one counted on the 4th row, under the 4th target's name and native flag. A polymorphic site (the `GetPrev` comparer, one shared body for many `Dictionary<K,V>`) would then credit unrelated callees to one class.
- **Fix:** `JCN_TGT` = 8 named targets per site, the rest on `tOther`, printed as `jitcallee <caller> <ip> <op> <lazy|normal> (other) native=? bound=0 nolazy=<n>`. The hot path is unchanged in kind: the same per-site scan (now up to 8 compares) on the sim thread, no allocation, no lock, only with `[MonoJit] Count=1`. `JitGuardSite` grows by 36 bytes (1024 sites = 36 KB of the region's data part, not of the code bytes; only with MonoJit on).
- **No new switch, counters or registry block:** `Count=1` (default 0) is the switch, the `jitcallee` rows are the table. Diag only: no behaviour change, no Sim in scope (household rule not touched).
- **Report:** `node tools/jit-hot.ts --game-count <ts3native.log> [--top 30]` adds the bail census to its output: guard "no lazy body" bails ranked by callee (bails in the run, share, EA native body yes / no / ?, sites, top site), from the last complete `jitcount` block (cumulative, so the last block = the run). `--self-check` has the format-string rows (match and no-match).
- **Checks:** native selftest ok (`TestMonoJitBoundCall` target rows: 10 targets, 8 named, 3 bails on `tOther`), `hook-sites --check` ok, `patch-bytes-check` 3148 expectations, mismatch 0 (no byte change), `jit-hot --self-check` 27 checks.
- **Queue:** `tools/harness/queues/jit-bailcensus.json` (prepared, NOT RUN): `bp-jit-bailcensus`, BP 10 min, the c3g switch set of master1112b's `bp-m1112b-jit` (Mode=2, Direct=1, DirectLeaf=0, CodeKB=4096) + `Count=1`, `BoundCall=0` (the census has to see the String comparer bails BoundCall would remove). Gates: version line 0.36.251, OK line with CodeKB 4096 / `Count=1` / `BoundCall=0x0`, a `jitcount: end` line, >= 1 `jitcallee` row, no verify MISMATCH, jitMismatch / jitFaults 0. Pair `bailcensus-1113` parked (`game-copy/ts3native.asi.bailcensus-1113`, sha256 8a728674, builds.json; ts3fixes rc1111e). Run: `node tools/harness/queue.ts tools/harness/queues/jit-bailcensus.json --no-smoke`.
- **What the run answers:** I-476-1 (share of guard bails whose callee is an EA native body; expected ~74% `String` on BP), the `GetPrev` comparer class(es), I-484-2 (native callees left after BoundCall's two rows). Region size: the census runs at the default 4096 KB; the jit-region A/B (4096 vs 2048) changes only the region and not these rows.

## 24. ClauseLazy back in the game, with guards (2026-11-13, branch `feature/monojit-clauselazy-guards`, ts3native 0.36.252, counters v195; built + host gates; run since: jit-bundle-ab-1113, jit-bundle-ab2-1114; default ON since b0507f79 [verified 2026-11-15: results])

Rodney 2026-11-13: "Build it and ship, as long as static analysis shows a gain and no performance penalty." So the C5 game path parked in f25275bb (§20.1, handoff C5) is back, behind the guards below. `[MonoJit] ClauseLazy` stays **0** until the bench gate (§24.4) is in. (§23 is the bail census on `feature/monojit-bailcensus`, not merged yet.)

### 24.1 What came back

The f25275bb removal reversed on top of master 0.36.250: `JitClauseMark`, `posProt`, the lazy-pass exits for every protected word, the proof line `jit: clause lazy body ...`, the ini key (OK line now ends `, BoundCall=0x%lX, ClauseLazy=%d`), `TestMonoJitClauseLazy` and the four `Array.Copy` list rows (`jit-hot.ts --emit-native` regenerates the same 119 rows from jit-hot.csv row 13, whose verdict is `compile` again). The 2 MB region problem that made the rows unsafe in §20.1 is gone (R1, `CodeKB=4096`).

### 24.2 Guards: found vs built

| Guard | Before (master + 9cb60639) | Now |
|---|---|---|
| (d) allow list | none: every clause method on the game list got a lazy body (host: 30) | `kJitClauseOk` in monojit.cpp: only `Array.Copy` with IL size 501 and the IL sha256 of the list row (= EA's bytes; the 5-arg `Copy(Array, int, Array, int, int)`, 2 clauses, 408 mint words). `JitOne` sets `g_jitClauseOk` from name, size and hash; any other clause method keeps its normal body only and counts `clNotListed`. Host: `MONOHOST_JITCLAUSELAZY=2` = the same list (name, 2 clauses, 408 words; the host does not hash). |
| (c) exceptions in try / handler regions | by design: every position in a try or handler range is a plain exit in the lazy body (frame written by JitLazyMat first), so EA's clause search, catch, finally and rethrow run on EA's frame; a handler resumes in the normal body | unchanged, confirmed in code (`JitClauseMark`, the `g_jitLazyPass && posProt[k]` exit) and in the host corpus block KCL (Array.Copy's catch paths: object[] with a string to int[], long[] to int[], object[] to string[]; clause callees with catch, rethrow, finally, uncaught types) with the allow list on: 0 differ (§24.3). A filter clause, any other kind or a range past the code: no lazy body. |
| (a) session kill switch, verify | per method only: a Mode=2 mismatch kills the **verified** method (`JitKill`); a clause method itself is never verified (`verifyOk = !rm[0x41]`), so its lazy body was checked only inside a verified caller's tree, and a mismatch there killed the caller, not the clause body | Mode=2 lazy bodies of clause methods start with `inc [clVerRuns]` (emitted only when verify is on; Mode=1 bodies have no such instruction). Each verified call stores `clVerRuns` at its start; a mismatch whose tree ran a clause lazy body (`clVerRuns` moved) calls `JitClauseKill(1)`: `FAIL mono jit clause lazy: verify mismatch ...: ClauseLazy off for the session`, every clause method's words back to EA's (`dead`), lazy cells and guard sites cleared, no new clause lazy body. Conservative: a clause body run by another activation during the same verified call also counts, which can only turn ClauseLazy off too early, never leave it on. |
| (b) fault fallback | none (a fault in compiled code was a game crash) | `JitClauseVeh`, a **last** vectored handler added with the first clause lazy body: on a first-chance system error (0xC0000000-0xCFFFFFFF; C++ throws 0xE06D7363, breakpoints and the reader trap's single steps pass) with eip inside a clause method's compiled code (lazy + normal body, `native0 .. +bytes`): `clFaults`++, `JitClauseKill(2)`, then `EXCEPTION_CONTINUE_SEARCH`. The faulting call itself is not resumed: a lazy body has no frame to hand to EA, and replaying the call is not exact after a partial copy (overlapping arrays). So the method and ClauseLazy go back to the interpreter for the session, and the fault still reaches the game's handlers (crash log as today). |

Counters v195 (0x62A8-0x62C7, registry `native-v195`): `clOn` (1 = in force, 0 after the kill), `clBodies`, `clNotListed`, `clKillWhy` (1 mismatch, 2 fault), `clFaults`, `clVerRuns` (Mode=2 only), `clSpare[2]`.

### 24.3 Host and native gates (no game run)

- Native selftest `TestMonoJitClauseLazy` (build.cmd: monojit ok, selftest ok): the old checks plus the allow list (right name / size / hash only; one hash bit or the size off = refused), an unlisted clause method gets no lazy body and counts `clNotListed`, the kill-switch table holds the two lazy clause methods, **no `clVerRuns` instruction in Mode=1 bodies**, the fault watch ignores a C++ throw and an AV one byte past the method, takes an AV inside (clFaults 1, clKillWhy 2, clOn 0, both cells NULL, both methods dead), no clause lazy body after the kill while a plain method still gets one, and a Mode=2 clause lazy body counts its entry (`clVerRuns` 1) on a lazy call. v195 layout static_assert.
- Host corpus, game switch set (`MONOHOST_JIT=verify`, Lazy, VtOps, CallExit, NewVt, Inline=2, Wide, FastCopy, Ldsflda = 1, DirectLeaf=0, **ClauseLazy=2**): 263 cases, **0 differ, 0 unstable, per-call verify ok 61,468, MISMATCH 0**; exactly one clause lazy body, `System.Array.Copy: 68 of 199 positions in clauses, 408 words, kind 0 try 205+15 handler 220+65, kind 0 try 317+15 handler 332+65`.
- Host replay of the three c3g game captures (`probe-out/jit-capture-{bp,ip,sv}-c3g.txt`, `--mode verify --lazy`, same switches): BP 4,466 inputs, 4,307 ran; IP 4,374 / 4,235; SV 4,416 / 4,275; all **0 differ, 0 unstable, 0 faulted, MISMATCH 0** (per-call ok 1,080,046 / 1,049,936 / 1,084,301). These captures predate the Array.Copy rows, so they hold no 5-arg Copy inputs of their own; only captured callers that reach Array.Copy run its lazy body. **A fresh game capture with the rows is still needed** (§24.5).
- IL branch coverage (`node tools/jit-coverage.ts --run`, lazy off + on): **FAIL for the new rows.** 5-arg Copy (il 501) 20 of 41 edges, 3-arg Copy (il 51) 3 of 5, the two long overloads (il 158, il 45) 0 (not compiled in the corpus); no reason rows. The 21 open 5-arg edges: the argument-check throws before the try (IL_0001, 000f, 001f, 0038, 0051, 00a0, 00b9 fall sides), IL_00ea / 00ee / 012b, the element-by-element loops (IL_019c, 01ae, 01c0, 01f2 both sides) and **both catch handlers (IL_0112, IL_0195 clause edges)**. The argument checks run natively in the lazy body, so these edges matter. So the KCL corpus block (built for exactly these paths, 11-08) does not reach them under the coverage switch set; to close: corpus cases per edge (null / negative / out-of-range arguments, rank mismatch, a mixed object[] to int[] copy that fails mid-loop) or reason rows, and drop the two long overloads from the list (not needed for ClauseLazy). The same run also lists 44 edges on master list rows with no reason row (master's `docs/data/jit-coverage.csv` predates the 115-row list); not touched here. Copy of the run: scratchpad, not committed.
- hook-sites `--check` ok; patch-bytes-check 3148 expectations, mismatch 0 (no byte patch in this change).

### 24.4 Gain and guard cost (static; bench pending)

- **Guard cost on the hot path, Mode=1 (play): zero instructions** [verified: emitter + selftest]. The kill switch is data (it clears `JitLazyCell.entry`, which every lazy call site reads anyway), not a check; the fault watch runs only when Windows dispatches an exception. Methods without clauses compile byte for byte as before (`lazyOk` is unchanged for `rm[0x41] == 0`), so **no penalty for other methods**. Mode=2 (verify runs, never timing): one `inc` per clause lazy body entry and one store per verified call.
- **Gain: not measured yet.** The saving is the lazy-call difference on calls into the 5-arg Copy from compiled code: the 3-arg `Copy(Array, Array, int)` (now compiled) calls it on every call [inferred: Mono 2.x shape; the host count's w44 site], so every 3-arg call, interpreted caller or not, takes the lazy path. Prior per-call estimate 22-33 ns (§18 host `JitLz` / `JitLzChain`), not this method. Rate: no game count has had Array.Copy on the list; the 11-13 bail census (BP, Count=1, rows absent) bounds calls from compiled code at <= ~10.5k/s, but that excludes the 3-arg path the rows add. At 10.5k/s x 22-33 ns = 0.23-0.35 ms/s; the true rate comes from the Count=1 correctness jobs (§24.5).
- The bench (interp vs compiled vs compiled + guards, ns/call median + p95, real 5-arg Copy body incl. the exception paths) is handed to the shared bench tool (the other JIT agent's `native/monohost` work); its numbers go into `docs/data/jit-gains.csv` (row "C5 ClauseLazy", pending) and here.

### 24.5 Not done / next

- **Superseded 2026-11-15:** `ClauseLazy=1` is the repo-ini default since b0507f79 (JIT pieces default ON after jit-bundle-ab2-1114 and the ip-jb2-verify PASS: `clFaults` 0, MISMATCH 0) [verified 2026-11-18: git, `native/ts3native/ts3native.ini`, docs/data/results/2026-11-14-queue-jit-bundle-ab2-1114.md]. The 11-13 verdict that follows is kept as written. The dedicated queue `jit-clauselazy.json` (Mode=2 + Count=1 per world, fresh-capture replay) never ran on its own; ClauseLazy ran only inside the bundle arms.
- 11-13 verdict: **stays OFF** (`ClauseLazy=0`): the gate is not passed. Open: the IL coverage gap of the Array.Copy rows (§24.3), the bench (gain vs guard cost), and a fresh game capture with the rows for the replay. Note for the release ini: `[MonoJit] Enabled=0` in every release so far and the release CI refuses any section outside its list, so `ClauseLazy=1` in the release ini is inert until MonoJit itself ships; until then it can only be ON in MonoJit test bundles.
- Queue `tools/harness/queues/jit-clauselazy.json` (prepared, NOT RUN; correctness only, `--no-smoke`): `{bp,ip,sv}-clauselazy-correct` 10 min Mode=2 verify + Count=1 (gates: no MISMATCH, no kill-switch line, proof line, `@clOn>=1,@clBodies>=1,@clKillWhy<=0,clFaults<=0,clVerRuns>=1`), then `{bp,ip,sv}-clauselazy-capture` 15 min Mode=1 Capture=1 for the fresh-capture replay gate. Pair `clauselazy-1113` parked (builds.json). The Count=1 rows give Array.Copy's calls/s per world for the gain model.
- Unverified: that mint throws inside EA's interpreter never raise a first-chance system exception with eip in our code (the VEH only acts then); that no game path enters the 5-arg Copy's lazy body from a frame whose fault the game would otherwise handle (none known: compiled code has no SEH of its own).
### 24.6 Coverage and bench closed on the host (2026-11-13; game: run since in the JIT bundle arms, default ON since b0507f79, see §24.5)

- **List:** the two long overloads (`Copy(Array, long, Array, long, long)`, `Copy(Array, Array, long)`) are off the [MonoJit] list (`jit-hot.ts` `LEFT_OUT`; 117 bodies). They had no known caller and 0 corpus edges; ClauseLazy needs only the int overloads.
- **Why the old cases missed the edges** [verified: trail log]: EA's interpreter carries an exception thrown in `Array.Copy` past a catch two frames up, so `JitKC3.Bad` escaped its case after the first throw and its other ten calls never ran; the 5-arg body ran once in that case. New corpus case 242 `JitKCL.Edges` puts every Copy in a try of its own caller.
- **Handler hits:** monohost's cover file now has `H <handler word> <runs>` per clause (the handler's first position run compiled); `jit-coverage.ts` maps them to the IL handlers in clause order (before, every handler counted as a miss). The lazy-on coverage arm adds `MONOHOST_JITCLAUSELAZY=2`, so the shipped lazy body is what is measured.
- **Coverage** (lazy off + on, case 110 `JitKO.S1AF` run out: its known stack-trace-text differ, §10 of docs/207, which a new class in MonoHostTest.dll brings back): 3-arg Copy **5 of 5**, 5-arg Copy **34 of 41** (was 20). The 7 left are the backward element loop's catch handler: `IL_0195` clause and the branches `IL_019C`, `IL_01AE`, `IL_01C0` (both sides). That loop runs only when source and dest are the same array (`IL_00EA` brfalse after `ReferenceEquals` not taken) with `source_pos <= dest_pos` (`IL_00EE` bgt not taken) and FastCopy refused (rank 2 / non-zero lower bound): SetValueImpl then stores a value GetValueImpl just read from that array and cannot throw [verified: IL; the loop itself runs in `JitKCL.Edges` on one `int[2,3]` both ways]. Reason rows in `docs/data/jit-coverage-reasons.csv`.
- Corpus with the game switch set and `ClauseLazy=2`: 264 cases, 1 differ (case 110 only, as above), MISMATCH 0, one clause lazy body (System.Array.Copy).
- **Regenerated `docs/data/jit-coverage.csv`** (separate commit; it predated the list): 117 bodies, 400 edges, 342 hit. Against the bar, not fixed here: 44 list bodies the host corpus never compiles (39 `*Component.get_BaseType`, `ScriptObject.get_Proxy`, `ScriptProxy.get_ObjectId`, 5 `Enumerator..ctor`), entry edge only, so `jit-coverage --self-check` FAILs until they get corpus calls or reason rows.
- **The 44 closed with corpus calls, 0 reason rows** (2026-11-13): accessor fixtures in `native/monohost/JitAccessors.cs` (`ProxyCase`, `ProxyIdCase`, `BaseTypeCase` over every listed ObjectComponent subclass, `EnumCtorCase` through reflection for Hashtable, SortedList, SortedList<,>, MatchCollection, LinkedList serialization constructors), each compiled and compared with the interpreter (corpus 268 cases, 0 differ but case 110, MISMATCH 0). The abstract PortalComponent, PartComponent and RoutingComponent get bare `Fx` subclasses: an exception in a fixture would end the whole case. `jit-coverage.ts --run` now accepts a stack-trace-text-only differ (the known case 110), so it no longer needs case 110 run out. `jit-coverage --self-check` OK, selftest-all 230 PASS.
- **Bench** (`tools/jit-piece-bench.ts --cases 32,33,34`, game switch set in both arms, `base` ClauseLazy=0 vs `clauselazy` =2, 4 rounds x 9 reps, core 1; `probe-out/jit-bench/clauselazy.csv`), ns per Copy call, median / p95:

| case | interp | compiled ClauseLazy=0 | ClauseLazy=2 | saving |
|---|---|---|---|---|
| 32 5-arg int[] 4-64 | 146.6 / 174.7 | 66.9 / 86.3 | 43.2 / 55.8 | 23.7 |
| 33 5-arg object[] 8-32 | 144.3 / 177.5 | 123.0 / 149.7 | 97.6 / 139.0 | 25.4 |
| 34 3-arg int[] / object[] | 279.7 / 334.4 | 141.0 / 184.5 | 100.8 / 136.4 | 40.2 |

  Checksums equal between the arms and against the interpreter. Model: 23.7-40.2 ns x <= 10.5k calls/s (BP bail census, an upper bound; the real rate comes from the Count=1 jobs) = **0.25-0.42 ms/s**. Verdict: **gain, no penalty** on the host; `ClauseLazy` stays 0 until the game correctness jobs and the fresh-capture replay (§24.5). The bench tool now writes one monohost log per run (`MONOHOST_LOG`).

## 25. Piece bench: host ns per call for every MonoJit piece (2026-11-13, branch `feature/jit-default-on-1113`, host only)

§23 is the bail census (branch `feature/monojit-bailcensus`), §24 ClauseLazy's (its own branch). Rodney: bench every built JIT piece and total the modelled gains.

- **Tool** `tools/jit-piece-bench.ts` (`--self-check`): monohost runs `HostTest.JitBench` cases (the game's real method bodies from `game-copy/assemblies`, EA's interpreter and our compiled code in one process). Per process the reps alternate interpreter / compiled (`JitSetPatched`); one process per arm (env set, e.g. `MONOHOST_JITBOUNDCALL=3`), arms A B B A across rounds. Columns: interp, compiled (first arm), compiled + the piece (later arms); median and p95 per call over all reps, the empty loop (case 20, same process) and the case's step taken off. Warm-up: every case runs 4096 iterations before timing. Pinned: `MONOHOST_JITCORE` (default 2), high priority; the tool refuses a core in the running game's affinity mask.
- **monohost change:** `JitBenchRun` swaps arm order per rep (was interpreter first always), keeps the best-of line (`tools/jit-bench.ts` parses it), adds `jitbench reps case <c> step <s> <interp|compiled> <ns>...`; `MONOHOST_JITCASES=<list>` times only those cases (+ case 20) and skips MintBench.
- **Ledger** `docs/data/jit-gains.csv`: one row per piece (bench ns, game calls/s per world and their source run, modelled ms/s, guard cost, verdict, bench commit); `node tools/jit-gains-total.ts` sums per world for default-ON pieces, all built pieces and parked estimates, and checks every row. Modelled, not measured.
- **How to bench one piece:** `docs/data/jit-bench-howto.md`.
- **Smoke [measured, host, 2026-11-13, core 2 while a game queue ran on 0xFFF0]:** case 14 (trivial compiled call), 2 rounds x 5 reps: interp 14.3 ns (p95 21.9), compiled 13.7 (16.3), compiled + `MONOHOST_JITLAZY=1` 14.7 (17.3, +1.0 vs base). Proves the tool only; no piece is judged here.
- **Shared guards [verified: source, monojit.cpp]:** a verify mismatch (Mode=2) unpatches that method for the session (`JitKill` + `JitLazyOff`); a fault inside the compiler stops all compiles (`g_jitDead`, `jitFaults`). Not present: a session-wide kill of all compiled code on the first mismatch or runtime fault, and a sampled verify cheap enough for play (Mode=2 is correctness-only). The ClauseLazy branch reserved counters v195 for "session kill switch, fault fallback" (`cl*`); not duplicated here, so one shared mechanism can come from there.
## 26. T4096: the method table past 2048 (2026-11-13, branch `feature/monojit-table-4096`, ts3native 0.36.254, counters v196) — built; run only inside the JIT bundle (`MaxMethods=4096`, jit-bundle-ab-1113 / ab2-1114), own queue never ran [verified 2026-11-15: results]

**2026-11-18:** its own queue `jit-table-4096.json` is deleted (superseded by §30 J2 `mono-jitsmall-table-1118`; 4096 is the repo default).

**Why [verified: counters].** In the BoundCall runs of 11-13 (`probe-out/queue/boundcall-2026-11-13-<bp|ip>-boundcall-ab-*-native.json`, `Mode=1`, `CodeKB=4096`) `jitMethods` = 2048 in BP and IP, `jitCodeKB` 3974 / 3971 of 4096, `jitFullN` 0, and the log names more than 32 `method table full` refusals. The `Mode=2 Count=1` jobs of the same run stop earlier on the region: 1622 methods, `jitFullN` 3972 (BP) / 3597 (IP). So at R1's 4096 KB both limits coincide in `Mode=1` (~1.94 KB a body), and raising only the table would buy ~60 bodies. T4096 raises both.

**Where the 2048 lived [verified: source, `native/ts3native/monojit.cpp`].** `JIT_METH_N` sized `g_jitMeth` (carved in `JitAlloc`) and `JcnTabs::calls` / `posRun` (count mode). Tied to it: `JIT_POS_N` 49152 (24 positions a method), the ip table `JIT_TAB_N` 2^16 (positions stay under 3/4 of it; `JitEnter`'s `and eax, 0xFFFF` is that mask as an immediate), lazy cells `JIT_CELL_N` 2048 and guard sites `JIT_GUARD_N` 1024. Not tied: `JIT_NEW_N` (verify's per-depth new-object set), `JIT_VD`, the capture tables. The host had `g_jitMeth[4096]` and its own limit at 3/4 of a 2^16 ip table.

**What changed.**
- `[MonoJit] MaxMethods` (512-4096, default 4096) sizes methods, positions (x24), lazy cells (x1) and guard sites (x1/2) at install. The ip table is 2^17 always (mask `0x1FFFF` in `JitEnter`; a cap above 4096 would need 2^18: `shortcut:` comment in the source).
- `[MonoJit] CodeKB` default 8192 (was 4096). Repo ini: `CodeKB=8192`, `MaxMethods=4096`.
- Guard: `JitAllocOrFallback` tries MaxMethods + CodeKB; if `VirtualAlloc` fails it tries 2048 methods and min(CodeKB, 4096 KB) and logs `jit: no address space for MaxMethods=... fell back to 2048 methods and ... KB`; if that fails too, `SKIP mono jit: no address space for the region`. The startup line adds `<n> methods (MaxMethods)`.
- Counters v196 (`native-v196`, 0x62CC): `jitTableFull` = compiles refused with "method table full"; `jitMethCap` = the table in force (4096, or 2048 after the fallback). Placed after master's v918 (`resv6018[173]` holds 0x6018-0x62CB for v189-v195 / v918 here); sizeof 6325 int32. `tools/probe/agent.js` takes master's counter list plus the two names.

**Address space [measured: selftest arithmetic over the real struct sizes, one allocation, only with `[MonoJit] Enabled=1`].** R1 (2048 methods, ip table 2^16, 4096 KB code): 5868 KB. T4096 (4096, 2^17, 8192 KB): **11512 KB (+5644 KB: +4096 code, +1548 tables)**. Fallback (2048, 2^17, 4096 KB): 6892 KB.

**Host mirror (`native/monohost/monohost-jit.cpp`).** ip table 2^17, code pool 8 MB, `MONOHOST_JITMAXMETHODS` (512-4096, default 4096) with the same "method table full" refusal and a count in `JitStats` (`jit: method table <n> of <cap> ..., <k> refused "method table full"`). `MONOHOST_JITFILL=<n>` takes n rows (21 positions each, spaced every 3rd word of a 64-word dummy body no mint word lives in) before the first compile, so the corpus's methods compile at rows past n in a crowded ip table. Bug fixed on the way: `JitMethOf` (verify mode, every fresh call) scanned every row; with 3000+ rows the M5 throughput checks fell under their pass bar (15-16 main passes vs 20; wrong results 0). It now goes through an rm -> row hash.

| Host run (corpus, `MONOHOST_JIT=verify`, 260 cases) | Rows / ip entries before | Compiled after | Differ | Per-call verify | "method table full" |
|---|---|---|---:|---|---:|
| defaults | 0 / 0 | 1051 (22487 entries) | 0 | ok 63422, MISMATCH 0 | 0 |
| `JITFILL=2100` | 2100 / 44100 | 3151 (66587 entries) | 0 | ok 63422, MISMATCH 0 | 0 |
| `JITFILL=3050` | 3050 / 64050 | 4096 (86449 entries) | 0 | ok 63422, MISMATCH 0 | 5 |
| `JITMAXMETHODS=2048 JITFILL=2100` | 2048 / 43008 | 2048 (nothing compiled) | 0 | ok 0 | 1052 |
| Replay `probe-out/jit-capture-bp-c3g.txt --mode verify`, `JITFILL=2100` (4466 inputs, 4307 ran, 0 unstable, 0 faulted) | 2100 | | 0 | ok 1080056, MISMATCH 0 | |

Selftest: the one known `AS-install` FAIL ([AutShadow] lane) in every arm, nothing else. Native selftest (`monojit: ok`): MaxMethods clamp, fallback (forced alloc failures: 2048 / 49152 positions / 2048 cells / 1024 guards / 4096 KB code; both failing = false), counter offsets, a full table refuses with its own reason, counts `jitTableFull`, patches nothing. `hook-sites --check` ok, `patch-bytes-check` 3143 ok 0 mismatch, `selftest-all` 221 PASS 0 FAIL.

**Open [inferred, not measured].** (1) Game run: the table and region in force (`jitMethCap`, `jitRegionKB`), `jitTableFull` 0 or not, `jitFullN`, and whether 8192 KB is enough in `Mode=2`/`Count=1` (1622 bodies filled 4096 KB there, ~2.5 KB a body, so ~3300 at 8192). (2) `JitLazyCellFor` is a linear scan, and `JitGuardFill` runs it on the sim thread each time a guarded site's inline cache changes target; 4096 cells double its worst case. (3) `JitOne`'s repeat-transform check scans every row once per transform. (4) No game data yet on how many bodies past 2048 are hot; the model and the queue are the next agent's (`docs/handoff/jit-table-4096-1113.md`).

**Model: what the table past 2048 buys (queue/model agent, 2026-11-13; [inferred], a LOWER BOUND; no game run).**
- Demand [verified: logs]. The BP Count=1 run (`probe-out/queue/jit-bailcensus-2026-11-13-bp-jit-bailcensus-1053-ts3native.log`, `Mode=2`, 4096 KB): 1671 bodies compiled, 3891 more refused "code region full" asking 79 MB, 32 "IL hash not known": ~5600 eligible methods are first-used in 10 min. The Mode=1 BoundCall run (BP/IP): 2048 compiled, 3508 refused (mostly "method table full"). So 4096 rows still leave ~1500 refused; T4096 adds the next 2048 methods in first-use order.
- Calls [measured: `jitcalls` rows, last count block, calls by compile index; the 6000-line cap leaves ~200-560 rows out]. Compile-index 1000 and up (BP 589 rows, IP 546): 6.27 M / 6.03 M calls over the run, 98% trimmed mean ~1.7k calls a body, median 52-56, idx 1300+ mean ~1.6k, median 38. The tail is a few heavy `Dictionary`2` variants (idx 1193-1201 and 1464: 0.23-1.5 M each, inside the first 2048 anyway).
- Gain a call [from `docs/data/jit-bench.csv`, host bodies, 88 rows]: saved ns median 22 (p25 11, p75 36). Tail bodies are small and cheap; the p25 is the safer pick.
- Estimate: extra 2048 bodies x ~1.6k calls / ~600 s = ~5.5k calls/s (the denominator is the 10 min play, so calls/s is itself low; halved once more for compile index 2048-4095 coming after 1300+) x 11-22 ns = **~0.03 - 0.12 ms/s a world** (BP and IP alike; SV has no 11-13 count run, the 11-08 ones predate the refusal log). The median-only reading is ~0.003 ms/s. Lower bound because refused bodies are never counted (a hot body refused at #2049+ is invisible) and the first-use order hides how many of the 3.5k refused are hot.
- Verdict: T4096 is a headroom change (no cliff at 2048 rows, `jitTableFull` 0 in `Mode=1`), not a ms/s gain by itself; the Count=1 jobs of the queue replace this guess with measured methods and calls/s.

**Lazy-cell search cost (host micro-bench, 2026-11-13, core 0 only; `MONOHOST_JITCELLBENCH=<n>`, `JitStats` line `jit: lazy cells ..., searches, rows walked a search`).** [measured] A hit at a uniform position walks N/2 rows: **247 ns at N=2048, 474 ns at N=4096** (0.23 ns a row, 200000 searches); a miss walks N rows (about 0.5 / 0.95 us) and then inserts. The host corpus (260 cases, lazy, 431 cells) made 1173 searches, 185 rows each. So 4096 cells add ~0.23 us a search over 2048. It matters only above ~430 fills/s (0.1 ms/s at 0.23 us extra) [inferred]. The game rate of `JitGuardFill` calls is NOT measured (no counter; the comparer guard bails of ~16-19k/s are an upper-ish bound for flip-flopping sites, a monomorphic site fills once). Smallest fix if the run shows a cost: `JitLazyCellFor` through a 2^13-entry open-addressing `rm -> cell index` hash carved in `JitAlloc` (the same shape as the host's `JitMethOf` hash); or, smaller, a one-entry last-hit cache. Cheapest decision aid first: a `jitCellScan` counter (searches, rows walked) next to `jitTableFull`, only if the Count=1 jobs show time in `JitGuardFill`.

**Queue.** `tools/harness/queues/jit-table-4096.json`: bp/ip/sv-jit-t4096-verify (Mode=2, 10 min each, first stops the queue), bp/ip/sv-jit-t4096-count (Mode=2 Count=1, 10 min each); ~6 x 14 min = ~85 min game time. Pair `game-copy/ts3native.asi.table4096-1113` (sha256 62a31950..., builds.json). `jitMethCap` / `jitRegionKB` are startup values: `flatDelta` now keeps their after value (they read a delta of 0 before; jit-region.json's `jitRegionKB>=4096` had the same flaw).
## 27. RetTeardown: a compiled ret runs EA's ret + frame return natively (2026-11-13, branch `feature/monojit-ret-teardown`, ts3native 0.36.255, counters v197; built + host gates; host bench no gain, stays off (2709bf70, unmerged branch); never run in game, `RetTeardown=0` in every queue [verified 2026-11-15: git, queues])

**CLOSED 2026-11-18 (J8 of the Dalexlol JIT list; no code change).** Not built further and not queued. Correction to the heading: 2709bf70 is an ancestor of master (merged through the jit-bundle-1113 integration), so the code is on master behind `[MonoJit] RetTeardown=0` (repo and release ini), where it emits the old exit byte for byte (zero instructions, §27 Guards) [verified 2026-11-18: `git merge-base --is-ancestor`, `native/ts3native/ts3native.ini`]. Reasons: the host bench shows no gain (hit path 0 to +3 ns per ret, bail path +2.4 to +5.9 ns, docs/data/jit-gains.csv row B3), the modelled ceiling is 1.92 ms/s over E1 at best, and E1 (`[Binder] TypeHandleDirect`, ON since b0507f79) already took the largest ret share (`get_Value`). The branch `feature/monojit-ret-teardown` has nothing left that master lacks and can be deleted. Reopen only if a game count shows ret exits well above the census (then a Mode 2 + Mode 1 queue first). Removing the inert code is a separate refactor, not done here.

Census piece B3 ("ret frame teardown", §21 table, 4.39 ms/s of held-back time). **Target is the remainder over E1 only:** the 4.39 includes `RuntimeTypeHandle.get_Value`'s 2.47 ms/s, which E1 (§20.6, `[Binder] TypeHandleDirect`, on this branch's base) removes outright, so RetTeardown is modelled against **~1.92 ms/s at most**, incremental over E1 [inferred: census split, not measured].

**What it does [verified: disassembly + selftest].** Today a compiled normal body's `ret` / `ret.void` is an exit: `mov [ebp-4], edi; jmp [table + op*4]` into EA's ret (`0xE591FF` / `0xE59236`), the frame return (`0xE543C7`) and EA's dispatch head (`0xE544D5`). With `[MonoJit] RetTeardown=1` the exit jumps to one shared native block (emitted once at the start of the JIT code region, 4 KB, read-only + execute after emit) that is `[MonoFast] CallPath`'s McRet / McRetVoid / McRetTail (mintcall.cpp, host-verified bit-exact against EA, docs/139 §8) without its verify hooks: the eligibility tests first (values left on the eval stack, depth 0, yield, pending exception, newobj return, arena pop across a chunk, base 0 / chunk 0), any of them jumps to the bail (the old exit, byte for byte), then the 8-byte value copy (`ret` only), the record pop and `movzx` dispatch of the caller's next word through the live table (words past 0x1C0 to EA's unimplemented handler). ret.vt and every ret inside a lazy body are unchanged. Steam 1.67 only: install requires table[6] / [7] to be EA's handlers (or CallPath's) and MonoJit already refuses to start unless CallPath's `kMcCode` hashes are stock.

**Guards.**
- Off = zero instructions: `RetTeardown=0` (repo and release ini) emits the old exit; nothing is allocated or hooked [verified: selftest compares the EmitExit bytes, 30 bytes off / 16 on].
- Verify (Mode=2; host `MONOHOST_JIT=verify`): every VerifyEvery-th eligible ret (host: `MONOHOST_JITRETTD_EVERY`, default 1) runs twice from one snapshot, the block then EA's real handler. Both end in a dispatch of the caller's next word, which is caught by pointing the caller record's saved ip (`[rec + 4]`) at a private JIT_OP word registered in the ip table, so `JitEnter` -> verify -> `JitRtTrap` catches both [verified: EA's ret path writes edi only to `[ebp-4]` and the register]. Compared: frame `[ebp-0x80, ebp)` minus EA's dead scratch slots (McScratch), the state arena words, chunk, thread context, the caller record block, both invocations, the return slot, the caller's eval top, plus edi / esi / esp. Only rets that pass the exact eligibility predicate are sampled, so EA's path cannot reach its exception / frame-save / exit paths while the trap is set.
- Session kill switch: a mismatch or fault writes `jmp short bail` over the 2-byte `mov edi, edi` at each entry; no new site is emitted. `rtdKillWhy` 1 = mismatch, 2 = fault. Log `FAIL mono jit ret teardown: ...`.
- Fault watch: vectored handler, only for eip inside the block; inside the read-only tests the fault resumes at the bail (EA runs the ret from the same state), after the first write it kills and passes the fault on.

**Switches and counters.** Game `[MonoJit] RetTeardown` (0/1, default 0); host `MONOHOST_JITRETTD=1`, `MONOHOST_JITRETTD_EVERY=<n>`; `tools/jit-replay.ts --switches ...,RetTeardown=1`. Counters v197 at `0x62D4` (`docs/registry.md`): `rtdOn, rtdSites` (exits emitted to the block), `rtdBails` (block took the old exit), `rtdVerified, rtdMismatch, rtdVSkipped, rtdFaults, rtdKillWhy`. OK line ends `, RetTeardown=<0|1>`. Host logs `jit ret teardown: on, sites, bails, verified, MISMATCH, skipped, faults, kill` (corpus end and replay summary).

**Host gates (2026-11-13) [measured].**
- Native selftest `TestMonoJitRetTeardown`: ret / ret.void field checks on a fake frame, 9 bail cases, EmitExit bytes on / off / ret.vt / after kill / Mode 2, the Mode 2 differential through the real `JitEnter` (ok for ret and ret.void), a negative control (a wrong "EA" that bumps `[esi-8]` gives mismatch + kill + patched entries), a fault in the tests (bail, `rtdFaults` 1, KillWhy 2). `selftest ok`.
- Corpus (264 cases in the host run, 243 from `jit-corpus.ts`; new KRT block, 4 cases: every return shape I / L / D / F / B / object-or-null / string-or-null / void / vt, ctors and virtual / instance returns, chains three deep, recursion 40 deep, a divide by zero unwinding through three compiled frames with no handler and caught outside / in a compiled caller), game switch set (`MINTCALL=fast`, `LAZY`, `VTOPS`, `CALLEXIT`, `NEWVT`, `INLINE=2`, `WIDE`, `FASTCOPY`, `LDSFLDA`):
  - verify + RetTeardown: 1 differ (`JitKO.S1AF`, the known stack-trace-text case, docs/207 §10, same with RetTeardown=0), 0 unstable, per-call MISMATCH 0; `jit ret teardown: verified 1327, MISMATCH 0, skipped 0, faults 0, kill 0`.
  - on + RetTeardown (block live, no verify): same 1 known differ; `sites 1422, bails 43183` (the corpus driver calls compiled bodies from native code, so most rets are depth 0 and correctly bail), faults 0, kill 0.
  - Selftest result 34 / 35 in every arm incl. RetTeardown=0: the one failure is the known `AS-install` contract-version check (docs/207 §10).
  - Fixed in passing: the first `Shapes` draft wrote a static, so verify's second run saw a different value (MISMATCH with RetTeardown off too); now a per-call array.
- Replay (c3g captures, `--mode verify --lazy`, `VtOps=1,CallExit=1,NewVt=1,Inline=2,Wide=1,RetTeardown=1`): BP 4466 inputs / 4307 ran, IP 4374 / 4235, SV 4416 / 4275; **0 differ, 0 unstable, 0 faulted, per-call MISMATCH 0** each; ret teardown verified 4 / 4 / 5, mismatch 0. The replay calls each captured method from the host (depth 0), so it barely reaches the block: the corpus is the real coverage gate here, the game Mode 2 run the final one.
- IL coverage: RetTeardown adds no list rows and compiles no new IL (it only changes the bytes of an existing exit), so `jit-coverage` is unchanged by construction [inferred from the diff].
- hook-sites `--check` rc 0; patch-bytes-check 3143 ok, 0 mismatch; selftest-all 226 PASS, 0 FAIL.

**Open risks.**
- Mode 1 has no verify: the block runs unchecked except the fault watch. Only the Mode 2 queue below proves it on game data.
- Verify adds two JitEnter trips per sampled ret (`jitCalls` +2 each); Mode 2 timing is not representative (as for every verify arm).
- EA's scratch slots (0x18, 0x1C, 0x24, 0x28, 0x34, 0x48, 0x50, 0x54, 0x58 below ebp) are excluded from the compare; they are dead across dispatch per CallPath's proof (docs/139), not re-proved here.
- Gain unknown: the bail rate in game decides it (a ret to a depth-0 or newobj caller pays the tests and then the old exit). Bench next, then a Mode 2 + Mode 1 game queue.

## 28. jit-bundle-ab2-1114 `bp-jb2-on` crash: crash I/V site, not JIT code (2026-11-14, static triage)

Run: queue `jit-bundle-ab2-1114`, job `bp-jb2-on` (BP, seed 12345, 10 min, bundle ON: MonoJit core + Wide + Inline=2 + BoundCall + MintFuse Sub + TypeHandleDirect + `[MonoFast] CallPath=1`), ts3native 0.36.256-jitbundle2 (branch `bugfix/jit-bundle-ab2-1114`, contains the Satb cold park merge `090a2931`). Died 15:51:34 UTC, ~6.5 min into the profile. The OFF arm `bp-jb2-off` passed. Sources: the job's `ts3native.log` (forensics from line ~11060), EA report `xcpt LAPTOP-M15 26-11-14 23.51.34.txt`, `game-copy/ts3native.map.jitbundle2-1114`, docs/67 §11 / §26. No minidump.

| | |
|---|---|
| Fault | sim thread 34008 (`mono thread: ... tid 34008 (sim)`): AV reading `0xFF37FF91` at `0x84EAC3` `mov eax, [edx+0x10]`; `ecx` `0x3EE1B958` = actor `[element+0x1C]`, `edx` `0xFF37FF81` = its vtable word (garbage: freed and reused block) [verified registers] |
| Site | the same 11-byte ask as crash I (docs/67 §11, vtable word 0) and crash V (§26, `0x002B002B`): the follower list walker `0x84EA00` calls slot `+0x10` of a `ConformToRouteController`'s raw actor pointer [verified address; actor type per §26.4] |
| Native frames | `0x957297` (`Locomotion_UpdateAgent 0x957210`) -> `0x956C6C` (agent step `0x956850`) -> `0x95669F` / `0x956684` (`0x9564A0`) -> `0x9559DE` -> `0x84EA00`. Matches crash I's path [verified stack refs vs docs/67 §11.1] |
| `0x03E...` refs | inside **ts3native.asi** (module `0x03D70000-0x0482E000`), not the JIT code region: `0x03E38A37` = `UnAgentThunk+0x437` (agent update wrapper; `[UnseenThrottle]`/`[UnseenGhost]` off, `[UnseenFallback] FinishWalk=0`: plain pass-through to `0x957210`), `0x03ECA5F8` = `_ts3native_counters` (data), `0x03E445B0` = `__except_handler4` (stale stack word) [verified map]. **No JIT-compiled method on the stack** |
| Second AV | `0x00008BF1` from `0x004D7001..` while the crash path ran: handler-path noise after the first fault |
| Not these | SpeedTree rebuild (`0x7B7040` / `0x95CFD0`): different site. Satb `mono_class_init`: the cold-park ring is quiet (last sim entry with domain `0x7FFF0F00` 192 s before, state 0). Quit: the profile was still running |

**Ours?** Both arms run the master ini: `[Discourage] DestroyPark=1` (P5c parked and released objects up to 0.7 s before the fault; the release ring has no object within 0x400 of `ecx`, as expected when the freed block is a separately allocated AnimationComponent, docs/67 §11.3 candidate A) and `[EaCrashFixes] ConformActor=0` (the guard written for exactly this site, docs/67 §26.4). The JIT pieces run managed code only; none touches the locomotion controller list or native actor lifetime [inferred: no JIT frame, no JIT write path to native objects known]. Verdict: **crash I/V family (EA raw actor pointer, possibly widened by DestroyPark's zombie window), not attributed to the JIT bundle** [inferred]. One ON crash vs one OFF pass is no evidence either way for a rare race; by the crash rule it stays ours until a ConformActor-on run shows it gone.

This is the first sighting in our own normal BP play since crash I (2026-10-22): it is the missing "seen in play" for the 2026-11-01 release rule (PLAN.md release rule audit), and the OFF-arm repro the earlier `eafix-offarm` queue never got.

**Next (no build needed, ini only).**
1. Repro: BP ON arm with `[EaCrashFixes] ConformActor=1`, x3 (same build, same seed). Pass = 3 clean runs, `^OK   ea fix: ConformActor` line, `caSkip[1]`/`caSkip[2]` > 0 is the direct proof the guard fired. Optional control: ON arm with `ConformActor=0`, `DestroyPark=0`, x3 to split the DestroyPark share.
2. If ConformActor fires and the runs stay clean: `ConformActor=1` default (rare-crash rule: seen + repro + fix works).
3. JIT bundle verdict unchanged by this crash; if a crash recurs with ConformActor=1, rerun ON with one piece off at a time (CallPath first, then BoundCall), 3 runs each.

Effort: triage ~40 min; repro queue 3-6 live jobs x ~12 min.

## 29. FaultRecover: runtime fault recovery for every compiled body (2026-11-15, branch `feature/mono-jitfault-1115`, ts3native 0.36.263-jitfault1, selftest ok; RUN in game 2026-11-16, gate PASS, ON on master)

**Game gate passed 2026-11-16 (J3 of the Dalexlol JIT list; no new queue needed)** [verified 2026-11-18: docs/data/results/2026-11-16-queue-mono-jitfault-correct-1116.md, -rerun1-1116-1116b.md, the jsonl rows and the job ts3native.log]. `bp-jitfault-forced` (asi master-1116, FaultTest=RuntimeTypeHandle.get_Value, FaultTestN=1000, TypeHandleDirect off in that job so get_Value is compiled): `jit: FaultTest armed`, then `jit: fault recovered: 0xC0000005 at eip ... in System.RuntimeTypeHandle.get_Value word 0`, `frRecovered` 1, `frPassed` 0, `frTestCalls` 1000 (stops there: method back in EA's interpreter), 0 new script errors. `bp-jitfault-on` PASS; `ip-jitfault-on` failed once on 1 new script error and PASSed on rerun with `sv-jitfault-on` (correctness PASS; timing VOID as noisy, not a timing queue). The 2026-11-15 runs (queue `-1115-mm`) failed only their early gate (`frTestCalls=0`: on that build get_Value was never compiled under TypeHandleDirect=1, fixed in the 1116 queue). `[MonoJit] FaultRecover=1` is in the repo ini.

docs/223 §8 risk 1 "Recovery" and the designed-not-built-1115 gate before MonoJit ON. Before this only clause methods had a fault watch (`JitClauseVeh`, §24: kill + pass on); a fault in any other compiled body was a game crash. **Decision (Rodney 2026-11-15): ships ON with the JIT** (`[MonoJit] FaultRecover`, code and repo-ini default 1; `0` = off); queue `mono-jitfault-correct-1115` is its gate.

| | |
|---|---|
| Handler | `JitFrVeh` (monojit.cpp), a **first** vectored handler, installed by `ApplyMonoJit` with the JIT. Takes only system faults: access violation, in-page error, illegal / privileged instruction, integer divide / overflow, stack overflow. Breakpoints, single steps (the reader trap), C++ and managed throws pass untouched. |
| Ours | eip inside a compiled method (`native0 .. +bytes`, lazy + normal body), or on the sim thread a return address into one in the top 64 stack words (follows `E8`, `FF 15` or `FF D0+r`: a helper the body called). Neither: `EXCEPTION_CONTINUE_SEARCH` with nothing touched (no counter, no log). In the region but in no method (the RetTeardown block): logged, passed on. |
| Always | the method is off for the session (`dead`, EA's words back, lazy cells and guard sites cleared) and its name is refused by later compiles (`JitOne`: "faulted earlier this session (FaultRecover)"; 32 names). A clause method also fires the §24 kill switch. |
| Resume (exact only) | Mode=1, no Capture, sim thread, eip in the **normal** body, the faulting instruction not a string op, and every instruction from the position's first byte to eip passes `JitFrClean`: a small x86 decoder of the emitter's forms that allows loads, compares, tests, jumps, scratch-register writes (eax / ecx / edx / edi) and `inc [counter]`, and refuses any other store, push / pop / call, x87 / SSE, a write to esi / esp / ebp / ebx, and unknown bytes. Jumps inside a position only go forward and backward jumps only reach position starts (Em / Fix), so the path to eip ran only checked bytes; x86 faults are precise, so the faulting instruction did nothing. The interpreter state is then the position's start state, and the handler does what `EmitExit` does: `[ebp-4]` = `edi` = the position's ip, `eax` = `edx` = its original word, eip = the live jump-table entry. EA's handler runs the instruction again (a null throws NullReferenceException as without the JIT; a fault EA also has happens in EA's code, outside our region, and goes on). Count `frRecovered`, log `jit: fault recovered: <code> at eip <eip> in <method> word <n>: ...`. |
| Pass on | everything else (lazy body: no frame to hand to EA; a helper; stack overflow; Mode=2; another thread; the position already wrote state): count `frPassed`, log `jit: fault passed on: <code> at eip <eip> in <method>: <why>; ...` (64 lines max), `EXCEPTION_CONTINUE_SEARCH`: the game's handlers and our crash log see the fault as before. |
| Test hook | `[MonoJit] FaultTest=<name>` `FaultTestN=<n>` (test only, read only with FaultRecover on): the first compiled method whose name ends in `<name>` gets `inc [frTestCalls]; cmp [frTestCalls], n; jne; mov eax, [0]` at the start of its normal body (all `JitFrClean`-allowed), so call n faults and must be recovered at word 0. |

Counters v203 0x6524-0x6533 (registry `native-v203`, after the v921 placeholder `resV921[64]` at 0x6424 reserved for import-395-1115): `frOn`, `frRecovered`, `frPassed`, `frTestCalls`. Existing JIT queues already forbid `jit: fault` lines, so any recovery in them shows as a FAIL to triage.

Selftest `TestMonoJitFaultRecover`: the decoder on hand-made bytes (loads / cmp / jcc / movzx SIB / 16-bit cmp / counter inc pass; store, `add esi`, ebx load, push, call, x87, `mov r/m, imm` and an inc of a non-counter refused; an end inside an instruction refused), the string-op and return-address checks; then a **real access violation**: a compiled body with the FaultTest hook (n = 3) runs twice as usual and faults on call 3, the handler resumes in the fake table's handler of word 0 with edi = ip, [ebp-4] = ip, esi = the arena start, nothing pushed; method dead, words restored, name banned, the 4th call is interpreted. Handcrafted contexts: outside the region untouched, a breakpoint untouched, Mode=2 passed on, a position's first byte resumed (edi / eax / edx / eip set), ADD's position not clean past its store, stack overflow passed on, a lazy body passed on (cell cleared). Not covered: the return-address path end to end (no call in the test bodies; the byte check is covered), a game run.

Not done: resuming in a lazy body (would need JitLazyMat from a fault context), resuming after a helper call.

Queue `tools/harness/queues/mono-jitfault-correct-1115.json` (PREPARED, NOT RUN, ~50 min): `bp-jitfault-forced` (FaultTest=RuntimeTypeHandle.get_Value, FaultTestN=1000: exactly one recovery, no pass-on, frTestCalls >= 1000) then `bp/ip/sv-jitfault-on` (normal JIT-on: frOn 1, no fault, no `jit: fault` line, jitMismatch / jitFaults / clFaults 0); all 0 script errors, 0 crashes.

### 29a. Foreign faults: another module's first-chance faults stay untouched (2026-11-20, branch `bugfix/jit-foreign-fault-1120`, no switch)

Bug [verified, game log]: in `jit-vslot-correct-1120-rerun1` (bp-vslot-on, VSlot=1), the handler logged 64 `jit: fault passed on: 0xC0000005 at eip 67C1A054 in System.Collections.Generic.Dictionary`2.GetSlot: in a helper the body called` lines and switched GetSlot off for the session. Eip 67C1A054 is `ApexRadiance.asi+0x12A054`. The crash log of the same session counts about 4000 first-chance AVs at `+0x12A048` / `+0x12A054` / `+0x133F77`, and the coremod run without VSlot has the same ones (`6441A048 x3901`, `6441A054 x399`). Apex raises these faults and catches them itself; the game goes on. The return-address scan ("Ours" above) blamed the compiled body because a return address into it sat in the top 64 stack words, under an EA call that Apex hooks. With VSlot, GetSlot's comparer calls stay compiled, so its frame sits under those calls far more often.

Fix: a helper fault counts as ours only when eip lies in TS3W.exe, MSVCR80.dll or ts3native.asi (the images a body's helpers live in; ranges taken at `JitFrInstall`). A fault in any other module returns `EXCEPTION_CONTINUE_SEARCH` with nothing touched: no ban, no `frPassed`, no `jit: fault` line. A fault whose eip is inside the region is handled as before. It is counted in `g_jitFrForeignN` with the first eip, and the tick logs at most every 5 min, only while the count grows: `jit: foreign faults left alone: <n> first-chance faults in other modules with a compiled body further up the stack, first at <module>+0x<off> (docs/537 §29a)`. The module lookup runs in the tick, not the handler, because it takes the loader lock. The game's handlers see the fault exactly as before; only the false ban goes.

Shipped builds: release/v0.3.0 has the same handler (FaultRecover is ON there). Across the 2658 `*-ts3native.log` files in probe-out/queue, the misattribution shows only in this VSlot run, so 0 methods were lost in non-VSlot runs [verified, counted]. Without VSlot a compiled body rarely sits under an Apex-hooked call. A player's session can still hit it [inferred]; the new tick line will show it.

Selftest `TestMonoJitFaultRecover`: the helper case now runs with the test exe's own image as an own range (passed on, method off, as before); then the same context with no own range: untouched, `frPassed` unchanged, method on, foreign count 1. The monohost has no vectored handler, so there is no host case.

## 30. Table grow: the method table past 4096 (2026-11-14, branch `feature/monojit-table-grow`, ts3native 0.36.257, no counter change) — built, NOT RUN

**J2 of the Dalexlol JIT list (2026-11-18, branch `feature/monojit-table-grow-1118`).** The branch `feature/monojit-table-grow` has no commit that master lacks (the grow is on master: `JIT_METH_MAX = 8192`) [verified: `git log master..feature/monojit-table-grow` empty, monojit.cpp]. The run queue `mono-jitsmall-table-1115` pinned `ts3native.asi.mono-jitsmall-1115` (its `-mm` copy `master-mono-1115`), parked builds that exist only on the maintainer PC, so a contributor harness refused it. New queue `tools/harness/queues/mono-jitsmall-table-1118.json`: same 4 jobs and gates, pinned to the registered master set `ts3native.asi.sweep5-1128` / `ts3fixes.package.harness-1128` / `ts3native.ini.sweep5-1128` (repinned 2026-11-29; `asi: "tested"` is not a source build, `queue.ts` resolves it to the newest registered set), version read-back `^ts3native 0.36.308-sweep5 ` with regexCases. **Run 2026-11-29: `bp-jitsmall-table` PASS** (12 min, `MaxMethods=8192 CodeKB=12288` read back, 0 script errors); ip, sv and cellhash not run.

**Which table [verified: counters + source].** The `jit-bundle-ab-1113` ON runs (`probe-out/queue/jit-bundle-ab-1113-2026-11-13-<bp|ip|sv>-jb-abba-on-<1|2>-*-native.json`, `Mode=1`, `MaxMethods=4096`, `CodeKB=8192`) end with `jitMethods` = `jitMethCap` = **4096** in all six, `jitTableFull` 1147-1435, `jitRefused` 1177-1466, `jitFullN` 0, region 6944-6986 of 8192 KB. So it is the method table `g_jitMeth` (cap `g_jitMethCap`), refused at `native/ts3native/monojit.cpp` `JitCompile` (`if (g_jitMethN >= g_jitMethCap) return ts3native_counters.jitTableFull++, "method table full";`, line 1212 at 5ec1797a). Not the ip hash table (`JitAdd` "ip table full" 0), not positions ("position table full" 0), not lazy cells / guard sites (they fail silently, no refusal), not the region (`jitFullN` 0). The table does not fill early: it fills **at** MaxMethods. At load 3395-3505 methods are compiled already; 10 min of play adds ~1.8-2.1k more first-used candidates, mostly closed generic types (each `List<T>` / `Dictionary<K,V>` / enumerator instantiation is its own runtime method, so `List`1.Add` compiles once per T). Demand ~5.2-5.5k a 10 min run, matching §26's BP count run (~5600 eligible).

**Verify runs differ.** `jit-bundle-verify-1113` (`Mode=2`) stop on the region instead: 3854-3873 methods, `code region full` 1237+ asking ~25 MB, 8188 of 8192 KB (~2.1 KB a body), `jitTableFull` 0. So at 4096 / 8192 KB both limits bind, depending on the mode.

**Refused methods are not freed or retried wrong [verified: source].** A refusal leaves no row (`JitCompile` returns before `g_jitMethN++`); a compiled rm is never compiled twice (`JitOne` scans the rows: "a repeat transform: compiled once"); killed methods keep their row (`dead`), which is correct (their code words stay restored). `jitTableFull` counts compile attempts, and a refused rm transformed again would count again, so 1147-1435 is an upper bound on distinct refused methods [inferred].

**What changed.**
- `JIT_METH_MAX` 4096 -> **8192**: `[MonoJit] MaxMethods` clamp 512-8192, default 8192 (positions x24 = 196608, lazy cells x1, guard sites x1/2).
- ip table `JIT_TAB_N` 2^17 -> **2^18** (`JitEnter` `and eax, 0x3FFFF`), so 8192 x 24 positions stay at or under 3/4 (the static_assert). Probe length unchanged at the old fill.
- `[MonoJit] CodeKB` default 8192 -> **16384** (`JitCodeBytes`' max): ~1.7 KB a `Mode=1` body fills 8192 rows in ~14 MB; `Mode=2` (~2.1 KB) fits ~7800.
- Repo ini (branch): `CodeKB=16384`, `MaxMethods=8192` (master since jitsmall 11-15: 8192 / 4096 until the table queue passes, see the lane note below). Guards unchanged: the alloc fallback (2048 methods / 4096 KB, logged), the session kill on compile fault, verify sampling and `JitKill`, ClauseLazy's kill switch, `jitSwitch`.

**Address space [measured: selftest arithmetic over the real struct sizes; one `VirtualAlloc`, only with `[MonoJit] Enabled=1`; the shipped ini has `Enabled=0` = 0 KB].** 8192 methods, ip table 2^18, 16384 KB code: **22948 KB** (was 11512 KB at 4096 / 2^17 / 8192 KB: **+11436 KB**, of which +8192 KB code, +2048 KB ip table, +1196 KB rows / positions / cells / guards). Fallback (2048, 2^18, 4096 KB): 8980 KB (was 6892 KB). A user who sets `MaxMethods=4096 CodeKB=8192` pays 13560 KB (the ip table stays 2^18). The pages are committed but only touched pages cost RAM; the reservation is what counts against the 4 GB (docs on Error 12). `CodeKB=12288` holds the measured ~5.5k demand with ~25% headroom for 4096 KB less, if address space is tight.

**Not changed.** The host mirror (`native/monohost/monohost-jit.cpp`: ip table 2^17, `MONOHOST_JITMAXMETHODS` 512-4096, static `[4096]` arrays): the corpus and replays compile ~1000-4300 methods, under its cap. `JitLazyCellFor` stays a linear scan: §26 measured 0.23 ns a row, so at ~5.5k cells a guard fill hit costs ~0.63 us (was ~0.47 us at 4096) [inferred from the bench]; matters only above ~400 fills/s.

**Gates (2026-11-14, at 5ec1797a, no game run).** `native/ts3native/build.cmd`: built, `selftest ok` (`monojit: T4096 address space: ... now 22948 KB (8192 methods, ip table 2^18, 16384 KB code), fallback 8980 KB`). `hook-sites --check` rc 0. `patch-bytes-check` 3150 ok, 0 mismatch. Host corpus (rebuilt `monohost.exe`, `MONOHOST_JIT=verify`, the jit-bundle ON-arm env): `SELFTEST OK: 41 passed`, 272 cases, 1 differ = the known `JitKO.S1AF` stack-trace text, 0 unstable, per-call verify ok 62943, MISMATCH 0. Replay BP / IP / SV c3g (`--mode verify --lazy`, ON-arm switches, `MONOHOST_MINTFUSE=sub`): BP 4466 inputs / 4307 ran, IP 4374 / 4235, SV 4416 / 4275: 0 differ, 0 unstable, 0 faulted, per-call verify MISMATCH 0 each. `node tools/selftest-all.ts`: 230 PASS, 0 FAIL, 0 TIMEOUT.

**Queue needed (game).** Bundle ON arm as `jit-bundle-ab-1113` with the new pair (`game-copy/ts3native.asi.jittable-1114`, ini `ts3native.ini.jittable-1114`); set `MonoJit.MaxMethods=8192`, `MonoJit.CodeKB=16384` explicitly. Read back: startup line `OK   mono jit .*code region 16384 KB \(CodeKB\), 8192 methods \(MaxMethods\)`, nativeRequire `@jitMethCap>=8192`, `@jitRegionKB>=16384`; pass rule `jitTableFull` ~0 (target 0; `<= 10` tolerates a long tail) and `jitFullN` 0; record `jitMethods` at end (expect ~5.2-5.5k) to see whether first-use demand levels off. One `Mode=2` verify job per world first (correctness, `jitMismatch` 0), then the ON/OFF timing. Handoff: `docs/handoff/jit-table-grow.md`.

**Lane jitsmall (2026-11-15, branch `feature/mono-jitsmall-1115`, build `ts3native.asi.mono-jitsmall-1115` 0.36.263-jitsmall1, NOT RUN).** This section and the paired timing (`[MonoJit] Time`, docs/handoff/jit-paired-timing.md) merged onto master aae8e1d6 (section renumbered from §28: master's §28 is the bp-jb2-on crash triage). The repo ini keeps `MaxMethods=4096`, `CodeKB=8192` (the shipped-ON JIT stays as it ran) until `tools/harness/queues/mono-jitsmall-table-1115.json` passes; its arms and `mono-jitsmall-time-1115.json` set 8192 / 12288. Code defaults (no ini key): 8192 / 12288. The ip table is 2^18 in every case (+1 MB with `Enabled=1`).

**D2 `[MonoJit] CellHash` (default 0).** `JitLazyCellFor` keeps its linear scan; with `CellHash=1` an open-addressed index (slot = cell index + 1, size the power of two >= 2 x cells, 64 KB heap at 8192) answers instead. Cells stay append-only and reset only to 0, so a slot whose index is >= N counts as free and a reset clears the index on the next lookup. Selftest `TestMonoJitCellHash` [verified: native selftest]: 20000 lookups over 700 rm values (two spacings, colliding low bits) with a 600-cell cap and a mid-run reset give the same cell index (or NULL at the cap) as the scan in every call. Log `OK   mono jit cell hash: CellHash=1, <n> slots for <cap> cells`. Gain is static (a guard fill hit: ~0.63 us scan at ~5.5k cells vs a few probes) and only matters above ~430 fills/s [inferred, §26 bench]; the fill rate comes from the `mono-jitsmall-time-1115` run.

**Host bench cases ported.** The unmerged bench branches' cases (feature/jitbench-newvt case 35, -ldsflda case 35, -groups cases 35-39) collided with master's 35-52; they are now HostTest.JitBench cases 53 (JitVt, NewVt), 54 (JitLs, Ldsflda), 55-59 (Groups families). Smoke 2026-11-15 (core 2, 1 x 1, game chain running, noisy) [measured]: checksums equal interp vs compiled for all seven. The branches' raw-rows column in tools/jit-piece-bench.ts was not ported (two different versions; summary rows unchanged). Rerun a piece: `node tools/jit-piece-bench.ts --cases 53 --arm base: --arm nv:MONOHOST_JITNEWVT=1 --rounds 2 --reps 9 --core 2` (54: `MONOHOST_JITLDSFLDA=1`; 32-34: `MONOHOST_JITFASTCOPY=1`; 45-48: `MONOHOST_JITRETTD=1`), quiet machine.

## 31. M2: `[MonoJit] YRows` compiles `Motive.UpdateMotiveWithDecay` (2026-11-16, branch `feature/m2-motive-jit-1116`, built + host corpus, NOT RUN, ledger §496)

docs/275 §4.3 (branch `feature/g3-rewind-measure-1116`) ranks M2 third for motive decay: the method is 2-3 ms/s of interpreted self time, stays out of the list only because jit-hot classes it Y (it can reach a yield), and the estimate is 1.0-2.3 ms/s if the compiled body does not exit too often.

**Why class Y is safe here [verified, static].** The Y closure is only the two store-object overrides of `Posture.GetPostureMotiveDecayUpdate`: BabySwing `InSwingPosture` (calls `StartChildNapping` / `StopChildCrying`) and WalkerClassic `InWalkerPosture` (calls `ClearInvalidInteractions`) (docs/275 §4.3). Neither override is listed. In the compiled body the posture callvirt is a guarded site: `JitGuardFill` finds no lazy cell for an unlisted target, and with BoundCall the bound path bails on `bound == 0`. The site therefore exits to EA's callvirt handler, so the override runs interpreted on EA's frame. `UpdateMotiveWithDecay` has no lazy body (two finally clauses; not on `kJitClauseOk`), so its own frame is EA's too. A yield inside the override suspends the interpreter frames as vanilla; the resume dispatches the caller's patched word after the call and continues in compiled code (§5 of docs/223).

**Built.**
- `tools/jit-hot.ts`: `Y_ADMIT` (hand-checked Y rows with the reason) and the verdict `opt-in Y ([MonoJit] YRows=1)`. `--emit-native` writes those rows to `kJitYRows` in `monojit-list.h`; today there is one row (`Motive.UpdateMotiveWithDecay`, IL 5132 bytes, sha256 `a08afbd9…`). `--game-count <log> --method Class.Method` prints executions, exits per execution, exits by opcode and call-exit sites taken. `docs/data/jit-hot.csv` row 22 carries the new verdict.
- `native/ts3native/monojit.cpp`: `[MonoJit] YRows` (default 0; ini key under `ClauseLazy`) adds `kJitYRows` to `JitListed` and `JitHashKnown`. A size or hash mismatch refuses as for every row. The OK line ends with `YRows=<rows in force>`. With Count=1 and YRows=1, each Y method gets one `jitcount yrow <name>: entries N, ret exits N, other exits N, exit sites taken N, call-exit sites taken N` line. The line is outside the 4000-line cap, which can drop `jitexit` rows.
- Native selftest: YRows off = not listed or known; on = listed and known; a wrong size is refused; no false name match; the yrow line appears only with YRows=1. Also fixed a page-straddle flake in the `PatchImm32` selftest (its buffer is now 16-aligned).
- ts3native `0.36.268-motive1116`, `game-copy/ts3native.asi.m2y1116` (builds.json `ts3native.asi.m2-motive-jit-1116`).

**Host corpus [measured, monohost].** `JitAcc.MotiveDecayCase` is corpus case 251 (`tools/jit-corpus.ts` `Y_ACCESSORS`). It drives the real method on 576 inputs (9 commodities x 64 shapes):
- buffs and traits present or absent;
- tuning decay types;
- no interaction, an interaction with three deltas, a matching delta then null, or a `MotiveDeltas` getter that throws;
- a stand-in posture override (`FxMotivePosture`) or none;
- positive or negative values.

Exceptions are caught in the fixture and hashed (type + first trace token). This is needed because the host interpreter loses a throw that leaves a case through a rethrow or reflection. Results:
- Coverage per run: 294 / 384 returns (none / deltas), 1050 throws (600 in the method's own frame, through the foreach finally; 450 in a callee), 864 posture calls, 1152 getter calls.
- Case 251: 0 differ, 0 unstable.
- Full corpus: 273 cases, 1 differ (the known case 110 `JitKO.S1AF`, stack text), per-call verify MISMATCH 0. The method also ran 576 times inside verified callers.
- **Yield task** (`HostTest.JitMotiveYield`): a scheduler task whose posture override sleeps (yields) inside each call, 18 calls, run interpreted and then compiled: `interpreted 63EA95D1 in 19 runs, compiled 63EA95D1 in 19 runs: same`. This is the dynamic proof that the override's exit, the yield and the resume into compiled code work.

**Early warning [measured, host count].** `MONOHOST_JITCOUNT=1` on case 251 lists 233 call-exit sites (83 taken) and about 19 non-ret exits per compiled call: callvirt ~11, call ~4.6, ldc.i8 ~1.9, endfinally / leave.s ~0.7. That is far above jit-hot's 0.1 exits-per-execution veto. Host inputs over-weight throws and posture calls, so the game number decides.

**Queues (NOT RUN).**
- `m2-motive-correct-1116` (RUN FIRST): BP + IP, 10 min, YRows=1, Mode=2, Count=1. It requires the version, the OK line with `YRows=1`, the method compiled, a yrow line with entries > 0 and a jitcount end. It forbids MISMATCH, faults and `FAIL mono jit`; script errors 0. Household: the compiled body is exact for every Sim, so household untouched = jitMismatch 0 + jitFaults 0 + script errors 0 (no gate needed, Rodney's brief). Read the yrow line plus `node tools/jit-hot.ts --game-count <log> --method Motive.UpdateMotiveWithDecay`.
- `m2-motive-time-1116` (needs quiet machine; only after the correctness queue passes): ABBA YRows 0/1 on BP then IP, 10 min, Mode=1, Count=0, smoke first.
- **Stop rule:** park M2 (YRows stays 0) when the pooled gain is under 1.0 ms/s on BP and on IP, or when the correctness job's exits per entry already eat the modelled gain (skip timing then).

### 31.1 First run: the simler90 core's twin body (2026-11-17)

`m2-motive-correct-1116` bp FAILed with no compile line [verified, log]: `jit: Sims3.Gameplay.Autonomy.Motive.UpdateMotiveWithDecay refused: the IL hash is not a known one (5132 bytes, sha256 e2bc359b31a349ed...)`. The test Mods hold `simler90GameplayCoreMod-UPDATE242-Steam.package`, whose Sims3GameplaySystems rebuild carries this method with renumbered metadata tokens: same 5132 bytes, 895 bytes differ, all in token operands; the token-resolved shape (`ilShapeBody`: header, locals, code, clauses) equals EA's [verified, static, `game-copy/simler90-242/dll`]. The row held only EA's hash (`a08afbd9…`), so the hash guard refused it as designed. `tools/jit-hot.ts --emit-native <EA dir> --alt <simler90 dll>` now adds a Y body of the alt assembly when its shape equals one of EA's (`shapeTwins`); a changed body never joins. kJitYRows has 2 bodies, so the OK line reads `YRows=2` with YRows=1. ts3native 0.36.269-motive1117 (`game-copy/ts3native.asi.m2y1117`), rerun queue `m2-motive-correct-1116-rerun1-1117`. `m2-motive-time-1116` still pins m2y1116 and needs the same repin (version, asi, `YRows=2$`) before it runs. The ordinary kJitRows are unchanged (their simler90 twins, e.g. the 11-byte `get_BaseType` getters, stay refused: a separate decision).

## 32. `[MonoJit] HotReserve`: room for the YRows body at the shipped region size (2026-11-17, branch `feature/jit-hot-reserve-1117`, built + selftest, NOT RUN, ledger §501)

**Problem [verified, log].** `m2-motive-correct-1116-rerun1-1117` (bp, Mode=2, master-1116c ini base CodeKB=8192 / MaxMethods=4096) logged `Motive.UpdateMotiveWithDecay refused: code region full`. It was the first region-full refusal, and at save the region held 8188 of 8192 KB in 4080 methods. The first run's log (`m2-motive-correct-1116`, same ini) shows the same fill: `code region 8188 of 8192 KB, 4084 methods, 1075 refused "code region full" asking 22732 KB`. Compiles are first come, first served at each method's first transform. The ~4k general bodies (one runtime method per closed generic, §30) come before the hot row's first transform. At shipped sizes a player with YRows=1 would never get the method compiled. The queue workaround (rerun2: CodeKB=16384) costs +8 MB of 32-bit address space.

**Data used.**
- Region fill: 4084 bodies in 8188 KB, ~2.0 KB a body in Mode=2 with Count=1. The 1075 refused bodies asked for 22732 KB of bound, ~21 KB each, so the bound sits far above the real size.
- The Y body [measured, monohost `MONOHOST_JITLAZY=1`, corpus case 251, `jit-dump.txt`]: 3931 mint words, 1686 positions (1474 native, 212 exits), 120873 bytes of code. The median compiled body in the same dump (480 bodies) has 16 positions.
- `JitCompile`'s refusal bound is `need = ((Direct ? 768 : 256) + (Count ? 256 : 0)) x positions + 2 x words + 512`. It is checked before emitting, because the emitter has no end check. For this body: 1694 KB with Direct + Count=1, 1273 KB with Direct, 431 KB with neither. The reserve must cover the bound, not the ~118 KB real size.

**Design.** Two alternatives were rejected. Evicting low-value bodies is unsafe: compiled code has live ip-table entries, lazy cells and possibly frames on the stack. Compiling hot rows first at startup needs new machinery: a method compiles only at EA's transform, and forcing one is new code. Instead, with YRows=1 and `HotReserve=1` (default), while any Y key is pending:
- a general body may not take the last `g_jitHotBytes` of the region (`code region full (HotReserve)`), the last method slot per pending key (`method table full (HotReserve)`) or the last 1792 positions (`position table full (HotReserve)`). Each refusal counts `jitHotHeld`.
- a Y row compiles as before and may use the whole region.
- a Y key is settled when it compiles or is refused for any reason except `another thread`. When every key is settled, the reserve is released (`jit: HotReserve released (...)`, `jitHotKB` 0) and general bodies may use the room again.
- the reserve is the bound formula for 1792 positions / 4096 words (measured + ~6%) under the session's Direct / Count: 1800 KB (Direct + Count=1), 1352 KB (Direct), 456 KB (neither), at most half the region. It logs `OK   mono jit hot reserve (docs/537 §32): HotReserve=1, <KB> KB of the <KB> KB region, ...`; the OK line itself is unchanged.
- the Y body's `jit: compiled` line is now outside the 256-line cap, because it comes after ~4k others.

**Address space.** None added: the reserve lives inside `CodeKB`. The cost: a general body whose first transform lands while the reserve is held is refused for the session (a refusal is final). That is at most one reserve's worth (1352-1800 KB, ~650-900 bodies at ~2 KB), and only when the region would otherwise fill before the Y transform. After the release, 1.2-1.7 MB of the bound comes back, since the body uses ~120 KB. The general bodies that lose out are the tail of the transform order: those not reached in the first minutes [inferred, I-501-2].

**Default.** `HotReserve=1`, but it acts only with `YRows=1` (default 0), so shipped behaviour is unchanged. It counts as a fix of YRows: without it, YRows does nothing at the shipped region size in Mode=2.

**Shortcut.** One method's room covers all Y keys (today one key, two twin bodies). Size it per key when a second Y key is admitted.

**Built.**
- ts3native `0.36.270-hotres1117` (`game-copy/ts3native.asi.hotres1117`, builds.json `ts3native.asi.jit-hot-reserve-1117`).
- Counters v206: `jitHotHeld` 0x6578 and `jitHotKB` 0x657C, after v205 `gcg*` (in the master struct since 0.36.273-hotres2, which filled the `resV206[2]` slot). `tools/probe/agent.js` names them.
- Native selftest:
  - YRows=0 means no reserve.
  - A general body that fits the region, but not the region minus the reserve, is held.
  - The last method slot is held.
  - `another thread` and a foreign name do not settle the key.
  - The Y body compiles into the reserve and releases it.
  - The general body then compiles.

**Queue (NOT RUN).** `jit-hot-reserve-correct-1117` (correctness, BP + IP 10 min, YRows=1, Mode=2, Count=1, CodeKB=8192, MaxMethods=4096 = shipped, HotReserve=1).
- Requires: the version, the OK line at 8192 / 4096 with `YRows=2`, the hot-reserve line at 1800 KB, the method's compile line, the release line naming it compiled, a `jitcount yrow` line with entries > 0, and `jitcount: end`.
- Forbids: MISMATCH, faults, `FAIL mono jit` and any `UpdateMotiveWithDecay refused`.
- nativeRequire `jitHotKB<=0`; script errors 0.

It supersedes `m2-motive-correct-1116-rerun2-1117` (dropped at the 11-17 merge, never run), which has two problems [verified, monojit.cpp + the 1116 log]. Its `^jit: compiled .*UpdateMotiveWithDecay \(` regex cannot match the real line (`NAME: N positions, ...`). Its asi (m2y1117) also caps compile lines at 256. So rerun2 would FAIL hollow on that regex even if the method compiled; its `jitcount yrow` line is still a valid proof.

**First run FAIL: the Y key is renamed by our own ts3fixes swap (2026-11-17, chain-1117i, bp-hotres-correct; branch `bugfix/jit-yrow-swap-alias-1117`, 0.36.274-yalias1) [missing transform verified in the log; the stub name `Motive.DecayOrig` inferred from `Fixes.SwapMethod` + `JitMethodName`, the rerun confirms it].** hotres2 with ts3fixes `dalexlol-1117b`: no log line names `UpdateMotiveWithDecay` (not compiled, not refused), `jitHotKB` stays 1800 to the end and 2147 general compiles were held back (`code region full (HotReserve)`), region 6388 of 8192 KB. The 11-16 runs (ts3fixes `master-1116c`) transformed it right after the world load. Cause: ts3fixes `motivemultonce` (PR #485, docs/589 B11 §2, on by default, patched unconditionally in `Fixes.Apply`) swaps `Motive.UpdateMotiveWithDecay`. `Fixes.SwapMethod` copies the header but keeps each method's own name, so EA's body (and its class pointer, Motive) moves into the stub and is transformed as `Sims3.Gameplay.Autonomy.Motive.DecayOrig`; the key name now carries `BMmHook.DecayHook`'s IL. Neither name ends in the key, so `JitOne` returned "not listed" silently and the reserve was never settled. Fix: `kJitYAlias` / `JitYEnds` in monojit.cpp. A Y key also matches its swap stub's name on the same class (`Motive.DecayOrig`) in `JitListed`, `JitHashKnown` (EA's IL hash still required), `JitHotKey` (settles the one key) and the `jitcount yrow` line. Selftest: stub listed + hash known, wrong size refused, `BMmHook.DecayOrig` / other classes not. Deadline (0.36.274-yalias2): the reserve holds for at most `JIT_HOT_DEADLINE_MS` (300 s) after its first held compile (`JitHotHeld` starts it, `JitHotHold` checks it, signed tick compare), then goes back to general compiles with one line `jit: HotReserve released (deadline: N YRows keys not transformed 300 s after the first held compile) ...`; selftest drives it past the deadline. Scan for the same collision (every ts3fixes / ts3agent `Patch(typeof(T), "M")` and direct `SwapMethod` target against every name key in native/ts3native, incl. the 117 + 2 JIT rows): only `Motive.UpdateMotiveWithDecay`; `Dictionary`2.ContainsKey` is only read by reflection (RefTable probe), not swapped. Rerun: `jit-hot-reserve-correct-1117-rerun1-1117` (regexes accept either name; the deadline line is forbidden). Without YRows=1 nothing changes.

## 33. `0xE525C0` call convention re-check: the "call EA's bound body directly" item is §22 (2026-11-17, static, no build, ledger §507)

`probe-out/mono-build-list-1117.md` item #8 listed "a guarded site calls EA's bound body directly (the `0xE525C0` path)" as unbuilt, from the §21.2 "next shape" paragraph. That shape is §22 `[MonoJit] BoundCall` (`monojit-bound.h`, `JitBoundCall`, `g_jitBoundEntry` = `0xE525C0`), default ON since b0507f79. Nothing in the item is left to build for the two `String` rows.

Convention, read again in the Steam 1.67 bytes [verified, disassembly `0xE525C0`-`0xE52621`]:

- **cdecl, two stack arguments `(MonoInvocation* frame, ThreadContext* ctx)`**: `[ebp+8]` = frame, `[ebp+0xC]` = ctx; plain `ret`, the caller pops 8 bytes. Prologue `55 8B EC 83 EC 48` (as docs/206 §17 states for the Satb detour).
- Saves ctx+0x10 (jmp_buf pointer) and ctx+0xC (env frame) in `[ebp-4]` / `[ebp-8]`, then `_setjmp3(&jb, 0)` (`0xF7EE92`, jmp_buf at `[ebp-0x48]`). Return path of a longjmp: restores both words and returns.
- Normal path: ctx+0x10 = &jb, ctx+0xC = frame, `call [[frame+4]+0x24]` with `(frame, ctx)` pushed (cdecl, `add esp, 8` after), restores both words, returns.
- **No usable return value**: `eax` holds the restored ctx+0x10 word at `ret`. The result is in the caller's slot that frame+8 points at; an exception is in frame+0x20. Registers: `esi` saved / restored here; `ebx` / `edi` / `ebp` are the invoker's to keep (cdecl callee-saved), and `ecx` / `edx` are clobbered.
- ctx+8 (current frame) is not touched by `0xE525C0`; the caller sets and restores it (EA's `ves_exec` at the call path, `JitBoundCall` in ours, §22.2).

What is still open is the scope, not the convention: §22.4 allows only `String.GetHashCode()` and `String.Equals(string)`. Any other bound body needs its own row (byte hash, purity proof, corpus case), and which native callees still bail after BoundCall is I-484-2, answered by one `Count=1` game run (`jitcallee ... native=1 bound=0` lines). Until that count names a callee with a real share, a third row has no measured target [inferred, I-507-1]. No code change from this check.

## 34. Core mods: the token-normalized IL hash (`[MonoJit] CoreModMatch`, 2026-11-20, branch `feature/jit-coremod-1120`, ledger §562)

**Why.** A tester's diag kit (ts3native 0.36.276, i5-7400, 743 packages) logged 34 named `the IL hash is not a known one` refusals, then the 32-name cap hid the rest [verified, log]. The core mods there re-emit EA assemblies: simler90's gameplay core mod replaces `Sims3GameplaySystems`, NRaas ErrorTrap replaces `ScriptCore`. An 8-byte `ldarg / stfld tok / ret` or an 11-byte `ldtoken tok / call tok / ret` body can only differ in its token operands, so the exact SHA-256 gate (`JitHashKnown`, docs/527 §4.2) refuses unchanged EA bodies. `InteractionObjectPair.Equals` (13.4% of that PC's sim CPU) is a list row in `Sims3GameplaySystems` and very likely among the hidden refusals [inferred, I-562-3]. Our own harness Mods hold the same two core mods (`simler90GameplayCoreMod-UPDATE242-Steam.package`, `NRaas_ErrorTrap.package`): the 11-15 table runs logged 35 such refusals [verified, `mono-jitsmall-table-1115-mm` summary line].

### 34.1 What was built (all default off)

- `monojit-norm.h` `JnNormSha`: decodes the body (ilpatch.cpp `IlpDecode`), copies every non-token byte as is and replaces each token operand by what it names, read from the assembly's own metadata (a small ECMA-335 reader over the PE bytes: `#~`, `#Strings`, `#US`, `#Blob`, all 45 table schemas, coded index sizes). Types: namespace + name, nested types with the enclosing chain, TypeDef and TypeRef give the same text (assembly scope left out), TypeSpec by its signature. Members: `F` / `M` by the signature's first byte (MethodDef and MemberRef alike), owner type + name + signature with every embedded type named. MethodSpec: the method + its instantiation; StandAloneSig (calli): the signature; `ldstr`: the `#US` bytes. Form tag `jn1`. Anything it cannot name (an unknown table, a cut blob, `#-` / Ptr tables) = no hash = refused as before.
- Input in game: MonoMethod +8 class -> MonoClass +0 image (docs/104 §4 [verified]) -> MonoImage +0x08 `raw_data`, +0x0C `raw_data_len` [verified: `mono_image_open_from_data_full` `0xE84780` stores the (copied) data at `0xE847F3 mov [esi+8], edi` and the length at `0xE847F6 mov [esi+0xC], ebp`; closes I-905-1]. The body must lie inside those bytes (checked); an [IlPatch]-rewritten body does not, and keeps the exact-hash path.
- `JitOne`: the exact hash stays the first check; only when it misses and `CoreModMatch=1` does `JitNormKnown` compare the normalized hash with `kJitNormRows` (and `kJitYNormRows` with `YRows=1`), same name rule. Log: `OK   mono jit core-mod match (docs/537 §34): CoreModMatch=1, N normalized rows + M YRows, form jn1` (own line: the main OK line's `YRows=N$` regexes stay valid), one `jit: <name> matched by the token-normalized IL hash (<n> bytes, ...)` per method (first 256), and the refusal summary ends with `; N matched by the normalized hash` (only with the switch on). A normalized match does not count for the ClauseLazy allow list (`kJitClauseOk`, EA bytes: `Array.Copy` in mscorlib, which no core mod replaces).
- Rows: `tools/jit-hot.ts --emit-native` asks the game's own normalizer for every row body (`selftest.exe --jitnorm <dll> <header offsets>`, `NORM_RE` with regexCases in its self-check), so the offline rows and the in-game hash come from one implementation. `--norm-check <EA dll> <core mod copy>` compares the normalizer with `managed-callgraph.ts`'s token-resolved shape (`ilShapeBody`) per method id. `tools/jit-coverage.ts listRows` reads only the EA-body tables.
- **Exactness** [verified, code]: `JitCompile` works on the mint code EA's transform built for the loaded body; every operand it emits comes from that runtime method's data items (`items[u16]`: classes, call targets, field offsets, strings), which EA's transform resolved through the loaded module. No EA token value or EA field offset is baked into a template, and no compile path is keyed to a method name beyond the list gate (YRows aliases and FaultRecover bans are names, not layouts). So a body that is EA's up to token numbers compiles to code that is exact for the mod's module. Household rule: n/a (exact code, every Sim).

### 34.2 Side items

- **Refusal names**: `JIT_REF_NAMES` 32 -> 256 per reason (the per-reason counts were already in the summary line).
- **Method table full right after load**: not a leak. The shipped ini still had `MaxMethods=4096` / `CodeKB=8192` (master kept them "until the §30 queue passes"). Every closed generic type is its own runtime method and load-time methods compile too, so a big mod set fills 4096 during the world load. The §30 queue passed on 2026-11-15 (BP, IP, SV, CellHash: 5741 methods in 8926 of 12288 KB, no table full [verified, results file + log]) and was never applied. **Applied now (Rodney via coordinator, 11-20): ini `CodeKB=12288`, `MaxMethods=8192`** (the code defaults were already these). **Memory: +7.2 MB of address space** with the JIT on (18852 vs 11512 KB: the larger code region, method / position / lazy-cell / guard tables; the ip table is sized for 8192 either way), not just RAM; no Error 12 claim either way. With CoreModMatch more methods pass the gate, so the table matters more. Also built: one `jit: the method table is full at N methods (MaxMethods=..., CodeKB=...)` line per session. Queue pins: 86 log regexes name a table size, all in jobs that set `MonoJit.CodeKB` / `MaxMethods` themselves (table tests, kept exact); none pins the ini default [verified, scan of tools/harness/queues], so no queue changed. On the v0.3.1 switch-on test list (probe-out/release-next-plan.md).
- **PcCheck few cores** (docs/299): the advice fired on every PC with <= 4 cores and blamed "our worker threads (N)", which are mostly idle monitors. Now it needs `busy game threads + other programs' cores + 1 > cores` only, reports how many of the busy threads are ts3native's, and says "compete" only when ours average >= 0.5 busy threads. Summary text shows the busy-ours figure too. Selftest fixtures for the three cases.

### 34.3 Tests

- Selftest `TestJitNorm`: a synthetic one-module assembly built in memory, and the same members in the other row order (different token numbers, as a re-emit): exact hash differs, normalized hash equal; another callee name differs; a body outside the image bytes, cut metadata, a `#US` row past the heap and a token in a nameless table give no hash; `JitNormKnown` off / on / wrong name / wrong size / foreign image.
- Offline on the real core mods: see §34.4.

### 34.4 Results

Offline, Steam 1.67 EA assemblies vs the harness Mods' core mods [verified, `tools/jit-hot.ts --norm-check` with build 0.36.298-coremod1's normalizer]:

| pair | methods in both | byte-identical IL | shape equal (`ilShapeBody`) | normalized equal | disagree |
|---|---|---|---|---|---|
| `Sims3GameplaySystems` vs simler90 UPDATE242 | 72669 | 3937 | 72013 | 72013 | 0 |
| `ScriptCore` vs NRaas ErrorTrap | 2635 | 65 | 2620 | 2620 | 0 |

So the exact hash refuses ~95% of unchanged EA bodies under these core mods; the normalizer and the independent TS shape agree on every method, and every body has a normalized hash. List bodies these copies carry: `Sims3GameplaySystems` 2 by the exact hash, **40 by the normalized hash** (38 `*Component.get_BaseType`, `ScriptObject.get_Proxy`, `Enumerator.MoveNext` / `..ctor`); `ScriptCore` 0 exact, **3 normalized** (`ScriptProxy.get_ObjectId`, `Enumerator.MoveNext` / `..ctor`). Rows: 117 bodies -> 117 normalized rows + 1 YRows row (`Motive.UpdateMotiveWithDecay`; its --alt twin needs no row).

**Correction to the tester triage:** `InteractionObjectPair.Equals` is not on the compile list at all (`jit-hot.csv` verdict "template first: callvirt, 0.3 exits per execution"), so it was never compiled, core mod or not; I-562-3 is refuted. Its 13.4% on that PC is the O(n^2) `List<InteractionObjectPair>.Contains` duplicate check (tester triage §5), a separate EA-perf item.

Build `ts3native.asi.coremod-1120` (0.36.298-coremod1) + `ts3native.ini.coremod-1120`; native selftest ok (first run hit the known `SrRetry` timing assert under load, `UsSince < 1000 us`; rerun ok). Queue `tools/harness/queues/jit-coremod-correct-1120.json` (correctness + coverage, 4 jobs ~65 min, dry-run clean): BP off vs on (Mode=1) for the coverage numbers, BP + IP Mode=2 verify with CoreModMatch=1 for exactness. NOT RUN.

### 34.5 Kit 1121.k2 sizing: ip table 2^19, MaxMethods up to 16384, CodeKB up to 24576 (2026-11-21, built, not run)

Kit k1 on a tester's PC (retail, ~1070 packages, core mods) filled the code region: 12285 of 12288 KB, 8059 methods,
1555 refused [verified, his ts3native.log]. ~1.52 KB a body, so ~9.6k bodies wanted ~14.6 MB.
Change (branch `feature/coremod-kit2-1121`, 0.36.298-mkit2): `JIT_TAB_N` 2^19 (JitEnter's and-mask `0x7FFFF`, a
static_assert ties the two), `JIT_METH_MAX` 16384 (`MaxMethods` default stays 8192, `JIT_METH_DEF`), `CodeKB` clamp 24576.
Cost: the ip table is 8 MB instead of 4 MB, committed whenever the jit is on, at any MaxMethods. Kit ini: `CodeKB=18432`,
`MaxMethods=12288` (selftest: 16384 methods + 24 MB code = 37764 KB of address space; 12288 / 18 MB is less). Release ini
unchanged. Smoke queue `kit-k2-smoke-1121` (Steam build of the same source, kit diag ini; version, the Mode=1 line with
18432 KB / 12288 methods, `@jitMethCap>=12288`, no mismatch / fault). I-566-2.

## 38. `[MonoJit] Count`: the exit-site table grows in chunks (`ExitSiteMaxMB`, 2026-11-29, branch `feature/jit-countsites-1129`, ts3native 0.36.308-jcs1129, counters v228)

**Why.** Count mode (diagnostic, default 0) kept one fixed table of 32768 exit sites (16 bytes each, 512 KB). On BP 2026-11-29 (`jit-yb-correct-1129` run 1, 5,513 methods) it was full before the late compiles, so the yield bodies' sites were never recorded and their `ybrow` lines read 0 exits [measured]. Rodney 2026-11-29: grow it, the address space has room since the renderer left the process.

**Static check [verified, our code].** Compiled code increments each site's counter by its absolute address (`EmitExit` -> `JcnExitSite` -> `e.incAbs(&s.n)`), so an entry must never move; nothing else holds a pointer into the table and no emitted code indexes it as an array. Sites are added only at compile time under `g_jitCs` (sim thread, or the loading thread before the first tick); the readers are `JcnReportTo` (sim thread: every 5 min, after saves, at exit) and the selftest. Chunked growth is therefore safe; the fixed-4x fallback was not needed.

**Design.** A list of 32768-entry chunks (512 KB each, `VirtualAlloc` commit), the next one committed by the insert that needs it (compile time, never on a compiled path), up to `[MonoJit] ExitSiteMaxMB` (default 16 = 32 chunks = 524,288 sites; 1-64). Past the cap, or when a commit fails, the site is dropped and counted (`jcsDrop`); the compile goes on and that exit is not counted. Counters v228 (0x6BB8): `jcsChunks`, `jcsEntries`, `jcsKB`, `jcsDrop`; the `jitcount: begin` line adds `N site chunks (K KB), D sites dropped`; the Count install line reads `OK   mono jit count: exit sites in 32768-entry chunks of 512 KB, ExitSiteMaxMB=16`. Memory: before 512 KB committed with Count=1 (fixed); after 512 KB per chunk in use, at most 16 MB by default (BP needed > 32768 sites: about 1-2 chunks more) [measured before, inferred after]. Nothing changes with Count=0 (no table).

**Lifetime (no-leaks rule).** Sites belong to compiled methods, which live for the session (the code region is never freed and survives world reloads), so the table is not per world: no reset on world quit, and growth stops once the method set is compiled. The chunks are not freed at DLL detach (process exit; compiled code may still run there). The leak check is `jcsKB` / `jcsEntries` flat across reload cycles (`save-reload.ts --native-flat`).

**Selftest.** `TestMonoJitCount`: with a 4-chunk cap, sites at the end of chunks 0-2 commit chunks 1-3 while the address of site 0 stays the same, `jcsKB` >= 2 MB; at the end of chunk 3 two more compiles succeed with their sites dropped and counted.
## 36. J9: `[MonoJit] YieldBodies`, region compile inside yielding methods (2026-11-18, branch `feature/jit-yieldbodies-1118`, ts3native 0.36.286-yb1118, built + native selftest, NOT RUN, ledger §638)

Contributor task J9 (Dalexlol's list, 2026-11-18): the compiler skips class-Y methods (they can reach a yield). Compile their straight stretches and leave to EA's handler at every call and yield opcode. §31 (YRows) already does this for one method whose yield sits behind a virtual call; this section covers bodies that hold a yield opcode themselves or call yielding methods directly.

### 34.1 R-0: static run-length split [measured, static]

`node tools/jit-hot.ts --yield-runs game-copy/assemblies` splits each body's IL at `call`, `callvirt`, `newobj`, `calli`, `ret`, `throw` and `rethrow` and counts the instructions in runs of 8+ and 16+. Branches do not split a run. Data: `docs/data/jit-yield-runs.csv` (the top 20 Y rows of `jit-hot.csv`; there is no class-D row in the top 20).

| Set | IL instructions | In runs >= 8 | Weighted by ms/s |
|---|---|---|---|
| Top-10 Y (29.4 ms/s) | 3,930 | **39.8%** | 33.1% |
| Top-20 Y (38.1 ms/s) | 5,711 | 38.7% | 33.5% |
| Top-10 Y without the 4 clause bodies (14.5 ms/s) | 1,026 | 23.6% | - |

- **The go gate (>= 40% of the top-10 Y IL in runs >= 8) fails by 0.2 points.** The number is unweighted and overstates the gain: the sampler has method names, no IL offsets.
- The four clause bodies (`SimUpdate.Simulate` 9.2 ms/s, `Motive.UpdateMotiveWithDecay`, `Motive.UpdateMotiveBuffs`, `Lot.UpdateReactions`) hold most of the long runs (44.6%, 47.1%, 42.7%, 37.5%). The task excludes clause bodies at first, so the first rows are the short-run ones: `Lot.Simulate` 11.1%, `Sim.DoInteraction` 16.6%, `CommonTests` 17.2%, `Sim.WaitForExitReason` 31.3%, `IdleManager.DistressIdle` 75.6%.
- Reading: with calls every ~4-6 instructions, a compiled stretch saves little against the exit it ends in. The realistic gain of the five rows is below the 3 ms/s default-on bar [inferred]; the count run (34.5) decides.

### 34.2 R-1: the yield save and the resume do not read opcode words [verified, disassembly of Steam 1.67]

The question: a compiled body's instruction-start words hold `0x1A9`. Does the yield save `0xE53620`, the may-yield test `0xE53550` or the resume read those words, and does a resume always land on an instruction start?

| Piece | Finding | Evidence |
|---|---|---|
| Save `0xE53620` | Arithmetic on the ip only: cell `+8` = (record `+4` - `[RuntimeMethod+0]`) >> 1. No read through an ip | `0xE53693`-`0xE536A0` |
| May-yield `0xE53550` | Reads state `+0x148`, `+0x140`, record `+0x128` and the method name. No ip | `0xE53554`-`0xE535CC` |
| `0x1A6` (sleep) | One word. Pops the ticks, ip += 2, calls `0xD70820`, stores ip + 2 in the record, then saves. On a refusal the ip is the sleep word's own | `0xE59758`, `0xE597A3`, `0xE597AC`, `0xE593B7` |
| `0x1A7`, `0x1A8` | ip += 2 and back to the dispatch head | `0xE54512`, `0xE5455D` |
| Suspended callers | Their record holds the ip after the call (the push stores it) | `0xE562B6`, return `0xE543F1`, save call `0xE544C2` |
| Resume `0xE53F18` | ip = `[RuntimeMethod]` + index x 2. The top frame goes to the dispatch head (reads the word at ip: `0x1A9` enters `JitEnter`); a pending exception goes to the clause search, which uses the index. Parents take the ordinary return path and dispatch at their saved ip. Nothing decodes ip - N | `0xE53FE2`-`0xE54004`, `0xE5407C`, `0xE540F4`, `0xE54486`-`0xE544D5` |
| Other readers by frame ip | Only the stack-trace text builder `0xE529A0` (opcode name from table `0x11949E0`; entry `0x1A9` is the empty string). Cell free `0xE535E0` and the stack walks only subtract | `0xE52A0F`-`0xE52A19` |

**Verdict: safe without changes. No shadow-array read is needed** (the original words are in `g_jitOrigW` as before). Every resumed ip is an instruction start: after a one-word sleep, or after a call. Two things the handlers rely on were checked in our code: `EmitExit` loads the original opcode into `eax` / `edx` before the jump (the shared `0xEA` / `0xEB` handler tells them apart by `ax`), and every position has its own `JitEnter` entry that takes its state from the interpreter frame. Not read: `0x5BFB90` (IL-offset mapping fed with the word index). Cosmetic, as for every compiled body today: a script-error stack trace shows an empty opcode name for a frame whose ip word is `0x1A9`.

Game saves do not hold interpreter frames, so "save-safety" here is the yield save; a `.sims3` file is not touched by this switch.

### 34.3 Built

- **Rows.** `tools/jit-hot.ts` `YB_ADMIT` (5 keys) with the verdict `opt-in Y body ([MonoJit] YieldBodies=1)`; `--emit-native` writes them to `kJitYbRows` in `monojit-list.h` (10 bodies: EA's and the simler90 UPDATE242 token twins of `Lot.Simulate`, `Sim.DoInteraction`, `Sim.WaitForExitReason`, `InteractionDefinitionUtilities.CommonTests`, `IdleManager.DistressIdle`) and throws on a body with exception clauses. The IL-hash gate is unchanged, so a mod rewrite (NRaas `DoInteraction`) stays interpreted.
- **Switch.** `[MonoJit] YieldBodies` (default 0). Its own log line: `OK   mono jit yield bodies (docs/537 §36): YieldBodies=1, 10 rows; ...`; the main OK line is unchanged.
- **Region code only (R-3).** For a yield-body row `JitCompile` makes no lazy body, no direct or guarded call site, no inlining, no icall shortcut and no RetTeardown: every call, `ret` and yield opcode is a plain exit to EA's handler on EA's frame. A row with clauses is refused (`a yield body with exception clauses`).
- **Swap stubs.** ts3fixes swaps `Sim.DoInteraction` and `Sim.WaitForExitReason` (WakePark, LoopSkip632), so EA's body transforms as `Sim.DoOrig` / `Sim.WaitOrig`; `kJitYAlias` maps both [inferred from `Fixes.SwapMethod`, as `Motive.DecayOrig` was; the count run confirms].
- **Verify rule (R-2).** `JitMeth.yld` marks a yield-body row and any body that holds `0x1A6`-`0x1A8`. Such a body is never a verify root (`verifyOk` false: running it twice would sleep twice), and when a verified activation reaches one, every pass of that activation ends as after a collection in pass 1 (`jitAbandoned`, `jitYbAbandon`). Limit: a yield in an *interpreted* callee of a verified body is not seen; class-N rows cannot reach one by the class closure.
- **HotReserve.** With YieldBodies=1 the reserve (§32) also holds one method slot per yield-body key, 1024 positions and the bound for them, so the rows still compile after the ~4k general bodies.
- **Run-time arm.** Counter `jitYbOn` (0x69C8) starts as the switch; `--ab yieldbodies` flips it. Off puts EA's words back in the yield bodies only (`JitTick`, between ticks); a frame suspended in one resumes on whatever word its ip holds.
- **Counters v217 (0x69C8-0x69E7, R-4):** `jitYbOn`, `jitYbRows`, `jitYbMeth`, `jitYbEntries`, `jitYbPos`, `jitYbExits`, `jitYbYieldExits`, `jitYbAbandon`. Entries / Pos / Exits / YieldExits count only with `Count=1` (an inc per position). Per row, with Count=1: `jitcount ybrow <name>: entries N, positions run N, ret exits N, other exits N, yield exits N, exits per position 0.xxx`.
- **Household.** No scope gate: a compiled stretch runs the same instructions in the same order for every Sim, and every call, sleep and return is EA's own handler. The switch changes no deadline, skip or answer.
- ts3native `0.36.286-yb1118`, builds.json `ts3native.asi.jit-yieldbodies-1118` (sha256 `1f4daf4d…`) + `ts3native.ini.jit-yieldbodies-1118`.

### 34.4 Native selftest

- YieldBodies=0: the row is not listed, its hash not known, no reserve.
- YieldBodies=1: listed with the right size only; the swap-stub names match on `Sim` only; a clause body is refused with its own reason; the reserve holds the yield bodies' room and is released when the row compiles.
- The body `{ldc, sleep, ret}` compiles to 1 native position and 2 exits with no lazy body. A run stops in EA's sleep handler with the ip at the sleep word; entering at the word after it (the resume) reaches the ret exit.
- Count mode: counters 1 entry, 3 positions, 2 exits, 1 yield exit and the `jitcount ybrow` line.
- A yield opcode in any other body: compiled as before, never verified.
- Mode=2: no pass starts on a yield body; two active passes of the activation end, one of another activation stays; the compiled ret takes EA's ret with no pass.
- Run-time arm: off restores the yield body's words and leaves another body compiled; on patches them again.

### 34.5 Queues (NOT RUN) and gates

- `jit-yb-correct-1129` (RUN FIRST, replaces jit-yieldbodies-correct-1118): BP / SV ON vs OFF pairs (10 min, Mode=2, Count=1, same seed), IP ON, BP Mode=1, a save-quit-reload; requires the version, the OK line, >= 3 yield bodies compiled, >= 3 `ybrow` lines with entries; forbids mismatches, faults, verify off; 0 script errors. `jit-yb-stress-1129`: BP crowd stress 25 min (`aut-live-crowd-view`), IP crowd 20 min, 4 save/reload cycles with `save-reload.ts --native-flat jitCodeKB:1024,jitMethods:256,jitYbMeth:0`.
- `jit-yb-time-1129` (was jit-yieldbodies-time-1118, repinned to 0.36.308-yb1129) (needs quiet machine): smoke, then BP / IP / SV 45 min in-load ABBAABBA `--ab yieldbodies`, Mode=1, Count=0.
- **Go gates.** R-0 >= 40%: **39.8%, fail by 0.2 points** (static). Exits per executed position <= 0.25: from the count run's `ybrow` lines. Host speedup >= 1.10x per method: **not measured** (monohost has no YieldBodies port). Default-on: >= 3 ms/s per world, 0 script errors, clean reload.
- **Stop rule.** Park (YieldBodies stays 0) when the count run shows more than 0.25 exits per position on the rows that carry the time (`Lot.Simulate`, `Sim.DoInteraction`), or when the A/B gain is under 3 ms/s on every world.

### 34.6 Open

- The clause bodies carry the long runs and 14.9 of the 29.4 ms/s. §31 already runs one (`UpdateMotiveWithDecay`, normal body, EA's clause handling). Admitting `SimUpdate.Simulate` the same way needs the may-yield rule checked for a compiled frame with a finally running (`+0x128`), which EA's handlers keep; not built, by the task's "excluded at first". **Built since: §35** (`YieldBodiesClauses`).
- No monohost port, so no host corpus case and no host speedup number for these rows.
- The yield bodies are never verified in game (Mode=2 skips them); their templates are the ones Mode=2 verifies in every other body.

### 34.7 Rebase 2026-11-29 (`feature/jit-yieldbodies-1129`, 0.36.308-yb1129, research docs/data/monojit-j9-research-1129.md)

- Section §34 -> §36, ledger §529 -> §638, counters v217 `jitYb*` 0x69C8-0x69E7 inside master's v215-v218 hold (block size unchanged).
- **Correction to 34.2 [verified, Steam 1.67]:** a native code path does read opcode words: EA's exception handler 0xE53740 (registered at 0xE5A70A) calls 0xE529A0 before its longjmp (0xE537B2); 0xE529A0 walks the frames and, for each frame's +0x1C below 0x1AA, looks the word up in the opcode-name table 0x11949E0 to format a stack-trace line. A compiled position holds `JIT_OP` 0x1A9, so the trace text names a different opcode; nothing else reads it. Same on master today for every compiled method; not a correctness issue.
- Verdict on the gate: worth it as the base of §37, not alone (the five rows are the short-run ones; I-640-2).

### 34.8 Game correctness 2026-11-29 (0.36.308-yb1129b, queue jit-yb-correct-1129)
- Build 1129b: rebuilt because the 1129 asi predated the §34 -> §36 log text (run 1 FAIL on the read-back regex, a hollow FAIL), plus per-method yield-body exit arrays (`ybRet`/`ybEx`/`ybYld`) so `ybrow` lines count even when the shared count-mode exit-site table is full (it was full on BP before the yield bodies compiled; master now grows that table in chunks, §38).
- [measured] BP and SV, ON vs OFF, Mode=2 + Count=1, 10 min, seed 12345: 4/4 PASS, 0 script errors, Mode=2 MISMATCH 0. BP Mode=1 (shipping path) ON: PASS. IP ON cancelled with no data (Rodney 11-29: one world is enough when Mode=2 verifies each call; the job had also logged nothing for 8 h after the agent answered, not triaged). Reload (1129c, save-matrix reload case, two restarts ON then OFF): PASS 8.3 min; the first try was a hollow PASS (queue.ts did the restarts only for release-mode matrix jobs; fixed).
- [measured] BP `ybrow` exits per position: DistressIdle 0.074, DoInteraction 0.217, WaitForExitReason 0.300, Lot.Simulate 0.255, CommonTests 0.172; the go-gate is < 0.25, so WaitForExitReason and Lot.Simulate stay over it until the i8 templates and leaf inlining land (branch feature/jit-i8-inline-1129).
## 37. J9 step 2: `[MonoJit] YieldBodiesClauses`, yield bodies with exception clauses (2026-11-18, branch `feature/jit-yieldbodies-clauses-1118` on `feature/jit-yieldbodies-1118`, ts3native 0.36.287-ybc1118, built + native selftest + host proof, NOT RUN in game, ledger §639)

§36 left out the yield bodies with try / catch / finally. They hold the long IL runs and 14.9 of the 29.4 ms/s of the top-10 Y methods. This section admits three of them behind a sub-switch: `SimUpdate.Simulate` (9.2 ms/s), `Motive.UpdateMotiveBuffs` (2.0), `Lot.UpdateReactions` (1.6). `Motive.UpdateMotiveWithDecay` stays under `YRows` (§31).

### 35.1 Static RE: how EA finds a handler [verified, disassembly of Steam 1.67, capstone over `game-copy/bin/TS3W.exe`]

| Question | Finding | Evidence |
|---|---|---|
| What does the clause search read? | For each frame from the throwing one up: the frame's own ip `inv+0x1C`, turned into a word index (`(ip - [rm+0]) >> 1`), compared with each clause's try start / length; kind 0 also asks `0xEA3820` for the class. Nothing else of the frame decides. A filter (kind 1) asserts | `0xE540C4`-`0xE54180`; ip read `0xE540E9`, index `0xE540F4`-`0xE540F9`, range test `0xE5411A`-`0xE5412A`, assert `0xE5414C` |
| What does the finally walk read? | The same `inv+0x1C`, the catching clause `inv+0x24`, the leave target `rec+0x12C`; it pushes the handler starts of the finally clauses whose try holds the ip (and not the target) to `rec+0x28 + 4n`, count `rec+0x128` | `0xE54198`-`0xE54344` |
| Who writes `inv+0x1C`? | Only EA handlers, each from its own `edi` (or from the ip slot `[ebp-4]` in the two shared throw stubs): 34 `mov [inv+0x1C], edi` sites. By dispatch-table owner: calls `0xEA`-`0xEE`, `0xEF`, `0xF0`, `0xF1`, `newobj` `0xF4`, castclass's throw `0xF6`, the static-field class-init path `0x66`-`0x6C`, `0x12D`, leave `0x9A` / `0x9C`, sleep `0x1A6`, throw `0x9D` and the shared throw blocks behind it and `0x9E` (null, bounds, overflow, cast, ...), the unimplemented-opcode block | scan of `0xE53EB0`-`0xE5C900` against the jump table `0xE59880`; shared stubs `0xE54373`-`0xE54378`, `0xE594D9`-`0xE594DE` |
| Does every route to the search have an ip an EA handler wrote? | Of the 32 jumps to the search head `0xE540AB`, 23 follow a write in the same block. The other 9: the two `[ebp-4]` stubs (`0xE543C2`, `0xE594F9`), one with the write 15 instructions up (`0xE5974C`), three after a call returned with an exception (`0xE591E8`, `0xE5927D`, `0xE5928F`: the call handler wrote the ip at its start, `0xE54949` / `0xE549F1`), two that hand a callee's exception to the caller frame (`0xE592FA`, `0xE59310`: the caller's ip is its call's), and the EA opcodes `0x199`-`0x1A0` (`0xE57F94`), which use the last ip written. Every writer is a throw path, a call / newobj, the class-init slow path of the static-field opcodes, leave or sleep: all exits in a yield body, so the sequence of ip writes is the same with and without compiled code | same scan; throw-only writes read at `0xE56478` (castclass), `0xE57AA5` (`0x12D`) |
| leave | Stores its own ip (`inv+0x1C = edi`), the target (`rec+0x12C`), drops the active catch (`inv+0x24`, `inv+0x20`) when the leave sits in that clause's handler (`[clause+0xC]` .. `+[clause+0x10]`: the handler length, so far [inferred]), then the finally walk. It reads its own opcode word (`cmp word [edi], 0x9C`), which is why `leave.s` keeps its word (`JitWord`) | `0xE59315`-`0xE59397` |
| endfinally | Pops the next ip from `rec+0x28` (`rec+0x128` - 1); with an empty list and an exception in flight it goes on unwinding | `0xE57E9E`-`0xE57ED0` |
| Yield inside a try | No state: a try is entered by reaching its first word. The save keeps the word index (§36.2); the resume rebuilds `inv+0x1C` from it and clears `inv+0x24`, `rec+0x14`, `rec+0x128`, `rec+0x12C`. A throw after the resume finds the clause by the new ip like any other | `0xE53FE2`-`0xE53FFE` |
| Yield inside a finally | Refused: the may-yield test returns 0 when any frame of the task has `rec+0x128 != 0`, and the sleep handler then throws (message `0x108E7CC`) with the sleep's ip | `0xE53580`-`0xE53587`, `0xE593B7`-`0xE593DA` |
| Yield inside a catch handler | Allowed by EA; the resume drops the active-clause pointer `inv+0x24` (EA's behaviour, the same with and without the JIT because handler bodies stay interpreted here) | `0xE53FFE` |

**What this means for compiled code.** The frame's clause state is `inv+0x1C` (ip), `inv+0x20` / `inv+0x24` (exception, catching clause), `rec+0x28..` / `rec+0x128` / `rec+0x12C` (pending finallys, leave target). Compiled templates write none of them (checked in `monojit.cpp`: the only writers are the Trap poison and the verifier's record reset, neither runs for a yield body). Every instruction that can throw, call or leave is an exit: `EmitExit` sets `edi` and `[ebp-4]` to the instruction's own word and jumps to EA's handler, which stores the ip itself. A template's own fault path (null, bounds, cast) is an exit of the same position before anything is written. So the answer to "does compiled code keep the interpreter ip valid at every throwing point" is: it does not keep it between exits, and it does not have to, because no reader of the ip runs without an EA handler having written it in the same instruction. A stale `inv+0x1C` between exits is the same as in the interpreter, whose non-throwing handlers do not write it either.

### 35.2 Design rules and how the code meets them

| Rule | Code |
|---|---|
| An instruction in a try or handler that can throw is an exit to EA's handler, or keeps the ip exact | §36's region code: no direct call, lazy frame, inline, icall shortcut, BoundCall or RetTeardown in a yield body; every template's slow path is `EmitExit` at its own position |
| Handler and finally bodies stay interpreted | `JitYbClauseMap` marks the positions inside each clause's handler range. They get no table entry and their words are never patched, so EA's interpreter runs them. In the native code each is one `EmitExit` stub, reached only by a native fall-through or branch into a handler (not legal IL): the word goes to EA's handler |
| Regions never span a clause boundary | At every position where a try or handler range starts or ends, `EmitYbSplit` ends a native arrival: `edi` and `[ebp-4]` get the position's ip, then a jump through the live `0x1A9` entry (`JitEnter`), which starts the next run at the word's own entry behind the stub. The dispatcher (a resume, a leave target, a handler's end) enters at that entry directly |
| Nothing new for leave / endfinally / throw / rethrow | They are exits as in every compiled body (`leave.s` keeps its word) |
| Refused, the body stays interpreted | A filter clause or an unknown kind; a clause range past the code; a boundary that is not an instruction start; a boundary on an inner position of a superop (`jitYbcRefused`) |

Cost: one `JitEnter` round trip per native arrival at a boundary. `SimUpdate.Simulate` is one catch around the whole body (try at IL 0, 3-byte handler): its only split site is word 0, reached natively only by a branch back to the first instruction. `UpdateMotiveBuffs` has two nested finallys (two foreach loops), `UpdateReactions` one.

### 35.3 Built

- **Switch.** `[MonoJit] YieldBodiesClauses` (default 0; read only with `YieldBodies=1`). No Wide needed. The run-time arm is YieldBodies' (`jitYbOn`, `--ab yieldbodies`): it takes the clause bodies' words back too; handler words never change.
- **Rows.** `tools/jit-hot.ts` `YBC_ADMIT` (3 keys), verdict `opt-in Y clause body ([MonoJit] YieldBodiesClauses=1)`; `--emit-native` writes `kJitYbcRows` (6 bodies: EA's and the simler90 UPDATE242 token twins) and throws when such a row has no clause. With the sub-switch the table in force is `kJitYbRows` + `kJitYbcRows` (16 rows); without it the clause keys are not listed at all. `kJitYAlias` gets `Lot.UpdateReactions` -> `Lot.ReactOrig` (WakePark's swap) [inferred, as the other aliases].
- **Log.** The yield-bodies OK line reads `(docs/537 §36, §37): YieldBodies=1, 16 rows; ..., YieldBodiesClauses=1 (6 clause rows: ...)`; per body `jit: clause yield body <name> (docs/537 §37): N clauses, H of P positions in handlers stay EA's, S split sites`.
- **Verify rule.** Unchanged from §36 and now also covering clause bodies: `verifyOk` is false (a yield body, and a body with clauses), so no pass starts on one, and the passes of an activation that reaches one end (`jitYbAbandon`).
- **HotReserve.** With the sub-switch the reserve holds 1536 more positions (three keys, 1194 IL instructions + 25%); `g_jitHotSettled` grew to 16 keys.
- **Counters v218 (0x69E8-0x6A07, block 6786 int32):** `jitYbcOn`, `jitYbcRows`, `jitYbcMeth`, `jitYbcHnd` (handler positions left to EA), `jitYbcSplits` (split sites), `jitYbcSplitRuns` (native runs ended at a boundary; always counted, one `inc` per split), `jitYbcRefused`, `jitYbcSpare`. `tools/probe/agent.js` names them.
- **Household.** No scope gate, as §36: the same instructions in the same order for every Sim; exceptions, leave and finally run in EA's own code.
- ts3native `0.36.287-ybc1118`, builds.json `ts3native.asi.jit-ybclauses-1118` (sha256 `80a6e821…`) + `ts3native.ini.jit-ybclauses-1118` (`d997d618…`).

### 35.4 Tests

- **Native selftest.** Sub-switch off: a clause yield body is refused (Wide=0: `exception clauses`; Wide=1: §36's reason). On: the reserve holds both position budgets; a filter clause, a range past the code and a boundary at a branch operand are refused with their reasons (`jitYbcRefused`); the body `ldc | try { ldc, add, leave } | finally { ldc, endfinally } | ret` compiles with 2 handler positions (words unpatched, no table entry) and 2 split sites; a run from word 0 ends at the try start, re-enters and stops in the leave's handler with `[ebp-4]` at the leave; entering at the try start or behind the handler takes no split; a native fall-through into a handler word is an exit at that word; the run-time arm restores and re-patches the words.
- **Host proof [measured, monohost].** `MONOHOST_JITYBC=1` ports the same map, split stub and unpublished handler positions to `monohost-jit.cpp` for one body, `HostTest.JitYbClauseBody` (10 clauses: nested catch / finally, sleeps inside a try and inside a catch handler, throws out of compiled stretches by array bound, null receiver, an interpreted callee and the throw opcode, an exception that passes a finally to an outer catch, `continue` / `break` across two finallys, a throw right after a resume, a sleep in a finally that EA refuses by a throw). `JitYbClauseTask` runs it as a scheduler task, interpreted and then compiled:
  `jit ybclause: 120 rounds, interpreted 96A8C9FD in 50 runs (thrown 61, finally 183, slept 49), compiled 96A8C9FD in 50 runs (thrown 61, finally 183, slept 49); body 240 positions, 117 in handlers, 11 split sites, 182 split runs: same`.
  The same line with `MONOHOST_JIT=verify MONOHOST_JITLAZY=1 MONOHOST_JITINLINE=2` (verify MISMATCH 0). Run: `native\monohost\build.cmd`, then `MONOHOST_JIT=on MONOHOST_JITYBC=1 out\monohost.exe <TS3W.exe copy> <assemblies> selftest <hostdata.txt>`; read `out\monohost.exe.log`. The host selftest's one FAIL (`AS-install`, the [AutShadow] contract count) is the known one of docs/207 §7.2 and is there without the JIT.
- **Not covered by the host:** the three game bodies themselves (they need a world), and a superop on a clause boundary (none in the test body; the game refuses such a body).

### 35.5 Queue (NOT RUN)

(11-18 plan, replaced 2026-11-29 by `jit-ybc-correct-1129` / `jit-ybc-stress-1129`, below) `jit-yieldbodies-correct-1118` was to get a clause-body arm after its four jobs:
- `bp-ybc-count`: BP 10 min, `YieldBodies=1 YieldBodiesClauses=1 Mode=2 Count=1`. Requires the OK line (16 rows, 6 clause rows), `SimUpdate.Simulate` compiled as a clause yield body and entered, a second clause body, `jitYbcSplitRuns >= 1`, `jitYbYieldExits >= 1`, no refusal of a clause key, 0 mismatches / faults / script errors.
- `bp-ybc-reload`: save / quit / reload (save-matrix `reload`) with both switches, Mode=1: households compared.
- **No forced-exception job.** The harness has no command that makes `SimUpdate.Simulate` throw without a script error on a household Sim (`scriptErrorsMax: 0`). The host run above is the thrown-exception proof; in the game the catch of `SimUpdate.Simulate` is reached when EA resets a Sim.
- The timing queue (now `jit-yb-time-1129`) gets a clause arm only after the count job shows the `SimUpdate.Simulate` exits per position (go gate 0.25, §36.5).

**Rebase 2026-11-29** (`feature/jit-yieldbodies-clauses-1129` on `feature/jit-yieldbodies-1129`, 0.36.308-ybc1129, ledger §639, research docs/data/monojit-j9-research-1129.md §3): section §35 -> §37; counters v218 `jitYbc*` 0x69E8-0x6A07 replace the `resV218[8]` hold. The 11-18 reading "only EA handlers write `inv+0x1C`" holds; what it missed is that the clause search walks the parent frames too (0xE54182 `ebx=[ebx]`, each frame's +0x1C read at 0xE540E9, re-search / finally walk of the parent after a child returns with an exception at 0xE592E3 / 0xE541E4) [verified]. A compiled caller frame is safe because every call in a yield body is an exit to EA's call handler, which stores the call-site ip first; a future inline icall or helper call in a yield body must store it too. Queues `jit-ybc-correct-1129` (RUN FIRST: BP / SV ON vs OFF Mode=2 + Count=1, IP, Mode=1, reload; requires >= 2 `clause yield body` lines) and `jit-ybc-stress-1129` (BP / IP crowd stress, 4 save/reload cycles, `jitYbMeth` / `jitYbcMeth` flat), dry-run ok.

### 35.6 Open

- Game run of the two jobs; `Lot.ReactOrig` alias [inferred] (the count job's `clause yield body` line names the body that compiled).
- Handler bodies stay interpreted "at first". Compiling them needs nothing new from §37.1 (EA enters a handler by setting the ip and dispatching), but the gain is small: 2 to 6 positions per finally.
- §36.6's other items stand (no host speedup number for the game rows).

### 37.x Game correctness 2026-11-29 (0.36.308-ybc1129c, queue jit-ybc-correct-1129, BP only)
- [measured] `bp-ybc-on-m2` (YieldBodies + YieldBodiesClauses = 1, Mode=2 + Count=1, 10 min, seed 12345): PASS, 0 script errors, MISMATCH 0. Clause yield bodies compiled: `SimUpdate.Simulate` (1 clause, 2 of 596 positions stay EA's in handlers), `Motive.UpdateMotiveBuffs` (2 clauses, 6 of 500), `Lot.ReactOrig` (1 clause, 3 of 87), all within the first ~4 min of play. The chunked exit-site table (§38) grew to 3 chunks (1536 KB, 76,990 sites, 0 dropped).
- [measured] `bp-ybc-on-m1-reload` (Mode=1, one session: 4 min play, save, quit to menu, reload, 2 min play, twice): PASS; jitFaults 0, jitMismatch 0, jitYbMeth 8 and jitYbcMeth 3 at every mark (no recompile per reload); --native-flat within slack. The first try failed on the queue layout (`--cycles 1`, the flat check needs 2 warm marks); save-reload.ts now refuses that up front.
- Stress dropped: GC during suspension is safe by construction (docs/51 §642). YieldBodiesClauses stays default 0; next step is the adversarial review.
- Adversarial review 2026-11-29 (no crash, no corruption, no interpreter mismatch; three minor findings, fixed in 0.36.308-ybc1129d): (1) the ybrow ret / other-exit split now uses the op kind (`K_RET`: ret, ret.void, ret.vt), so `rethrow` counts as an other exit; (2) HotReserve no longer settles a key on an "IL hash is not a known one" refusal (the alias stub under a ts3fixes swap can come before the matching body; the 300 s deadline covers keys that never transform); (3) the held positions shrink by each settled key's share instead of staying until the last key. Host corpus 1129d: MISMATCH 0 (case 110 stack text only, as before); the AS-install host FAIL is the same on master. The 3 of 6 clause rows are 3 keys x 2 hashes (EA and the core-mod twin): all 3 keys compile in each run. Pre-existing master hazard logged unverified: docs/51 §644 (JitPatchMeth after a script-domain unload).
- 2026-11-29, rerun on master 151108230 (with the K_STINARGFP lazy-body fix), build 0.36.308-ybc1129e: BP Mode=1 + 2 in-session save/reload cycles PASS in 12 min, 0 script errors, 8 yield keys (3 clause keys), jitFaults 0, jitMismatch 0, jitYbMeth 8 / jitYbcMeth 3 at every mark. The 1129d NRE did not recur (signature kept in the results page). **Shipped ON:** `YieldBodies=1` and `YieldBodiesClauses=1` in ts3native.ini (code default 0). Timing (jit-yb-time-1129) still open, needs a quiet machine.

## 39. `[MonoJit] I8Tmpl` and `[MonoJit] YbInline`: i8 branches as templates, leaf calls inlined in yield bodies (2026-11-29, branch `feature/jit-i8-inline-1129` on master 5e4b9287b, yield-body build `feature/jit-i8-inline-yb-1129`, built + native selftest + host corpus, NOT RUN in game, ledger §641)

**Why.** Run 2 of `jit-yb-correct-1129` (BP, count mode) left `Lot.Simulate` at 0.255 and `Sim.WaitForExitReason` at 0.300 exits per position (ybrow), above the 0.25 bar. The exits are calls (yield bodies exit on every call, §36) and, in `WaitForExitReason`, the `blt` on two longs of its tick loop: no i8 compare-and-branch had a template, so every one exited [measured, ybrow line; IL dump of both methods].

**I8Tmpl (group 2048).** 21 new `kJitTmpl` rows: `ldc.i8` and the ten i8 compare-and-branches (`beq`, `bne.un`, `blt`, `bge`, `bgt`, `ble`, and the four `.un` ones), short and long forms. EA's handlers [verified, disassembly of Steam 1.67]: `blt.i8.s` 0xE55091 compares the high dwords signed, then the low dwords unsigned; `blt.un.i8` 0xE55837 compares both unsigned; both pop 16 bytes (`sub esi,0x10`); the short form carries an i16 word offset (2 words), the long form an i32 (3 words), relative to the instruction start; `ldc.i8` 0xE546D0 writes words 1-4 and moves on 5 words. The emitter (`EmitBr8`, `monojit-ybi.h`): `mov eax,[a.lo]; mov edx,[a.hi]; cmp eax,[b.lo]; sbb edx,[b.hi]; jcc` (operands swapped for `>` / `<=`, so only the flags of `a - b` are read: `jl`/`jge` signed, `jb`/`jae` unsigned), equality as `xor` of both halves `or`ed. Group 2048 is outside `g_jitGroups`, so the `Groups=` field of the OK line stays as it was; it applies to every compiled body (normal, lazy, yield). Switch `[MonoJit] I8Tmpl`, default 0. Read-back: `OK   mono jit i8 templates (docs/537 §39): I8Tmpl=1, 21 templates (...)`.

**YbInline (four keys).** At a call site (`call` 0xEA / `callvirt` 0xEC) whose callee name ends with a key, the callee runs inline; anything unexpected is EA's call (an exit), never a guess:
- `GameUtils.IsInstalled` (static leaf; IL `ldsfld sProductFlags; ldarg.0; and; ldc.i4.0; ceq; ldc.i4.0; ceq; ret` [verified, IL]): the transformed words are read and emitted when every op is in the leaf set (ldarg, ldsfld, constants, binary / compare ops, pop, ret). Guards at run time: ForceJIT byte, the method's code pointer still the body that was read (a swap goes back to EA), the class initialised (`vt+0x18` bit; otherwise EA's ldsfld runs the class constructor), the callee frame fits the arena chunk.
- `Lot.UpdateDoorPrivacy` (guard; IL starts `ldarg.0; ldfld mbNeedPrivacyUpdate; brfalse -> ret` [verified, IL]; ts3fixes swaps it: Batch591 B12DpHook, FarObj / HitchCause DoorHook): only the early return is inlined. Null receiver, remoting proxy class, ForceJIT, code pointer changed or the field set: EA's call. Flag clear: `this` is popped and the call skipped. The skipped ret also skips EA's may-yield check at that ret; the callee never yields [verified, docs/247 swap audit].
- `SimClock.get_CurrentTicks` (bound): an EA native body (invoker 0xE05860, body 0xE057C0), called through `g_jitBoundEntry` 0xE525C0 with a static fake frame (§22 BoundCall). The invoker and body bytes must hash to FNV-1a 0xC0259CA6 (Steam 1.67, PE stamp 0x52DEC247) or the site stays EA's call; an exception written to the frame sends the site to EA's call, which runs the reader again (it has no side effects).
- `List`1.get_Count`: through the existing instance inliner (`Inline=2`), now also in yield bodies.
Keyed callees are not IL-hash gated like `JitTryInline`'s: the site reads the callee's own transformed words and checks the code pointer at run time (decision for Rodney, below). Switch `[MonoJit] YbInline`, default 0. Read-back: `OK   mono jit yield-body inlining (docs/537 §39): YbInline=1, 4 keys (...)`; per site `jit: ybinline <static|guard|bound> <callee> in <method>` (64 per kind).
**Why a live check here, not the hash-gated list (Rodney 11-29: keep as built).** The keyed callees are inlined from the loaded method's own current code: if it fits one of the safe shapes the site was built for, the inline runs exactly that code, so the result equals what the loaded method (EA's, or a core mod's replacement) returns; any other shape is refused and the call goes to EA. A hash list would refuse every core mod that re-emits these assemblies (the get_ObjectId case of §35) for no safety gain, since the check already proves the shape. Test focus for mod-modified callees (same name, changed IL): (1) one whose current IL still fits a safe shape is inlined and its result equals the interpreter's; (2) one with an unknown or unsafe shape (extra calls, side effects, a different return path) is refused and the call goes to EA.

**ON rule (Rodney 11-29).** New work, so no adversarial review: I8Tmpl and YbInline go ON when the host tests, the BP gate Mode=2 and the Mode=1 + reload job pass and the gate shows ybrow exits per position <= 0.25 for Lot.Simulate and WaitForExitReason.

**Yield bodies.** Master has no yield bodies (§36 is on `feature/jit-yieldbodies-1129`). On master the hook applies to normal and lazy bodies. The yield-body branch needs one more line where its `default:` case exits on every call: `if (g_jitYbInline && posReal[k] && JitInlineAt(e, ip, op, rm)) { nat++; continue; }` before `EmitExit`. Branch `feature/jit-i8-inline-yb-1129` (on 076ff8946) carries that line plus a yield-body guard selftest; the gate queue targets its build.

**Selftest (native, `monojit-ybi-test.h`).** I8: 20 ops (10 short + 10 long) x 20 x 20 edge values (Int64 Max / Min, 0, -1, 0x7FFFFFFF / 0x80000000 / 0xFFFFFFFF boundaries, values that differ only in the high dword) = 8,000 compiled runs, each equal to C's 64-bit compare; `ldc.i8` both dwords; group 511 maps none of the new ops. YbInline: static leaf over 7 flag values; class not initialised, ForceJIT, code pointer changed, no chunk room all go to EA's call; a body with a store is refused. Guard: flag clear skips, set / null / proxy / ForceJIT / code changed call EA, only a byte is read; three refusal shapes. Bound: 8-byte result, exception exits, ForceJIT, a non-EA invoker refused. Yield-body branch only: the guard site in a yield body skips and exits as above.

**Host corpus (`MONOHOST_JITI8`, `MONOHOST_JITYBI`; new `JitKI8` and `JitKYB` kernels in `tools/jit-corpus.ts`).** Game switch set (`MONOHOST_JIT=verify`, Lazy, VtOps, CallExit, NewVt, Inline=2, Wide, FastCopy, Ldsflda, DirectLeaf=0, ClauseLazy=2), 275 cases each [measured 2026-11-29]:

| Arm | differ | unstable | per-call verify ok | MISMATCH | native ops | exits | ybinline sites |
|---|---|---|---|---|---|---|---|
| base | 1 (case 110, trace text only) | 0 | 61,548 | 0 | 26,892 | 3,053 | - |
| I8Tmpl | 1 (same) | 0 | 61,548 | 0 | 27,006 | 2,939 | - |
| YbInline | 1 (same) | 0 | 61,548 | 0 | 26,892 | 3,053 | static 5, guard 4, refused 16 |
| both | 1 (same) | 0 | 61,548 | 0 | 27,006 | 2,939 | static 5, guard 4, refused 16 |

I8Tmpl turns 114 exits into native code. YbInline's sites replace lazy calls in the host (same native count, 1.2 KB less code); one is EA's own `GameUtils.IsInstalled` in `Motive.UpdateMotiveWithDecay`. The bound kind is not reachable in the host (no binder body); the native selftest covers it.

**Queue.** `tools/harness/queues/jit-i8-inline-gate-1129.json` (PREPARED, NOT RUN, BP only, two jobs): Mode=2 + Count=1 10 min profile (the gate), then Mode=1 with save and reload in one session (save-reload.ts, MemDiag + UserDiag on, JIT counters flat across the reload); both with YieldBodies=1, I8Tmpl=1, YbInline=1 on `ts3native.jit-i8yb-1129`. Gate: both ybrow ratios under 0.25 (how to read it: the queue note).

**Decisions for Rodney.** (1) Keyed callees are checked by their live words + code pointer, not by an IL hash list: decided 11-29, keep (see above). (2) Ship order: I8Tmpl can go on with master's JIT after the gate; YbInline only matters with YieldBodies.
- 2026-11-29 game gate on 0.36.308-i8yb1129d (branch feature/jit-i8-inline-yb-1129 on master 851616afd, YieldBodies + clauses ON): bp-i8yb-m2 (BP 10 min, Mode=2): MISMATCH 0, faults 0, 0 script errors, 3 ybinline sites; exits per position Sim.WaitForExitReason 0.160, Lot.Simulate 0.232 (the 0.25 gate; 0.255 / 0.300 without I8Tmpl / YbInline). bp-i8yb-m1-reload (Mode=1, 2 in-session save/reload cycles): PASS, jitFaults 0, jitMismatch 0, counters flat, 0 script errors. Both jobs were marked FAIL by stale read-back regexes only (the YieldBodies line now names §37; an unescaped "(first tick)"); fixed and checked on the logs, not rerun. YbInline stays out of clause yield bodies (the host corpus does not inline there). **Shipped ON:** I8Tmpl=1, YbInline=1 in ts3native.ini (code default 0).
## 35. `[MonoJit] LazyRetVt`: ret.vt in a lazy body returns natively (2026-11-18, branch `feature/monojit-lazyretvt-1118`, ts3native 0.36.285-lrv1, J5 of the Dalexlol JIT list; built + selftest + host corpus, NOT RUN in game)

**Why.** §8 left `Enumerator.get_Current` (5.5 ms/s) unmoved: `newobj` of `KeyValuePair` (a value type, NewVt covers it) plus `ret.vt`, which never got a lazy ret. With CallExit=0 (the repo ini) a `ret.vt` position drops the whole lazy body; with CallExit=1 it stays, but as an exit that writes every pending frame on each call (no saving). `Array.Resize` / `Array.Copy` stay out (their raise paths, §8, unchanged here).

**EA's path [verified: capstone on the Steam 1.67 exe].** Opcode 0x08 is `ret.vt` (EA's name table `0x011949E0`; 0x06 ret, 0x07 ret.void, 0x09 vtresult). Its handler `0xE5923E`: `ecx = [edi+2]` (size), `edx = [esi-8]` (the value's address), `esi -= 8`, `memcpy([frame->retval], edx, ecx)` through the CRT thunk `0xF7E8A6`, then the shared values-left check (`0xE59216`: warning call when `esi > frame->stack`) and the frame return `0xE543C7`. The frame return copies the 8-byte retval stackval to the caller's top for every method whose `[method+0x44]` is not 1 (void), ret and ret.vt alike (`0xE54489`-`0xE544A1`); the caller's `vtresult` then advances the vt cursor.

**What it does.** With `[MonoJit] LazyRetVt=1` (default 0; needs Direct=1) a `ret.vt` position no longer blocks a lazy body, and in the lazy pass it emits `EmitLazyRetVt`: values left below the returned one take the old exit (frame written, EA's handler logs as before); else `memcpy(retval->data.p, [esi-8], size)` through the same thunk (`VtCopy`; retval = the return slot the lazy call site wrote, data.p = the caller's vt cursor), the arena pop and a native `ret`. The lazy call site already copies the slot's 8 bytes to the caller's top for non-void callees, as EA's frame return does, so the caller side is unchanged. The normal body's `ret.vt` stays an exit. The opcode is found by name (`JitTemplates`), not hard-coded. Logs: `jit: LazyRetVt=1: ...` at install, `jit: lazy ret.vt <method> (<n> bytes)` for the first 32 sites. No counter change (no registry slot). The OK line is unchanged (48 queue pins end at `YRows=N$`). Host: `MONOHOST_JITLAZYRETVT=1`, same code.

**Gain** [inferred, docs/51 §637 I-637-1]: the §8 row is 5.5 ms/s of sampled `get_Current` self time; with NewVt=1 + LazyRetVt=1 that body runs as a lazy leaf (newobj of the value-type ctor native, ret.vt native) instead of the interpreter's call + frame. The share recovered is the call/return overhead per call (host §18: lazy call ~22-33 ns cheaper than a frame), not measured in game.

**Checks.**
- Native selftest `TestMonoJitLazyRetVt`: off = no lazy body for a ret.vt leaf; on = a caller's compiled call into the leaf copies the 12-byte value to the caller's vt cursor, pushes the cursor, pops the arena, writes no frame (`jitLazyMats` unchanged); a value left below the returned one takes the exit on a written frame. Template-count asserts +1 (the new `ret.vt` row in the fake table). `selftest ok` (the first run of each build hit a known load-flaky timing assert in another test while a game job ran; rerun clean).
- Host corpus (monohost, verify, game switch set + NewVt=1, ClauseLazy=2): LazyRetVt off / on with CallExit=1 / on with CallExit=0: each 273 cases, **1 differ** (the known stack-trace-text case 110, same in the off arm), 0 unstable, per-call verify MISMATCH 0 (ok 61,545 / 61,546 / 61,807); MintBench checksum equal to the interpreter. On arms compile lazy ret.vt sites (log cap 32 reached) incl. `Enumerator.get_Current` (8 bytes), `List.GetEnumerator`, `Corners.get_Item`, `ScriptObject.get_ObjectId`.
- Not proved: game data (no run tonight), the ms/s gain (I-637-1), the exception / yield argument beyond the corpus (I-637-2).

**Queue (11-18, replaced 2026-11-29)** `mono-lazyretvt-correct-1118.json` (removed, never run, correctness, `--no-smoke`, ~4 x 13 min): BP / IP / SV Mode=2 verify, then BP Mode=1, NewVt=1 + LazyRetVt=1 on the repo JIT set, built from source (`asi: "tested"`, `build/ts3fixes.package`, read-back `0.36.285-lrv1`). Pass: 0 script errors, no crash, `jitMismatch` / `jitFaults` / `clFaults` 0, the `jit: LazyRetVt=1` and `jit: lazy ret.vt` lines. Parked build `ts3native.asi.lazyretvt-1118` (sha256 5333d0f951e5). Next after a pass: a Count=1 run for get_Current calls/s, then an ABBA timing pair (needs quiet machine; LazyRetVt is read at install, so cross-load pairs).

**Rebase 2026-11-29** (`feature/monojit-lazyretvt-1129`, ts3native 0.36.308-lrv1129 on master 3fd078bbd, ledger §637; research `docs/data/monojit-j9-research-1129.md`). Section number §34 -> §35 (master §34 = CoreModMatch). No counter change. Host corpus (273 cases, `monohost` fixed to build on master in the same branch): arms off (NewVt=1), on (+LazyRetVt=1), on + CallExit=1, and LazyRetVt=1 with NewVt=0 (the master set) each 1 differ (case 110, the known stack-trace text case), 0 unstable, per-call verify MISMATCH 0 (62,330 / 62,240 / 61,546 / 62,945 checks), MintBench checksum equal to the interpreter; lazy ret.vt sites 0 / 32 / 32 / 12. With NewVt=0 (master) the get_Current row (§8, 5.5 ms/s) does not compile: only small sites such as `ScriptObject.get_ObjectId` and `Slots.GetParentId` (8 bytes) do, and in game it is inert: In game it is inert on the master set: the 2026-11-29 BP smoke (LazyRetVt=1, NewVt=0, Mode=2, 10 min, 5,485 methods compiled) logged the switch line and 0 `jit: lazy ret.vt` sites; the two ret.vt exits it counted (`jitexit 47 8 ret.vt`, `jitexit 158 8 ret.vt`) are in bodies that are not lazy [measured, docs/data/results/2026-11-29-queue-jit-lrv-correct-1129-smoke.md]. A second BP smoke with NewVt=1 (Mode=2, 10 min, 5,500 methods) also logged 0 lazy ret.vt sites [measured]: the game list has no `Enumerator.get_Current` row and the ret.vt methods that do compile (`List`1.get_Item` over a value type) are not lazy bodies because their `ldelem.any.vt` stays an exit (VtOps=0). Both smokes were otherwise clean: no crash, 0 script errors, MISMATCH 0, no fault. **Verdict: LazyRetVt is safe but inert in game today; it does nothing until get_Current gets a list row and NewVt=1 (probably VtOps=1 too) are proven.** Parked at default 0; the correctness / stress queues stay prepared for that step and are not run now. Static [verified, docs/data/monojit-j9-research-1129.md §1]: EA returns 8-byte values by copy in the frame return (0xE5448F-0xE544A1) and larger ones through memcpy 0xE5923E; the shared exit 0xE543C7 does depth-1, the arena pop at child+0x10 and the exception propagate (0xE592E3); a lazy body that returns ret.vt natively has to do the same three, which the selftest `mono jit LazyRetVt` covers.

**Queues 2026-11-29 (PREPARED, NOT RUN, dry-run ok):** `jit-lrv-correct-1129.json` (BP / SV ON vs OFF pairs Mode=2 + Count=1, IP ON, BP Mode=1, BP NewVt=1 + LazyRetVt=1, save-quit-reload) and `jit-lrv-stress-1129.json` (BP crowd stress 25 min, IP crowd 20 min, 4 save/reload cycles with `save-reload.ts --native-flat jitCodeKB:1024,jitMethods:256,jitLazyBodies:64`). ON stays a decision for Rodney after his review.

### 35.x Game fix 2026-11-29 (0.36.308-lrv1129c, docs/51 §643)
- The two 11-29 BP smokes compiled 0 lazy ret.vt sites: the list rows that return a value type were either not hash-known in game (ScriptCore bodies a core mod re-emits, CoreModMatch=0) or not lazy (`ldelem.any.vt` exits while VtOps=0). [verified, static]
- `tools/jit-hot.ts` now writes the 17 `Enumerator.get_Current` bodies (verdict "opt-in ret.vt") to their own table `kJitLrvRows` plus their token-normalized twins `kJitLrvNormRows`; `JitHashKnown` / `JitNormKnown` admit them only while `LazyRetVt=1 && NewVt=1 && VtOps=1` (`JitLrvRowsOn`), and the install line says how many get_Current rows are in force. Nothing changes with any of the three at 0.
- Game queue `jit-lrv-correct-1129`: BP only (worlds line in its note), ON = LazyRetVt + NewVt + VtOps + CoreModMatch = 1 in Mode=2 + Count=1 (needs >= 1 `jit: lazy ret.vt` line and MISMATCH 0), Mode=1, reload. The OFF arms, the master-set arm, SV / IP and the stress queue are cut (Rodney 11-29). This also runs NewVt + VtOps in game for the first time, held to the same bar.
- 2026-11-29 game results on 0.36.308-lrv1129d (master 151108230 with the K_STINARGFP fix), LazyRetVt + NewVt + VtOps + CoreModMatch = 1: bp-lrv-on-m2 (BP 5 min, Mode=2) 32 lazy ret.vt sites, MISMATCH 0, faults 0, 0 script errors (its etspread self-check FAIL is ErrorTrapSpread being slow by design, docs/51 §645); bp-lrv-on-m1-reload (Mode=1, 2 save/reload cycles) jitFaults 0, jitMismatch 0, ErrorTrapSpread one full pass per load, PASS on offline re-score once the jitLazyBodies slack matched jitMethods' 256 (lazy bodies are bounded: one cell a method, capped by MaxMethods). Short review (fresh agent, code only): one fix, the get_Current rows now also need Direct=1 (0.36.308-lrv1129e, same code whenever Direct=1); the ret.vt return slot is written by the call site (EmitLazyCall `[return slot] = vt cursor`, [verified]). **Shipped ON:** LazyRetVt=1 in ts3native.ini (code default 0). With the shipped NewVt=0 / VtOps=0 it compiles no extra rows; the tested gain needs NewVt=1 + VtOps=1 (+ CoreModMatch=1 for core-mod twins), a separate decision.

## 40. Final JIT set ON and `[YieldRefuseDiag]`: why EA refused a yield (2026-11-29, 0.36.308-jit1129b)

**Shipped set** (ts3native.ini, code defaults stay 0): YieldBodies, YieldBodiesClauses (§36, §37), I8Tmpl, YbInline (§39), LazyRetVt with NewVt, VtOps and CoreModMatch (§35), on master with the K_STINARGFP fix (151108230). Host corpus 277 cases MISMATCH 0 with this set.

**jit-final-1129** (0.36.308-jit1129, the shipped ini, BP Mode=1, 2 save/reload cycles): JIT clean (jitFaults 0, jitMismatch 0, save/reload PASS, counters flat) but one ScriptError `System.NotSupportedException: Attempting to yield in a non-yielding context!` at `Services.Simulate` `sim_sleep` 0x37 from `ScriptProxy.Simulate` `leave.s` 0x27, at the first quit to the main menu (the second file was ErrorTrap's summary of the same one, "Counter: 1"); not at the second quit. Neither method is compiled (no JIT row list holds them). The same signature was logged on 2026-11-26 (`loadprof-switch-1126` `sv-switch-warm-2`, master's older JIT set, none of today's switches) at a world switch: pre-existing, not from this set [verified: the 11-26 ScriptError]. Its cause is not known [unknown].

**EA's test [verified disassembly TS3W 1.67]:** the throw block `0xE593B7` (`mov ebx,[ebp-8]; push 0x108E7CC; ... call 0xE773E0`) is reached from opcode 0x1A6 `sim_sleep` (0xE593A7) and from the 0x1A7 / CheckYieldingContext paths (0xE5450C, 0xE5454C) after `0xE53550(state, records)` said no: `state+0x148` clear, or for a record `i` in `0..state+0x140` (stride 0x130, records at `ebp-0x4C74`) `+0x128 != 0` (a finally running) or the record's method named `.ctor` / `.cctor` (`[[[rec+0]+4]+8]+0x18`).

**`[YieldRefuseDiag]`** (yieldrefuse.cpp, counters v229 yr*, Enabled=1 in code and ini, MaxLines 16: light key logging): a detour at 0xE593B7 re-runs that test on the same state and records and logs once per refusal `yieldrefuse: EA yield refused #n (thread t): cause <which> at record i; depth (state+0x140) d, state+0x148 f; in <method> ip 0x..; records: [0] fin=.. <method> ...` (first 16 records, the rest counted). Logging only: the stolen bytes run unchanged and the exception stays EA's. Bytes checked at install (else SKIP); TS3W 1.67 only (EA 1.69: SKIP). Selftest: the decoder (flag clear, finally at 1, .cctor at 2, none, 21 records capped at 16, unreadable state) and the hook on a fake interpreter frame (counters, line cap). Counters: yrOn, yrRefusals, yrFlagClear, yrLinesDropped.

**Release smoke jit-release-smoke-1129** (0.36.308-jit1129b + shipped ini, BP Mode=1, 1 save/reload cycle): the known ScriptError is reported, not a FAIL; if it fires, its `yieldrefuse:` line must be in ts3native.log. Result: see docs/data/results/2026-11-29-queue-jit-release-smoke-1129.md.

### 40.1 EA app 1.69.47 address (2026-12-03, `bugfix/swarmguard-ea169-1203`) [verified: static, no game run]

The throw block `0xE593B7` is `0xE59407` on EA 1.69.47 (+0x50, like the mapped neighbours `0xE59236` -> `0xE59286` and
`0xE593DF` -> `0xE5942F`). Evidence: `tools/sigmap.ts` masked signatures of `0xE593B7`, the `sim_sleep` call `0xE593A7`,
the CheckYieldingContext paths `0xE5450C` / `0xE5454C` and the may-yield test `0xE53550` each match once in the EA memory
image (`0xE59407`, `0xE593F7`, `0xE5455C`, `0xE5459C`, `0xE535A0`; the last equals its existing row); `0xE593F7` calls
`0xE535A0`. dumpbin listings of the whole interpreter function (Steam `0xE53EB0`, EA `0xE53F00`, frame `0x4C74` in both)
are identical up to its `ret` with 6-8 digit operands masked, so everything `YrThrowHook` reads holds: `[ebp+8]` state,
`[ebp-8]` frame, records at `ebp-0x4C74` (`lea ecx, [ebp-4C74h]` at `0xE593EF`), `edi` = ip (`mov [ebx+1Ch], edi`
after the throw block), and the test's offsets `+0x140`, `+0x148`, stride `0x130`, `+0x128` (`0xE53550` -> `0xE535A0`
identical masked). The 8 stolen bytes differ in the push operand only: EA `8B 5D F8 68 CC 91 0D 01` (`push 0x10D91CC`);
both pointers hold the string `Attempting to yield in a non-yielding context!`. That is a new `ts3bytes-ea169.h` row
(`0xE59407`, 8 bytes, "ported"), which `ExpectedAt` uses instead of the Steam literal on EA; the Steam `kYrThrow` and the
Steam path are unchanged. The trampoline copies the live bytes, so the push operand is EA's own. The same identity (all 7025 instructions at +0x50, ebp/esp operands identical unmasked) maps the 22 `[Interp] Depth128` fields, docs/873 §8.

Code: `ts3addr-ea169.h` row filled; the SKIP in `ApplyYieldRefuseDiag` is retail-only (`TS3A_RETAIL`, row still 0) and
`tools/ea-ini.ts` `eaSkipKeys` ignores SKIP lines inside retail-only blocks (`#ifdef TS3A_RETAIL`, non-negated `defined(TS3A_RETAIL)`), so it no longer reads it
as an EA SKIP: the EA ini keeps `[YieldRefuseDiag]`. Read-back on EA: `OK   detour yield refusal throw (yieldrefusediag)
at 0x00E59407` and `OK   yield refusal diag (docs/537 §40): EA yield refusals logged with cause, depth and records
(MaxLines 16), logging only`. Ledger docs/51 §648.

### 40.2 Depth128 record base and the run that cleared +0x148 (2026-12-04, `fix/vlgetinboat-yield-1204`) [selftest only, NOT RUN in game]

Bug: the hook read the records at `ebp-0x4C74` (EA's base). With `[Interp] Depth128` on (docs/873) they start at `ebp-0x99A4`, so the 12-04 Isla Paradiso
lines said `records: (unreadable)`. The hook now passes ebp and `YrOnRefuse` reads `ebp + g_idRecBase` (interpdepth.h), the base mintcall.cpp and
monojit.cpp use. Selftest: the hook on one fake frame per layout, a .cctor at the layout's base and a plain method at the other base.

The line now ends `; run <slice start> at +0x.., ...; state+0xC <class>|empty`. Only three EA writes clear +0x148 on a task state, and each runs
the state at once [verified disassembly TS3W 1.67]: RunTask 0xD7F000's reset path 0xD7F059 (entry reset byte; ResetException in state+0xC for
the run), teardown 0xD7F210 at 0xD7F23A (same, immediate), and the new or restored object state at 0xD800BC (first run, call 0xD800FC). A
cleared state cannot pause, so the clear belongs to the refusing slice. The hook scans the C stack from its own frame to the stack base for
the return addresses of the 7 calls that start a slice (RunTask calls 0xD7FA74, 0xD7FB53, 0xD7FE01, 0xD800FC; teardown calls 0xD80444,
0xD804DE, 0xD80697), lists up to 4 innermost first with their offsets, and names state+0xC's class. Read: a RunTask with a ResetException =
0xD7F059; a teardown = 0xD7F23A; the 0xD800FC call = 0xD800BC. Limit: a stack word, not a walked frame, so a stale return address in an unset
local can list before the live one (its offset sits inside the interpreter's frame). The teardown rows are Steam-only (0 in both tables).
