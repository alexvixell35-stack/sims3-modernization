# 890. EA directory-watch thread overrun (msvcr80+0xC776 AV, once per game); `[DirWatchGuard]`

2026-12-03. Ghidra on a copy of the Steam 1.67 exe, ts3native crash-forensics lines from the test rig's run logs, and an
off/on run (§5). Marks: **[verified]** = read in disassembly, a decompile or a log; **[inferred]** = reasoning.

## 1. The AV

Every game on the Wine test rig logs one first-chance `exception C0000005 at msvcr80.dll+0xC776` on one thread, early in
live mode, with return address `0x4DAF37` on the stack, then about 15 AVs at `eip 0` on the same thread **[verified: 472
run logs, both arms of every A/B]**. Registers at the first AV (every log the same shape): `edi` (destination) =
`esi` (source) - `0x2204`, read fault exactly at `esi` rounded up to a 64 KB boundary.

## 2. The thread: `0x4DAE40`

- Started by `0x4DB290` (thread start `0x4DB220`, calls `0x4DAE40` and returns to `0x4DB271`) for EAIO directory
  watchers. Three creators **[verified: xrefs]**: the resource system's `ResourceSystem/ShadowWatcher` (`0x737950`,
  callback `0x7376F0`), ArgScript's file parser (`0x409820`, `Services/ArgScript/...`), and a config watcher `0x4A43C0`
  (callback `0x4A4210`).
- Loop **[verified: decompile + disassembly]**: `ReadDirectoryChangesW` (resolved by `GetProcAddress` into `0x11C7BD4` at
  `0xF7FE30`) with an 8 KB stack buffer `[esp+0x3D4]`, `bWatchSubtree = [obj+0x210] & 1`, an `OVERLAPPED` at `obj+0x22C`
  (event `obj+0x23C`) and `lpBytesReturned` pointing at a local (unused for an overlapped call); then
  `WaitForMultipleObjectsEx(2, obj+0x21C, ...)`; then, while `[obj+0x240]` (running) is set, the record walk:
  `memcpy([esp+0x1D4], rec+0xC, rec->FileNameLength)` (call at `0x4DAF32`), a 0 at `(len & ~1)`, path building
  (`GetLongPathNameW`), the watcher's callback `[obj+0x214]` with an action code, then `rec += NextEntryOffset` until 0.
- The byte count (`OVERLAPPED.InternalHigh`) is never read; `FileNameLength` is never checked against the 0x200-byte
  name buffer, which sits directly below the 8 KB record buffer.
- What a change does (ShadowWatcher, the resource system's watcher of a shadowed package directory): the callback adds
  the watcher to a "dirty" list under a lock and restamps a timer **[verified: decompile of `0x7376F0`]**; the resource
  system later rescans that directory **[inferred]**. Nothing in normal play depends on it (it is a development
  hot-reload path); when the thread dies the game only stops noticing file changes in that directory **[inferred]**.
- The stack words at the AV hold the watched path in UTF-16, `\The Sims 3\Ga...`: a directory under the game's `Game\`
  folder **[verified: stack refs `0054005C 00650068 ...`]**. The fix's first-batch line names it in full (§5).

## 3. Why the walk overruns

All logged cases fault with `esi - edi = 0x2204` = `0x200` (name buffer) + `0xC` (header) + `0x1FF8`: the record being
copied starts at buffer offset `0x1FF8` **[verified]**. Its `FileNameLength` (offset 8) is the dword just past the buffer,
a stack word, e.g. `0x011C0DD2` (the `edx` of the first AV) **[verified]**. So the previous record's `NextEntryOffset`
pointed at a header that does not fit the buffer. ReadDirectoryChangesW on Windows reports an overflowing batch as 0
bytes and leaves the buffer content undefined; the game ignores the count and walks whatever is there **[verified:
disassembly]**. On Wine the buffer of such a batch holds a chain whose last link points at the buffer's last 8 bytes
**[verified in §6: status 0x10C, 0 bytes]**.

## 4. What the overrun writes

`rep movsd` copies upward with the source 0x2204 bytes ahead of the destination, so every byte written was first read;
the copy stops at the first unreadable page of the **source**. In all 472 logs the read fault is exactly
**1 MB above the watch thread's stack top** (stack top from the `ebx` of the following eip-0 AV, rounded up to 64 KB;
offset `0x100000` in 472 of 472) **[verified]**. So the write covered the rest of the thread's own stack above the name
buffer (its frames, SEH records and thread start frame, hence the eip-0 AVs and the dead thread) and nearly all of one
1 MB read-write region mapped right above that stack, with no guard page between. A fixed 1 MB, no-guard region allocated
next to every thread stack matches Wine's per-thread kernel stack (allocated right after the user stack, size 1 MB, no
guard page) **[inferred]**, i.e. memory of the same dying thread, not the game heap or another thread's stack: the
fault address never varied relative to the stack, which a heap neighbour would. So on this rig the overrun is very
likely not a cause of random heap corruption (docs/539 Float-5) **[inferred]**. On Windows the region above a thread's
stack reservation is whatever the allocator put there; the overrun could then write into a readable-writable neighbour
(heap segment, another mapping) until an unreadable page **[inferred, not observed]**.

## 5. `[DirWatchGuard]` (dirwatch.cpp, dirwatch-core.h; default on)

- Site: the 6-byte `mov al,[ebx+0x240]` at `0x4DAF06` (between the wait and the walk) becomes `call DwgStub; nop`. The
  install checks 24 bytes there, the read's `push 0x2000` / buffer at `0x4DAED1` and the memcpy setup at `0x4DAF22`
  (the 0x200 name buffer at `[esp+0x1D4]`), else SKIP.
- `DwgBatch` walks the chain first: the bound is `OVERLAPPED.InternalHigh` when the request succeeded with 12..0x2000
  bytes, else the buffer's end. A record whose header leaves the bound (or a `NextEntryOffset` that points out of it),
  whose name leaves it, or whose `FileNameLength` is above 0x1FF (the game's buffer with its terminator) ends the batch:
  the last good record's `NextEntryOffset` is set to 0, so the game's own loop stops after it. No good record: `al` = 0,
  the game takes its `je 0x4DB1EA`, which reads the running flag again and issues the next read. Records the game walks
  in bounds today are untouched.
- Lines: `dir watch guard: watcher ... watches "<path>"` (first batch per watcher, 16 lines), `... batch cut / skipped
  after N good records: <reason> at offset ..., status, bytes` (32 lines), and the counter line `dir watch guard: batches
  ...` with the other ts3native counters.
- Privacy (2026-12-11, v0.3.4 RC fix, rc-v034-1211b): players share ts3native.log, so `<path>` goes through crashreport.cpp's
  `CrScrub` before it is logged: `<TS3User>\Mods` (needles from [UserDiag]/[CrashReport]) or `C:\Users\<user>\...` (the
  `\Users\` rule, always). `tools/check-log-paths.ts` (in selftest-all) flags any native `Log()` with a raw wide string or
  path-named argument; the 16 non-path hits carry `// log-path: ok <why>`, and lotstream / p4 / verify open errors and the
  [EaDiag] install dir now log the file name / a scrubbed dir. Selftest: `TestDirWatchGuard` checks both scrub forms.
- Steam 1.67 only: EA 1.69 and retail 1.67 rows are 0 (no exe on hand), the feature SKIPs there.
- Selftest `TestDirWatchGuard` (dirwatch-test.h) on fake buffers, including the logged `0x1FF8` case.

## 6. Test

One Sunset Valley load per arm, 12 min idle in live mode each (rig s1090), same Bin pair (upstream main CI asi + shipped
ini), same ts3fixes package. The on arm could not use an MSVC build of this branch (no CI build), so it ran the
**exact** `dirwatch.cpp` / `dirwatch-core.h` of this branch in a separate test-only asi built with clang-cl next to the
unchanged ts3native (the code has no `__try`, so the clang SEH limit does not apply; the ts3native wiring is only the
include, the install call and the counter line, checked with clang-cl `/Zs /W4` for Steam, EA and retail and a full
clang-cl link). **[verified: logs]**

| arm | first-chance AVs (`msvcr80+0xC776` / eip 0 / other) | watch thread | reached |
|---|---|---|---|
| off (guard absent) | 1 / 14 / 1 (`0xF6BB804F`, main thread, not seen in the on arm) | dies at the AV | sim hour 13 |
| on (`[DirWatchGuard]` logic) | 0 / 0 / 0 | alive to the end: 2,676 batches, over 18,000 records walked | sim hour 12 |

- Watched directory **[verified]**: `C:\The Sims 3\Game\Bin\` with subtree (ShadowWatcher, filter flags 0x5). Bin holds
  `ts3native.log` and the other log files the mods write all session, so the watcher sees a constant stream of changes:
  about 3 batches a second.
- Cut batches **[verified]**: 16 in 13 min, every one with status `0x0000010C` (`STATUS_NOTIFY_ENUM_DIR`, the overflow
  completion) and 0 bytes, after 164 good records, the next header at `0x1FF8` (or a link out of the buffer). So on Wine
  the overflow completion leaves a chain in the buffer whose last link points at the buffer's last 8 bytes; the game,
  which never reads the status or count, walked it into the overrun. The 92 not-ok batches the counter line shows are
  the other overflow completions, whose chain ended in bounds (walked as before).
- No game hitch line in either arm; memory snaps within noise (wCom at the end: on 1971, off 2002).
- Effect of the thread surviving: the ShadowWatcher keeps marking Bin dirty for each log write, as EA's code intends;
  no hitch or cost showed in this run. Before the fix the thread died once per session and Bin changes went unnoticed.

## 7. EA app 1.69.47 (2026-12-24, static; not run in an EA game)

| Steam 1.67 | EA 1.69.47 | what |
|---|---|---|
| `0x4DAE40` | `0x4DADF0` | watch thread function (log text only) |
| `0x4DAED1` | `0x4DAE81` | read size and buffer check, 12 bytes |
| `0x4DAF06` | `0x4DAEB6` | hook site, 24 bytes checked, 6 written |
| `0x4DAF22` | `0x4DAED2` | name copy check, 17 bytes |

- **[verified: dumpbin listings of both exes]** Thread function plus thread start (`0x4DAE40`..`0x4DB28F`, EA
  `0x4DADF0`..`0x4DB23F`): 335 instructions each, all at -0x50. 17 differ, only in the address of an import, a global,
  a string or a function outside the range. So stack frame, object offsets, `ebx` = watcher, registers live at the site and
  the calling convention are the same.
- **[verified]** Each of the three checked byte blocks occurs once in each exe. The 6 bytes are one whole instruction and
  no branch in the function lands inside it. EA's copy call goes to `0xFC415E`, the mapped memcpy thunk of `0xF7E8A6`;
  the read goes through `0x1221C54`, which EA fills with `ReadDirectoryChangesW`.
- The guard no longer returns on `ts3a_noaddr`. Other bytes, and the retail 1.67 rows (still 0), fail `Matches` and log SKIP.
- Steam asi built with `/Brepro` before and after: byte-identical **[verified]**.
- Open: an EA start with the line `OK   dir watch guard: 0x004DAEB6` and a first-batch line.
