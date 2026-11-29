# MonoJit J5 / J9 research: LazyRetVt, YieldBodies, YieldBodiesClauses (2026-11-29)

Scope: our three 11-18 JIT PRs, #569 `[MonoJit] LazyRetVt` (docs/537 §35), #570 `[MonoJit] YieldBodies` (J9, §36), #571 `[MonoJit] YieldBodiesClauses` (J9 step 2, §37, stacked on #570). They sat 1,327 commits behind master. This note records what each one does, what changed on master since, the static checks, the expected gain, the failure modes and the test plan. Ledger docs/51 §640. Static reads are of Steam 1.67 `TS3W.exe` (capstone on a game-copy; REA timed out on the full binary); EA 1.69 was not checked.

Branches (rebased onto master 3fd078bbd, all switches default 0):

| PR | Branch | Build | Counters |
|----|--------|-------|----------|
| #569 | `feature/monojit-lazyretvt-1129` | `ts3native.asi.lazyretvt-1129` (0.36.308-lrv1129) | none |
| #570 | `feature/jit-yieldbodies-1129` | `ts3native.asi.jit-yieldbodies-1129` (0.36.308-yb1129) | v217 `jitYb*` 0x69C8-0x69E7 |
| #571 | `feature/jit-yieldbodies-clauses-1129` (on #570) | `ts3native.asi.jit-ybclauses-1129` (0.36.308-ybc1129) | v218 `jitYbc*` 0x69E8-0x6A07 |

v217 and v218 sit inside master's reserved hold `resV215_218[64]` (0x6908); the counter block stays 6894 int32, so no other layout moves.

## 1. LazyRetVt (#569)

**Mechanism.** A lazy body (Direct=1) that reaches `ret.vt` used to exit to EA. With the switch it copies the value natively and returns. EA's `ret.vt` handler is a memcpy of `size` bytes from `[esi-8]` into `retval->data.p` (0xE5923E, through the 0xF7E8A6 thunk to the CRT memcpy); the frame return (0xE5448F-0xE544A1) copies the 8-byte retval to the caller for `ret` and `ret.vt` alike, unless the return type byte (+0x44) is 1 (void) [verified]. EA's shared exit (0xE543C7) also does depth-1, the arena pop at child+0x10 (0xE54437, 0xD71A20) and, on an exception, the propagate path (0xE592E3); a `newobj` value type pushes the cursor at rec+0x14 (0xE561B0); the yield check (+0x149, to 0xE53620) runs there too [verified]. `ret.vt` changes nothing else, so the native return has to do the copy, the cursor push and the arena pop; the selftest `TestMonoJitLazyRetVt` covers those three and the "extra value = exit" case.

**Master since 11-18.** CoreModMatch (§34) took the section number; `NewVt` stayed 0 on master (host-only); `HotReserve=1`, `ClauseLazy=1`, `FaultRecover=1` are on. Nothing on master does the same job. Conflicts were textual (section numbers, list tables, the version line).

**Gain.** The 5.5 ms/s row (`Dictionary/List Enumerator.get_Current`, §8) compiles only with `NewVt=1` too. With master's `NewVt=0` the host corpus compiles 12 small ret.vt sites (`ScriptObject.get_ObjectId`, `Slots.GetParentId`, 8 bytes; test methods 12-24 bytes) [measured, host]. Expected game gain with NewVt=0: none. In game it is inert on the master set: the 2026-11-29 BP smoke (LazyRetVt=1, NewVt=0, Mode=2, 10 min, 5,485 methods compiled) logged the switch line and 0 `jit: lazy ret.vt` sites; the two ret.vt exits it counted (`jitexit 47 8 ret.vt`, `jitexit 158 8 ret.vt`) are in bodies that are not lazy [measured, docs/data/results/2026-11-29-queue-jit-lrv-correct-1129-smoke.md]. A second BP smoke with NewVt=1 (Mode=2, 10 min, 5,500 methods) also logged 0 lazy ret.vt sites [measured]: the game list has no `Enumerator.get_Current` row and the ret.vt methods that do compile (`List`1.get_Item` over a value type) are not lazy bodies because their `ldelem.any.vt` stays an exit (VtOps=0). Both smokes were otherwise clean: no crash, 0 script errors, MISMATCH 0, no fault. **Verdict: LazyRetVt is safe but inert in game today; it does nothing until get_Current gets a list row and NewVt=1 (probably VtOps=1 too) are proven.** Parked at default 0; the correctness / stress queues stay prepared for that step and are not run now. With NewVt=1: part of the 5.5 ms/s, the call/frame overhead of ~22-33 ns per call (I-637-1) [inferred]. Verdict: safe and cheap, small alone; the real value is as the base of a NewVt=1 step, which needs its own game proof (the ON arms of `jit-lrv-correct-1129`).

**Host proof [measured].** monohost corpus, 273 cases, game switch set: arms off (NewVt=1), on (+LazyRetVt=1), on + CallExit=1, and on with NewVt=0: 1 differ each (case 110, the known stack-trace text case), 0 unstable, per-call verify MISMATCH 0 (62,330 / 62,240 / 61,546 / 62,945 checks), MintBench checksum 1671347618 equal to the interpreter; lazy ret.vt sites 0 / 32 / 32 / 12.

## 2. YieldBodies (#570)

**Mechanism.** Region code inside yielding methods (5 keys, 10 bodies with the token twins: `Lot.Simulate`, `Sim.DoInteraction`, `Sim.WaitForExitReason`, `InteractionDefinitionUtilities.CommonTests`, `IdleManager.DistressIdle`); calls, rets and the yield opcodes 0x1A6-0x1A8 exit to EA's handlers; no Direct, no lazy entry, no inline; never verified (Mode=2 abandons the pass when it reaches such a body: `jitYbAbandon`).

**Static checks [verified].** Yield save 0xE53620 (save arithmetic 0xE53693-0xE536A0), may-yield 0xE53550 (reads +0x148, +0x140, rec+0x128 and the name), 0x1A6 is one word, the after-call ip 0xE562B6, resume 0xE53FE7-0xE53FEA (ip = code + idx*2 into inv+0x1C), the suspended-task cleanup 0xE535E0 reads no ip. Every resumed ip is an instruction start.

**Correction to §36.2.** "Only the trace builder reads opcode words" is wrong: EA's native exception handler 0xE53740 (registered at 0xE5A70A) calls 0xE529A0 before it longjmps (0xE537B2), and 0xE529A0 reads the word at each frame's +0x1C (bounded `< 0x1AA`) and walks the parents. Disassembly shows what it does with it: it indexes the opcode-name table 0x11949E0 and formats a stack-trace line [verified]. Our patched word is `JIT_OP` = 0x1A9 (inside the bound), so a frame stopped on a compiled position prints a different opcode name in the trace text, nothing more. This is the same for every compiled method on master today (Enabled=1), not new with YieldBodies, and it matches the known host case-110 text differ.

**Gate.** R-0: 39.8% of the top-10 Y IL sits in runs >= 8 instructions, gate 40% (unweighted); weighted by ms/s 33.1%; without the four clause bodies 23.6% (1,026 of 3,930 instructions). The five admitted rows are the short-run ones (`Lot.Simulate` 11.1%, `Sim.DoInteraction` 16.6% in long runs). Verdict: **not worth it alone** [inferred]: with a call every ~4-6 instructions a compiled stretch saves little against the exit it ends in, and the five rows' realistic gain is under the 3 ms/s bar. Keep #570 as the base of #571 (the clause bodies hold the long runs); the count job's `ybrow` exits-per-position (gate 0.25) is the number that decides.

**Host.** monohost has no YieldBodies port (only the clause port of #571, below); the game count run is the first measurement.

## 3. YieldBodiesClauses (#571)

**Mechanism.** Yield bodies with catch / finally clauses (sub-switch, needs YieldBodies=1): `SimUpdate.Simulate` (9.2 ms/s), `Motive.UpdateMotiveBuffs` (2.0), `Lot.UpdateReactions` (1.6). Handler bodies stay EA's (their positions are not patched, `jitYbcHnd`); native runs end at clause boundaries (split sites store the ip and dispatch through JitEnter); filter clauses and boundaries inside superops are refused (`jitYbcRefused`).

**Parent-frame question: the 11-18 claim is refuted, the design holds [verified].** EA's clause search walks the parent chain (0xE54182 `ebx=[ebx]`) and reads each frame's +0x1C (0xE540E9; +0x1C is a pointer, the index is computed at 0xE540F4-0xE540F9); after a child returns with an exception, 0xE592E3 searches again or walks the finally clauses of the parent at its +0x1C (0xE541E4). So every exit that can throw must have stored inv+0x1C first. EA stores it in the call handlers (0xE54949, 0xE549F1, 0xE547FD, 0xE54890, 0xE54793, 0xE56158) and in the throwing non-call opcodes (0x66-0x6C, 0x9D, 0x9E, 0x12D, 0x1A9/0x1AA); leave stores its ip (0xE59337); 0xE57E9E pops rec+0x128. Yield bodies disable the icall shortcuts and direct calls, so every call is an exit to EA's own handler, which stores +0x1C: safe by construction. Any later change that lets a yield body call an icall or helper inline must store the call-site ip in +0x1C first; that rule is in the code comment and here.

**GC [verified docs/29, docs/120; inferred for arena chunks].** Boehm scans only the collector's own C stack (0xD71820) and registers (0xE4BA10); mint frames and records live on that stack; cells are `GC_malloc_uncollectable`; collections run on the sim thread. A reference held in a register across an exit is safe when callee-saved or spilled. Arena chunks come from `GC_malloc_explicitly_typed` (0xD718BB) [inferred].

**Gain.** The three bodies carry 12.8 ms/s and 37-47% of their IL in long runs. If native runs halve the cost of those stretches, the gain is ~2-3 ms/s on BP-like worlds [inferred, rough, no count yet]; the count run's ybrow lines and an in-load ABBA (`jitYbOn` is a run-time arm, `--ab yieldbodies`) decide.

**Host proof [measured, 11-18].** `MONOHOST_JITYBC=1`, `HostTest.JitYbClauseBody` (10 clauses: nested catch / finally, sleeps inside a try and a handler, throws out of compiled stretches), verify MISMATCH 0. Rerun on the rebased branch needs the monohost build fix of the LazyRetVt branch (cherry-picked).

## 4. Failure modes and how the tests reach them

| Mode | Where it would show | Test |
|------|---------------------|------|
| Double execution of a yielding body after resume | wrong Sim state, script errors | static (resume ip = instruction start); ON/OFF pairs with 0 script errors; crowd stress |
| Exception unwinding through a compiled frame | ScriptError xml, crash in 0xE540E9 / 0xE592E3 | static (+0x1C stored before every throwing exit); host clause test; game jobs scriptErrorsMax 0 |
| GC moving or freeing a value held natively | crash, corrupted objects | static (conservative stack scan); 25 min crowd stress + reloads |
| Stack depth (deep yields) | stack overflow crash | crowd stress (30 Sims), IP |
| HotReserve / code region room | `code region full`, later methods interpreted | refusals line read back; jitCodeKB flat across reloads |
| Thread affinity | `jitOtherTid` | compiles under g_jitCs on the sim thread; counter in the /native read |
| Leak per world load (recompile, table growth) | jitCodeKB / jitMethods / body counts climbing per reload | `save-reload.ts --native-flat` over 4 menu reloads |
| Stack-trace text (JIT_OP 0x1A9 named in a trace) | text only | known; same as master today |

Household: a JIT runs the same instructions in the same order for every Sim, and every call, sleep, return and exception runs in EA's own code, so no exemption is needed; no path found that changes results. Verify (Mode=2) covers LazyRetVt; yield bodies are never verified, so for #570 / #571 the proof is static + host + 0 script errors + no crash.

## 5. Queues (PREPARED, NOT RUN, dry-run ok)

Per feature `<f>` = lrv / yb / ybc, on the branch's parked build, master ts3fixes / ts3agent harness-1128:

- `jit-<f>-correct-1129.json`: BP and SV ON vs OFF (same seed, Mode=2 + Count=1, 10 min), IP ON, BP ON Mode=1, a save-quit-reload; lrv ON = LazyRetVt=1 + NewVt=1 (OFF = master, both 0) plus a BP master-set arm (LazyRetVt=1, NewVt=0). Read-back: version, `Mode=2 ... Count=1`, the feature's install line and compile lines (≥ 3 yield bodies, ≥ 2 clause bodies), ybrow entries; forbid MISMATCH, `jit: fault`, verify off, `FAIL mono jit`; OFF arms forbid the feature's lines.
- `jit-<f>-stress-1129.json`: BP crowd stress 25 min (repro `aut-live-crowd-view`, Count=1), IP crowd 20 min, `save-reload.ts` 4 menu reloads with `--native-flat jitCodeKB:1024,jitMethods:256,<feature body count>:0` (lrv: `jitLazyBodies:64`).

Order: lrv, yb, ybc correct; then the stress queues. Run with `TS3_NO_PUBLISH=1`, holdOnFail, one game at a time. Timing (ABBA, needs quiet machine) only after both pass: yb / ybc in-load via `--ab yieldbodies`; LazyRetVt is read at install, so cross-load pairs.
