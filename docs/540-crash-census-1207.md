# 540. Crash census 2026-11-23 to 12-07, `[EaCrashFixes] IcNullGuard` and `DrainDestroyGuard`

2026-12-07. Sources: the test rig's run logs of the last 14 days (ts3native crash-forensics lines, autotest `RESULT:` lines),
Ghidra on a copy of the Steam 1.67 exe, objdump of the same copy. Marks: **[verified]** = read in a log, the disassembly or
a decompile; **[inferred]** = reasoning. CI-built; safety soak s2490 passed, effect not yet proven (§4).

## 1. Counting

Method (scripts, not hand reads): every log modified in the window with a non-C++ exception line (`exception C...`, not
`E06D7363`). Dropped as not a cause: the directory-watch burst (`msvcr80+0xC776` and the `eip 0` lines on the same thread,
docs/890: first chance, every game), the teardown line `0xF???_?04F` (docs/67 §48) and our handler's own fault
`Sims3SettingsSetter.asi+0x4E313` (docs/980). The cause is the first fault of the last cascade before the teardown or the
end of the log (faults less than 400 lines apart, within 600 lines of the end). One count per process (same fault line =
same crash, logs are copied between folders). Cross-check: the 28 autotest cycles that ended `RESULT: CRASH`.

| rank | crashes | signature | where | builds, dates | owner |
|---|---|---|---|---|---|
| 1 | 6 | `eip 0` on the sim thread, `[esp]` = `0xE526C4` (mint internal-call path) | §2 | 0.36.305 (v0.3.2 RC) only, 11-27 to 12-01, Sunset Valley, 0-1 min into live mode | ours (a script IC with no registration) |
| 2 | 4 | `ts3cla.asi+0x1915` write to 0, worker thread | not ours: a third-party asi in Bin on those 12-04 runs | 0.36.308-m395, 12-04 | third party (lead) |
| 3 | 3 | `FrameDb_DrainEvents` destroy call into the heap (`[esp]` = `0x59386B`), main thread | §3 | 11-25 TB, 11-30 BP, 12-05 BP (0.36.311, newest) | EA code, seen only with `[UnseenAnim] Mode=1` (ours) |
| 3 | 3 | Bridgeport realm, `0x6824D0` / `0x6824EC` / `msvcr80+0xC868` from `0x68250D`, stack `0x94E601` | docs/67 §40 | 11-26 x2, 12-04 | EA; fix exists (`[EaCrashFixes] LotLevelPastEnd`, off in those runs) |
| 3 | 3 | EA heap free `0x4E5200` / `0x4E521D` / `0x7F56A2` (1-2 min into Bridgeport) | the early live-mode crash | 11-26, 12-03, 12-04 | open lead (heap corruption before the free; no cause in the logs) |
| 6 | 3 | Bridgeport death with only the teardown line `0xF6B?804F` (1, 6, 14 min) | docs/67 §48 | 11-26, 11-27 | no fault logged: earlyoom (journal gone) or the §40 crash with no slot left |
| - | 4 | `0.36.307-exithooks1` cycles flagged CRASH with no fault line (26-80 min, an exit) | | 11-28, 11-29 | experiment build; not a crash signature |
| - | 3-4 | `ApexRadiance.asi+0x12D478` / `+0x129F58` / ... | | 12-01, 12-02 | Apex (third party) |
| - | 0 | `msvcr80+0xC776` thread 600 as the cause | docs/890 `[DirWatchGuard]` | first chance in every game, never the last fault | |

The "Bridgeport main-thread crash at `0xF6B?804F`, 12-15 min in" is the teardown line, not a cause (docs/67 §48): under it are
the §40 realm crashes (two of the 14-15 min deaths) and the silent deaths of row 6.

## 2. `eip 0` from the mint internal-call path: `[EaCrashFixes] IcNullGuard`

**Fault [verified, 6 logs].** `C0000005 at 0x00000000`, `ebp = esp + 4`, `edx = 0`, `[esp]` in the per-signature stub, stack
refs `0xE526C4 0xE5265D 0xE52028 0xE45A28 0xE591D4`: the stub's `mov edx,[ebp+8]; call edx` with a 0 function pointer
(same shape as I-950-1, read from a minidump).

**Path [verified, Ghidra + objdump].** `0xE52630` (mint's internal-call call): `local_8 = [[frame+4]+0x10]` (the stub), then at
`0xE526BD` `mov edx,[ebp+10h]; push ecx; push edx; call eax`: the resolved function pointer goes to the stub unchecked. An
`[InternalCall]` method whose name was never registered resolves to 0, so the interpreter jumps to address 0; the managed
`try { ... } catch` fallbacks in ts3fixes (`AutShadow.Ready` `Version()`, `EnvListExact.ExPrint`, `UnseenTable` "missing"
paths) never see a `MissingMethodException`.

**Who [inferred].** All six on 0.36.305 and in the A/B phases with `[RouteAsync] H2Ic=1`: m1124d autotest cycles with H2Ic on
10, crashed 9 (6 of them this signature); H2Ic off 27, crashed 0. On 0.36.308 / 0.36.311 with H2Ic on: 0 of 46. Which IC
was unregistered is not in the logs (only native addresses). The guard logs it.

**Guard (default 0).** `[EaCrashFixes] IcNullGuard=1`: the 7 site bytes become `call InStub; xchg ax,ax`. `InStub` builds the
stub's 4-argument frame as the game did; a non-zero pointer jumps to the stub (same behaviour), a zero one skips it, zeroes the
8-byte return slot (0 / null / false to the script) and logs `ea fix: IcNullGuard #n: internal call <full name> ... script stack:`
once per method. Site bytes are checked first (SKIP when different). Self-test: return slot zeroed, one log per method.

## 3. Render-message destroy into the heap: `[EaCrashFixes] DrainDestroyGuard`

**Fault [verified, 3 logs, `AaDrainFaultDump` lines].** Main thread, `eip` = a heap address, `[esp]` = `0x59386B`. The
message's `+4` manager is a heap object and its first word ("vtable") is heap too (`0x06E81C04`, `0x066C1C04`, `0x07901C04`
pattern), so `call [[ecx]]` lands in the heap. Posters set `+4` to a static manager or 0 (docs/144 §3.5.1, I-421-1).
All three runs had `[UnseenAnim] Mode=1 Every=4 CapPasses=4`; the root cause (who leaves a message with a dead manager)
is open.

**Guard (default 1 since 2026-12-31).** `[EaCrashFixes] DrainDestroyGuard=1`: both destroy sites (`0x593866`, `0x59387B`: `push eax;
mov eax,[edx]; call eax`) become `call DdStub`. The destroy runs when the manager's vtable lies in a loaded image (the exe's
.rdata fast path, else `VirtualQuery` MEM_IMAGE) and its slot 0 in image code; otherwise it is skipped (the payload leaks)
and logged (`ea fix: DrainDestroyGuard #n`, first 8). Return addresses stay `0x59386B` / `0x593880`. Self-test: image manager
destroyed with the argument, heap and slotless managers skipped, stack balanced, site patched once.

### 3.1 What the bad manager is (2026-12-31)

The crash came back in a long run of the ready fixes (Sunset Valley, 26 minutes, about 11 minutes after a save and reload;
v0.3.6 native) [verified, log]. The dump of the message shows:

- The message is whole: id `0x5358A028` (the transform publish `0x958430`), a real object id at `+8`, a matrix and a position.
- Its poster writes `+4 = 0`. The copy constructor `0x593370` calls through `+4` when it is not 0, so a bad value at posting
  would have crashed there. `+4` was therefore overwritten while the message waited in the queue [inferred].
- `+4` held `0x86395994`. The two words there are `0x07091C04` and `0x8D8C11F4`, and `0x8D8C11F4` is this message's own `+4`.
  That is a doubly linked list node whose `prev` points into the message.

So a list node was freed while it was still linked, its memory went to the message chunk, and the list then wrote a neighbour's
address into it [inferred]. The other fields of the message stay good, and `+4` is read only by the destroy, so skipping the
destroy loses nothing: a transform message has nothing to destroy.

**Changed:** `DrainDestroyGuard` is on by default. When it skips a destroy it also logs the two list words and the vtables up to
`0x400` bytes before the node and before its `next`. In all four logged crashes that first word ends in `1C04`, and this time it
lies in the same startup heap segment as the FrameDatabase, so `next` is probably the list head inside one object made at
startup [inferred]. The nearest vtables name the classes, which is what is still missing to fix the cause. Whose list it is, and whether it is EA's or ours, is not known.

## 4. Proof status and next

- Both: CI MSVC build (run 47727973825, PR #1008). Safety soak **s2490** (2026-12-07, Bridgeport, 17.7 min wall, Apex Bin
  pair, `IcNullGuard=1`, `DrainDestroyGuard=1`, `[UnseenAnim] Mode=1 Every=4 CapPasses=4`): **safe**. Both install lines
  present (`OK   ea fix: DrainDestroyGuard (docs/540 §3): 2 of 2 ...`, `OK   ea fix: IcNullGuard (docs/540 §2) ...`), no
  crash, game quit normally, 0 guard hits (no `IcNullGuard #` / `DrainDestroyGuard #` line), 0 script exceptions (the one
  new file is NRaas ErrorTrap's load correction log: 4 destroyed doors found). Two first-chance ntdll AVs on the sim thread
  (handled; the same shape is in 3 of 60 logs from 12-05/06 without the guards). The harness verdict read FAIL only because
  its `must` patterns are not matched against ts3native-full.log; the lines are there. The far-lot visit did not queue
  (`Def_TestFailed`), so there was no lot change. Neither crash fired, so the guards' effect is not proven yet.
- Game proof plan: IcNullGuard: rerun the m1124d H2Ic A/B phase (Sunset Valley, s703/s800 switch set) with the guard on;
  must line `IcNullGuard #` with the IC name, no `eip 0` crash. DrainDestroyGuard: Bridgeport `[UnseenAnim] Mode=1` soak; must
  no main-thread crash at `0x59386B`; skip lines show how often.
- Leads: the IC the guard names (then fix the managed caller: gate the first call on a native "registered" answer over the
  viewer channel, as `UnseenTable` does with code 25); sibling shape: every ts3fixes IC call protected only by `catch`
  (`EnvListExact.ExPrint`, `AutShadow.Ready`, `UnseenTable` Bits "missing"); `ts3cla.asi` (third party); EA heap free
  `0x4E5200` family; who frees the render-message manager under `[UnseenAnim]`.
