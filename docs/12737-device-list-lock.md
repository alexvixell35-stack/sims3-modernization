# 12737. The list of device listeners gets a lock (2027-01-01)

Status: run in game on 1 January 2027 (two threads seen on the list, no damage, no harm); the crash itself was only made outside the game. Source `native/ts3native/eafix.cpp` (`DeviceListLock`), self-check `TestDeviceListLock` in `eafix-test.h`. Code claims are [verified, disassembly of the Steam 1.67 exe] unless marked otherwise.

## Release facts

| | |
|---|---|
| Key | `[EaCrashFixes] DeviceListLock=1` in `ts3native.ini`, on by default; 0 = the game's own behaviour. Read once at start |
| Player gets | fewer crashes that come minutes after a Sim changed clothes, aged up or was made, in code that has nothing to do with it [expected, not measured] |
| Builds | Steam 1.67. Retail 1.67 and EA 1.69: the asi logs `SKIP ea fix: DeviceListLock`, nothing is changed |
| Hooks | entry detours at `0x610500` (add) and `0x610550` (remove), bytes checked first |
| Readable | export `ts3native_devlist` (docs/registry.md), `ea fix: DeviceListLock` lines in `ts3native.log` |
| Save data, scripts, tuning | not touched |
| Proof | offline only (see Proof status); no game run, no speed measured |

## The fault

- The graphics device (`[0x11CECC8]`) keeps a circular doubly linked list of everything that must hear about a device loss or reset. Head at device `+0xE4`, links in the listener at `+4` (next) and `+8` (prev). Members: each CAS SimBuilder, lot imposters, the thumbnail renderer, lighting and others.
- Add `0x610500` and remove `0x610550` first search the list (`0x619B60`), then write the links (remove through `0x6104B0`). None of the four takes a lock.
- A script's SimBuilder is made on the calling script thread (`0x5A52D0`) and registers itself in its constructor. Its destructor runs later from a message (`0x5AD500`), which also frees the block. That the message arrives on another thread is [inferred].
- Two adds at the same moment: both read the same old tail. One listener ends up in the chain, the other is named only by `head.prev`. When that second one is removed, the search does not reach it, and the game's remove returns without a word. The block is freed while `head.prev` still names it. The next add writes `[old tail] + 4 = new listener`: a pointer into word `+4` of whatever owns that memory by then. The new listener is not reached either, so its own remove fails the same way: one race keeps doing damage for the rest of the session.
- Six crash logs show that picture: a word `+4` that holds a pointer to a SimBuilder's links, whose `next` is the list head. In five of them, and in the one of PR #1008 (its docs/540, not merged yet), it was a waiting render message. The freed listener itself was never seen, so the race is [inferred].

## The fix

- Both functions run whole under one shared recursive lock.
- Inside the lock the remove is checked. If the game's search did not reach the listener and a neighbour still points to it, that neighbour is corrected as an unlink would: `prev.next` gets the listener's `next`; `next.prev` gets the last listener the forward walk reaches.
- Nothing else changes: same order, same results, same calls. A broken tail before an add is only counted and logged. So is a listener the search reaches although its own links do not agree.

## Questions settled before building

- **Calling convention.** Both are thiscall: device in `ecx`, the listener on the stack, `ret 4`. No caller reads `eax`, `ecx`, `edx` or an SSE register as a result after the call (all 36 sites checked by script). There is no jump to either function and no pointer to them in the exe.
- **Callers.** 19 direct calls to add and 17 to remove. None of the calling functions takes the engine lock `0x4E16F0` or a critical section itself before the call. Whether a function further up holds one was not traced, and it does not matter, because of the next point.
- **No deadlock.** The lock is a leaf: inside it run only add, remove, search, unlink and our link checks. The four game functions call nothing else (the whole bodies were read), our checks only read and write links, and our log lines are written after the lock is released. A thread that holds the lock never waits for anything, so no order of outer locks can close a circle. One exception, in a damaged list only: our checks read links guarded. If a link names unreadable memory, the access violation goes through the first-chance exception handlers while the lock is held, once per such read. Ours (`XcptLog`) writes its log lines there and never calls the list functions; handlers of other mods are not known. The log then has an `exception C0000005` entry with an `eip` inside ts3native: a caught read, not a crash. If a garbage collection stops a thread inside the lock, the collector itself never touches this list, and the thread goes on afterwards.
- **Called back from the walks: yes.** The walk after a reset (`0x610D91`) calls slot `+4` of each listener. For a SimBuilder that is `0x5E25E0`, which calls two build steps (`0x5E17B0`, `0x5E2050`) that can add the builder to the list. The walk holds no lock of ours, so the add takes the lock for itself, as anywhere else.
- **Added twice.** The search comes first, so a second add of a listener that is reached changes nothing. SimBuilder also keeps a flag at `+0x68`. Only when the chain is already broken, and the listener is not reached, would it be linked a second time.
- **Removed twice: normal.** When a lot's lighting is torn down, `0xAE4980` calls the manager's shutdown `0xADB6A0` (at `0xAE4994`), which removes it from the list without checking a flag (`0xADB771`). Right after that it deletes the manager, and the destructor `0xADCD70` calls the same shutdown again (`0xADCD87`). The second remove finds nothing, and no neighbour points to the object, so neither the game nor the fix writes anything.

## The walks stay as they are

Two walks go over this list: `0x610590` (device lost: slot 0 of each listener) and `0x610D91` (after the reset: slot `+4`). The loop at `0x610D40` goes over another list, at `+0xD8`, with its own add and remove (`0x610370`, `0x610390`).

- A lock around a walk would be held during the callbacks, which build textures and call the driver. That could deadlock.
- A copy of the pointers taken under the lock would let a walk call a listener that was freed since. The walk of today reads the next link after each callback and sees such a remove. The copy could be worse than the original.
- Not covered: a listener that is freed without any remove call. The lock can't help there. The destructors of all listener classes were not checked.
- Also left open: a listener removed and freed by another thread just while a walk stands on it. Walks run only when the graphics device is lost or its mode changes. An add during a walk is harmless: the new listener's own links are written before the chain points to it.

## Log and counters

`ts3native_devlist`, ten `LONG`: `on`, `adds`, `removes`, `addOff`, `removeOff` (not on the main thread), `waits` (a thread found another one inside), `noFind`, `unlinked`, `badTail`, `oddLinks`. Lines, the first 20 of each kind:

- `add on thread ...` and `remove on thread ...`: not the main thread, with the thread, object, vtable and caller. They show which threads use the list.
- `remove of object ..., which is not in the list`: harmless, see "Removed twice". It has its own 20 lines, so it can't use up those for damage.
- `remove did not find object ..., unlinked there`: a neighbour still pointed to it. `remove found a badly linked object ...`: reached, but its own links did not agree. These two share 20 lines.
- `broken tail before an add`: `head.prev` names something that does not point back.
- `DeviceListLock totals at world load / world quit`: all counters, up to 50 times.

`noFind` above 0 is normal (see "Removed twice"). With the lock on, `unlinked`, `badTail` and `oddLinks` should stay 0. If one rises, either a listener was freed without a remove, or something else writes into this list.

## Other builds

The exe files of retail 1.67 and EA 1.69 are not on the build machine, and the neighbouring rows of the address tables are not shifted by one constant. The two functions can't be proven there, so their rows are 0 and the part stands down with a log line. `tools/ea-ini.ts` writes the key as 0 for EA.

## Proof status

Two game runs of ten minutes each, Bridgeport, 1 January 2027 (repro `devlist-age-outfit`: 36 age-ups, outfit changes of 12 townies at a time, new Sims, one save, back to the main menu):

- Lock on (multi-11on): no crash, steps done. 597 adds, 319 of them on the sim thread and the rest on the main thread; 339 removes, all on the main thread. So two threads do share the list. They never met in this run (`waited` 0), and `unlinked`, `broken tail` and `odd links` stayed 0.
- Lock off with `[UafCheck]` on blocks of 640 bytes (multi-11off): no crash. 4937 freed blocks were held and none was written to, so the old fault did not show in these ten minutes.

Both logs have one caught read error (`exception C0000005` at 0x7763C4EE) directly before a `yieldrefuse` line with unreadable records. It comes with the lock off too, so it is not from this fix.

What is proven: two threads use the list in a real game, and the lock does no harm in this run. What is not: that a real game crash goes away, because the fault is rare and was only made outside the game.

Offline:

- Self-check: order and results as the game's, second add, remove of a stranger (also more often than there are log lines), a listener only `head.prev` names, a broken tail, two threads (one inside at a time, the list whole at the end).
- The game's own two functions, read from a local exe into a small test program (not in the repository), were called by two threads. Without the lock the list was damaged in each of six runs, and a removed listener was still named by the head; one of the runs then hung in the broken chain. With `DeviceListLock` installed on the same bytes, 200,000 rounds of four adds and four removes ended with an empty, whole list.
- That shows the fault and the fix in the functions themselves. It does not show how often two threads meet in the game, or that this was the cause of every one of the six crashes.

`[UafCheck]` limited to 640 bytes (a SimBuilder is `0x280`) with the key at 0 is the test that can show the old fault in the game: a write at offset 4 of a freed block. `DrainDestroyGuard` of PR #1008, if merged, skips the bad call in the render message case only and is still useful beside this.
